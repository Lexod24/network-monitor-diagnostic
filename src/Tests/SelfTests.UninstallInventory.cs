using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class InventoryFake : IApplicationRegistry
        {
            internal const string Code = "{12345678-1234-1234-1234-1234567890AB}";
            internal readonly List<string> Calls = new List<string>();
            internal readonly Dictionary<string, object> Values = new Dictionary<string, object>();
            public bool Is64BitOperatingSystem { get; set; }
            internal Action<RegistryHive, RegistryView> BeforeEnumeration { get; set; }
            internal bool Faults { get; set; }

            public string[] SubKeys(RegistryHive hive, RegistryView view)
            {
                Calls.Add(hive + "/" + view);
                if (BeforeEnumeration != null) BeforeEnumeration(hive, view);
                if (Faults) return new[] { "denied", "gone", "missing", "later" };
                return new[] { Code, "invalid" };
            }

            public IDictionary<string, object> Read(RegistryHive hive, RegistryView view, string subKey)
            {
                if (subKey == "denied") throw new UnauthorizedAccessException();
                if (subKey == "gone") throw new IOException();
                if (subKey == "missing") return null;
                return Values;
            }
        }

        private static void TestUninstallInventory(List<string> results)
        {
            Action<bool, string> check = (ok, name) =>
                results.Add((ok ? "PASS" : "FAIL") + " | inventory | " + name);
            var fake = new InventoryFake { Is64BitOperatingSystem = true };
            var v = fake.Values;
            v["DisplayName"] = "Example";
            v["Publisher"] = "Vendor";
            v["DisplayVersion"] = "1.2";
            v["InstallDate"] = "20240229";
            v["EstimatedSize"] = 123;
            v["WindowsInstaller"] = 1;
            v["DisplayIcon"] = "test.ico";
            v["InstallLocation"] = "%LOCALAPPDATA%";
            v["UninstallString"] = "synthetic";
            v["QuietUninstallString"] = "synthetic quiet";
            v["SystemComponent"] = 1;
            var rows = ApplicationInventory.Read(fake);
            check(fake.Calls.OrderBy(x => x).SequenceEqual(new[] {
                "CurrentUser/Registry32", "CurrentUser/Registry64",
                "LocalMachine/Registry32", "LocalMachine/Registry64" }), "four views");
            check(rows.Count == 8 && rows.Select(x => x.Identity.Hive + "/" + x.Identity.View +
                "/" + x.Identity.SubKey).Distinct().Count() == 8, "duplicates retained");
            var app = rows.FirstOrDefault(x => x.Identity.SubKey == InventoryFake.Code);
            check(app != null && app.DisplayName == "Example" && app.Publisher == "Vendor" &&
                app.DisplayVersion == "1.2" && app.DisplayIcon == "test.ico", "unfiltered metadata");
            check(app != null && app.InstallLocation == "%LOCALAPPDATA%" &&
                app.UninstallString == "synthetic" && app.QuietUninstallString == "synthetic quiet",
                "raw strings");
            check(app != null && app.InstallDate == new DateTime(2024, 2, 29), "leap day");
            check(app != null && app.EstimatedSizeBytes == 125952L, "KB to bytes");
            check(app != null && app.Identity.ProductCode == new Guid(InventoryFake.Code), "MSI GUID");
            check(rows.Any(x => x.Identity.SubKey == "invalid" && !x.Identity.ProductCode.HasValue),
                "invalid GUID");

            fake.Is64BitOperatingSystem = false;
            fake.Calls.Clear();
            v.Clear();
            rows = ApplicationInventory.Read(fake);
            check(fake.Calls.OrderBy(x => x).SequenceEqual(new[] {
                "CurrentUser/Registry32", "LocalMachine/Registry32" }), "32-bit views");
            Func<InstalledApplication> read = () => ApplicationInventory.Read(fake)
                .FirstOrDefault(x => x.Identity.SubKey == InventoryFake.Code);
            app = read();
            check(app != null && app.DisplayName == null && app.EstimatedSizeBytes == null &&
                app.InstallDate == null && app.WindowsInstaller == null &&
                app.Identity.ProductCode == null, "absent values");
            v["DisplayName"] = "";
            v["EstimatedSize"] = 0;
            v["WindowsInstaller"] = 0;
            app = read();
            check(app != null && String.IsNullOrEmpty(app.DisplayName) &&
                app.EstimatedSizeBytes == 0 && app.Identity.ProductCode == null, "empty name and zero");
            v["DisplayName"] = 12;
            v["WindowsInstaller"] = "1";
            v["UninstallString"] = new[] { "value" };
            v["EstimatedSize"] = Int64.MaxValue;
            v["InstallDate"] = 20240101;
            app = read();
            check(app != null && app.DisplayName == null && app.WindowsInstaller == null &&
                app.Identity.ProductCode == null && app.UninstallString == null &&
                app.EstimatedSizeBytes == null && app.InstallDate == null, "wrong registry types");
            v["EstimatedSize"] = -1;
            app = read();
            check(app != null && app.EstimatedSizeBytes == 4398046510080L, "maximum DWORD");
            foreach (string date in new[] { "20230229", "20241301", "2024-01-01", "2024011", "20240101 " })
            {
                v["InstallDate"] = date;
                app = read();
                check(app != null && !app.InstallDate.HasValue, "invalid date [" + date + "]");
            }
            fake.Faults = true;
            rows = ApplicationInventory.Read(fake);
            check(rows.Count == 2 && rows.All(x => x.Identity.SubKey == "later"),
                "continue after denied vanished and missing keys");

            fake = new InventoryFake { Is64BitOperatingSystem = true };
            fake.BeforeEnumeration = (hive, view) =>
            {
                if (hive == RegistryHive.LocalMachine && view == RegistryView.Registry64)
                    throw new UnauthorizedAccessException();
            };
            const string one = "continue after one SubKeys failure";
            try
            {
                rows = ApplicationInventory.Read(fake);
                check(rows.Count == 6 && rows.All(x => x.Identity.Hive != RegistryHive.LocalMachine ||
                    x.Identity.View != RegistryView.Registry64) &&
                    rows.GroupBy(x => new { x.Identity.Hive, x.Identity.View }).Count() == 3, one);
            }
            catch (UnauthorizedAccessException) { check(false, one); }

            fake.Calls.Clear();
            fake.BeforeEnumeration = (hive, view) =>
            {
                if (view == RegistryView.Registry32) throw new IOException();
                throw new System.Security.SecurityException();
            };
            const string all = "empty inventory when all SubKeys calls fail";
            try
            {
                rows = ApplicationInventory.Read(fake);
                check(rows.Count == 0 && fake.Calls.Distinct().Count() == 4, all);
            }
            catch (IOException) { check(false, all); }
            catch (System.Security.SecurityException) { check(false, all); }
        }
    }
}
