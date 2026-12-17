using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class PlanFiles : ICommandFiles
        {
            public string SystemFolder { get { return @"C:\Windows\System32"; } }
            public string[] Roots { get { return new[] { @"C:\Program Files", @"C:\Data" }; } }
            public string[] Denied { get { return new[] { @"C:\Windows", @"C:\Temp" }; } }
            public bool Fixed(string drive) { return drive == @"C:\"; }
            public FileAttributes Attributes(string path)
            {
                if (path.Contains("missing")) throw new FileNotFoundException();
                if (path.Contains("link")) return FileAttributes.ReparsePoint;
                return path.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ?
                    FileAttributes.Normal : FileAttributes.Directory;
            }
        }

        private static void TestUninstallCommands(List<string> results)
        {
            Action<bool,string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | command plan | " + name);
            const string dir = @"C:\Tools\Sample App";
            const string exe = dir + @"\remove.exe";
            var files = new PlanFiles();
            var inventory = new ApplicationInventoryResult();
            var app = new InstalledApplication { DisplayName = "Sample", Publisher = "Example",
                InstallLocation = dir, QuietUninstallString = "cmd.exe", WindowsInstaller = 1 };
            var item = new ApplicationDecision { Application = app, Visible = true };
            inventory.Entries.Add(item);
            Func<string,UninstallPlan> plan = command =>
            {
                app.UninstallString = command;
                return UninstallCommandPolicy.Build(item, inventory, files);
            };
            Action<string,PlanReason,string> fallback = (command, reason, name) =>
            {
                var value = plan(command);
                check(value.Kind == PlanKind.Fallback && value.Reason == reason &&
                    value.Executable == null && value.Arguments == null, name);
            };
            var id = new Guid("12345678-4321-4321-4321-123456789012");
            app.Identity = new ApplicationIdentity(RegistryHive.LocalMachine, RegistryView.Registry64, id.ToString("B"), id);
            foreach (var flag in new[] { "/I", "/X" })
            {
                var msi = plan("msiexec " + flag + "{11111111-2222-3333-4444-555555555555} /quiet /forcerestart");
                check(msi.Kind == PlanKind.Msi && msi.ProductCode == id && msi.Arguments == "/x" + id.ToString("B") &&
                    msi.Executable == files.SystemFolder + @"\msiexec.exe", "own MSI code " + flag);
            }
            app.WindowsInstaller = null;
            fallback("msiexec /x", PlanReason.InvalidMsi, "missing installer flag");
            app.Identity = new ApplicationIdentity(RegistryHive.CurrentUser, RegistryView.Registry32, "sample", null);
            app.WindowsInstaller = 1;
            fallback(exe, PlanReason.InvalidMsi, "invalid GUID");
            app.WindowsInstaller = null;
            var quoted = plan("\"" + exe + "\" /remove \"Mode 2\"");
            check(quoted.Kind == PlanKind.Exe && quoted.Executable == exe &&
                quoted.Arguments == "/remove \"Mode 2\"", "quoted path and arguments");
            var plain = plan(exe);
            check(plain.Kind == PlanKind.Exe && plain.Executable == exe && plain.Arguments == "", "unquoted spaces");
            check(!String.IsNullOrEmpty(plain.Fingerprint) && plain.Fingerprint != quoted.Fingerprint &&
                plain.Fingerprint == plan(exe).Fingerprint, "stable command fingerprint");
            foreach (char c in "&|><^%;" + (char)96 + "$\0\r\n\"")
                fallback(exe + " /a" + c, PlanReason.Arguments, "argument U+" + ((int)c).ToString("X4"));
            foreach (string name in new[] { "cmd", "powershell", "pwsh", "rundll32", "wscript", "cscript", "mshta", "python" })
                fallback(dir + "\\" + name + ".exe", PlanReason.Interpreter, "blocked " + name);
            fallback(exe + " run.ps1", PlanReason.Arguments, "script argument");
            fallback(dir + @"\missing.exe", PlanReason.UnsafeFile, "missing file");
            fallback(dir + @"\link.exe", PlanReason.UnsafeFile, "linked file");
            fallback(dir + @"\link\run.exe", PlanReason.UnsafeFile, "linked parent");
            fallback(@"\\host\share\a.exe", PlanReason.InvalidCommand, "UNC");
            fallback(@"..\a.exe", PlanReason.InvalidCommand, "relative");
            fallback(dir + @"\..\a.exe", PlanReason.InvalidCommand, "traversal");
            fallback("remove.exe", PlanReason.InvalidCommand, "no PATH");
            fallback(@"%TEMP%\remove.exe", PlanReason.Variables, "command variable");
            fallback(@"C:\Data\Package Cache\Bundle\setup.exe", PlanReason.PackageCache, "Burn");
            fallback(@"C:\Tools\Update.exe --uninstall", PlanReason.Squirrel, "Squirrel");
            fallback(@"C:\Temp\App\a.exe", PlanReason.DeniedPath, "temp");
            fallback(@"C:\Tools\Sample App2\a.exe", PlanReason.UnknownFolder, "prefix collision");
            app.InstallLocation = @"C:\";
            fallback(exe, PlanReason.InvalidLocation, "drive root");
            app.InstallLocation = @"%APPDATA%\Sample";
            fallback(exe, PlanReason.Variables, "location variable");
            app.InstallLocation = @"D:\Sample";
            fallback(@"D:\Sample\r.exe", PlanReason.InvalidLocation, "nonfixed volume");
            app.InstallLocation = null;
            const string known = @"C:\Program Files\Sample\remove.exe";
            check(plan(known).Kind == PlanKind.Exe, "unique known folder");
            inventory.Entries.Add(new ApplicationDecision { Application = new InstalledApplication {
                InstallLocation = @"C:\Program Files\Sample" } });
            fallback(known, PlanReason.SharedFolder, "hidden co-owner");
            item.Reason = ProtectionReason.Runtime;
            check(plan(exe).Reason == PlanReason.Ineligible && plan(exe).Kind == PlanKind.Refused, "protected");
            item.Visible = false;
            item.Reason = ProtectionReason.None;
            check(plan(exe).Reason == PlanReason.Ineligible && plan(exe).Executable == null, "invisible");
        }
    }
}
