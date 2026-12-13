using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class CaptureFixture : INetworkSnapshot, IProbeTransport, INetworkEventSource
        {
            internal bool Offline;
            internal bool Portal;
            internal int DnsCalls;
            internal int Requests;

            public string GetNetworkSnapshot(out int? signal, out WifiTelemetry telemetry, out string gateway, out string type)
            {
                signal = 80;
                telemetry = new WifiTelemetry { Channel = 44, AccessPointChanged = Offline };
                gateway = Offline ? null : "router";
                type = Offline ? "Unavailable" : "Wi-Fi";
                return Offline ? "Disconnected" : "Connected";
            }

            public void GetTrafficCounters(string gateway, out long? received, out long? sent, out string id)
            {
                received = 1000000;
                sent = 500000;
                id = Offline ? "second" : "first";
            }

            public ProbeResult Ping(string address)
            {
                if (Offline) throw new InvalidOperationException();
                return new ProbeResult { Status = "Success", LatencyMs = address == "router" ? 2 : 12 };
            }

            public ProbeResult Request(string url)
            {
                System.Threading.Interlocked.Increment(ref Requests);
                return new ProbeResult { Status = Portal ? "PortalOrIntercept" : "Success", LatencyMs = 20 };
            }

            public List<ProbeResult> Resolve()
            {
                DnsCalls++;
                return new List<ProbeResult> { new ProbeResult { Status = Offline ? "Failed" : "Success", LatencyMs = 9 } };
            }

            public List<string> Capture(DateTimeOffset timestamp, out List<WindowsEventObservation> markers)
            {
                markers = new List<WindowsEventObservation>();
                return Offline ? new List<string> { "WindowsDnsTimeout:2" } : new List<string>();
            }

            public string AccessStatus() { return "WindowsEventAccessReadable"; }
        }

        private static void TestNetworkCapture(List<string> results)
        {
            Action<bool, string> check = delegate(bool ok, string name)
            {
                results.Add((ok ? "PASS" : "FAIL") + " | network capture | " + name);
            };
            var source = new CaptureFixture();
            var sampler = new NetworkSampleCapture(source, source, source);
            var time = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var history = new List<Sample>();
            Sample first = sampler.Capture(history, time, false);
            check(first.GatewayLatencyMs == 2 && first.InternetLatencyMs == 12 && first.Ipv6LatencyMs == 12, "latencies");
            check(first.InternetTargetAttempted == 3 && first.Ipv6TargetResults.Count == 3, "dual stack");
            check(first.DnsStatus == "NotChecked" && first.HttpsStatus == "NotNeeded" && source.Requests == 0 && source.DnsCalls == 0, "skip probes");
            check(first.WifiChannel == 44 && first.WifiSignalPercent == 80 && first.WifiRelevant, "wireless sample");
            check(first.DownloadMbps == null && history.Count == 0 && first.Timestamp == time, "first observation");
            first.NetworkBytesReceived = first.NetworkBytesSent = 0;
            history.Add(first);
            Sample next = sampler.Capture(history, time.AddSeconds(2), true);
            check(next.DownloadMbps == 4 && next.UploadMbps == 2, "throughput");
            check(next.HttpsAttempted == 3 && source.Requests == 3 && next.HttpsLatencyMs == 20, "HTTPS probes");
            check(next.DnsSucceeded == 1 && next.DnsLatencyMs == 9 && source.DnsCalls == 1, "DNS enabled");
            check(next.Connectivity == "OK" && next.InternetLossPct == 0 && next.GatewayLossPct == 0, "healthy");
            source.Offline = source.Portal = true;
            Sample lost = sampler.Capture(history, time.AddSeconds(4), true);
            check(lost.GatewayPingStatus == "NoGateway" && lost.GatewayLossPct == 0, "ignore missing gateway");
            check(lost.InternetLossPct == 50 && lost.InternetTargetSucceeded == 0, "faulted pings");
            check(lost.ActiveInterfaceChanged && lost.DownloadMbps == null && lost.UploadMbps == null, "interface changed");
            check(lost.CaptivePortalSuspected && lost.DnsStatus == "AllFailed", "portal and DNS failure");
            check(lost.Events.EndsWith("WifiAccessPointChanged;WindowsDnsTimeout:2") && lost.WindowsEventAccess == source.AccessStatus(), "event order");
            Sample isolated = sampler.Capture(new List<Sample>(), time, false);
            check(isolated.GatewayLossPct == null && isolated.HttpsAttempted == 3 && isolated.DnsAttempted == null, "HTTPS fallback");
        }
    }
}
