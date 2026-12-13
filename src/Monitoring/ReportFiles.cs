using System;

namespace NetworkMonitorApp
{
    internal interface IReportStorage
    {
        DateTime UtcNow { get; }
        void OpenLogs();
        void Save(string path, string text);
    }

    internal sealed class ReportFiles
    {
        private readonly IReportStorage storage;
        private DateTime lastLaunch = DateTime.MinValue;

        internal ReportFiles(IReportStorage storage) { this.storage = storage; }

        internal void OpenLogs()
        {
            if (ShouldLaunchLogs(storage.UtcNow, ref lastLaunch)) storage.OpenLogs();
        }

        internal void Save(string path, string text) { storage.Save(path, text); }

        internal static bool ShouldLaunchLogs(DateTime nowUtc, ref DateTime lastLaunchUtc)
        {
            if ((nowUtc - lastLaunchUtc).TotalMilliseconds < 1200) return false;
            lastLaunchUtc = nowUtc;
            return true;
        }
    }
}
