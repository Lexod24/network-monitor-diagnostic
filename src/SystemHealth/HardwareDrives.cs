using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NetworkMonitorApp
{
    internal sealed class DriveMetric
    {
        internal string Name;
        internal long TotalBytes;
        internal long FreeBytes;
        internal bool IsSystem;
        internal int Severity;
    }

    internal sealed class HardwareAlert { internal string Key; internal int Severity; internal string Message; }

    internal sealed class HardwareDrives
    {
        private readonly IHardwareVolumes volumes;
        internal HardwareDrives(IHardwareVolumes volumes) { this.volumes = volumes; }

        internal List<DriveMetric> BuildDriveSummary(AppLanguage currentLanguage, List<HardwareAlert> alerts)
        {
            List<DriveMetric> drives = new List<DriveMetric>();
            foreach (IHardwareVolume drive in volumes.Drives().Where(delegate(IHardwareVolume d) { return d.IsReady && d.DriveType == DriveType.Fixed; }).OrderBy(delegate(IHardwareVolume d) { return d.Name; }))
            {
                long total = drive.TotalSize, free = drive.AvailableFreeSpace;
                bool system = String.Equals(volumes.SystemRoot, drive.Name, StringComparison.OrdinalIgnoreCase);
                int severity = HardwareAlertPolicy.DiskSeverity(free, total, system);
                alerts.Add(new HardwareAlert { Key = "disk:" + drive.Name, Severity = severity, Message = Localization.Pair(currentLanguage, "Low disk space on ", "Spațiu redus pe ") + drive.Name + ": " + HardwareText.FormatBytes(free) + Localization.Pair(currentLanguage, " free", " liberi") });
                drives.Add(new DriveMetric { Name = drive.Name.TrimEnd('\\'), TotalBytes = total, FreeBytes = free, IsSystem = system, Severity = severity });
            }
            return drives;
        }
    }
}
