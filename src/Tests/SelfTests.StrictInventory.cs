using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class StrictRegistryFake : IApplicationRegistry
        {
            internal ApplicationIdentity Target;
            internal string Mode = "";
            internal int Reads;
            public bool Is64BitOperatingSystem { get; set; }
            public string[] SubKeys(RegistryHive hive, RegistryView view)
            {
                if (view == RegistryView.Registry64 && !Is64BitOperatingSystem)
                    throw new InvalidOperationException();
                if (Target.Hive != hive || Target.View != view) return new[] { "other" };
                if (Mode == "denied") throw new UnauthorizedAccessException();
                if (Mode == "system") throw new IOException();
                if (Mode == "absent") return new string[0];
                return new[] { "target" };
            }

            public IDictionary<string, object> Read(RegistryHive hive, RegistryView view, string key)
            {
                Reads++;
                if (key.Equals("target", StringComparison.OrdinalIgnoreCase) && Mode == "security") throw new SecurityException();
                if (key.Equals("target", StringComparison.OrdinalIgnoreCase) && (Mode == "missing" || Mode == "absent")) return null;
                if (key == "other" && Mode == "partial") throw new IOException();
                return new Dictionary<string, object> { { "DisplayName", Mode == "changed" && Reads > 4 ? "replacement" : key.ToLowerInvariant() } };
            }
        }

        private static void TestStrictInventory(List<string> results)
        {
            Action<bool,string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | strict inventory | " + name);
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                var target = new ApplicationIdentity(hive, view, "Target", null);
                var source = new StrictRegistryFake { Target = target, Is64BitOperatingSystem = true };
                string suffix = " " + hive + "/" + view;
                var full = StrictInventoryReader.Read(source, target);
                check(full.State == InventoryReadState.Complete && full.Entries.Count == 4, "complete" + suffix);
                source.Mode = "absent";
                var absent = StrictInventoryReader.Read(source, target);
                check(absent.State == InventoryReadState.KeyAbsent && absent.Entries.Count == 3, "absent" + suffix);
                foreach (string mode in new[] { "denied", "security", "missing", "partial", "system", "changed" })
                {
                    source.Mode = mode;
                    source.Reads = 0;
                    var result = StrictInventoryReader.Read(source, target);
                    var state = mode == "system" ? InventoryReadState.SystemError :
                        mode == "denied" || mode == "security" ? InventoryReadState.AccessDenied : InventoryReadState.Incomplete;
                    check(result.State == state && result.Entries == null &&
                        (state != InventoryReadState.Incomplete || source.Reads > 0), mode + suffix);
                }
            }
            var key = new ApplicationIdentity(RegistryHive.CurrentUser, RegistryView.Registry32, "target", null);
            var x86 = new StrictRegistryFake { Target = key };
            check(StrictInventoryReader.Read(x86, key).State == InventoryReadState.Complete, "32-bit views only");
        }
    }
}
