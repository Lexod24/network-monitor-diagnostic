using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal sealed class HardwareAlerts
    {
        private readonly Dictionary<string, int> alertLevels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> alertTimes = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private readonly IHardwareClock clock;

        internal HardwareAlerts(IHardwareClock clock) { this.clock = clock; }

        internal void Check(string key, int severity, Action notify)
        {
            int previous; alertLevels.TryGetValue(key, out previous);
            DateTime last; alertTimes.TryGetValue(key, out last);
            DateTime now = clock.UtcNow;
            if (HardwareAlertPolicy.ShouldNotify(previous, severity, last, now, TimeSpan.FromMinutes(30)))
            {
                notify();
                alertTimes[key] = now;
            }
            alertLevels[key] = severity;
        }
    }
}
