using System;
using System.Collections.Generic;
using System.Linq;
using System.Globalization;
using System.Threading.Tasks;

namespace NetworkMonitorApp
{
    internal sealed class NetworkSampleCapture
    {
        private readonly INetworkSnapshot snapshot;
        private readonly IProbeTransport transport;
        private readonly INetworkEventSource events;

        internal NetworkSampleCapture(INetworkSnapshot snapshot, IProbeTransport transport, INetworkEventSource events)
        {
            this.snapshot = snapshot;
            this.transport = transport;
            this.events = events;
        }

        private static readonly InternetTargetDefinition[] InternetPingTargets = new InternetTargetDefinition[]
        {
            new InternetTargetDefinition { Name = "Cloudflare", Address = "1.1.1.1" },
            new InternetTargetDefinition { Name = "Google", Address = "8.8.8.8" },
            new InternetTargetDefinition { Name = "Quad9", Address = "9.9.9.9" }
        };
        private static readonly InternetTargetDefinition[] InternetIpv6Targets = new InternetTargetDefinition[]
        {
            new InternetTargetDefinition { Name = "Cloudflare IPv6", Address = "2606:4700:4700::1111" },
            new InternetTargetDefinition { Name = "Google IPv6", Address = "2001:4860:4860::8888" },
            new InternetTargetDefinition { Name = "Quad9 IPv6", Address = "2620:fe::fe" }
        };
        private static readonly string[] HttpsProbeUrls = new string[]
        {
            "https://www.msftconnecttest.com/connecttest.txt",
            "https://www.google.com/generate_204",
            "https://cp.cloudflare.com/generate_204"
        };

