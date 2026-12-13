using System;

namespace NetworkMonitorApp
{
    internal sealed class GamePeaks
    {
        internal double? Cpu, Gpu, Ram, Gateway, Internet;
        private DateTimeOffset started;

        internal void Begin(DateTimeOffset now)
        {
            Cpu = Gpu = Ram = Gateway = Internet = null;
            started = now;
        }

        private static double? Peak(double? old, double? sample)
        {
            return sample.HasValue && (!old.HasValue || sample > old) ? sample : old;
        }

        internal void ObserveHardware(double? cpu, double? gpu, int? ram)
        {
            Cpu = Peak(Cpu, cpu);
            Gpu = Peak(Gpu, gpu);
            Ram = Peak(Ram, ram);
        }
        internal void ObserveNetwork(Sample sample)
        {
            if (sample.Timestamp < started) return;
            Gateway = Peak(Gateway, sample.GatewayLatencyMs);
            Internet = Peak(Internet, sample.InternetLatencyMs);
        }
        internal static string Metric(double? value, string unit) { return value.HasValue ? value.Value.ToString("0.#") + unit : "—"; }
    }
}
