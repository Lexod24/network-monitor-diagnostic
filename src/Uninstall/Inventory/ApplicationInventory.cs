using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static class ApplicationInventory
    {
        internal static List<InstalledApplication> Read(IApplicationRegistry source)
        {
            var result = new List<InstalledApplication>();
            var views = source.Is64BitOperatingSystem
                ? new[] { RegistryView.Registry32, RegistryView.Registry64 }
                : new[] { RegistryView.Registry32 };
            foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
            foreach (var view in views)
            foreach (string key in source.SubKeys(hive, view))
            {
                IDictionary<string, object> values;
                try { values = source.Read(hive, view, key); }
                catch (UnauthorizedAccessException) { continue; }
                catch (SecurityException) { continue; }
                catch (IOException) { continue; }
                if (values != null)
                    result.Add(ApplicationEntryParser.Parse(hive, view, key, values));
            }
            return result;
        }
    }
}
