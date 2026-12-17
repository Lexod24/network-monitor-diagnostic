using System;
using System.Collections;
using System.Collections.Generic;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal sealed class ApplicationDeduplicator
    {
        private readonly Dictionary<Tuple<RegistryHive, string>, IDictionary<string, object>> first =
            new Dictionary<Tuple<RegistryHive, string>, IDictionary<string, object>>();
        private readonly HashSet<Tuple<RegistryHive, string>> conflicts =
            new HashSet<Tuple<RegistryHive, string>>();

        internal bool Conflicts(ApplicationIdentity id)
        {
            return conflicts.Contains(Tuple.Create(id.Hive, id.SubKey));
        }

        // Inventory visits Registry32 first. Compare raw values before parsing can turn
        // distinct malformed dates or value types into the same missing field.
        internal bool Keep(RegistryHive hive, RegistryView view, string key, IDictionary<string, object> values)
        {
            var id = Tuple.Create(hive, key);
            if (view == RegistryView.Registry32)
            {
                first[id] = new Dictionary<string, object>(values, StringComparer.Ordinal);
                return true;
            }
            IDictionary<string, object> previous;
            if (!first.TryGetValue(id, out previous)) return true;
            if (SameValues(previous, values)) return false;
            conflicts.Add(id);
            return true;
        }

        private static bool SameValues(IDictionary<string, object> first, IDictionary<string, object> second)
        {
            if (first.Count != second.Count) return false;
            foreach (var item in second)
            {
                object original;
                if (!first.TryGetValue(item.Key, out original)) return false;
                if (original != null && item.Value != null && original.GetType() != item.Value.GetType())
                    return false;
                if (!StructuralComparisons.StructuralEqualityComparer.Equals(original, item.Value)) return false;
            }
            return true;
        }
    }
}
