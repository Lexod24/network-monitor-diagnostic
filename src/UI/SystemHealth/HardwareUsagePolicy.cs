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
    internal static class HardwareUsagePolicy
    {
        internal const string GpuEngineQuery = "SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine";

        internal static double? AggregateGpuEngineUsage(IEnumerable<KeyValuePair<string, double>> engines)
        {
            if (engines == null) return null;
            Dictionary<string, double> totals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, double> engine in engines)
            {
                double value = engine.Value;
                if (Double.IsNaN(value) || Double.IsInfinity(value) || value < 0 || value > 100) continue;
                string name = engine.Key ?? String.Empty;
                int adapterStart = name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
                string key = adapterStart >= 0 ? name.Substring(adapterStart) : name;
                double current;
                totals.TryGetValue(key, out current);
                totals[key] = Math.Min(100.0, current + value);
            }
            bool found = false;
            double maximum = 0;
            foreach (double value in totals.Values)
            {
                if (!found || value > maximum) maximum = value;
                found = true;
            }
            return found ? (double?)maximum : null;
        }
    }
}
