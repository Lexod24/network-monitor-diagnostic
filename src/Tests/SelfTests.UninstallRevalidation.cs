using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class RecheckFake : IApplicationRegistry, IExecutableIdentityReader, IMsiProductQuery, ICommandFiles
        {
            internal const string Own = @"C:\Tools\Monitor";
            internal const string Location = @"C:\Tools\Sample";
            internal readonly ExecutableIdentity Expected = new ExecutableIdentity(1, 2, 3, 4, 5);
            internal ExecutableIdentity Current;
            internal ApplicationIdentity Target;
            internal UninstallPlan Confirmed;
            internal MsiProductState State = MsiProductState.Installed;
            internal string Mode = "";
            internal bool Link;
            internal bool LeaseOpen;
            internal string LeaseMode { get; set; }
            public ExecutableLease Acquire(string path)
            {
                if (LeaseMode == "blocked") return null;
                LeaseOpen = true;
                var identity = LeaseMode == "changed" ? new ExecutableIdentity(9,2,3,4,5) : Current;
                return new ExecutableLease(path, identity, () =>
                {
                    LeaseOpen = false;
                    if (LeaseMode == "throw on dispose") throw new InvalidOperationException();
                });
            }
            internal string TestKey = "example";
            internal readonly Dictionary<string, object> Values = new Dictionary<string, object> {
                { "DisplayName", "Sample" }, { "Publisher", "Example" }, { "InstallLocation", Location },
                { "UninstallString", Location + @"\remove.exe /remove" }
            };
            private readonly PlanFiles files = new PlanFiles();

            internal RecheckFake(bool installer = false)
            {
                Current = Expected;
                if (installer)
                {
                    Values["WindowsInstaller"] = 1;
                    Values["UninstallString"] = "msiexec /I";
                }
                var inventory = ApplicationInventoryResult.Read(this, Own);
                var item = inventory.Entries[0];
                Target = item.Application.Identity;
                Confirmed = UninstallCommandPolicy.Build(item, inventory, this);
            }

            internal RevalidationResult Check()
            {
                return UninstallRevalidation.Check(Target, Confirmed, Expected, this, Own, this, this, this);
            }

            public bool Is64BitOperatingSystem { get { return true; } }
            public string[] SubKeys(RegistryHive hive, RegistryView view)
            {
                if (Mode == "denied") throw new UnauthorizedAccessException();
                if (Mode == "error") throw new IOException();
                if (Mode == "absent" || hive != RegistryHive.CurrentUser ||
                    (view == RegistryView.Registry64 && Mode != "duplicate" && Mode != "conflict"))
                    return new string[0];
                string key = Values.ContainsKey("WindowsInstaller") ? MsiApiFake.Code : TestKey;
                return Mode == "shared" ? new[] { key, "other" } : new[] { key };
            }

            public IDictionary<string, object> Read(RegistryHive hive, RegistryView view, string key)
            {
                if (Mode == "absent" || Mode == "incomplete") return null;
                if (key == "other") return new Dictionary<string, object> { { "InstallLocation", Location } };
                var data = new Dictionary<string, object>(Values);
                if (Mode == "conflict" && view == RegistryView.Registry64) data["DisplayVersion"] = "2";
                return data;
            }

            public string SystemFolder { get { return files.SystemFolder; } }
            public string[] Roots { get { return files.Roots; } }
            public string[] Denied { get { return files.Denied; } }
            public bool Fixed(string drive) { return files.Fixed(drive); }
            public FileAttributes Attributes(string path)
            {
                return Link && path == Location ? FileAttributes.ReparsePoint : files.Attributes(path);
            }
            public ExecutableIdentity Read(string path) { return path == Confirmed.Executable ? Current : null; }
            public MsiProductState Query(ApplicationIdentity target) { return State; }
        }

        private static void TestUninstallRevalidation(List<string> results)
        {
            Action<string,RevalidationReason,Action<RecheckFake>,bool> expect = (name, reason, change, installer) =>
            {
                var fake = new RecheckFake(installer);
                change(fake);
                var result = fake.Check();
                bool ok = result.Reason == reason && result.Approved == (reason == RevalidationReason.None);
                results.Add((ok ? "PASS" : "FAIL") + " | revalidation | " + name);
            };
            expect("EXE approved", RevalidationReason.None, f => { }, false);
            expect("MSI approved", RevalidationReason.None, f => { }, true);
            expect("same HKCU in both views", RevalidationReason.None, f => f.Mode = "duplicate", false);
            expect("conflicting views", RevalidationReason.Protected, f => f.Mode = "conflict", false);
            expect("removed key", RevalidationReason.KeyAbsent, f => f.Mode = "absent", false);
            expect("partial inventory", RevalidationReason.Incomplete, f => f.Mode = "incomplete", false);
            expect("access denied", RevalidationReason.AccessDenied, f => f.Mode = "denied", false);
            expect("system error", RevalidationReason.SystemError, f => f.Mode = "error", false);
            expect("protected", RevalidationReason.Protected, f => f.Values["NoRemove"] = 1, false);
            expect("own application", RevalidationReason.Protected, f => f.Values["InstallLocation"] = RecheckFake.Own, false);
            expect("hidden", RevalidationReason.Protected, f => f.Values["SystemComponent"] = 1, false);
            expect("fingerprint", RevalidationReason.FingerprintChanged, f => f.Values["DisplayVersion"] = "2", false);
            expect("shared folder", RevalidationReason.SharedFolder, f => f.Mode = "shared", false);
            expect("new junction", RevalidationReason.UnsafeFile, f => f.Link = true, false);
            expect("unreadable file", RevalidationReason.UnsafeFile, f => f.Current = null, false);
            expect("volume", RevalidationReason.FileChanged, f => f.Current = new ExecutableIdentity(9,2,3,4,5), false);
            expect("ID low", RevalidationReason.FileChanged, f => f.Current = new ExecutableIdentity(1,9,3,4,5), false);
            expect("ID high", RevalidationReason.FileChanged, f => f.Current = new ExecutableIdentity(1,2,9,4,5), false);
            expect("size", RevalidationReason.FileChanged, f => f.Current = new ExecutableIdentity(1,2,3,9,5), false);
            expect("write time", RevalidationReason.FileChanged, f => f.Current = new ExecutableIdentity(1,2,3,4,9), false);
            expect("MSI file changed", RevalidationReason.FileChanged, f => f.Current = new ExecutableIdentity(1,2,3,4,9), true);
            foreach (var kind in new[] { PlanKind.Fallback, PlanKind.Refused })
                expect(kind.ToString(), RevalidationReason.InvalidPlan, f =>
                    f.Confirmed = new UninstallPlan(kind, PlanReason.Ineligible, f.Confirmed.Fingerprint), false);
            foreach (string part in new[] { "type", "exe", "arguments", "product" })
                expect("changed " + part, RevalidationReason.PlanChanged, f =>
                {
                    var p = f.Confirmed;
                    f.Confirmed = new UninstallPlan(part == "type" ? PlanKind.Msi : p.Kind, p.Reason, p.Fingerprint,
                        part == "exe" ? "other.exe" : p.Executable, part == "arguments" ? "/other" : p.Arguments,
                        part == "product" ? Guid.Empty : p.ProductCode);
                }, false);
            foreach (MsiProductState state in Enum.GetValues(typeof(MsiProductState)))
                if (state != MsiProductState.Installed)
                    expect("MSI " + state, RevalidationReason.MsiNotInstalled, f => f.State = state, true);
        }
    }
}
