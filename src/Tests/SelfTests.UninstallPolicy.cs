using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class PolicyRegistry : IApplicationRegistry
        {
            internal const string Own = @"C:\Tools\Monitor";
            internal string Key = "Example";
            internal readonly Dictionary<string, object> Values = new Dictionary<string, object>
            {
                { "DisplayName", "Example" }, { "Publisher", "Example Labs" },
                { "UninstallString", @"C:\Tools\Example\remove.exe" }
            };
            internal RegistryHive? Hive = RegistryHive.CurrentUser;
            internal bool Both;
            internal Action<Dictionary<string, object>> Change;
            public bool Is64BitOperatingSystem { get { return true; } }

            public string[] SubKeys(RegistryHive hive, RegistryView view)
            {
                if ((Hive.HasValue && Hive != hive) || (!Both && view == RegistryView.Registry64))
                    return new string[0];
                return new[] { Key };
            }

            public IDictionary<string, object> Read(RegistryHive hive, RegistryView view, string key)
            {
                var copy = new Dictionary<string, object>(Values);
                if (view == RegistryView.Registry64 && Change != null) Change(copy);
                return copy;
            }

            internal ApplicationInventoryResult Result()
            {
                return ApplicationInventoryResult.Read(this, Own);
            }
        }

        private static void TestUninstallPolicy(List<string> results)
        {
            Action<bool, string> check = (ok, name) =>
                results.Add((ok ? "PASS" : "FAIL") + " | uninstall policy | " + name);
            Action<PolicyRegistry, ProtectionReason, bool, string> expect = (source, reason, visible, name) =>
            {
                var list = source.Result().Entries;
                check(list.Count == 1 && list[0].Visible == visible && list[0].Reason == reason &&
                    list[0].CanUninstall == (visible && reason == ProtectionReason.None), name);
            };
            var f = new PolicyRegistry();
            var v = f.Values;
            v["SystemComponent"] = 0;
            v["NoRemove"] = 0;
            v["ParentKeyName"] = "parent";
            v["ReleaseType"] = "Update";
            var app = ApplicationInventory.Read(f).Single();
            check(app.SystemComponent == 0 && app.NoRemove == 0 &&
                app.ParentKeyName == "parent" && app.ReleaseType == "Update", "four metadata fields");
            v["SystemComponent"] = v["NoRemove"] = "1";
            v["ParentKeyName"] = v["ReleaseType"] = 1;
            app = ApplicationInventory.Read(f).Single();
            check(app.SystemComponent == null && app.NoRemove == null &&
                app.ParentKeyName == null && app.ReleaseType == null, "wrong types absent");
            f = new PolicyRegistry();
            v = f.Values;
            app = ApplicationInventory.Read(f).Single();
            check(app.SystemComponent == null && app.NoRemove == null &&
                app.ParentKeyName == null && app.ReleaseType == null, "missing flags absent");
            foreach (string name in new[] { null, "  ", "kb1234", " UPDATE   FOR Example " })
            {
                v["DisplayName"] = name;
                check(f.Result().Entries.All(x => !x.Visible), "hidden name [" + name + "]");
            }
            v["DisplayName"] = "Example";
            foreach (string release in new[] { "Update", "HOTFIX", "Service Pack", "Security  Update", "Update Rollup" })
            {
                v["ReleaseType"] = release;
                expect(f, ProtectionReason.WindowsComponent, false, "hidden " + release);
            }
            v.Remove("ReleaseType");
            v["ParentKeyName"] = "Parent";
            expect(f, ProtectionReason.WindowsComponent, false, "parent");
            v.Remove("ParentKeyName");
            v["SystemComponent"] = 1;
            expect(f, ProtectionReason.WindowsComponent, false, "system");
            v.Remove("SystemComponent");
            v["NoRemove"] = 1;
            expect(f, ProtectionReason.NoRemove, true, "NoRemove");
            v.Remove("NoRemove");
            v["UninstallString"] = " ";
            expect(f, ProtectionReason.NoUninstallCommand, true, "missing command");
            f = new PolicyRegistry();
            v = f.Values;
            v["Publisher"] = null;
            expect(f, ProtectionReason.Ambiguous, true, "unknown publisher");
            v["Publisher"] = "Microsoft";
            expect(f, ProtectionReason.MicrosoftPublisher, true, "Microsoft publisher");
            v["Publisher"] = "Example";
            v["InstallLocation"] = @"..\unknown";
            expect(f, ProtectionReason.Ambiguous, true, "relative folder");
            v.Remove("InstallLocation");
            v["WindowsInstaller"] = 1;
            expect(f, ProtectionReason.Ambiguous, true, "MSI without product code");
            v.Remove("WindowsInstaller");
            v["Publisher"] = "Logitech";
            v["DisplayName"] = "Logitech G HUB";
            expect(f, ProtectionReason.None, true, "Logitech G HUB");
            v["Publisher"] = "Discord Inc.";
            v["DisplayName"] = "Discord";
            expect(f, ProtectionReason.None, true, "Discord HKCU");
            v["DisplayName"] = "Știință  Édition";
            v["InstallLocation"] = PolicyRegistry.Own + "Plus";
            expect(f, ProtectionReason.None, true, "diacritics and sibling path");
            v["InstallLocation"] = PolicyRegistry.Own + @"\bin";
            expect(f, ProtectionReason.OwnApplication, true, "own folder");
            v.Remove("InstallLocation");
            v["UninstallString"] = "\"c:\\tools\\MONITOR\\remove.exe\" /x";
            expect(f, ProtectionReason.OwnApplication, true, "own command");
            f = new PolicyRegistry { Key = "{5AA03A60-1278-4B18-9A25-4B7A443A6E48}_is1" };
            expect(f, ProtectionReason.OwnApplication, true, "own key");
            f = new PolicyRegistry();
            var culture = Thread.CurrentThread.CurrentCulture;
            try
            {
                Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
                Action<string, ProtectionReason> named = (name, reason) =>
                {
                    f.Values["DisplayName"] = name;
                    expect(f, reason, true, name);
                };
                named("  NETWORK  & SYSTEM MONITOR ", ProtectionReason.OwnApplication);
                foreach (var name in new[] { "Windows Update", "Microsoft Windows 11", "Windows Component" })
                    named(name, ProtectionReason.WindowsComponent);
                foreach (var name in new[] { "Microsoft Visual C++ 2022 Redistributable", ".NET Runtime 8",
                    "Windows Desktop Runtime", "WebView2 Runtime", "DirectX End-User Runtime" })
                    named(name, ProtectionReason.Runtime);
                foreach (var name in new[] { "Windows Driver Package", "NVIDIA Graphics Driver",
                    "Realtek High Definition Audio Driver", "AMD Chipset Software", "Intel Network Adapter Driver" })
                    named(name, ProtectionReason.Driver);
                foreach (var name in new[] { "Microsoft Defender", "Example Antivirus", "Endpoint Protection" })
                    named(name, ProtectionReason.Security);
                f.Values["Publisher"] = " MICROSOFT   CORPORATION ";
                named("Visual Studio Code", ProtectionReason.MicrosoftPublisher);
            }
            finally { Thread.CurrentThread.CurrentCulture = culture; }

            f.Hive = null;
            f.Both = true;
            var pair = f.Result().Entries;
            check(pair.Count == 2 && pair.Select(x => x.Application.Identity.Hive).Distinct().Count() == 2 &&
                pair.All(x => !x.CanUninstall), "VS Code user and machine");
            foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
            {
                f = new PolicyRegistry { Both = true, Hive = hive };
                check(f.Result().Entries.Count == 1, hive + " equal views");
                f.Change = data => data["InstallDate"] = "bad";
                f.Values["InstallDate"] = "invalid";
                check(f.Result().Entries.Count == 2, hive + " differing raw dates");
                f.Change = data => data["QuietUninstallString"] = "different";
                check(f.Result().Entries.Count == 2, hive + " differing quiet commands");
                f.Change = data => data["NoRemove"] = 0;
                var conflict = f.Result().Entries;
                check(conflict.Count == 2, hive + " missing versus zero");
                check(conflict.All(x => !x.CanUninstall && x.Reason == ProtectionReason.Ambiguous),
                    hive + " conflicting views blocked");
            }
        }
    }
}
