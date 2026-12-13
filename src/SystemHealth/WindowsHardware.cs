using System;
using System.Collections.Generic;
using System.IO;
using System.Management;

namespace NetworkMonitorApp
{
    internal interface IHardwareQuery
    {
        IEnumerable<Func<string, object>> Rows(string query);
        int Count(string query);
    }

    internal interface IHardwareClock
    {
        DateTime Now { get; }
        DateTime UtcNow { get; }
    }

    internal interface IHardwareVolumes
    {
        IEnumerable<IHardwareVolume> Drives();
        string SystemRoot { get; }
    }

    internal interface IHardwareVolume
    {
        string Name { get; }
        bool IsReady { get; }
        DriveType DriveType { get; }
        long TotalSize { get; }
        long AvailableFreeSpace { get; }
    }

    internal sealed class WindowsHardware : IHardwareQuery, IHardwareClock, IHardwareVolumes
    {
        public DateTime Now { get { return DateTime.Now; } }
        public DateTime UtcNow { get { return DateTime.UtcNow; } }

        public IEnumerable<Func<string, object>> Rows(string query)
        {
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query))
                foreach (ManagementObject item in searcher.Get())
                {
                    ManagementObject row = item;
                    yield return property => row[property];
                }
        }

        public int Count(string query)
        {
            using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query))
                return searcher.Get().Count;
        }

        public string SystemRoot { get { return Path.GetPathRoot(Environment.SystemDirectory); } }

        public IEnumerable<IHardwareVolume> Drives()
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives()) yield return new Volume(drive);
        }

        private sealed class Volume : IHardwareVolume
        {
            private readonly DriveInfo drive;
            internal Volume(DriveInfo drive) { this.drive = drive; }
            public string Name { get { return drive.Name; } }
            public bool IsReady { get { return drive.IsReady; } }
            public DriveType DriveType { get { return drive.DriveType; } }
            public long TotalSize { get { return drive.TotalSize; } }
            public long AvailableFreeSpace { get { return drive.AvailableFreeSpace; } }
        }
    }
}
