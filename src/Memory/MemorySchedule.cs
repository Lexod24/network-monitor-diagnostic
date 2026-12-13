using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal sealed class MemorySchedule
    {
        private readonly IMemoryEnvironment environment;
        private DateTime? lowMemorySince;
        private DateTime? lastOptimization;
        private DateTime lastProcessRefresh = DateTime.MinValue;
        private readonly List<double> history = new List<double>();

        internal MemorySchedule(IMemoryEnvironment environment) { this.environment = environment; }
        internal bool RefreshDue { get { return (environment.Now - lastProcessRefresh).TotalSeconds >= 5; } }
        internal void Refreshed() { lastProcessRefresh = environment.Now; }
        internal void ResetThreshold() { lowMemorySince = null; }
        internal void Completed()
        {
            lastOptimization = environment.Now;
            ResetThreshold();
        }

        internal double[] History { get { return history.ToArray(); } }
        internal void Record(double availablePercent)
        {
            history.Add(100 - availablePercent);
            if (history.Count > 60) history.RemoveAt(0);
        }

        internal bool ShouldRun(double availablePercent, decimal limit, decimal cooldown, bool enabled)
        {
            DateTime now = environment.Now;
            int threshold = Decimal.ToInt32(limit);
            if (availablePercent < threshold)
            {
                if (!lowMemorySince.HasValue) lowMemorySince = now;
            }
            else lowMemorySince = null;

            bool fullScreen = environment.FullScreen;
            return MemoryOptimizerPolicy.ShouldOptimize(enabled, availablePercent, threshold, lowMemorySince,
                now, lastOptimization, Decimal.ToInt32(cooldown), fullScreen);
        }
    }
}
