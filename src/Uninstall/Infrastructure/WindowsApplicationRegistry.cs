using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal sealed class WindowsApplicationRegistry : IApplicationRegistry
    {
        private const string Root = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        private static readonly string[] Fields = {
            "DisplayName", "Publisher", "DisplayVersion", "InstallDate", "EstimatedSize",
            "InstallLocation", "UninstallString", "QuietUninstallString", "DisplayIcon", "WindowsInstaller",
            "SystemComponent", "ParentKeyName", "ReleaseType", "NoRemove"
        };

        public bool Is64BitOperatingSystem { get { return Environment.Is64BitOperatingSystem; } }

        public string[] SubKeys(RegistryHive hive, RegistryView view)
        {
            using (var basis = RegistryKey.OpenBaseKey(hive, view))
            using (var root = basis.OpenSubKey(Root, false))
                return root == null ? new string[0] : root.GetSubKeyNames();
        }

        public IDictionary<string, object> Read(RegistryHive hive, RegistryView view, string subKey)
        {
            using (var basis = RegistryKey.OpenBaseKey(hive, view))
            using (var entry = basis.OpenSubKey(Root + "\\" + subKey, false))
            {
                if (entry == null) return null;
                var values = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                foreach (string field in Fields)
                {
                    object value = entry.GetValue(field, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                    if (value != null) values.Add(field, value);
                }
                return values;
            }
        }
    }
}
