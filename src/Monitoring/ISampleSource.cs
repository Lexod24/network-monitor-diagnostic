using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal interface ISampleSource
    {
        DateTimeOffset Now { get; }
        void Begin(DateTimeOffset now, bool collectEvents);
        Sample Capture(List<Sample> previous, DateTimeOffset now, bool checkDns);
        void Write(Sample sample);
    }

    internal sealed class WindowsSampleSource : ISampleSource
    {
        public DateTimeOffset Now { get { return DateTimeOffset.Now; } }

        public void Begin(DateTimeOffset now, bool collectEvents)
        {
            WindowsNetworkEvents.BeginSession(now, collectEvents);
            WifiTelemetryReader.BeginSession();
        }

        public Sample Capture(List<Sample> previous, DateTimeOffset now, bool checkDns)
        {
            return NetworkProbe.Capture(previous, now, checkDns);
        }

        public void Write(Sample sample) { CsvLogger.Write(sample); }
    }
}
