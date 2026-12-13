using System;
using System.Collections.Generic;
using System.Globalization;

namespace NetworkMonitorApp
{
    internal static class HardwareText
    {
        internal static string FormatPercent(double? value) { return value.HasValue && !Double.IsNaN(value.Value) ? value.Value.ToString("0", CultureInfo.CurrentCulture) + "%" : "—"; }
        internal static string EmptyFallback(string value) { return String.IsNullOrWhiteSpace(value) ? "—" : value.Trim(); }
        internal static string FormatBytes(long bytes)
        {
            string[] units = new string[] { "B", "KB", "MB", "GB", "TB" }; double size = Math.Max(0, bytes); int unit = 0;
            while (size >= 1024 && unit < units.Length - 1) { size /= 1024; unit++; }
            return size.ToString(unit == 0 ? "0" : "0.0", CultureInfo.CurrentCulture) + " " + units[unit];
        }

        internal static double? UsageBar(double? next)
        {
            return next.HasValue && !Double.IsNaN(next.Value) && !Double.IsInfinity(next.Value) ? Math.Max(0, Math.Min(100, next.Value)) : (double?)null;
        }

        internal static double UsedFraction(DriveMetric drive)
        {
            return drive.TotalBytes <= 0 ? 0 : 1.0 - Math.Max(0, Math.Min(1, (double)drive.FreeBytes / drive.TotalBytes));
        }

        internal static string DriveDetail(DriveMetric drive, AppLanguage language)
        {
            double freePercent = drive.TotalBytes > 0 ? 100.0 * drive.FreeBytes / drive.TotalBytes : 0;
            return FormatBytes(drive.FreeBytes) + Localization.Pair(language, " free of ", " liberi din ") + FormatBytes(drive.TotalBytes) + " · " + freePercent.ToString("0.#", CultureInfo.CurrentCulture) + Localization.Pair(language, "% free", "% liber");
        }

        internal static string Tooltip(double? cpu, double? gpu, int? ram)
        {
            string text = "CPU " + FormatPercent(cpu) + " · GPU " + FormatPercent(gpu) + " · RAM " + (ram.HasValue ? ram.Value.ToString(CultureInfo.CurrentCulture) + "%" : "—");
            return text.Length > 63 ? text.Substring(0, 63) : text;
        }

        internal static string Balloon(string message)
        {
            return message.Length > 240 ? message.Substring(0, 237) + "..." : message;
        }

        internal static string Updated(AppLanguage language, DateTime timestamp)
        {
            return Localization.Pair(language, "Automatically updated ", "Actualizat automat ") + timestamp.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
        }
    }
}
