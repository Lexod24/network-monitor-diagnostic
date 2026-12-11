using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal static class MemoryOptimizerPolicy
    {
        internal const int DefaultThresholdPercent = 10;
        internal const int LowMemoryDurationSeconds = 30;
        internal const int DefaultCooldownMinutes = 5;
        internal const int MaximumProcessesPerPass = 6;

        internal static bool ShouldOptimize(bool enabled, double availablePercent, int thresholdPercent,
            DateTime? lowSince, DateTime now, DateTime? lastOptimization, int cooldownMinutes, bool foregroundIsFullScreen)
        {
            if (!enabled || foregroundIsFullScreen || availablePercent < 0 || availablePercent >= thresholdPercent) return false;
            if (!lowSince.HasValue || (now - lowSince.Value).TotalSeconds < LowMemoryDurationSeconds) return false;
            if (lastOptimization.HasValue && (now - lastOptimization.Value).TotalMinutes < Math.Max(1, cooldownMinutes)) return false;
            return true;
        }

        internal static bool CanTrimProcess(int processId, int currentProcessId, int foregroundProcessId, string processName)
        {
            if (processId <= 4 || processId == currentProcessId || processId == foregroundProcessId) return false;
            return !IsProtectedProcessName(processName);
        }

        internal static bool CanCloseApplication(int processId, int currentProcessId, string processName, bool hasUserWindow)
        {
            if (!hasUserWindow || processId <= 4 || processId == currentProcessId || IsProtectedProcessName(processName)) return false;
            string name = (processName ?? String.Empty).Trim();
            string[] protectedShellNames = new string[]
            {
                "explorer", "sihost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost",
                "SearchApp", "RuntimeBroker", "ApplicationFrameHost", "TextInputHost", "ctfmon"
            };
            return !protectedShellNames.Any(delegate(string protectedName) { return String.Equals(name, protectedName, StringComparison.OrdinalIgnoreCase); });
        }

        private static bool IsProtectedProcessName(string processName)
        {
            string name = (processName ?? String.Empty).Trim();
            if (String.IsNullOrWhiteSpace(name)) return true;
            string[] protectedNames = new string[]
            {
                "System", "Idle", "Registry", "Memory Compression", "Secure System", "smss", "csrss",
                "wininit", "winlogon", "services", "lsass", "svchost", "dwm", "fontdrvhost", "audiodg"
            };
            return protectedNames.Any(delegate(string protectedName) { return String.Equals(name, protectedName, StringComparison.OrdinalIgnoreCase); });
        }

        internal static string FormatBytes(double value, AppLanguage language)
        {
            if (Double.IsNaN(value) || Double.IsInfinity(value) || value < 0) return "—";
            string[] units = new string[] { "B", "KB", "MB", "GB", "TB" };
            int unit = 0;
            while (value >= 1024.0 && unit < units.Length - 1) { value /= 1024.0; unit++; }
            return value.ToString(unit == 0 ? "0" : "0.0", Localization.CultureFor(language)) + " " + units[unit];
        }
    }
}
