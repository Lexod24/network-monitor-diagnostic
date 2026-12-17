using System;

namespace NetworkMonitorApp
{
    internal sealed class InstalledApplication
    {
        internal ApplicationIdentity Identity { get; set; }
        internal string DisplayName { get; set; }
        internal string Publisher { get; set; }
        internal string DisplayVersion { get; set; }
        internal DateTime? InstallDate { get; set; }
        internal long? EstimatedSizeBytes { get; set; }
        internal string InstallLocation { get; set; }
        internal string UninstallString { get; set; }
        internal string QuietUninstallString { get; set; }
        internal string DisplayIcon { get; set; }
        internal int? SystemComponent { get; set; }
        internal string ParentKeyName { get; set; }
        internal string ReleaseType { get; set; }
        internal int? NoRemove { get; set; }
        internal int? WindowsInstaller { get; set; }
    }
}
