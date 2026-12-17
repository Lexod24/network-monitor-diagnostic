using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal enum InventoryReadState { Complete, KeyAbsent, AccessDenied, Incomplete, SystemError }

    internal sealed class StrictInventoryResult
    {
        internal readonly InventoryReadState State;
        internal readonly IList<InstalledApplication> Entries;

        internal StrictInventoryResult(InventoryReadState state, List<InstalledApplication> entries = null)
        {
            State = state;
            Entries = entries == null ? null : entries.AsReadOnly();
        }
    }

    internal static class StrictInventoryReader
    {
        internal static StrictInventoryResult Read(IApplicationRegistry source, ApplicationIdentity target)
        {
            bool readingEntries = false;
            try
            {
                bool x64 = source.Is64BitOperatingSystem;
                if (target == null || !ValidKey(target.SubKey) ||
                    (target.Hive != RegistryHive.CurrentUser && target.Hive != RegistryHive.LocalMachine) ||
                    (target.View != RegistryView.Registry32 && !(x64 && target.View == RegistryView.Registry64)))
                    return new StrictInventoryResult(InventoryReadState.Incomplete);

                var views = x64 ? new[] { RegistryView.Registry32, RegistryView.Registry64 }
                    : new[] { RegistryView.Registry32 };
                var entries = new List<InstalledApplication>();
                var snapshots = new Dictionary<Tuple<RegistryHive, RegistryView>, HashSet<string>>();
                IDictionary<string, object> original = null;
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (var view in views)
                {
                    var keys = source.SubKeys(hive, view);
                    if (keys == null) return new StrictInventoryResult(InventoryReadState.Incomplete);
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    snapshots.Add(Tuple.Create(hive, view), names);
                    foreach (var key in keys)
                    {
                        if (!ValidKey(key) || !names.Add(key))
                            return new StrictInventoryResult(InventoryReadState.Incomplete);
                        readingEntries = true;
                        var values = source.Read(hive, view, key);
                        // A key observed during enumeration must still be readable.
                        if (values == null) return new StrictInventoryResult(InventoryReadState.Incomplete);
                        readingEntries = false;
                        entries.Add(ApplicationEntryParser.Parse(hive, view, key, values));
                        if (hive == target.Hive && view == target.View &&
                            key.Equals(target.SubKey, StringComparison.OrdinalIgnoreCase))
                            original = new Dictionary<string, object>(values, StringComparer.OrdinalIgnoreCase);
                    }
                }

                // Keep both views, including duplicates. A changing inventory cannot prove absence.
                foreach (var pair in snapshots)
                {
                    var current = source.SubKeys(pair.Key.Item1, pair.Key.Item2);
                    if (current == null || current.Length != pair.Value.Count || !pair.Value.SetEquals(current))
                        return new StrictInventoryResult(InventoryReadState.Incomplete);
                }
                readingEntries = true;
                var last = source.Read(target.Hive, target.View, target.SubKey);
                if (!SameTarget(original, last)) return new StrictInventoryResult(InventoryReadState.Incomplete);
                return new StrictInventoryResult(original != null ? InventoryReadState.Complete : InventoryReadState.KeyAbsent, entries);
            }
            catch (Exception e)
            {
                if (e is UnauthorizedAccessException || e is SecurityException)
                    return new StrictInventoryResult(InventoryReadState.AccessDenied);
                if (e is IOException && readingEntries)
                    return new StrictInventoryResult(InventoryReadState.Incomplete);
                if (e is IOException || e is ArgumentException || e is InvalidOperationException || e is NotSupportedException)
                    return new StrictInventoryResult(InventoryReadState.SystemError);
                throw;
            }
        }

        private static bool SameTarget(IDictionary<string, object> before, IDictionary<string, object> after)
        {
            if (before == null || after == null) return before == after;
            if (before.Count != after.Count) return false;
            foreach (var pair in after)
            {
                object original;
                if (!before.TryGetValue(pair.Key, out original) ||
                    !System.Collections.StructuralComparisons.StructuralEqualityComparer.Equals(original, pair.Value))
                    return false;
            }
            return true;
        }

        private static bool ValidKey(string key)
        {
            return !String.IsNullOrWhiteSpace(key) && key.IndexOfAny(new[] { '\\', '\0' }) < 0;
        }
    }
}
