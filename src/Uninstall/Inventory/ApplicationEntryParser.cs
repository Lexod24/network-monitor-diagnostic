using System;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static class ApplicationEntryParser
    {
        internal static InstalledApplication Parse(RegistryHive hive, RegistryView view,
            string key, IDictionary<string, object> values)
        {
            Func<string, object> get = name =>
            {
                object value;
                return values.TryGetValue(name, out value) ? value : null;
            };
            int? installer = get("WindowsInstaller") as int?;
            Guid code;
            Guid? product = installer == 1 && Guid.TryParse(key, out code) ? code : (Guid?)null;
            DateTime date;
            bool validDate = DateTime.TryParseExact(get("InstallDate") as string, "yyyyMMdd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
            // RegistryKey returns DWORD bits as a signed Int32, including values above Int32.MaxValue.
            int? size = get("EstimatedSize") as int?;
            return new InstalledApplication
            {
                Identity = new ApplicationIdentity(hive, view, key, product),
                DisplayName = get("DisplayName") as string,
                Publisher = get("Publisher") as string,
                DisplayVersion = get("DisplayVersion") as string,
                InstallDate = validDate ? date : (DateTime?)null,
                EstimatedSizeBytes = size.HasValue ? checked(unchecked((uint)size.Value) * 1024L) : (long?)null,
                InstallLocation = get("InstallLocation") as string,
                UninstallString = get("UninstallString") as string,
                QuietUninstallString = get("QuietUninstallString") as string,
                DisplayIcon = get("DisplayIcon") as string,
                SystemComponent = get("SystemComponent") as int?,
                ParentKeyName = get("ParentKeyName") as string,
                ReleaseType = get("ReleaseType") as string,
                NoRemove = get("NoRemove") as int?,
                WindowsInstaller = installer
            };
        }
    }
}