        internal Sample Capture(List<Sample> previousSamples, DateTimeOffset timestamp, bool checkDns)
        {
            int? signal;
            WifiTelemetry wifiTelemetry;
            string gateway;
            string activeInterfaceType;
            string wifiState = snapshot.GetNetworkSnapshot(out signal, out wifiTelemetry, out gateway, out activeInterfaceType);
            long? bytesReceived;
            long? bytesSent;
            string interfaceId;
            snapshot.GetTrafficCounters(gateway, out bytesReceived, out bytesSent, out interfaceId);
            Sample lastSample = previousSamples == null ? null : previousSamples.LastOrDefault();
            double elapsedSeconds = lastSample == null ? 0 : (timestamp - lastSample.Timestamp).TotalSeconds;
            bool sameInterface = lastSample != null && !String.IsNullOrEmpty(interfaceId) && String.Equals(interfaceId, lastSample.NetworkInterfaceId, StringComparison.Ordinal);
            Task<ProbeResult> gatewayTask = gateway == null ? null : Task.Factory.StartNew(delegate { return transport.Ping(gateway); });
            Task<ProbeResult>[] internetTasks = InternetPingTargets.Select(delegate(InternetTargetDefinition target)
            {
                return Task.Factory.StartNew(delegate { return transport.Ping(target.Address); });
            }).ToArray();
            Task<ProbeResult>[] ipv6Tasks = InternetIpv6Targets.Select(delegate(InternetTargetDefinition target)
            {
                return Task.Factory.StartNew(delegate { return transport.Ping(target.Address); });
            }).ToArray();
            Task<List<ProbeResult>> dnsTask = checkDns ? Task.Factory.StartNew(delegate { return transport.Resolve(); }) : null;
            try
            {
                List<Task> pingTaskList = internetTasks.Cast<Task>().ToList();
                pingTaskList.AddRange(ipv6Tasks.Cast<Task>());
                if (gatewayTask != null) pingTaskList.Add(gatewayTask);
                Task[] pingTasks = pingTaskList.ToArray();
                Task.WaitAll(pingTasks, IcmpProbe.TimeoutMs + 250);
            }
            catch { }
            ProbeResult gatewayProbe = gateway == null ? new ProbeResult { Status = "NoGateway", LatencyMs = null }
                : (gatewayTask.IsCompleted && !gatewayTask.IsFaulted ? gatewayTask.Result : new ProbeResult { Status = "Timeout", LatencyMs = IcmpProbe.TimeoutMs });
            List<InternetTargetObservation> targetResults = new List<InternetTargetObservation>();
            for (int i = 0; i < internetTasks.Length; i++)
            {
                ProbeResult result = internetTasks[i].IsCompleted && !internetTasks[i].IsFaulted
                    ? internetTasks[i].Result : new ProbeResult { Status = "Timeout", LatencyMs = IcmpProbe.TimeoutMs };
                targetResults.Add(new InternetTargetObservation { Name = InternetPingTargets[i].Name, Status = result.Status, LatencyMs = result.LatencyMs });
            }
            ProbeResult internetProbe = NetworkProbe.AggregateInternetTargets(targetResults);
            List<InternetTargetObservation> ipv6TargetResults = new List<InternetTargetObservation>();
            for (int i = 0; i < ipv6Tasks.Length; i++)
            {
                ProbeResult result = ipv6Tasks[i].IsCompleted && !ipv6Tasks[i].IsFaulted
                    ? ipv6Tasks[i].Result : new ProbeResult { Status = "Timeout", LatencyMs = IcmpProbe.TimeoutMs };
                ipv6TargetResults.Add(new InternetTargetObservation { Name = InternetIpv6Targets[i].Name, Status = result.Status, LatencyMs = result.LatencyMs });
            }
            ProbeResult ipv6Probe = NetworkProbe.AggregateInternetTargets(ipv6TargetResults);

            List<ProbeResult> httpsResults = new List<ProbeResult>();
            int totalTargetSuccesses = targetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; }) +
                ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; });
            if (NetworkProbe.ShouldCheckHttps(checkDns, totalTargetSuccesses))
            {
                Task<ProbeResult>[] requests = HttpsProbeUrls.Select(delegate(string url)
                {
                    return Task.Factory.StartNew(delegate { return transport.Request(url); });
                }).ToArray();
                try { Task.WaitAll(requests, HttpsProbe.TimeoutMs + 1000); } catch { }
                foreach (Task<ProbeResult> task in requests)
                    httpsResults.Add(task.IsCompleted && !task.IsFaulted ? task.Result : new ProbeResult { Status = "Timeout", LatencyMs = HttpsProbe.TimeoutMs });
            }
            int httpsSucceeded = httpsResults.Count(delegate(ProbeResult p) { return p.Status == "Success"; });
            ProbeResult https = new ProbeResult
            {
                Status = httpsResults.Count == 0 ? "NotNeeded" : (httpsSucceeded > 0 ? "Success" : "AllFailed"),
                LatencyMs = httpsResults.Where(delegate(ProbeResult p) { return p.Status == "Success" && p.LatencyMs.HasValue; })
                    .Select(delegate(ProbeResult p) { return p.LatencyMs.Value; }).DefaultIfEmpty().Min()
            };

            if (dnsTask != null && !dnsTask.IsCompleted) dnsTask.Wait(DnsProbe.TimeoutMs + 250);
            List<ProbeResult> dnsResults = dnsTask != null && dnsTask.IsCompleted && !dnsTask.IsFaulted ? dnsTask.Result : new List<ProbeResult>();
            int dnsSucceeded = dnsResults.Count(delegate(ProbeResult p) { return p.Status == "Success"; });
            ProbeResult dns = !checkDns ? new ProbeResult { Status = "NotChecked", LatencyMs = null }
                : new ProbeResult { Status = dnsSucceeded > 0 ? "Success" : "AllFailed", LatencyMs = dnsResults.Select(delegate(ProbeResult p) { return p.LatencyMs ?? 0; }).DefaultIfEmpty().Max() };

            Sample sample = new Sample();
            sample.Timestamp = timestamp;
            sample.WifiState = wifiState;
            sample.WifiSignalPercent = signal;
            sample.WifiChannel = wifiTelemetry.Channel;
            sample.WifiBand = wifiTelemetry.Band;
            sample.WifiRadioType = wifiTelemetry.RadioType;
            sample.WifiReceiveRateMbps = wifiTelemetry.ReceiveRateMbps;
            sample.WifiTransmitRateMbps = wifiTelemetry.TransmitRateMbps;
            sample.WifiSignalSource = wifiTelemetry.SignalSource;
            sample.WifiSignalPrecision = wifiTelemetry.SignalPrecision;
            sample.WifiChannelSource = wifiTelemetry.ChannelSource;
            sample.WifiChannelPrecision = wifiTelemetry.ChannelPrecision;
            sample.WifiBandSource = wifiTelemetry.BandSource;
            sample.WifiBandPrecision = wifiTelemetry.BandPrecision;
            sample.WifiRadioSource = wifiTelemetry.RadioSource;
            sample.WifiRadioPrecision = wifiTelemetry.RadioPrecision;
            sample.WifiRateSource = wifiTelemetry.RateSource;
            sample.WifiRatePrecision = wifiTelemetry.RatePrecision;
            sample.WifiSsid = wifiTelemetry.Ssid;
            sample.WifiBssid = wifiTelemetry.Bssid;
            sample.GatewayPingStatus = gatewayProbe.Status;
            sample.GatewayLatencyMs = gatewayProbe.LatencyMs;
            sample.InternetPingStatus = internetProbe.Status;
            sample.InternetLatencyMs = internetProbe.LatencyMs;
            sample.InternetTargetResults = targetResults;
            sample.Ipv6LatencyMs = ipv6Probe.LatencyMs;
            sample.Ipv6TargetResults = ipv6TargetResults;
            sample.InternetTargetSucceeded = targetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; });
            sample.InternetTargetAttempted = targetResults.Count;
            sample.ActiveInterfaceType = activeInterfaceType;
            sample.WifiRelevant = activeInterfaceType == "Wi-Fi" ||
                (activeInterfaceType == "Unavailable" && lastSample != null && (lastSample.ActiveInterfaceType == "Wi-Fi" || lastSample.WifiRelevant));
            sample.ActiveInterfaceChanged = lastSample != null && !String.IsNullOrEmpty(interfaceId) && !String.IsNullOrEmpty(lastSample.NetworkInterfaceId) && !String.Equals(interfaceId, lastSample.NetworkInterfaceId, StringComparison.Ordinal);
            sample.NetworkBytesReceived = bytesReceived;
            sample.NetworkBytesSent = bytesSent;
            sample.NetworkInterfaceId = interfaceId;
            sample.DownloadMbps = NetworkProbe.CalculateMegabitsPerSecond(bytesReceived, sameInterface ? lastSample.NetworkBytesReceived : (long?)null, elapsedSeconds);
            sample.UploadMbps = NetworkProbe.CalculateMegabitsPerSecond(bytesSent, sameInterface ? lastSample.NetworkBytesSent : (long?)null, elapsedSeconds);
            sample.HttpsStatus = https.Status;
            sample.HttpsLatencyMs = httpsResults.Any(delegate(ProbeResult p) { return p.Status == "Success"; }) ? https.LatencyMs : (double?)null;
            sample.HttpsSucceeded = httpsResults.Count == 0 ? (int?)null : httpsSucceeded;
            sample.HttpsAttempted = httpsResults.Count == 0 ? (int?)null : httpsResults.Count;
            sample.HttpsUsedProxy = httpsResults.Any(delegate(ProbeResult result) { return result.UsedProxy; });
            sample.CaptivePortalSuspected = NetworkProbe.IsCaptivePortalSuspected(httpsResults);
            sample.HttpsEndpointResults = httpsResults.Count == 0 ? "NotNeeded" : String.Join(";", httpsResults.Select(delegate(ProbeResult p, int i)
            {
                return new Uri(HttpsProbeUrls[i]).Host + "=" + p.Status + (p.LatencyMs.HasValue ? "@" + p.LatencyMs.Value.ToString("0", CultureInfo.InvariantCulture) + "ms" : "");
            }).ToArray());
            sample.DnsStatus = dns.Status;
            sample.DnsLatencyMs = dns.LatencyMs;
            sample.DnsSucceeded = checkDns ? dnsSucceeded : (int?)null;
            sample.DnsAttempted = checkDns ? dnsResults.Count : (int?)null;
            sample.DnsEndpointResults = !checkDns ? "NotChecked" : String.Join(";", dnsResults.Select(delegate(ProbeResult p, int i) { return DnsProbe.GetHostName(i) + "=" + p.Status; }).ToArray());

            List<Sample> window = previousSamples.Skip(Math.Max(0, previousSamples.Count - NetworkProbe.LatencySpikeHistorySamples)).ToList();
            window.Add(sample);
            sample.GatewayLossPct = RollingLoss(window, delegate(Sample s) { return s.GatewayPingStatus; });
            sample.InternetLossPct = RollingTargetLoss(window);
            sample.Events = String.Join(";", NetworkProbe.FindSampleEvents(sample, window.Take(window.Count - 1).ToList()));
            if (wifiTelemetry.AccessPointChanged)
                sample.Events = String.Join(";", new[] { sample.Events, "WifiAccessPointChanged" }.Where(delegate(string value) { return !String.IsNullOrEmpty(value); }).ToArray());
            List<WindowsEventObservation> eventMarkers;
            List<string> windowsEvents = events.Capture(timestamp, out eventMarkers);
            sample.WindowsEventMarkers = eventMarkers;
            if (windowsEvents.Count > 0)
                sample.Events = String.Join(";", new[] { sample.Events }.Concat(windowsEvents).Where(delegate(string value) { return !String.IsNullOrEmpty(value); }).ToArray());
            sample.WindowsEventAccess = events.AccessStatus();

            sample.Connectivity = NetworkProbe.DetermineConnectivity(sample);

            return sample;
        }

        private static double? RollingLoss(List<Sample> samples, Func<Sample, string> status)
        {
            List<string> attempted = samples.Select(status).Where(delegate(string value)
            {
                return value != "Unavailable" && value != "NoGateway" && value != "NotChecked";
            }).ToList();
            if (attempted.Count == 0) return null;
            int failed = attempted.Count(delegate(string value) { return value != "Success"; });
            return Math.Round(100.0 * failed / attempted.Count, 1);
        }

        private static double? RollingTargetLoss(IList<Sample> samples)
        {
            int attempted = 0;
            int failed = 0;
            foreach (Sample sample in samples)
            {
                if (sample.InternetTargetResults != null && sample.InternetTargetResults.Count > 0)
                {
                    attempted += sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; });
                    failed += sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable" && result.Status != "Success"; });
                }
                else if (sample.InternetPingStatus != "Unavailable" && sample.InternetPingStatus != "NoGateway" && sample.InternetPingStatus != "NotChecked")
                {
                    attempted++;
                    if (sample.InternetPingStatus != "Success") failed++;
                }
            }
            return attempted == 0 ? (double?)null : Math.Round(100.0 * failed / attempted, 1);
        }
    }
}
