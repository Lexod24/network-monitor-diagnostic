using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;

namespace NetworkMonitorApp
{
    internal static class AutomaticCleanupPolicy
    {
        internal static bool ShouldRunOnExit(int settingValue)
        {
            return settingValue != 0;
        }

        internal static bool IsCategoryEligible(string categoryId, bool supportedBrowserRunning)
        {
            return String.Equals(categoryId, "browser-cache", StringComparison.Ordinal) && !supportedBrowserRunning;
        }

        internal static bool IsOldEnough(DateTime lastWriteUtc, DateTime cutoffUtc)
        {
            return lastWriteUtc < cutoffUtc;
        }
    }
}
