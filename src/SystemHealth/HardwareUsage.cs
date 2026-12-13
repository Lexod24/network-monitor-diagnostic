using System;
using System.Collections.Generic;
using System.Globalization;

namespace NetworkMonitorApp
{
    internal sealed class HardwareUsage
    {
        private readonly IHardwareQuery source;
        internal HardwareUsage(IHardwareQuery source) { this.source = source; }

        internal double? ReadCpuUsage()
        {
            try
            {
                foreach (var item in source.Rows("SELECT PercentProcessorTime FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'")) return Convert.ToDouble(item("PercentProcessorTime"), CultureInfo.InvariantCulture);
            }
            catch { }
            return null;
        }

        internal double? ReadGpuUsage()
        {
            try
            {
                List<KeyValuePair<string, double>> engines = new List<KeyValuePair<string, double>>();
                foreach (var item in source.Rows(HardwareUsagePolicy.GpuEngineQuery))
                    engines.Add(new KeyValuePair<string, double>(Convert.ToString(item("Name"), CultureInfo.InvariantCulture), Convert.ToDouble(item("UtilizationPercentage"), CultureInfo.InvariantCulture)));
                return HardwareUsagePolicy.AggregateGpuEngineUsage(engines);
            }
            catch { return null; }
        }
    }
}
