using System;

namespace NetworkMonitorApp
{
    internal static class HardwareSensorPolicy
    {
        internal static string ComponentForSensor(string hardwareType, string sensorType, double? celsius)
        {
            if (!String.Equals(sensorType, "Temperature", StringComparison.Ordinal) || !celsius.HasValue ||
                Double.IsNaN(celsius.Value) || Double.IsInfinity(celsius.Value) || celsius.Value < -20 || celsius.Value > 150)
                return null;

            if (String.Equals(hardwareType, "Cpu", StringComparison.Ordinal)) return "CPU";
            if (String.Equals(hardwareType, "GpuAmd", StringComparison.Ordinal) ||
                String.Equals(hardwareType, "GpuNvidia", StringComparison.Ordinal) ||
                String.Equals(hardwareType, "GpuIntel", StringComparison.Ordinal)) return "GPU";
            return null;
        }
    }
}
