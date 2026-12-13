using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal static partial class NetworkProbe
    {
        private static readonly WindowsProbeSource Source = new WindowsProbeSource();
        private static readonly NetworkSampleCapture Sampler = new NetworkSampleCapture(Source, Source, Source);

        public static Sample Capture(List<Sample> previousSamples, DateTimeOffset timestamp, bool checkDns)
        {
            return Sampler.Capture(previousSamples, timestamp, checkDns);
        }

        private sealed class WindowsProbeSource : INetworkSnapshot, IProbeTransport, INetworkEventSource
        {
            public string GetNetworkSnapshot(out int? signal, out WifiTelemetry telemetry, out string gateway, out string type)
            {
                return NetworkProbe.GetNetworkSnapshot(out signal, out telemetry, out gateway, out type);
            }

            public void GetTrafficCounters(string gateway, out long? received, out long? sent, out string id)
            {
                NetworkProbe.GetTrafficCounters(gateway, out received, out sent, out id);
            }

            public ProbeResult Ping(string address) { return IcmpProbe.Execute(address); }
            public ProbeResult Request(string url) { return HttpsProbe.Execute(url); }
            public List<ProbeResult> Resolve() { return DnsProbe.Execute(); }

            public List<string> Capture(DateTimeOffset timestamp, out List<WindowsEventObservation> markers)
            {
                return WindowsNetworkEvents.Capture(timestamp, out markers);
            }

            public string AccessStatus()
            {
                return WindowsNetworkEvents.AccessStatusKey(WindowsNetworkEvents.EnabledThisSession,
                    WindowsNetworkEvents.AccessDeniedThisSession, WindowsNetworkEvents.ReadableThisSession);
            }
        }
    }
}
