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
    internal static class PerformanceWidgetFormatting
    {
        internal static string FormatPercent(double? value)
        {
            if (!value.HasValue || Double.IsNaN(value.Value) || Double.IsInfinity(value.Value)) return "—";
            return Math.Max(0, Math.Min(100, value.Value)).ToString("0", CultureInfo.CurrentCulture) + "%";
        }

        internal static string FormatRate(double bytesPerSecond)
        {
            if (Double.IsNaN(bytesPerSecond) || Double.IsInfinity(bytesPerSecond) || bytesPerSecond < 0) return "—";
            double bitsPerSecond = bytesPerSecond * 8.0;
            if (bitsPerSecond >= 1000000.0) return (bitsPerSecond / 1000000.0).ToString("0.#", CultureInfo.CurrentCulture) + "Mbps";
            if (bitsPerSecond >= 1000.0) return (bitsPerSecond / 1000.0).ToString("0", CultureInfo.CurrentCulture) + "Kbps";
            return bitsPerSecond.ToString("0", CultureInfo.CurrentCulture) + "bps";
        }
    }
}
