using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal static class HardwareAlertPolicy
    {
        internal static int DiskSeverity(long? freeBytes, long totalBytes, bool systemDrive)
        {
            if (!freeBytes.HasValue || totalBytes <= 0 || freeBytes.Value < 0) return 0;
            double freePercent = 100.0 * freeBytes.Value / totalBytes;
            long warningBytes = systemDrive ? 15L : 5L;
            long criticalBytes = systemDrive ? 5L : 1L;
            int warningPercent = systemDrive ? 15 : 10;
            int criticalPercent = systemDrive ? 5 : 2;
            if (freeBytes.Value <= criticalBytes * 1024L * 1024L * 1024L || freePercent <= criticalPercent) return 2;
            if (freeBytes.Value <= warningBytes * 1024L * 1024L * 1024L || freePercent <= warningPercent) return 1;
            return 0;
        }

        internal static bool ShouldNotify(int previousSeverity, int currentSeverity, DateTime lastNotificationUtc, DateTime nowUtc, TimeSpan cooldown)
        {
            if (currentSeverity <= 0 || currentSeverity < previousSeverity) return false;
            return previousSeverity == 0 || currentSeverity > previousSeverity || nowUtc - lastNotificationUtc >= cooldown;
        }
    }
}
