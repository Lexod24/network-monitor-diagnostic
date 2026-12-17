using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    // Apply the original policy to the exact raw values validated by the strict read.
    // Re-reading the live registry here could silently lose entries on an access error.
    internal sealed class RevalidationInventory : IApplicationRegistry
    {
        private readonly IApplicationRegistry source;
        private readonly Dictionary<Tuple<RegistryHive, RegistryView>, string[]> names =
            new Dictionary<Tuple<RegistryHive, RegistryView>, string[]>();
        private readonly Dictionary<Tuple<RegistryHive, RegistryView, string>, IDictionary<string, object>> values =
            new Dictionary<Tuple<RegistryHive, RegistryView, string>, IDictionary<string, object>>();
        private bool replay;
        private bool x64;

        internal RevalidationInventory(IApplicationRegistry source) { this.source = source; }

        public bool Is64BitOperatingSystem
        {
            get
            {
                if (!replay) x64 = source.Is64BitOperatingSystem;
                return x64;
            }
        }

        public string[] SubKeys(RegistryHive hive, RegistryView view)
        {
            var key = Tuple.Create(hive, view);
            if (replay) return names[key];
            var keys = source.SubKeys(hive, view);
            if (keys != null && !names.ContainsKey(key)) names.Add(key, (string[])keys.Clone());
            return keys;
        }

        public IDictionary<string, object> Read(RegistryHive hive, RegistryView view, string subKey)
        {
            var key = Tuple.Create(hive, view, subKey);
            if (replay) return values[key];
            var entry = source.Read(hive, view, subKey);
            if (entry != null && !values.ContainsKey(key))
                values.Add(key, new Dictionary<string, object>(entry, StringComparer.OrdinalIgnoreCase));
            return entry;
        }

        internal ApplicationInventoryResult Replay(string ownDirectory)
        {
            replay = true;
            return ApplicationInventoryResult.Read(this, ownDirectory);
        }
    }
}
