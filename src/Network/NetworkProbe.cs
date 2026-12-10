using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static class NetworkProbe
    {
        private const int PingTimeoutMs = 900;
        private const int HttpsTimeoutMs = 3000;
        private const int DnsTimeoutMs = 2500;
        private const int LatencySpikeMinimumMs = 150;
        private const int LatencySpikeMinimumSamples = 3;
        internal const int LatencySpikeHistorySamples = 12;
        private const int LatencySpikeDeltaMs = 50;
        private const double LatencySpikeRelativeIncrease = 0.5;
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int GetBestInterface(uint destinationAddress, out uint interfaceIndex);
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int GetBestInterfaceEx(ref SockAddrIn6 destinationAddress, out uint interfaceIndex);
        [StructLayout(LayoutKind.Sequential)]
        private struct SockAddrIn6
        {
            public ushort Family;
            public ushort Port;
            public uint FlowInfo;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public byte[] Address;
            public uint ScopeId;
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
        private static readonly string[] DnsProbeHosts = new string[] { "www.microsoft.com", "www.google.com", "www.cloudflare.com" };
        private static readonly string[] HttpsProbeUrls = new string[]
        {
            "https://www.msftconnecttest.com/connecttest.txt",
            "https://www.google.com/generate_204",
            "https://cp.cloudflare.com/generate_204"
        };

        public static Sample Capture(List<Sample> previousSamples, DateTimeOffset timestamp, bool checkDns)
        {
            int? signal;
            WifiTelemetry wifiTelemetry;
            string gateway;
            string activeInterfaceType;
            string wifiState = GetNetworkSnapshot(out signal, out wifiTelemetry, out gateway, out activeInterfaceType);
            long? bytesReceived;
            long? bytesSent;
            string interfaceId;
            GetTrafficCounters(gateway, out bytesReceived, out bytesSent, out interfaceId);
            Sample lastSample = previousSamples == null ? null : previousSamples.LastOrDefault();
            double elapsedSeconds = lastSample == null ? 0 : (timestamp - lastSample.Timestamp).TotalSeconds;
            bool sameInterface = lastSample != null && !String.IsNullOrEmpty(interfaceId) && String.Equals(interfaceId, lastSample.NetworkInterfaceId, StringComparison.Ordinal);
            Task<ProbeResult> gatewayTask = gateway == null ? null : Task.Factory.StartNew(delegate { return PingTarget(gateway); });
            Task<ProbeResult>[] internetTasks = InternetPingTargets.Select(delegate(InternetTargetDefinition target)
            {
                return Task.Factory.StartNew(delegate { return PingTarget(target.Address); });
            }).ToArray();
            Task<ProbeResult>[] ipv6Tasks = InternetIpv6Targets.Select(delegate(InternetTargetDefinition target)
            {
                return Task.Factory.StartNew(delegate { return PingTarget(target.Address); });
            }).ToArray();
            Task<List<ProbeResult>> dnsTask = checkDns ? Task.Factory.StartNew(delegate { return ProbeDnsHosts(); }) : null;
            try
            {
                List<Task> pingTaskList = internetTasks.Cast<Task>().ToList();
                pingTaskList.AddRange(ipv6Tasks.Cast<Task>());
                if (gatewayTask != null) pingTaskList.Add(gatewayTask);
                Task[] pingTasks = pingTaskList.ToArray();
                Task.WaitAll(pingTasks, PingTimeoutMs + 250);
            }
            catch { }
            ProbeResult gatewayProbe = gateway == null ? new ProbeResult { Status = "NoGateway", LatencyMs = null }
                : (gatewayTask.IsCompleted && !gatewayTask.IsFaulted ? gatewayTask.Result : new ProbeResult { Status = "Timeout", LatencyMs = PingTimeoutMs });
            List<InternetTargetObservation> targetResults = new List<InternetTargetObservation>();
            for (int i = 0; i < internetTasks.Length; i++)
            {
                ProbeResult result = internetTasks[i].IsCompleted && !internetTasks[i].IsFaulted
                    ? internetTasks[i].Result : new ProbeResult { Status = "Timeout", LatencyMs = PingTimeoutMs };
                targetResults.Add(new InternetTargetObservation { Name = InternetPingTargets[i].Name, Status = result.Status, LatencyMs = result.LatencyMs });
            }
            ProbeResult internetProbe = AggregateInternetTargets(targetResults);
            List<InternetTargetObservation> ipv6TargetResults = new List<InternetTargetObservation>();
            for (int i = 0; i < ipv6Tasks.Length; i++)
            {
                ProbeResult result = ipv6Tasks[i].IsCompleted && !ipv6Tasks[i].IsFaulted
                    ? ipv6Tasks[i].Result : new ProbeResult { Status = "Timeout", LatencyMs = PingTimeoutMs };
                ipv6TargetResults.Add(new InternetTargetObservation { Name = InternetIpv6Targets[i].Name, Status = result.Status, LatencyMs = result.LatencyMs });
            }
            ProbeResult ipv6Probe = AggregateInternetTargets(ipv6TargetResults);

            List<ProbeResult> httpsResults = new List<ProbeResult>();
            int totalTargetSuccesses = targetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; }) +
                ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; });
            if (ShouldCheckHttps(checkDns, totalTargetSuccesses))
            {
                Task<ProbeResult>[] requests = HttpsProbeUrls.Select(delegate(string url)
                {
                    return Task.Factory.StartNew(delegate { return HttpsProbe(url); });
                }).ToArray();
                try { Task.WaitAll(requests, HttpsTimeoutMs + 1000); } catch { }
                foreach (Task<ProbeResult> task in requests)
                    httpsResults.Add(task.IsCompleted && !task.IsFaulted ? task.Result : new ProbeResult { Status = "Timeout", LatencyMs = HttpsTimeoutMs });
            }
            int httpsSucceeded = httpsResults.Count(delegate(ProbeResult p) { return p.Status == "Success"; });
            ProbeResult https = new ProbeResult
            {
                Status = httpsResults.Count == 0 ? "NotNeeded" : (httpsSucceeded > 0 ? "Success" : "AllFailed"),
                LatencyMs = httpsResults.Where(delegate(ProbeResult p) { return p.Status == "Success" && p.LatencyMs.HasValue; })
                    .Select(delegate(ProbeResult p) { return p.LatencyMs.Value; }).DefaultIfEmpty().Min()
            };

            if (dnsTask != null && !dnsTask.IsCompleted) dnsTask.Wait(DnsTimeoutMs + 250);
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
            sample.DownloadMbps = CalculateMegabitsPerSecond(bytesReceived, sameInterface ? lastSample.NetworkBytesReceived : (long?)null, elapsedSeconds);
            sample.UploadMbps = CalculateMegabitsPerSecond(bytesSent, sameInterface ? lastSample.NetworkBytesSent : (long?)null, elapsedSeconds);
            sample.HttpsStatus = https.Status;
            sample.HttpsLatencyMs = httpsResults.Any(delegate(ProbeResult p) { return p.Status == "Success"; }) ? https.LatencyMs : (double?)null;
            sample.HttpsSucceeded = httpsResults.Count == 0 ? (int?)null : httpsSucceeded;
            sample.HttpsAttempted = httpsResults.Count == 0 ? (int?)null : httpsResults.Count;
            sample.HttpsUsedProxy = httpsResults.Any(delegate(ProbeResult result) { return result.UsedProxy; });
            sample.CaptivePortalSuspected = IsCaptivePortalSuspected(httpsResults);
            sample.HttpsEndpointResults = httpsResults.Count == 0 ? "NotNeeded" : String.Join(";", httpsResults.Select(delegate(ProbeResult p, int i)
            {
                return new Uri(HttpsProbeUrls[i]).Host + "=" + p.Status + (p.LatencyMs.HasValue ? "@" + p.LatencyMs.Value.ToString("0", CultureInfo.InvariantCulture) + "ms" : "");
            }).ToArray());
            sample.DnsStatus = dns.Status;
            sample.DnsLatencyMs = dns.LatencyMs;
            sample.DnsSucceeded = checkDns ? dnsSucceeded : (int?)null;
            sample.DnsAttempted = checkDns ? dnsResults.Count : (int?)null;
            sample.DnsEndpointResults = !checkDns ? "NotChecked" : String.Join(";", dnsResults.Select(delegate(ProbeResult p, int i) { return DnsProbeHosts[i] + "=" + p.Status; }).ToArray());

            List<Sample> window = previousSamples.Skip(Math.Max(0, previousSamples.Count - LatencySpikeHistorySamples)).ToList();
            window.Add(sample);
            sample.GatewayLossPct = RollingLoss(window, delegate(Sample s) { return s.GatewayPingStatus; });
            sample.InternetLossPct = RollingTargetLoss(window);
            sample.Events = String.Join(";", FindSampleEvents(sample, window.Take(window.Count - 1).ToList()));
            if (wifiTelemetry.AccessPointChanged)
                sample.Events = String.Join(";", new[] { sample.Events, "WifiAccessPointChanged" }.Where(delegate(string value) { return !String.IsNullOrEmpty(value); }).ToArray());
            List<WindowsEventObservation> eventMarkers;
            List<string> windowsEvents = WindowsNetworkEvents.Capture(timestamp, out eventMarkers);
            sample.WindowsEventMarkers = eventMarkers;
            if (windowsEvents.Count > 0)
                sample.Events = String.Join(";", new[] { sample.Events }.Concat(windowsEvents).Where(delegate(string value) { return !String.IsNullOrEmpty(value); }).ToArray());
            sample.WindowsEventAccess = WindowsNetworkEvents.AccessStatusKey(WindowsNetworkEvents.EnabledThisSession,
                WindowsNetworkEvents.AccessDeniedThisSession, WindowsNetworkEvents.ReadableThisSession);

            sample.Connectivity = DetermineConnectivity(sample);

            return sample;
        }

        internal static double? CalculateMegabitsPerSecond(long? currentBytes, long? previousBytes, double elapsedSeconds)
        {
            if (!currentBytes.HasValue || !previousBytes.HasValue || elapsedSeconds <= 0 || currentBytes.Value < previousBytes.Value) return null;
            return (currentBytes.Value - previousBytes.Value) * 8.0 / elapsedSeconds / 1000000.0;
        }

        internal static ProbeResult AggregateInternetTargets(IList<InternetTargetObservation> results)
        {
            if (results == null || results.Count == 0) return new ProbeResult { Status = "Unavailable", LatencyMs = null };
            List<double> successfulLatencies = results.Where(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success" && result.LatencyMs.HasValue; })
                .Select(delegate(InternetTargetObservation result) { return result.LatencyMs.Value; }).OrderBy(delegate(double value) { return value; }).ToList();
            int successes = results.Count(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; });
            string status = successes == 0 ? "AllFailed" : (successes == results.Count ? "Success" : (successes >= 2 ? "Success" : "Partial"));
            double? latency = null;
            if (successfulLatencies.Count > 0)
                latency = successfulLatencies.Count % 2 == 0
                    ? (successfulLatencies[successfulLatencies.Count / 2 - 1] + successfulLatencies[successfulLatencies.Count / 2]) / 2.0
                    : successfulLatencies[successfulLatencies.Count / 2];
            return new ProbeResult { Status = status, LatencyMs = latency };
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

        internal static string FormatInternetTargets(IList<InternetTargetObservation> results, AppLanguage language)
        {
            if (results == null || results.Count == 0) return Localization.Get(language, "Unavailable");
            return String.Join("; ", results.Select(delegate(InternetTargetObservation result)
            {
                string state = result.Status == "Success" && result.LatencyMs.HasValue
                    ? result.LatencyMs.Value.ToString("0", CultureInfo.InvariantCulture) + " ms"
                    : Localization.Status(language, result.Status);
                return result.Name + " " + state;
            }).ToArray());
        }

        internal static string FormatInternetTargets(IList<InternetTargetObservation> ipv4, IList<InternetTargetObservation> ipv6, AppLanguage language)
        {
            string v4 = FormatInternetTargets(ipv4, language);
            string v6 = FormatInternetTargets(ipv6, language);
            if (ipv4 == null || ipv4.Count == 0) return "IPv6: " + v6;
            if (ipv6 == null || ipv6.Count == 0) return "IPv4: " + v4;
            return "IPv4: " + v4 + "; IPv6: " + v6;
        }

        internal static string DetermineConnectivity(Sample sample)
        {
            int targetSuccesses = CountExternalSuccesses(sample);
            bool internetReachable = targetSuccesses > 0 || sample.HttpsStatus == "Success" || sample.CaptivePortalSuspected;
            if (!internetReachable) return "OutageSuspected";
            string[] events = (sample.Events ?? "").Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            bool actionableEvent = events.Any(delegate(string code)
            {
                return code == "WiFiDisconnected" || code == "DNSFailure" || code == "GatewayLatencySpike" ||
                    code == "InternetLatencySpike" || code == "HTTPSLatencySpike" || code == "CaptivePortalSuspected";
            });
            if (actionableEvent || sample.DnsStatus == "AllFailed") return "Degraded";
            if (events.Any(delegate(string code)
            {
                return code == "InternetTargetDisagreement" || code == "IPv6TargetDisagreement" ||
                    code == "HTTPSProbeDisagreement" || code == "DNSProbeDisagreement" ||
                    code == "ICMPUnavailableHTTPSOk";
            })) return "Partial";
            return "OK";
        }

        internal static int CountExternalSuccesses(Sample sample)
        {
            if (sample == null) return 0;
            int ipv4 = sample.InternetTargetResults == null ? (sample.InternetPingStatus == "Success" ? 1 : 0) :
                sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; });
            int ipv6 = sample.Ipv6TargetResults == null ? 0 :
                sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; });
            return ipv4 + ipv6;
        }

        internal static int? GetBestInterfaceIndex(string destination)
        {
            try
            {
                IPAddress address = IPAddress.Parse(destination);
                uint index;
                if (address.AddressFamily == AddressFamily.InterNetwork)
                {
                    byte[] bytes = address.GetAddressBytes();
                    if (GetBestInterface(BitConverter.ToUInt32(bytes, 0), out index) != 0 || index == 0) return null;
                }
                else if (address.AddressFamily == AddressFamily.InterNetworkV6)
                {
                    SockAddrIn6 socketAddress = new SockAddrIn6
                    {
                        Family = (ushort)AddressFamily.InterNetworkV6,
                        Port = 0,
                        FlowInfo = 0,
                        Address = address.GetAddressBytes(),
                        ScopeId = (uint)address.ScopeId
                    };
                    if (GetBestInterfaceEx(ref socketAddress, out index) != 0 || index == 0) return null;
                }
                else return null;
                return checked((int)index);
            }
            catch { return null; }
        }

        internal static string DescribeInterfaceType(NetworkInterfaceType type)
        {
            if (type == NetworkInterfaceType.Wireless80211) return "Wi-Fi";
            if (type == NetworkInterfaceType.Ethernet || type == NetworkInterfaceType.GigabitEthernet) return "Ethernet";
            if (type == NetworkInterfaceType.Tunnel) return "Tunnel";
            return "Other";
        }

        internal static bool TryGetPrimaryTrafficCounters(out long bytesReceived, out long bytesSent, out string interfaceId)
        {
            bytesReceived = 0;
            bytesSent = 0;
            interfaceId = null;
            try
            {
                int? ipv4Index = GetBestInterfaceIndex("1.1.1.1");
                bool ipv6Route = !ipv4Index.HasValue;
                int? routeIndex = ipv4Index ?? GetBestInterfaceIndex("2606:4700:4700::1111");
                if (!routeIndex.HasValue) return false;
                foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (networkInterface.OperationalStatus != OperationalStatus.Up) continue;
                    try
                    {
                        IPInterfaceProperties properties = networkInterface.GetIPProperties();
                        int index = ipv6Route ? properties.GetIPv6Properties().Index : properties.GetIPv4Properties().Index;
                        if (index != routeIndex.Value) continue;
                        IPv4InterfaceStatistics counters = networkInterface.GetIPv4Statistics();
                        bytesReceived = counters.BytesReceived;
                        bytesSent = counters.BytesSent;
                        interfaceId = networkInterface.Id;
                        return true;
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        private static void GetTrafficCounters(string gateway, out long? bytesReceived, out long? bytesSent, out string interfaceId)
        {
            bytesReceived = null;
            bytesSent = null;
            interfaceId = null;
            if (String.IsNullOrEmpty(gateway)) return;
            try
            {
                NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
                int? bestIndex = GetBestInterfaceIndex(gateway) ?? GetBestInterfaceIndex("1.1.1.1") ?? GetBestInterfaceIndex("2606:4700:4700::1111");
                NetworkInterface selected = bestIndex.HasValue ? interfaces.FirstOrDefault(delegate(NetworkInterface ni)
                {
                    try { return ni.OperationalStatus == OperationalStatus.Up && ni.GetIPProperties().GetIPv4Properties().Index == bestIndex.Value; }
                    catch { return false; }
                }) : null;
                if (selected == null)
                    selected = interfaces.FirstOrDefault(delegate(NetworkInterface ni)
                    {
                        if (ni.OperationalStatus != OperationalStatus.Up) return false;
                        try
                        {
                            return ni.GetIPProperties().GatewayAddresses.Any(delegate(GatewayIPAddressInformation address)
                            {
                                return address.Address.AddressFamily == IPAddress.Parse(gateway).AddressFamily && String.Equals(address.Address.ToString(), gateway, StringComparison.OrdinalIgnoreCase);
                            });
                        }
                        catch { return false; }
                    });
                if (selected != null)
                {
                    IPv4InterfaceStatistics counters = selected.GetIPv4Statistics();
                    bytesReceived = counters.BytesReceived;
                    bytesSent = counters.BytesSent;
                    interfaceId = selected.Id;
                }
            }
            catch { bytesReceived = null; bytesSent = null; interfaceId = null; }
        }

        private static string GetNetworkSnapshot(out int? signalPercent, out WifiTelemetry wifiTelemetry, out string gateway, out string activeInterfaceType)
        {
            signalPercent = null;
            wifiTelemetry = new WifiTelemetry();
            gateway = null;
            activeInterfaceType = "Unavailable";
            NetworkInterface[] interfaces;
            try { interfaces = NetworkInterface.GetAllNetworkInterfaces(); }
            catch { return "Unavailable"; }

            NetworkInterface[] wifi = interfaces.Where(delegate(NetworkInterface ni)
            {
                return ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            }).ToArray();

            NetworkInterface wifiUp = wifi.FirstOrDefault(delegate(NetworkInterface ni)
            {
                return ni.OperationalStatus == OperationalStatus.Up;
            });

            string state;
            if (wifi.Length == 0)
                state = "Unavailable";
            else if (wifiUp != null)
                state = "Connected";
            else
                state = "Disconnected";

            int? ipv4RouteIndex = GetBestInterfaceIndex("1.1.1.1");
            bool ipv6Route = !ipv4RouteIndex.HasValue && GetBestInterfaceIndex("2606:4700:4700::1111").HasValue;
            int? bestIndex = ipv4RouteIndex ?? (ipv6Route ? GetBestInterfaceIndex("2606:4700:4700::1111") : (int?)null);
            NetworkInterface activeInterface = bestIndex.HasValue ? interfaces.FirstOrDefault(delegate(NetworkInterface ni)
            {
                try { return ni.OperationalStatus == OperationalStatus.Up && ni.GetIPProperties().GetIPv4Properties().Index == bestIndex.Value; }
                catch { return false; }
            }) : null;
            if (activeInterface == null) activeInterface = wifiUp;
            if (activeInterface != null)
            {
                activeInterfaceType = DescribeInterfaceType(activeInterface.NetworkInterfaceType);
                gateway = GetGateway(activeInterface, ipv6Route ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork);
                if (activeInterface.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                {
                    wifiTelemetry = WifiTelemetryReader.Read(activeInterface.Id, activeInterface.Name);
                    signalPercent = wifiTelemetry.SignalPercent;
                }
            }

            bool routeInterfaceKnown = bestIndex.HasValue && activeInterface != null;
            if (gateway == null && !routeInterfaceKnown)
            {
                NetworkInterface fallback = interfaces.FirstOrDefault(delegate(NetworkInterface ni)
                {
                    return ni.OperationalStatus == OperationalStatus.Up && GetGateway(ni, AddressFamily.InterNetwork) != null;
                });
                if (fallback != null)
                {
                    gateway = GetGateway(fallback, AddressFamily.InterNetwork);
                    activeInterfaceType = DescribeInterfaceType(fallback.NetworkInterfaceType);
                }
            }
            return state;
        }

        private static string GetGateway(NetworkInterface networkInterface, AddressFamily preferredFamily)
        {
            try
            {
                foreach (GatewayIPAddressInformation item in networkInterface.GetIPProperties().GatewayAddresses)
                {
                    IPAddress address = item.Address;
                    if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) continue;
                    if (address.AddressFamily == preferredFamily) return address.ToString();
                }
            }
            catch { }
            return null;
        }

        private static ProbeResult PingTarget(string address)
        {
            try
            {
                using (Ping ping = new Ping())
                {
                    PingReply reply = ping.Send(address, PingTimeoutMs);
                    if (reply.Status == IPStatus.Success)
                        return new ProbeResult { Status = "Success", LatencyMs = reply.RoundtripTime };
                    return new ProbeResult { Status = reply.Status.ToString(), LatencyMs = null };
                }
            }
            catch
            {
                return new ProbeResult { Status = "Unavailable", LatencyMs = null };
            }
        }

        private static List<ProbeResult> ProbeDnsHosts()
        {
            Task<ProbeResult>[] tasks = DnsProbeHosts.Select(delegate(string host)
            {
                return Task.Factory.StartNew(delegate
                {
                    Stopwatch watch = Stopwatch.StartNew();
                    try
                    {
                        IPAddress[] addresses = Dns.GetHostAddresses(host);
                        return new ProbeResult { Status = addresses != null && addresses.Length > 0 ? "Success" : "Failed", LatencyMs = watch.Elapsed.TotalMilliseconds };
                    }
                    catch { return new ProbeResult { Status = "Failed", LatencyMs = watch.Elapsed.TotalMilliseconds }; }
                });
            }).ToArray();
            try { Task.WaitAll(tasks, DnsTimeoutMs); } catch { }
            List<ProbeResult> results = new List<ProbeResult>();
            foreach (Task<ProbeResult> task in tasks)
                results.Add(task.IsCompleted && !task.IsFaulted ? task.Result : new ProbeResult { Status = "Timeout", LatencyMs = DnsTimeoutMs });
            return results;
        }

        private static ProbeResult HttpsProbe(string url)
        {
            Stopwatch watch = Stopwatch.StartNew();
            HttpWebRequest request = null;
            bool usedProxy = false;
            try
            {
                request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.Timeout = HttpsTimeoutMs;
                request.ReadWriteTimeout = HttpsTimeoutMs;
                request.AllowAutoRedirect = false;
                request.UserAgent = "Windows-Network-Monitor/1.0";
                usedProxy = IsUsingProxy(request.Proxy, new Uri(url));
                using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
                {
                    string status = ClassifyHttpsResponse(url, response);
                    watch.Stop();
                    return new ProbeResult { Status = status, LatencyMs = watch.Elapsed.TotalMilliseconds, UsedProxy = usedProxy };
                }
            }
            catch (WebException exception)
            {
                HttpWebResponse response = exception.Response as HttpWebResponse;
                if (response != null)
                {
                    string status = ClassifyHttpsResponse(url, response);
                    response.Close();
                    watch.Stop();
                    return new ProbeResult { Status = status, LatencyMs = watch.Elapsed.TotalMilliseconds, UsedProxy = usedProxy };
                }
                return new ProbeResult { Status = "Failed", LatencyMs = watch.Elapsed.TotalMilliseconds, UsedProxy = usedProxy };
            }
            catch
            {
                return new ProbeResult { Status = "Failed", LatencyMs = watch.Elapsed.TotalMilliseconds, UsedProxy = usedProxy };
            }
            finally
            {
                if (request != null) request.Abort();
            }
        }

        internal static bool IsUsingProxy(IWebProxy proxy, Uri destination)
        {
            if (proxy == null || destination == null) return false;
            try { return !proxy.IsBypassed(destination); }
            catch { return false; }
        }

        internal static bool ShouldCheckHttps(bool checkDns, int successfulIpTargets)
        {
            return checkDns || successfulIpTargets < 2;
        }

        internal static bool IsCaptivePortalSuspected(IList<ProbeResult> results)
        {
            return results != null && results.Count(delegate(ProbeResult result) { return result != null && result.Status == "PortalOrIntercept"; }) >= 2;
        }

        internal static int Ipv6SockAddrSize()
        {
            return Marshal.SizeOf(typeof(SockAddrIn6));
        }

        internal static string ClassifyUnexpectedHttpsResponse(int statusCode, string contentType, bool expectedResponse)
        {
            if (expectedResponse) return "Success";
            if ((statusCode >= 300 && statusCode < 400) ||
                (statusCode == 200 && (contentType ?? "").IndexOf("text/html", StringComparison.OrdinalIgnoreCase) >= 0))
                return "PortalOrIntercept";
            return "HTTP_" + statusCode.ToString(CultureInfo.InvariantCulture);
        }

        internal static string ClassifyHttpsResponse(string url, HttpWebResponse response)
        {
            if (response == null) return "Failed";
            int code = (int)response.StatusCode;
            return ClassifyUnexpectedHttpsResponse(code, response.ContentType, IsExpectedHttpsResponse(url, response));
        }

        private static bool IsExpectedHttpsResponse(string url, HttpWebResponse response)
        {
            string host = new Uri(url).Host;
            if (host == "www.google.com" || host == "cp.cloudflare.com")
                return (int)response.StatusCode == 204;
            if (host == "www.msftconnecttest.com" && (int)response.StatusCode == 200)
            {
                using (StreamReader reader = new StreamReader(response.GetResponseStream()))
                    return MatchesConnectTest(reader);
            }
            return false;
        }

        internal static bool MatchesConnectTest(TextReader reader)
        {
            char[] sample = new char[65];
            int count = reader.ReadBlock(sample, 0, sample.Length);
            return count < sample.Length && new string(sample, 0, count).Trim() == "Microsoft Connect Test";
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

        internal static bool IsLatencySpike(double? currentMs, IEnumerable<double?> history)
        {
            if (!currentMs.HasValue || currentMs.Value < LatencySpikeMinimumMs) return false;
            List<double> baseline = (history ?? Enumerable.Empty<double?>()).Where(delegate(double? value) { return value.HasValue; })
                .Select(delegate(double? value) { return value.Value; }).OrderBy(delegate(double value) { return value; }).ToList();
            if (baseline.Count < LatencySpikeMinimumSamples) return false;
            double median = baseline.Count % 2 == 0
                ? (baseline[baseline.Count / 2 - 1] + baseline[baseline.Count / 2]) / 2.0
                : baseline[baseline.Count / 2];
            double requiredIncrease = Math.Max(LatencySpikeDeltaMs, median * LatencySpikeRelativeIncrease);
            return currentMs.Value >= median + requiredIncrease;
        }

        internal static bool HasWifiIssue(Sample sample)
        {
            return sample != null && (sample.WifiRelevant || String.Equals(sample.ActiveInterfaceType, "Wi-Fi", StringComparison.OrdinalIgnoreCase)) &&
                sample.WifiState == "Disconnected";
        }

        internal static List<string> FindSampleEvents(Sample sample, IList<Sample> previousSamples)
        {
            List<string> events = new List<string>();
            int targetSuccesses = sample.InternetTargetResults == null ? (sample.InternetPingStatus == "Success" ? 1 : 0) : sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; });
            int targetAttempts = sample.InternetTargetResults == null ? (sample.InternetPingStatus == "Unavailable" || sample.InternetPingStatus == "NotChecked" ? 0 : 1) :
                sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; });
            int ipv6Successes = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; });
            int ipv6Attempts = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; });
            if (HasWifiIssue(sample)) events.Add("WiFiDisconnected");
            if (sample.WifiRelevant && sample.WifiSignalPercent.HasValue && sample.WifiSignalPercent.Value < 35) events.Add("WeakWiFiSignal");
            if (sample.ActiveInterfaceChanged) events.Add("ActiveRouteChanged");
            if (sample.GatewayPingStatus != "Success" && sample.GatewayPingStatus != "Unavailable" && sample.GatewayPingStatus != "NoGateway")
                events.Add("GatewayUnreachable");
            if (targetAttempts > 1 && targetSuccesses > 0 && targetSuccesses < targetAttempts) events.Add("InternetTargetDisagreement");
            if (ipv6Attempts > 1 && ipv6Successes > 0 && ipv6Successes < ipv6Attempts) events.Add("IPv6TargetDisagreement");
            if (targetSuccesses == 0 && ipv6Successes > 0) events.Add("IPv6OnlyReachable");
            if (targetSuccesses == 0 && ipv6Successes == 0 && sample.HttpsStatus == "Success") events.Add("ICMPUnavailableHTTPSOk");
            if (targetSuccesses == 0 && ipv6Successes == 0 && sample.HttpsStatus == "AllFailed") events.Add("InternetOutageSuspected");
            if (sample.HttpsSucceeded.HasValue && sample.HttpsSucceeded.Value > 0 && sample.HttpsAttempted.HasValue && sample.HttpsSucceeded.Value < sample.HttpsAttempted.Value)
                events.Add("HTTPSProbeDisagreement");
            if (sample.DnsStatus == "AllFailed") events.Add("DNSFailure");
            if (sample.DnsSucceeded.HasValue && sample.DnsSucceeded.Value > 0 && sample.DnsAttempted.HasValue && sample.DnsSucceeded.Value < sample.DnsAttempted.Value)
                events.Add("DNSProbeDisagreement");
            if (sample.CaptivePortalSuspected) events.Add("CaptivePortalSuspected");
            if (IsLatencySpike(sample.GatewayLatencyMs, previousSamples.Select(delegate(Sample item) { return item.GatewayLatencyMs; }))) events.Add("GatewayLatencySpike");
            if (IsLatencySpike(sample.InternetLatencyMs, previousSamples.Select(delegate(Sample item) { return item.InternetLatencyMs; }))) events.Add("InternetLatencySpike");
            if (sample.HttpsStatus == "Success" && IsLatencySpike(sample.HttpsLatencyMs, previousSamples.Select(delegate(Sample item) { return item.HttpsLatencyMs; })))
                events.Add("HTTPSLatencySpike");
            return events;
        }
    }
}
