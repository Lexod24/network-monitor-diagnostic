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
    internal sealed class ProbeResult
    {
        public string Status;
        public double? LatencyMs;
        public bool UsedProxy;
    }

    internal sealed class InternetTargetObservation
    {
        public string Name;
        public string Status;
        public double? LatencyMs;
    }

    internal sealed class InternetTargetDefinition
    {
        public string Name;
        public string Address;
    }

    internal sealed class Sample
    {
        public DateTimeOffset Timestamp;
        public string WifiState;
        public int? WifiSignalPercent;
        public int? WifiChannel;
        public string WifiBand;
        public string WifiRadioType;
        public double? WifiReceiveRateMbps;
        public double? WifiTransmitRateMbps;
        public string WifiSignalSource;
        public string WifiSignalPrecision;
        public string WifiChannelSource;
        public string WifiChannelPrecision;
        public string WifiBandSource;
        public string WifiBandPrecision;
        public string WifiRadioSource;
        public string WifiRadioPrecision;
        public string WifiRateSource;
        public string WifiRatePrecision;
        public string WifiSsid; // memory only; excluded from CSV and AI
        public string WifiBssid; // memory only; excluded from CSV and AI
        public string GatewayPingStatus;
        public double? GatewayLatencyMs;
        public double? GatewayLossPct;
        public string InternetPingStatus;
        public double? InternetLatencyMs;
        public double? InternetLossPct;
        public List<InternetTargetObservation> InternetTargetResults;
        public double? Ipv6LatencyMs;
        public List<InternetTargetObservation> Ipv6TargetResults;
        public int? InternetTargetSucceeded;
        public int? InternetTargetAttempted;
        public string ActiveInterfaceType;
        public bool ActiveInterfaceChanged;
        public bool WifiRelevant;
        public bool HttpsUsedProxy;
        public bool CaptivePortalSuspected;
        public long? NetworkBytesReceived;
        public long? NetworkBytesSent;
        public double? DownloadMbps;
        public double? UploadMbps;
        public string NetworkInterfaceId; // retained only in memory to detect adapter switches; never written to logs or sent to AI
        public string HttpsStatus;
        public double? HttpsLatencyMs;
        public string HttpsEndpointResults;
        public int? HttpsSucceeded;
        public int? HttpsAttempted;
        public string DnsStatus;
        public double? DnsLatencyMs;
        public string DnsEndpointResults;
        public int? DnsSucceeded;
        public int? DnsAttempted;
        public string Connectivity;
        public string Events;
        public List<WindowsEventObservation> WindowsEventMarkers = new List<WindowsEventObservation>();
        public string WindowsEventAccess;
    }

    internal sealed class WindowsEventObservation
    {
        public DateTimeOffset Timestamp;
        public string Category;
        public string ChannelCategory;
        public int EventId;
    }

    internal sealed class WifiTelemetry
    {
        public int? SignalPercent;
        public int? Channel;
        public string Band;
        public string RadioType;
        public double? ReceiveRateMbps;
        public double? TransmitRateMbps;
        public string SignalSource;
        public string SignalPrecision;
        public string ChannelSource;
        public string ChannelPrecision;
        public string BandSource;
        public string BandPrecision;
        public string RadioSource;
        public string RadioPrecision;
        public string RateSource;
        public string RatePrecision;
        public string Ssid;
        public string Bssid;
        public bool AccessPointChanged;
    }

    internal static class WifiTelemetryReader
    {
        private static readonly object Gate = new object();
        private static string lastBssid;

        internal static void BeginSession()
        {
            lock (Gate) lastBssid = null;
            NativeWifiReader.BeginSession();
        }

        internal static WifiTelemetry Parse(string output)
        {
            return Parse(output, null);
        }

        internal static WifiTelemetry Parse(string output, string interfaceName)
        {
            WifiTelemetry result = new WifiTelemetry();
            if (String.IsNullOrWhiteSpace(output)) return result;
            output = SelectInterfaceBlock(output, interfaceName);
            if (String.IsNullOrWhiteSpace(output)) return result;
            Match match = Regex.Match(output, @"(?im)^\s*(?:Signal|Semnal)\s*:\s*(\d{1,3})\s*%");
            int integer;
            if (match.Success && Int32.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out integer) && integer <= 100)
                result.SignalPercent = integer;
            match = Regex.Match(output, @"(?im)^\s*(?:Channel|Canal)\s*:\s*(\d{1,3})\s*$");
            if (match.Success && Int32.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out integer) && integer > 0 && integer <= 233)
                result.Channel = integer;
            match = Regex.Match(output, @"(?im)^\s*(?:Band|Banda)\s*:\s*(2\.4|5|6)\s*GHz\s*$");
            if (match.Success) result.Band = match.Groups[1].Value + " GHz";
            else
            {
                match = Regex.Match(output, @"(?im)^\s*(?:Frequency|Frecven(?:c|ț)ă)\s*:\s*(\d{4,5})\s*MHz\s*$");
                double frequency;
                if (match.Success && Double.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out frequency))
                    result.Band = frequency < 2500 ? "2.4 GHz" : (frequency < 5925 ? "5 GHz" : (frequency <= 7125 ? "6 GHz" : null));
            }
            match = Regex.Match(output, @"(?im)^\s*(?:Radio type|Tip radio|Tip de radio)\s*:\s*(.*?)\s*$");
            if (match.Success && Regex.IsMatch(match.Groups[1].Value.Trim(), @"^802\.11[a-z0-9. -]{0,16}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) result.RadioType = match.Groups[1].Value.Trim();
            result.ReceiveRateMbps = ParseRate(output, @"(?:Receive rate|Rata de primire|Rata de recep(?:t|ț)ie)\s*\(Mbps\)");
            result.TransmitRateMbps = ParseRate(output, @"(?:Transmit rate|Rata de transmitere|Rata de transmisie)\s*\(Mbps\)");
            return result;
        }

        internal static WifiTelemetry Read(string interfaceId, string interfaceName)
        {
            NativeWifiSnapshot native = NativeWifiReader.Read(interfaceId);
            WifiTelemetry result = new WifiTelemetry
            {
                SignalPercent = native.SignalPercent,
                Channel = native.Channel,
                Band = native.Band,
                RadioType = native.RadioType,
                SignalSource = native.SignalSource,
                SignalPrecision = native.SignalPrecision,
                ChannelSource = native.ChannelSource,
                ChannelPrecision = native.ChannelPrecision,
                BandSource = native.BandSource,
                BandPrecision = native.BandPrecision,
                RadioSource = native.RadioSource,
                RadioPrecision = native.RadioPrecision,
                RateSource = null,
                RatePrecision = null,
                Ssid = native.Ssid,
                Bssid = native.Bssid,
                AccessPointChanged = native.AccessPointChanged
            };
            try
            {
                string netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");
                if (!File.Exists(netsh)) return result;
                ProcessStartInfo info = new ProcessStartInfo(netsh, "wlan show interfaces");
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                using (Process process = Process.Start(info))
                {
                    if (!process.WaitForExit(1500)) { try { process.Kill(); } catch { } return result; }
                    string output = SelectInterfaceBlock(process.StandardOutput.ReadToEnd(), interfaceName);
                    WifiTelemetry fallback = Parse(output);
                    if (!result.SignalPercent.HasValue && fallback.SignalPercent.HasValue)
                    {
                        result.SignalPercent = fallback.SignalPercent;
                        result.SignalSource = "Windows netsh fallback (wlan show interfaces)";
                        result.SignalPrecision = "Whole-number percentage reported by the Windows WLAN driver; not a direct measure of interference.";
                    }
                    if (!result.Channel.HasValue && fallback.Channel.HasValue)
                    {
                        result.Channel = fallback.Channel;
                        result.ChannelSource = "Windows netsh fallback (wlan show interfaces)";
                        result.ChannelPrecision = "Whole-number channel reported by Windows; band is not inferred from channel.";
                    }
                    if (String.IsNullOrEmpty(result.Band) && !String.IsNullOrEmpty(fallback.Band))
                    {
                        result.Band = fallback.Band;
                        result.BandSource = "Windows netsh fallback (explicit band/frequency field)";
                        result.BandPrecision = "Band is used only when Windows explicitly reports it or reports frequency.";
                    }
                    if (String.IsNullOrEmpty(result.RadioType) && !String.IsNullOrEmpty(fallback.RadioType))
                    {
                        result.RadioType = fallback.RadioType;
                        result.RadioSource = "Windows netsh fallback (wlan show interfaces)";
                        result.RadioPrecision = "Radio type reported by the Windows WLAN driver.";
                    }
                    if (!result.ReceiveRateMbps.HasValue && fallback.ReceiveRateMbps.HasValue) result.ReceiveRateMbps = fallback.ReceiveRateMbps;
                    if (!result.TransmitRateMbps.HasValue && fallback.TransmitRateMbps.HasValue) result.TransmitRateMbps = fallback.TransmitRateMbps;
                    if (fallback.ReceiveRateMbps.HasValue || fallback.TransmitRateMbps.HasValue)
                    {
                        result.RateSource = "Windows netsh (explicit Mbps field)";
                        result.RatePrecision = "Rounded Mbps value reported by Windows/driver; link rate, not measured Internet throughput.";
                    }
                    Match bssid = Regex.Match(output ?? "", @"(?im)^\s*BSSID\s*:\s*([0-9a-f]{2}(?:-[0-9a-f]{2}){5})\s*$");
                    if (String.IsNullOrEmpty(result.Bssid) && bssid.Success)
                    {
                        result.Bssid = bssid.Groups[1].Value.ToUpperInvariant();
                        Match ssid = Regex.Match(output ?? "", @"(?im)^\s*SSID\s*:\s*(?:\d+\s*)?(.*?)\s*$");
                        if (ssid.Success) result.Ssid = ssid.Groups[1].Value.Trim();
                        string current;
                        using (SHA256 sha = SHA256.Create())
                            current = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(result.Bssid)));
                        lock (Gate)
                        {
                            result.AccessPointChanged = result.AccessPointChanged || (!String.IsNullOrEmpty(lastBssid) && !String.Equals(lastBssid, current, StringComparison.Ordinal));
                            lastBssid = current;
                        }
                    }
                    return result;
                }
            }
            catch { return result; }
        }

        private static double? ParseRate(string output, string labelPattern)
        {
            Match match = Regex.Match(output, @"(?im)^\s*" + labelPattern + @"\s*:\s*(\d+(?:[.,]\d+)?)");
            double value;
            if (!match.Success || !Double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) || value < 0 || value > 100000)
                return null;
            return value;
        }

        private static string SelectInterfaceBlock(string output, string interfaceName)
        {
            if (String.IsNullOrWhiteSpace(output)) return "";
            MatchCollection names = Regex.Matches(output, @"(?im)^\s*(?:Name|Nume)\s*:\s*(.*?)\s*$");
            if (names.Count == 0) return output;
            if (!String.IsNullOrWhiteSpace(interfaceName))
            {
                for (int i = 0; i < names.Count; i++)
                {
                    int start = names[i].Index;
                    int end = i + 1 < names.Count ? names[i + 1].Index : output.Length;
                    if (String.Equals(names[i].Groups[1].Value.Trim(), interfaceName.Trim(), StringComparison.OrdinalIgnoreCase))
                        return output.Substring(start, end - start);
                }
            }
            if (names.Count == 1) return output.Substring(names[0].Index);
            return "";
        }
    }

    internal static class WindowsNetworkEvents
    {
        private static readonly object Gate = new object();
        private static readonly HashSet<string> SeenRecords = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Queue<string> SeenOrder = new Queue<string>();
        private static DateTimeOffset nextPoll = DateTimeOffset.MinValue;
        private static DateTimeOffset sessionStarted = DateTimeOffset.MinValue;
        private static bool readableThisSession;
        private static bool accessDeniedThisSession;
        private static bool enabledThisSession;

        internal static bool ReadableThisSession { get { lock (Gate) return readableThisSession; } }
        internal static bool AccessDeniedThisSession { get { lock (Gate) return accessDeniedThisSession; } }
        internal static bool EnabledThisSession { get { lock (Gate) return enabledThisSession; } }

        internal static string AccessStatusKey(bool enabled, bool denied, bool readable)
        {
            return !enabled ? "WindowsEventAccessNotConsented" : denied ? "WindowsEventAccessDenied" : readable ? "WindowsEventAccessReadable" : "WindowsEventAccessUnavailable";
        }

        internal static void BeginSession(DateTimeOffset start, bool enabled = true)
        {
            lock (Gate)
            {
                sessionStarted = start;
                nextPoll = DateTimeOffset.MinValue;
                readableThisSession = false;
                accessDeniedThisSession = false;
                enabledThisSession = enabled;
                SeenRecords.Clear();
                SeenOrder.Clear();
            }
        }

        internal static string Classify(string channel, string provider, int id, byte? level)
        {
            string source = (channel ?? "") + " " + (provider ?? "");
            if (source.IndexOf("WLAN-AutoConfig", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                if (id == 8001) return "WindowsWifiConnected";
                if (id == 8002) return "WindowsWifiConnectFailed";
                if (id == 8003) return "WindowsWifiDisconnected";
            }
            if (source.IndexOf("DNS-Client", StringComparison.OrdinalIgnoreCase) >= 0 && id == 1014) return "WindowsDnsTimeout";
            if (source.IndexOf("Dhcp-Client", StringComparison.OrdinalIgnoreCase) >= 0 && level.HasValue && (level.Value == 2 || level.Value == 3)) return "WindowsDhcpIssue";
            if (source.IndexOf("Tcpip", StringComparison.OrdinalIgnoreCase) >= 0 && id == 4202) return "WindowsInterfaceDisconnected";
            if (source.IndexOf("Tcpip", StringComparison.OrdinalIgnoreCase) >= 0 && id == 4201) return "WindowsInterfaceConnected";
            if (source.IndexOf("NDIS", StringComparison.OrdinalIgnoreCase) >= 0 && (id == 10400 || id == 10401)) return "WindowsAdapterReset";
            return null;
        }

        internal static string Classify(string channel, string provider, int id)
        {
            return Classify(channel, provider, id, null);
        }

        internal static List<string> Capture(DateTimeOffset timestamp)
        {
            List<WindowsEventObservation> ignored;
            return Capture(timestamp, out ignored);
        }

        internal static List<string> Capture(DateTimeOffset timestamp, out List<WindowsEventObservation> observations)
        {
            observations = new List<WindowsEventObservation>();
            lock (Gate) if (!enabledThisSession) return new List<string>();
            lock (Gate)
            {
                if (timestamp < nextPoll) return new List<string>();
                nextPoll = timestamp.AddSeconds(15);
            }
            Dictionary<string, int> counts = new Dictionary<string, int>(StringComparer.Ordinal);
            ReadChannel("Microsoft-Windows-WLAN-AutoConfig/Operational", counts, observations, timestamp);
            ReadChannel("Microsoft-Windows-Dhcp-Client/Operational", counts, observations, timestamp);
            ReadChannel("Microsoft-Windows-Dhcp-Client/Admin", counts, observations, timestamp);
            ReadChannel("Microsoft-Windows-DNS-Client/Operational", counts, observations, timestamp);
            ReadChannel("System", counts, observations, timestamp);
            return counts.OrderBy(delegate(KeyValuePair<string, int> item) { return item.Key; })
                .Select(delegate(KeyValuePair<string, int> item) { return item.Key + ":" + item.Value.ToString(CultureInfo.InvariantCulture); }).ToList();
        }

        private static void ReadChannel(string channel, Dictionary<string, int> counts, List<WindowsEventObservation> observations, DateTimeOffset sessionEnd)
        {
            try
            {
                string started = sessionStarted.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture);
                string filter = "*[System[TimeCreated[@SystemTime >= '" + started + "']]]";
                EventLogQuery query = new EventLogQuery(channel, PathType.LogName, filter) { ReverseDirection = true };
                using (EventLogReader reader = new EventLogReader(query))
                {
                    lock (Gate) readableThisSession = true;
                    for (int i = 0; i < 128; i++)
                    {
                        using (EventRecord record = reader.ReadEvent())
                        {
                            if (record == null) break;
                            string category = Classify(channel, record.ProviderName, record.Id, record.Level);
                            if (category == null || !record.RecordId.HasValue) continue;
                            DateTime createdLocal = record.TimeCreated.HasValue ? record.TimeCreated.Value : sessionStarted.LocalDateTime;
                            DateTimeOffset created = new DateTimeOffset(createdLocal).ToUniversalTime();
                            if (created < sessionStarted.ToUniversalTime() || created > sessionEnd.ToUniversalTime()) continue;
                            string key = channel + "|" + record.RecordId.Value.ToString(CultureInfo.InvariantCulture);
                            bool fresh;
                            lock (Gate)
                            {
                                fresh = SeenRecords.Add(key);
                                if (fresh) { SeenOrder.Enqueue(key); while (SeenOrder.Count > 4096) SeenRecords.Remove(SeenOrder.Dequeue()); }
                            }
                            if (!fresh) continue;
                            if (!counts.ContainsKey(category)) counts[category] = 0;
                            counts[category]++;
                            observations.Add(new WindowsEventObservation
                            {
                                Timestamp = created,
                                Category = category,
                                ChannelCategory = EventChannelCategory(channel),
                                EventId = record.Id
                            });
                        }
                    }
                }
            }
            catch (UnauthorizedAccessException) { lock (Gate) accessDeniedThisSession = true; }
            catch (EventLogException ex)
            {
                if ((ex.HResult & 0xFFFF) == 5) lock (Gate) accessDeniedThisSession = true;
            }
            catch (System.Security.SecurityException) { lock (Gate) accessDeniedThisSession = true; }
            catch { /* Disabled, missing, malformed, or unreadable channels never stop active monitoring. */ }
        }

        private static string EventChannelCategory(string channel)
        {
            if ((channel ?? "").IndexOf("WLAN", StringComparison.OrdinalIgnoreCase) >= 0) return "Wi-Fi";
            if ((channel ?? "").IndexOf("DHCP", StringComparison.OrdinalIgnoreCase) >= 0) return "DHCP";
            if ((channel ?? "").IndexOf("DNS", StringComparison.OrdinalIgnoreCase) >= 0) return "DNS";
            return "Adapter/System";
        }
    }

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

    internal sealed class RouteTraceHop
    {
        public int Number;
        public string Probe1;
        public string Probe2;
        public string Probe3;
        public string Address;
        public bool Responded;
    }

    internal static class RouteTrace
    {
        internal const string Target = "1.1.1.1";
        internal const string Ipv6Target = "2606:4700:4700::1111";
        private static readonly Regex HopLineRegex = new Regex(
            @"^\s*(?<hop>\d+)\s+(?<p1>\*|\d+(?:[\.,]\d+)?\s*\p{L}+)\s+(?<p2>\*|\d+(?:[\.,]\d+)?\s*\p{L}+)\s+(?<p3>\*|\d+(?:[\.,]\d+)?\s*\p{L}+)\s*(?<address>.*?)\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static string BuildArguments()
        {
            return BuildArguments(false);
        }

        internal static string BuildArguments(bool ipv6)
        {
            return "/d " + (ipv6 ? "/6" : "/4") + " /h 8 /w 350 " + (ipv6 ? Ipv6Target : Target);
        }

        internal static bool SelectIpv6Route(bool ipv4RouteAvailable, bool ipv6RouteAvailable)
        {
            return !ipv4RouteAvailable && ipv6RouteAvailable;
        }

        internal static List<RouteTraceHop> ParseHops(string output)
        {
            List<RouteTraceHop> hops = new List<RouteTraceHop>();
            if (String.IsNullOrWhiteSpace(output)) return hops;
            foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Match match = HopLineRegex.Match(line);
                if (!match.Success) continue;
                int number;
                if (!Int32.TryParse(match.Groups["hop"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out number)) continue;
                string probe1 = match.Groups["p1"].Value.Trim();
                string probe2 = match.Groups["p2"].Value.Trim();
                string probe3 = match.Groups["p3"].Value.Trim();
                bool responded = probe1 != "*" || probe2 != "*" || probe3 != "*";
                string address = match.Groups["address"].Value.Trim();
                if (!responded || address == "*") address = "";
                hops.Add(new RouteTraceHop { Number = number, Probe1 = probe1, Probe2 = probe2, Probe3 = probe3, Address = address, Responded = responded });
            }
            return hops;
        }

        internal static string Summarize(IList<RouteTraceHop> hops, string target, AppLanguage language)
        {
            if (hops == null || hops.Count == 0) return Localization.Get(language, "RouteTraceSummaryUnavailable");
            RouteTraceHop last = hops[hops.Count - 1];
            if (last.Responded && !String.IsNullOrWhiteSpace(last.Address) &&
                last.Address.IndexOf(target ?? "", StringComparison.OrdinalIgnoreCase) >= 0)
                return Localization.Get(language, "RouteTraceSummaryReached");
            if (!hops.Any(delegate(RouteTraceHop hop) { return hop.Responded; }))
                return Localization.Get(language, "RouteTraceSummaryNoReplies");
            return Localization.Get(language, "RouteTraceSummaryPartial");
        }

        internal static string SelectedTarget
        {
            get
            {
                bool ipv6 = SelectIpv6Route(NetworkProbe.GetBestInterfaceIndex(Target).HasValue, NetworkProbe.GetBestInterfaceIndex(Ipv6Target).HasValue);
                return ipv6 ? Ipv6Target : Target;
            }
        }

        internal static string Run(AppLanguage language)
        {
            string executable = Path.Combine(Environment.SystemDirectory, "tracert.exe");
            if (!File.Exists(executable)) return Localization.Get(language, "WindowsTraceUnavailable");
            bool ipv6 = SelectIpv6Route(NetworkProbe.GetBestInterfaceIndex(Target).HasValue, NetworkProbe.GetBestInterfaceIndex(Ipv6Target).HasValue);
            ProcessStartInfo info = new ProcessStartInfo(executable, BuildArguments(ipv6));
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            info.StandardErrorEncoding = info.StandardOutputEncoding;
            using (Process process = Process.Start(info))
            {
                if (!process.WaitForExit(12000))
                {
                    try { process.Kill(); } catch { }
                    try { process.WaitForExit(1000); } catch { }
                    return Localization.Get(language, "WindowsTraceTimeout");
                }
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                if (String.IsNullOrWhiteSpace(output)) output = error;
                return String.IsNullOrWhiteSpace(output) ? Localization.Get(language, "WindowsTraceEmpty") : output.Trim();
            }
        }
    }

    internal sealed class LoadLatencyComparison
    {
        public int QuietSamples;
        public int ActiveSamples;
        public double? QuietMedianMs;
        public double? ActiveMedianMs;
        public double? GatewayQuietMedianMs;
        public double? GatewayActiveMedianMs;
    }

    internal static class LoadLatencyAnalysis
    {
        internal static LoadLatencyComparison Compare(IList<Sample> samples)
        {
            List<Sample> quiet = (samples ?? new List<Sample>()).Where(delegate(Sample s)
            {
                return s.InternetLatencyMs.HasValue && s.DownloadMbps.HasValue && s.UploadMbps.HasValue && s.DownloadMbps.Value < 0.25 && s.UploadMbps.Value < 0.25;
            }).ToList();
            List<Sample> active = (samples ?? new List<Sample>()).Where(delegate(Sample s)
            {
                return s.InternetLatencyMs.HasValue && s.DownloadMbps.HasValue && s.UploadMbps.HasValue && (s.DownloadMbps.Value >= 1.0 || s.UploadMbps.Value >= 1.0);
            }).ToList();
            return new LoadLatencyComparison
            {
                QuietSamples = quiet.Count,
                ActiveSamples = active.Count,
                QuietMedianMs = quiet.Count < 3 ? (double?)null : Median(quiet.Select(delegate(Sample s) { return s.InternetLatencyMs.Value; })),
                ActiveMedianMs = active.Count < 3 ? (double?)null : Median(active.Select(delegate(Sample s) { return s.InternetLatencyMs.Value; })),
                GatewayQuietMedianMs = quiet.Count(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; }) < 3 ? (double?)null : Median(quiet.Where(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; }).Select(delegate(Sample s) { return s.GatewayLatencyMs.Value; })),
                GatewayActiveMedianMs = active.Count(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; }) < 3 ? (double?)null : Median(active.Where(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; }).Select(delegate(Sample s) { return s.GatewayLatencyMs.Value; }))
            };
        }

        private static double Median(IEnumerable<double> values)
        {
            List<double> ordered = values.OrderBy(delegate(double value) { return value; }).ToList();
            if (ordered.Count == 0) return 0;
            return ordered.Count % 2 == 0 ? (ordered[ordered.Count / 2 - 1] + ordered[ordered.Count / 2]) / 2.0 : ordered[ordered.Count / 2];
        }
    }

    internal sealed class LatencyStatistics
    {
        public int Count;
        public double? Minimum;
        public double? Median;
        public double? P95;
        public double? Maximum;
        public double? Jitter;

        public static LatencyStatistics Calculate(IEnumerable<double?> values)
        {
            List<double?> sequence = values.ToList();
            List<double> samples = sequence.Where(delegate(double? value) { return value.HasValue && !Double.IsNaN(value.Value) && !Double.IsInfinity(value.Value) && value.Value >= 0; })
                .Select(delegate(double? value) { return value.Value; }).ToList();
            if (samples.Count == 0) return new LatencyStatistics();
            List<double> ordered = samples.OrderBy(delegate(double value) { return value; }).ToList();
            double jitterTotal = 0;
            int jitterIntervals = 0;
            double? previous = null;
            foreach (double? value in sequence)
            {
                if (!value.HasValue || Double.IsNaN(value.Value) || Double.IsInfinity(value.Value) || value.Value < 0) { previous = null; continue; }
                if (previous.HasValue) { jitterTotal += Math.Abs(value.Value - previous.Value); jitterIntervals++; }
                previous = value;
            }
            double median = ordered.Count % 2 == 0 ? (ordered[ordered.Count / 2 - 1] + ordered[ordered.Count / 2]) / 2.0 : ordered[ordered.Count / 2];
            int p95Index = Math.Max(0, (int)Math.Ceiling(0.95 * ordered.Count) - 1);
            return new LatencyStatistics
            {
                Count = samples.Count,
                Minimum = ordered[0],
                Median = median,
                P95 = ordered[p95Index],
                Maximum = ordered[ordered.Count - 1],
                Jitter = jitterIntervals > 0 ? (double?)(jitterTotal / jitterIntervals) : null
            };
        }
    }

    internal static class LiquidGlassTheme
    {
        internal static readonly Color Window = Color.FromArgb(7, 9, 15);
        internal static readonly Color WindowRaised = Color.FromArgb(255, 11, 15, 23);
        internal static readonly Color GlassTop = Color.FromArgb(255, 32, 46, 65);
        internal static readonly Color GlassBottom = Color.FromArgb(255, 11, 16, 25);
        internal static readonly Color GlassInset = Color.FromArgb(255, 17, 25, 39);
        internal static readonly Color Stroke = Color.FromArgb(116, 135, 165, 205);
        internal static readonly Color Highlight = Color.FromArgb(50, 165, 197, 255);
        internal static readonly Color Text = Color.FromArgb(248, 249, 250);
        internal static readonly Color SecondaryText = Color.FromArgb(197, 210, 230);
        internal static readonly Color MutedText = Color.FromArgb(139, 158, 188);
        internal static readonly Color Sapphire = Color.FromArgb(126, 163, 255);
        internal static readonly Color SapphireHover = Color.FromArgb(168, 197, 255);
        internal static readonly Color Good = Color.FromArgb(105, 235, 198);
        internal static readonly Color Warning = Color.FromArgb(255, 195, 112);
        internal static readonly Color Danger = Color.FromArgb(255, 139, 158);
        internal static readonly Color NavigationActive = Color.FromArgb(255, 20, 49, 51);
        internal static readonly Color NavigationInactive = Color.FromArgb(255, 12, 18, 29);
        internal static readonly Color ChartViolet = Color.FromArgb(195, 164, 255);
        internal static Color Opaque(Color color) { return Color.FromArgb(255, color.R, color.G, color.B); }

        internal static void ApplyTree(Control root, GlassButton primaryButton)
        {
            foreach (Control control in root.Controls)
            {
                if (control is Label)
                {
                    control.ForeColor = control.Font.Size <= 9.5F ? MutedText : Text;
                    control.BackColor = Color.Transparent;
                }
                else if (control is GlassButton)
                {
                    GlassButton button = (GlassButton)control;
                    if (Object.ReferenceEquals(button, primaryButton))
                    {
                        button.BackColor = Sapphire;
                        button.ForeColor = Color.FromArgb(9, 15, 24);
                    }
                    else
                    {
                        button.BackColor = GlassInset;
                        button.ForeColor = Text;
                    }
                }
                else if (control is ComboBox || control is TextBox || control is NumericUpDown)
                {
                    control.BackColor = Color.FromArgb(255, 11, 15, 23);
                    control.ForeColor = Text;
                }
                else if (control is DataGridView)
                {
                    DataGridView data = (DataGridView)control;
                    data.BackgroundColor = WindowRaised;
                    data.GridColor = Color.FromArgb(55, 74, 103);
                    data.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(255, 17, 26, 42);
                    data.ColumnHeadersDefaultCellStyle.ForeColor = SecondaryText;
                    data.DefaultCellStyle.BackColor = Color.FromArgb(255, 12, 18, 29);
                    data.DefaultCellStyle.ForeColor = Text;
                    data.DefaultCellStyle.SelectionBackColor = Color.FromArgb(255, 34, 52, 82);
                    data.DefaultCellStyle.SelectionForeColor = Text;
                    data.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(255, 15, 22, 35);
                    data.RowHeadersDefaultCellStyle.BackColor = WindowRaised;
                    data.RowHeadersDefaultCellStyle.ForeColor = MutedText;
                }
                else if (control is TableLayoutPanel)
                {
                    control.BackColor = Color.Transparent;
                }
                else if (String.Equals(control.Name, "AppBrandLogo", StringComparison.Ordinal))
                    control.BackColor = WindowRaised;
                else if (String.Equals(control.Name, "AppSidebarDivider", StringComparison.Ordinal))
                    control.BackColor = Stroke;
                else if (String.Equals(control.Name, "AppNavigationSidebar", StringComparison.Ordinal) || (control is Panel && control.Dock == DockStyle.Top) || control is FlowLayoutPanel)
                {
                    control.BackColor = WindowRaised;
                }
                else if (!(control is SoftSurfacePanel) && !(control is LiquidBackdropPanel))
                {
                    if (control.BackColor.A != 0) control.BackColor = Window;
                }
                ApplyTree(control, primaryButton);
            }
        }
    }

    internal sealed class PearlProgressTrack : Control
    {
        private readonly System.Windows.Forms.Timer animation;
        private int offset;

        internal PearlProgressTrack()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleRole = AccessibleRole.ProgressBar;
            BackColor = LiquidGlassTheme.Window;
            animation = new System.Windows.Forms.Timer { Interval = 24 };
            animation.Tick += delegate { offset = (offset + 7) % Math.Max(1, Width + 110); Invalidate(); };
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (animation == null) return;
            if (Visible) animation.Start(); else animation.Stop();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 4 || Height < 4) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(1, 2, Width - 3, Height - 4);
            using (GraphicsPath path = RoundedPath(bounds))
            using (SolidBrush track = new SolidBrush(Color.FromArgb(255, 25, 34, 48)))
            using (Pen edge = new Pen(Color.FromArgb(115, LiquidGlassTheme.Stroke), 1F))
            {
                e.Graphics.FillPath(track, path);
                e.Graphics.DrawPath(edge, path);
                GraphicsState state = e.Graphics.Save();
                e.Graphics.SetClip(path);
                int segmentWidth = Math.Max(70, Width / 3);
                int x = offset - segmentWidth;
                Rectangle segment = new Rectangle(x, bounds.Top, segmentWidth, bounds.Height);
                using (LinearGradientBrush glow = new LinearGradientBrush(segment,
                    Color.FromArgb(0, LiquidGlassTheme.Good), Color.FromArgb(230, LiquidGlassTheme.Good), 0F))
                {
                    glow.SetBlendTriangularShape(0.5F);
                    e.Graphics.FillRectangle(glow, segment);
                }
                e.Graphics.Restore(state);
            }
        }

        private static GraphicsPath RoundedPath(Rectangle bounds)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = Math.Max(2, bounds.Height);
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 90F, 180F);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270F, 180F);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { animation.Stop(); animation.Dispose(); }
            base.Dispose(disposing);
        }
    }

    internal sealed class UpdateProgressStrip : Panel
    {
        private readonly Label heading = new Label();
        private readonly Label detail = new Label();
        private readonly PearlProgressTrack progress = new PearlProgressTrack();
        private readonly Font headingFont = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold);
        private readonly Font detailFont = new Font("Segoe UI", 9.5F);
        private bool arranging;

        internal UpdateProgressStrip()
        {
            Name = "UpdateProgressStrip";
            Dock = DockStyle.Bottom;
            BackColor = LiquidGlassTheme.WindowRaised;
            heading.Font = headingFont;
            heading.ForeColor = LiquidGlassTheme.Text;
            detail.Font = detailFont;
            detail.ForeColor = LiquidGlassTheme.SecondaryText;
            foreach (Label label in new[] { heading, detail })
            {
                label.UseMnemonic = false;
                label.AutoEllipsis = false;
                label.FontChanged += delegate { ArrangeContents(); };
                Controls.Add(label);
            }
            Controls.Add(progress);
            Visible = false;
            ClientSizeChanged += delegate { ArrangeContents(); };
        }

        internal void Render(AppLanguage language, UpdateProgressStage stage, Version version)
        {
            if (stage == UpdateProgressStage.Hidden || version == null)
            {
                Visible = false;
                return;
            }
            heading.Text = Localization.Format(language, "UpdateProgressTitle", version.ToString());
            detail.Text = Localization.Get(language, stage == UpdateProgressStage.Downloading ? "UpdateDownloading" :
                stage == UpdateProgressStage.Verifying ? "UpdateVerifying" : "UpdateRestarting");
            progress.AccessibleName = detail.Text;
            ArrangeContents();
            Visible = true;
        }

        private void ArrangeContents()
        {
            if (arranging || ClientSize.Width <= 26) return;
            arranging = true;
            try
            {
                int inset = ClientSize.Width < 360 ? 12 : 26;
                int width = ClientSize.Width - inset * 2;
                int top = 9;
                foreach (Label label in new[] { heading, detail })
                {
                    int height = label.GetPreferredSize(new Size(width, 0)).Height + 2;
                    label.SetBounds(inset, top, width, height);
                    top = label.Bottom + 3;
                }
                progress.SetBounds(inset, top + 2, width, 11);
                Height = progress.Bottom + 9;
            }
            finally { arranging = false; }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                headingFont.Dispose();
                detailFont.Dispose();
            }
        }
    }

    internal static class GlassWindowEffects
    {
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwaSystemBackdropType = 38;
        private const int DwmwcpRound = 2;
        private const int DwmsbtMainWindow = 2;
        private const int DwmsbtTransientWindow = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left; public int Top; public int Right; public int Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct ComboBoxInfo
        {
            public int Size;
            public NativeRect ItemRect;
            public NativeRect ButtonRect;
            public uint ButtonState;
            public IntPtr ComboHandle;
            public IntPtr ItemHandle;
            public IntPtr ListHandle;
        }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetComboBoxInfo(IntPtr hwndCombo, ref ComboBoxInfo info);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteObject(IntPtr handle);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        private const int WmNcLButtonDown = 0x00A1;
        private static readonly IntPtr HtCaption = new IntPtr(2);

        internal static void Attach(Form form, bool transient)
        {
            if (transient)
            {
                form.SizeChanged += delegate { ApplyRoundedFormRegion(form, 18); };
                form.Shown += delegate { ApplyRoundedFormRegion(form, 18); };
            }
            form.Shown += delegate { Apply(form.Handle, transient); };
        }

        internal static void BeginWindowDrag(Form form)
        {
            if (form == null || !form.IsHandleCreated) return;
            ReleaseCapture();
            SendMessage(form.Handle, WmNcLButtonDown, HtCaption, IntPtr.Zero);
        }

        private static void ApplyRoundedFormRegion(Form form, int radius)
        {
            if (form == null || form.ClientSize.Width < 2 || form.ClientSize.Height < 2) return;
            try
            {
                Rectangle bounds = new Rectangle(0, 0, form.ClientSize.Width, form.ClientSize.Height);
                using (GraphicsPath path = RoundedPath(bounds, radius))
                {
                    Region old = form.Region;
                    form.Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch { /* Native window corners remain a fallback on Windows versions that reject a custom region. */ }
        }

        private static GraphicsPath RoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(rect.Width, rect.Height)));
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void Apply(IntPtr handle, bool transient)
        {
            try
            {
                int dark = 1;
                int corners = DwmwcpRound;
                int backdrop = transient ? DwmsbtTransientWindow : DwmsbtMainWindow;
                DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
                DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref corners, sizeof(int));
                DwmSetWindowAttribute(handle, DwmwaSystemBackdropType, ref backdrop, sizeof(int));
            }
            catch { /* DWM materials are optional; the painted glass theme remains available. */ }
        }

        internal static Rectangle FitComboPopup(Rectangle anchor, Rectangle viewport, int desiredHeight)
        {
            anchor = Rectangle.Intersect(anchor, viewport);
            if (anchor.Width < 1 || anchor.Height < 1 || desiredHeight < 1) return Rectangle.Empty;
            int below = viewport.Bottom - anchor.Bottom;
            int above = anchor.Top - viewport.Top;
            bool openBelow = below >= desiredHeight || below >= above;
            int height = Math.Min(desiredHeight, openBelow ? below : above);
            if (height < 1) return Rectangle.Empty;
            return new Rectangle(anchor.Left, openBelow ? anchor.Bottom : anchor.Top - height, anchor.Width, height);
        }

        internal static void ApplyRoundedComboPopup(IntPtr comboHandle, Rectangle anchor, Rectangle viewport)
        {
            try
            {
                ComboBoxInfo info = new ComboBoxInfo();
                info.Size = Marshal.SizeOf(typeof(ComboBoxInfo));
                if (!GetComboBoxInfo(comboHandle, ref info) || info.ListHandle == IntPtr.Zero) return;
                int corners = DwmwcpRound;
                DwmSetWindowAttribute(info.ListHandle, DwmwaWindowCornerPreference, ref corners, sizeof(int));
                NativeRect rect;
                if (!GetWindowRect(info.ListHandle, out rect)) return;
                Rectangle actual = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
                Rectangle bounded = FitComboPopup(anchor, viewport, actual.Height);
                const uint DoNotActivateOrReorder = 0x0010 | 0x0004 | 0x0200;
                if (!bounded.IsEmpty && bounded != actual &&
                    SetWindowPos(info.ListHandle, IntPtr.Zero, bounded.X, bounded.Y, bounded.Width, bounded.Height, DoNotActivateOrReorder))
                    actual = bounded;
                int width = Math.Max(1, actual.Width);
                int height = Math.Max(1, actual.Height);
                IntPtr region = CreateRoundRectRgn(0, 0, width + 1, height + 1, 20, 20);
                if (region == IntPtr.Zero) return;
                if (SetWindowRgn(info.ListHandle, region, true) == 0) DeleteObject(region);
            }
            catch { /* Rounded popup corners are cosmetic; keep the native list usable on older Windows. */ }
        }

        internal static void ApplyDarkScrollbars(Control root)
        {
            if (root == null) return;
            ScrollableControl scrollable = root as ScrollableControl;
            if (scrollable != null && scrollable.AutoScroll)
            {
                try { SetWindowTheme(scrollable.Handle, "DarkMode_Explorer", null); }
                catch { /* The painted interface remains usable if Windows ignores dark scrollbar themes. */ }
            }
            TextBox textBox = root as TextBox;
            if (textBox != null && textBox.Multiline && textBox.ScrollBars != ScrollBars.None)
            {
                try { SetWindowTheme(textBox.Handle, "DarkMode_Explorer", null); }
                catch { /* Older Windows versions keep the native scrollbar if the theme is unavailable. */ }
            }
            DataGridView grid = root as DataGridView;
            if (grid != null && grid.ScrollBars != ScrollBars.None)
            {
                try { SetWindowTheme(grid.Handle, "DarkMode_Explorer", null); }
                catch { /* Keep the native grid scrollbar if this Windows version ignores dark theming. */ }
            }
            foreach (Control child in root.Controls) ApplyDarkScrollbars(child);
        }
    }

    internal sealed class GlassButton : Control, IButtonControl
    {
        private bool hovering;
        private bool pressed;
        private bool isDefault;
        private DialogResult dialogResult;
        private int cornerRadius;
        internal bool TextLeftAligned;

        internal int CornerRadius
        {
            get { return cornerRadius; }
            set { cornerRadius = Math.Max(0, value); UpdateRoundedRegion(); Invalidate(); }
        }

        public DialogResult DialogResult { get { return dialogResult; } set { dialogResult = value; } }

        public GlassButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.UserMouse | ControlStyles.SupportsTransparentBackColor, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            Font = new Font("Segoe UI", 9F);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hovering = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovering = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && Enabled) { pressed = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { bool click = pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location); pressed = false; Invalidate(); base.OnMouseUp(e); if (click) PerformClick(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnBackColorChanged(EventArgs e) { Invalidate(); base.OnBackColorChanged(e); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); UpdateRoundedRegion(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { pressed = true; Invalidate(); e.Handled = true; e.SuppressKeyPress = true; }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            bool click = pressed && Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter);
            pressed = false;
            Invalidate();
            base.OnKeyUp(e);
            if (click) PerformClick();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Form form = FindForm();
            if (form != null && DialogResult != DialogResult.None) form.DialogResult = DialogResult;
        }

        public void NotifyDefault(bool value) { isDefault = value; Invalidate(); }
        public void PerformClick() { if (Enabled && CanSelect) { Focus(); OnClick(EventArgs.Empty); } }

        private void UpdateRoundedRegion()
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            int radius = cornerRadius > 0 ? cornerRadius : Math.Max(8, ClientSize.Height / 2);
            using (GraphicsPath path = RoundedPath(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), radius))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            SoftSurfacePanel glassParent = Parent as SoftSurfacePanel;
            if (glassParent != null)
            {
                glassParent.PaintBackgroundForChild(e.Graphics, this);
                return;
            }

            Control ancestor = Parent;
            while (ancestor != null && ancestor.BackColor.A == 0) ancestor = ancestor.Parent;
            Color surface = ancestor == null ? LiquidGlassTheme.Window : ancestor.BackColor;
            using (SolidBrush brush = new SolidBrush(surface)) e.Graphics.FillRectangle(brush, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(1, 1, ClientSize.Width - 3, ClientSize.Height - 3);
            int radius = cornerRadius > 0 ? Math.Min(cornerRadius, bounds.Height / 2) : Math.Min(15, Math.Max(8, bounds.Height / 2));
            Color buttonAccent = BackColor == LiquidGlassTheme.NavigationActive ? LiquidGlassTheme.Good : LiquidGlassTheme.Sapphire;
            using (GraphicsPath path = RoundedPath(bounds, radius))
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds,
                Enabled ? (pressed ? Darken(BackColor, 12) : (hovering ? Lighten(BackColor, 12) : Lighten(BackColor, 4))) : Color.FromArgb(255, 28, 39, 57),
                Enabled ? (hovering && !pressed ? BackColor : Darken(BackColor, 8)) : Color.FromArgb(255, 14, 21, 34), 90F))
            using (Pen glow = new Pen(Color.FromArgb(48, buttonAccent.R, buttonAccent.G, buttonAccent.B), 7F))
            using (Pen edge = new Pen(Enabled ? (BackColor == LiquidGlassTheme.Sapphire || BackColor == LiquidGlassTheme.SapphireHover ? Color.FromArgb(190, 198, 216, 255) : (BackColor == LiquidGlassTheme.NavigationActive ? Color.FromArgb(175, LiquidGlassTheme.Good.R, LiquidGlassTheme.Good.G, LiquidGlassTheme.Good.B) : LiquidGlassTheme.Stroke)) : Color.FromArgb(50, 160, 170, 185), isDefault ? 1.5F : 1F))
            using (Pen sheen = new Pen(Color.FromArgb(34, 255, 255, 255)))
            {
                e.Graphics.FillPath(fill, path);
                if (Enabled && (BackColor == LiquidGlassTheme.Sapphire || BackColor == LiquidGlassTheme.NavigationActive)) e.Graphics.DrawPath(glow, path);
                e.Graphics.DrawPath(edge, path);
                e.Graphics.DrawLine(sheen, bounds.Left + radius, bounds.Top + 1, bounds.Right - radius, bounds.Top + 1);
            }
            Color textColor = Enabled ? ForeColor : LiquidGlassTheme.MutedText;
            TextFormatFlags alignment = TextLeftAligned ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter;
            Rectangle textBounds = TextLeftAligned ? new Rectangle(bounds.Left + 20, bounds.Top, Math.Max(0, bounds.Width - 28), bounds.Height) : bounds;
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, textColor,
                alignment | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (Focused || isDefault)
            {
                Rectangle focusBounds = Rectangle.Inflate(bounds, -2, -2);
                using (GraphicsPath focusPath = RoundedPath(focusBounds, Math.Max(7, focusBounds.Height / 2)))
                using (Pen focusRing = new Pen(Color.FromArgb(210, LiquidGlassTheme.Sapphire.R, LiquidGlassTheme.Sapphire.G, LiquidGlassTheme.Sapphire.B), 1.4F))
                    e.Graphics.DrawPath(focusRing, focusPath);
            }
        }

        private static Color Lighten(Color color, int amount)
        {
            return Color.FromArgb(color.A, Math.Min(255, color.R + amount), Math.Min(255, color.G + amount), Math.Min(255, color.B + amount));
        }

        private static Color Darken(Color color, int amount)
        {
            return Color.FromArgb(color.A, Math.Max(0, color.R - amount), Math.Max(0, color.G - amount), Math.Max(0, color.B - amount));
        }

        private static GraphicsPath RoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(rect.Width, rect.Height)));
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class LatencyChartPanel : Panel
    {
        private List<Sample> samples = new List<Sample>();
        private AppLanguage language = AppLanguage.English;
        public AppLanguage Language
        {
            get { return language; }
            set { if (language != value) { language = value; Invalidate(); } }
        }

        public LatencyChartPanel()
        {
            DoubleBuffered = true;
            BackColor = LiquidGlassTheme.WindowRaised;
            BorderStyle = BorderStyle.None;
        }

        public void SetSamples(IList<Sample> values)
        {
            samples = values == null ? new List<Sample>() : values.Skip(Math.Max(0, values.Count - 60)).ToList();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Rectangle plot = new Rectangle(48, 34, Math.Max(1, ClientSize.Width - 62), Math.Max(1, ClientSize.Height - 60));
            using (Pen pulse = new Pen(LiquidGlassTheme.Sapphire, 1.8F))
            {
                PointF[] glyph = { new PointF(8, 14), new PointF(13, 14), new PointF(17, 7), new PointF(22, 21), new PointF(27, 11), new PointF(32, 14) };
                e.Graphics.DrawLines(pulse, glyph);
            }
            using (Font titleFont = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold))
                TextRenderer.DrawText(e.Graphics, Localization.Get(Language, "LatencyChartTitle"), titleFont, new Point(39, 3), LiquidGlassTheme.Text);
            double maximum = samples.SelectMany(delegate(Sample s) { return new double?[] { s.GatewayLatencyMs, s.InternetLatencyMs, s.Ipv6LatencyMs }; })
                .Where(delegate(double? v) { return v.HasValue; }).Select(delegate(double? v) { return v.Value; }).DefaultIfEmpty(50).Max();
            maximum = Math.Max(25, Math.Ceiling(maximum / 25.0) * 25.0);
            using (Pen gridPen = new Pen(Color.FromArgb(74, 83, 106, 138)))
            using (Pen gatewayPen = new Pen(LiquidGlassTheme.Sapphire, 2F))
            using (Pen internetPen = new Pen(LiquidGlassTheme.ChartViolet, 2F))
            using (Pen ipv6Pen = new Pen(LiquidGlassTheme.Good, 2F))
            using (Brush pointGateway = new SolidBrush(gatewayPen.Color))
            using (Brush pointInternet = new SolidBrush(internetPen.Color))
            using (Brush pointIpv6 = new SolidBrush(ipv6Pen.Color))
            {
                for (int i = 0; i <= 4; i++)
                {
                    float y = plot.Bottom - plot.Height * i / 4F;
                    e.Graphics.DrawLine(gridPen, plot.Left, y, plot.Right, y);
                    TextRenderer.DrawText(e.Graphics, (maximum * i / 4.0).ToString("0", CultureInfo.InvariantCulture), Font, new Point(5, (int)y - 7), LiquidGlassTheme.MutedText);
                }
                DrawSeries(e.Graphics, plot, maximum, gatewayPen, pointGateway, delegate(Sample s) { return s.GatewayLatencyMs; });
                DrawSeries(e.Graphics, plot, maximum, internetPen, pointInternet, delegate(Sample s) { return s.InternetLatencyMs; });
                DrawSeries(e.Graphics, plot, maximum, ipv6Pen, pointIpv6, delegate(Sample s) { return s.Ipv6LatencyMs; });
                int legend = Math.Max(55, ClientSize.Width - 230);
                TextRenderer.DrawText(e.Graphics, Localization.Get(Language, "LatencyChartGateway"), Font, new Point(legend, 4), gatewayPen.Color);
                TextRenderer.DrawText(e.Graphics, "IPv4", Font, new Point(legend + 80, 4), internetPen.Color);
                TextRenderer.DrawText(e.Graphics, "IPv6", Font, new Point(legend + 135, 4), ipv6Pen.Color);
            }
            if (samples.Count == 0) TextRenderer.DrawText(e.Graphics, Localization.Get(Language, "LatencyChartEmpty"), Font, plot, LiquidGlassTheme.MutedText, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        private void DrawSeries(Graphics graphics, Rectangle plot, double maximum, Pen pen, Brush brush, Func<Sample, double?> selector)
        {
            List<PointF> segment = new List<PointF>();
            using (Pen glow = new Pen(Color.FromArgb(42, pen.Color), 6F))
            using (Pen curve = new Pen(pen.Color, 2.4F))
            {
                for (int i = 0; i < samples.Count; i++)
                {
                    double? value = selector(samples[i]);
                    if (!value.HasValue)
                    {
                        DrawSmoothSegment(graphics, segment, glow, curve, brush);
                        segment.Clear();
                        continue;
                    }
                    float x = samples.Count == 1 ? plot.Left : plot.Left + plot.Width * i / (float)(samples.Count - 1);
                    float y = plot.Bottom - (float)Math.Min(maximum, value.Value) / (float)maximum * plot.Height;
                    segment.Add(new PointF(x, y));
                }
                DrawSmoothSegment(graphics, segment, glow, curve, brush);
            }
        }

        private static void DrawSmoothSegment(Graphics graphics, IList<PointF> points, Pen glow, Pen curve, Brush markers)
        {
            if (points == null || points.Count == 0) return;
            if (points.Count == 1)
            {
                graphics.FillEllipse(markers, points[0].X - 2F, points[0].Y - 2F, 4F, 4F);
                return;
            }
            if (points.Count == 2)
            {
                graphics.DrawLine(glow, points[0], points[1]);
                graphics.DrawLine(curve, points[0], points[1]);
                foreach (PointF point in points) graphics.FillEllipse(markers, point.X - 2F, point.Y - 2F, 4F, 4F);
                return;
            }
            PointF[] path = points.ToArray();
            graphics.DrawCurve(glow, path, 0.28F);
            graphics.DrawCurve(curve, path, 0.28F);
            foreach (PointF point in points) graphics.FillEllipse(markers, point.X - 2F, point.Y - 2F, 4F, 4F);
        }
    }

    internal sealed class DashboardGlyph : Control
    {
        private readonly int kind;
        private readonly Color accent;

        internal DashboardGlyph(int kind, Color accent)
        {
            this.kind = kind;
            this.accent = accent;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (ClientSize.Width < 4 || ClientSize.Height < 4) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = Math.Min(ClientSize.Width, ClientSize.Height) / 36F;
            e.Graphics.TranslateTransform((ClientSize.Width - 36F * scale) / 2F, (ClientSize.Height - 36F * scale) / 2F);
            e.Graphics.ScaleTransform(scale, scale);
            using (SolidBrush bloom = new SolidBrush(Color.FromArgb(22, accent)))
            using (SolidBrush glass = new SolidBrush(Color.FromArgb(255, 13, 23, 39)))
            using (Pen rim = new Pen(Color.FromArgb(115, accent), 1F))
            using (Pen glyph = new Pen(Color.FromArgb(242, accent), 1.8F))
            using (Pen softGlyph = new Pen(Color.FromArgb(194, accent), 1.4F))
            {
                RectangleF tile = new RectangleF(2, 2, 32, 32);
                using (GraphicsPath tilePath = RoundedPath(tile, 10))
                {
                    e.Graphics.FillPath(bloom, tilePath);
                    e.Graphics.FillPath(glass, tilePath);
                    e.Graphics.DrawPath(rim, tilePath);
                }
                if (kind == 0) // Gateway/router
                {
                    using (GraphicsPath body = RoundedPath(new RectangleF(9, 17, 18, 9), 3)) e.Graphics.DrawPath(glyph, body);
                    e.Graphics.DrawLine(glyph, 13, 17, 13, 11); e.Graphics.DrawLine(glyph, 23, 17, 23, 11);
                    e.Graphics.DrawArc(softGlyph, 13, 8, 10, 7, 205, 130);
                    using (SolidBrush dots = new SolidBrush(accent))
                    {
                        e.Graphics.FillEllipse(dots, 12, 21, 2, 2);
                        e.Graphics.FillEllipse(dots, 17, 21, 2, 2);
                        e.Graphics.FillEllipse(dots, 22, 21, 2, 2);
                    }
                }
                else if (kind == 1) // Internet/globe
                {
                    e.Graphics.DrawEllipse(glyph, 8, 8, 20, 20);
                    e.Graphics.DrawLine(softGlyph, 8, 18, 28, 18);
                    e.Graphics.DrawArc(softGlyph, 13, 8, 10, 20, 90, 180);
                    e.Graphics.DrawArc(softGlyph, 13, 8, 10, 20, 270, 180);
                    e.Graphics.DrawArc(softGlyph, 9, 12, 18, 7, 180, 180);
                    e.Graphics.DrawArc(softGlyph, 9, 17, 18, 7, 0, 180);
                }
                else if (kind == 2) // DNS/stack
                {
                    PointF[] top = { new PointF(18, 9), new PointF(27, 14), new PointF(18, 19), new PointF(9, 14), new PointF(18, 9) };
                    e.Graphics.DrawLines(glyph, top);
                    e.Graphics.DrawLines(softGlyph, new[] { new PointF(10, 19), new PointF(18, 24), new PointF(26, 19) });
                    e.Graphics.DrawLines(softGlyph, new[] { new PointF(10, 23), new PointF(18, 28), new PointF(26, 23) });
                }
                else if (kind == 4) // Processor chip
                {
                    using (GraphicsPath chip = RoundedPath(new RectangleF(10, 10, 16, 16), 3)) e.Graphics.DrawPath(glyph, chip);
                    e.Graphics.DrawRectangle(softGlyph, 14, 14, 8, 8);
                    for (int i = 0; i < 4; i++)
                    {
                        float p = 12 + i * 4;
                        e.Graphics.DrawLine(softGlyph, p, 6, p, 10); e.Graphics.DrawLine(softGlyph, p, 26, p, 30);
                        e.Graphics.DrawLine(softGlyph, 6, p, 10, p); e.Graphics.DrawLine(softGlyph, 26, p, 30, p);
                    }
                }
                else if (kind == 5) // Graphics adapter
                {
                    using (GraphicsPath board = RoundedPath(new RectangleF(7, 11, 22, 14), 3)) e.Graphics.DrawPath(glyph, board);
                    e.Graphics.DrawEllipse(softGlyph, 11, 13, 9, 9); e.Graphics.DrawEllipse(softGlyph, 13, 15, 5, 5);
                    e.Graphics.DrawLine(softGlyph, 22, 16, 27, 16); e.Graphics.DrawLine(softGlyph, 22, 20, 27, 20);
                    e.Graphics.DrawLine(glyph, 13, 25, 13, 29); e.Graphics.DrawLine(glyph, 23, 25, 23, 29);
                }
                else // Activity/down and up
                {
                    e.Graphics.DrawLine(glyph, 12, 9, 12, 25); e.Graphics.DrawLine(glyph, 8, 21, 12, 25); e.Graphics.DrawLine(glyph, 16, 21, 12, 25);
                    e.Graphics.DrawLine(softGlyph, 24, 27, 24, 11); e.Graphics.DrawLine(softGlyph, 20, 15, 24, 11); e.Graphics.DrawLine(softGlyph, 28, 15, 24, 11);
                }
            }
        }

        private static GraphicsPath RoundedPath(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2F;
            path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class ConnectionRoutePanel : Control
    {
        private Sample sample;
        private Sample dnsSample;
        private AppLanguage language;

        internal ConnectionRoutePanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = new Font("Segoe UI", 8F);
        }

        internal void SetSample(Sample value, AppLanguage selectedLanguage, Sample latestDnsSample = null)
        {
            sample = value;
            dnsSample = latestDnsSample ?? value;
            language = selectedLanguage;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            SoftSurfacePanel parent = Parent as SoftSurfacePanel;
            if (parent != null) parent.PaintBackgroundForChild(e.Graphics, this);
            else base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            bool ro = language == AppLanguage.Romanian;
            TextRenderer.DrawText(e.Graphics, ro ? "TRASEUL CONEXIUNII" : "CONNECTION PATH", Font, new Rectangle(14, 5, ClientSize.Width - 28, 16), LiquidGlassTheme.MutedText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            string[] names = ro ? new[] { "Acest PC", "Gateway", "Internet", "DNS" } : new[] { "This PC", "Gateway", "Internet", "DNS" };
            string[] values =
            {
                sample == null ? "—" : Localization.Status(language, sample.WifiState),
                sample == null || !sample.GatewayLatencyMs.HasValue ? "—" : sample.GatewayLatencyMs.Value.ToString("0.0", CultureInfo.CurrentCulture) + " ms",
                sample == null || !sample.InternetLatencyMs.HasValue ? "—" : sample.InternetLatencyMs.Value.ToString("0.0", CultureInfo.CurrentCulture) + " ms",
                dnsSample == null || !dnsSample.DnsLatencyMs.HasValue ? "—" : dnsSample.DnsLatencyMs.Value.ToString("0.0", CultureInfo.CurrentCulture) + " ms"
            };
            Color[] nodeColors =
            {
                sample == null ? LiquidGlassTheme.MutedText : LiquidGlassTheme.Sapphire,
                sample != null && sample.GatewayLatencyMs.HasValue ? LiquidGlassTheme.Good : LiquidGlassTheme.MutedText,
                sample != null && sample.InternetLatencyMs.HasValue ? LiquidGlassTheme.Good : LiquidGlassTheme.MutedText,
                dnsSample != null && String.Equals(dnsSample.DnsStatus, "Success", StringComparison.OrdinalIgnoreCase) ? LiquidGlassTheme.Good : LiquidGlassTheme.MutedText
            };
            int left = 88;
            int right = Math.Max(left + 1, ClientSize.Width - 88);
            int step = (right - left) / 3;
            int nodeY = 39;
            using (Pen route = new Pen(Color.FromArgb(145, LiquidGlassTheme.Good.R, LiquidGlassTheme.Good.G, LiquidGlassTheme.Good.B), 2F))
            using (Pen halo = new Pen(Color.FromArgb(38, LiquidGlassTheme.Good.R, LiquidGlassTheme.Good.G, LiquidGlassTheme.Good.B), 9F))
            using (Font nodeFont = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold))
            {
                e.Graphics.DrawLine(halo, left, nodeY, right, nodeY);
                e.Graphics.DrawLine(route, left, nodeY, right, nodeY);
                for (int i = 0; i < names.Length; i++)
                {
                    int x = left + step * i;
                    Rectangle iconBounds = new Rectangle(x - 18, nodeY - 18, 36, 36);
                    Rectangle nameBounds = new Rectangle(x - 84, 57, 168, 16);
                    Rectangle valueBounds = new Rectangle(x - 84, 72, 168, 14);
                    using (GraphicsPath tile = CreateNodeTile(iconBounds, 11))
                    using (LinearGradientBrush tileFill = new LinearGradientBrush(iconBounds, Color.FromArgb(255, 24, 39, 61), Color.FromArgb(255, 10, 17, 29), 90F))
                    using (SolidBrush bloom = new SolidBrush(Color.FromArgb(35, nodeColors[i].R, nodeColors[i].G, nodeColors[i].B)))
                    using (Pen rim = new Pen(Color.FromArgb(150, nodeColors[i].R, nodeColors[i].G, nodeColors[i].B), 1F))
                    {
                        e.Graphics.FillPath(bloom, tile);
                        e.Graphics.FillPath(tileFill, tile);
                        e.Graphics.DrawPath(rim, tile);
                    }
                    DrawRouteGlyph(e.Graphics, iconBounds, i, nodeColors[i]);
                    TextRenderer.DrawText(e.Graphics, names[i], nodeFont, nameBounds, LiquidGlassTheme.Text,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(e.Graphics, values[i], Font, valueBounds, LiquidGlassTheme.SecondaryText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
            }
        }

        private static GraphicsPath CreateNodeTile(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void DrawRouteGlyph(Graphics graphics, Rectangle bounds, int kind, Color color)
        {
            float scale = Math.Min(bounds.Width, bounds.Height) / 36F;
            GraphicsState state = graphics.Save();
            graphics.TranslateTransform(bounds.Left, bounds.Top);
            graphics.ScaleTransform(scale, scale);
            using (Pen line = new Pen(Color.FromArgb(242, color), 1.7F))
            using (Pen soft = new Pen(Color.FromArgb(204, color), 1.25F))
            using (SolidBrush dot = new SolidBrush(color))
            {
                if (kind == 0)
                {
                    using (GraphicsPath body = CreateNodeTile(new Rectangle(8, 17, 20, 10), 3)) graphics.DrawPath(line, body);
                    graphics.DrawLine(line, 13, 17, 13, 10); graphics.DrawLine(line, 23, 17, 23, 10); graphics.DrawArc(soft, 13, 7, 10, 7, 205, 130);
                    graphics.FillEllipse(dot, 12, 21, 2, 2); graphics.FillEllipse(dot, 17, 21, 2, 2); graphics.FillEllipse(dot, 22, 21, 2, 2);
                }
                else if (kind == 1)
                {
                    graphics.DrawRectangle(line, 9, 8, 18, 15); graphics.DrawLine(line, 7, 27, 29, 27); graphics.DrawLine(soft, 11, 24, 25, 24);
                }
                else if (kind == 2)
                {
                    graphics.DrawEllipse(line, 8, 8, 20, 20); graphics.DrawLine(soft, 8, 18, 28, 18); graphics.DrawArc(soft, 13, 8, 10, 20, 90, 180); graphics.DrawArc(soft, 13, 8, 10, 20, 270, 180);
                }
                else
                {
                    graphics.DrawRectangle(line, 10, 9, 16, 7); graphics.DrawRectangle(soft, 10, 17, 16, 7); graphics.DrawRectangle(soft, 10, 25, 16, 5);
                    graphics.FillEllipse(dot, 13, 11, 2, 2); graphics.FillEllipse(dot, 13, 19, 2, 2); graphics.FillEllipse(dot, 13, 26, 2, 2);
                }
            }
            graphics.Restore(state);
        }
    }

    internal sealed class GlassComboBox : UserControl
    {
        private readonly ComboBox combo;
        private const int CornerRadius = 10;

        public GlassComboBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.ComboBox;
            AccessibleName = "Language";
            BackColor = Color.FromArgb(255, 17, 19, 23);
            ForeColor = LiquidGlassTheme.Text;
            combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawFixed, FlatStyle = FlatStyle.Flat, IntegralHeight = false, ItemHeight = 22, BackColor = BackColor, ForeColor = ForeColor };
            combo.DrawItem += DrawGlassItem;
            combo.Visible = false;
            combo.DropDown += delegate
            {
                combo.Region = null;
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (IsDisposed || Disposing || !combo.IsHandleCreated || !combo.DroppedDown) return;
                        Rectangle anchor, viewport;
                        if (TryGetPopupViewport(out anchor, out viewport))
                            GlassWindowEffects.ApplyRoundedComboPopup(combo.Handle, anchor, viewport);
                        else combo.DroppedDown = false;
                    }));
                }
                catch (InvalidOperationException) { }
            };
            combo.DropDownClosed += delegate
            {
                if (Disposing || IsDisposed) return;
                Form owner = FindForm();
                bool keepFocusInApp = owner != null && owner.ContainsFocus;
                combo.Visible = false;
                if (keepFocusInApp) Focus();
                Invalidate();
            };
            combo.SelectedIndexChanged += delegate { Invalidate(); };
            Controls.Add(combo);
            LayoutChildren();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Control ancestor = Parent;
            while (ancestor != null && ancestor.BackColor.A == 0) ancestor = ancestor.Parent;
            Color surface = ancestor == null ? LiquidGlassTheme.Window : ancestor.BackColor;
            using (SolidBrush brush = new SolidBrush(surface)) e.Graphics.FillRectangle(brush, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            using (GraphicsPath path = RoundedPath(bounds, CornerRadius))
            using (SolidBrush fill = new SolidBrush(BackColor))
            using (Pen edge = new Pen(LiquidGlassTheme.Stroke))
            using (Pen sheen = new Pen(LiquidGlassTheme.Highlight))
            using (Pen divider = new Pen(Color.FromArgb(48, 221, 233, 249)))
            using (Pen chevron = new Pen(Enabled ? LiquidGlassTheme.SecondaryText : LiquidGlassTheme.MutedText, 1.6F))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(edge, path);
                e.Graphics.DrawLine(sheen, bounds.Left + CornerRadius, bounds.Top + 1, bounds.Right - CornerRadius, bounds.Top + 1);
                int arrowX = bounds.Right - 30;
                int centerY = bounds.Height / 2;
                e.Graphics.DrawLine(divider, arrowX, 6, arrowX, bounds.Bottom - 6);
                e.Graphics.DrawLine(chevron, arrowX + 11, centerY - 2, arrowX + 15, centerY + 2);
                e.Graphics.DrawLine(chevron, arrowX + 15, centerY + 2, arrowX + 19, centerY - 2);
            }
            string selectedText = combo.SelectedIndex >= 0 ? combo.GetItemText(combo.SelectedItem) : Text;
            Rectangle textBounds = new Rectangle(13, 1, Math.Max(1, ClientSize.Width - 49), ClientSize.Height - 2);
            TextRenderer.DrawText(e.Graphics, selectedText, Font, textBounds,
                Enabled ? ForeColor : LiquidGlassTheme.MutedText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            OpenDropDown();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down)
            {
                OpenDropDown();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Space || keyData == Keys.Enter || keyData == Keys.Down) return true;
            return base.IsInputKey(keyData);
        }

        private void OpenDropDown()
        {
            if (!Enabled || combo.Items.Count == 0 || combo.DroppedDown) return;
            Rectangle anchor, viewport;
            if (!TryGetPopupViewport(out anchor, out viewport)) return;
            const int ListBorderHeight = 4;
            int desiredHeight = Math.Min(combo.Items.Count, combo.MaxDropDownItems) * combo.ItemHeight + ListBorderHeight;
            Rectangle popup = GlassWindowEffects.FitComboPopup(anchor, viewport, desiredHeight);
            if (popup.Height < combo.ItemHeight + ListBorderHeight) return;
            Point left = PointToClient(anchor.Location);
            // Windows takes the larger of the native control width and DropDownWidth.
            combo.SetBounds(left.X, 0, anchor.Width, ClientSize.Height);
            combo.DropDownWidth = anchor.Width;
            int completeItems = (popup.Height - ListBorderHeight) / combo.ItemHeight;
            combo.DropDownHeight = completeItems * combo.ItemHeight + ListBorderHeight;
            combo.Visible = true;
            combo.BringToFront();
            combo.Focus();
            combo.DroppedDown = true;
        }

        private bool TryGetPopupViewport(out Rectangle anchor, out Rectangle viewport)
        {
            anchor = RectangleToScreen(ClientRectangle);
            Form owner = FindForm();
            if (owner == null || owner.IsDisposed || !owner.Visible)
            {
                viewport = Rectangle.Empty;
                return false;
            }
            viewport = Rectangle.Intersect(owner.RectangleToScreen(owner.ClientRectangle),
                Screen.FromRectangle(anchor).WorkingArea);
            anchor = Rectangle.Intersect(anchor, viewport);
            for (Control parent = Parent; parent != null && parent != owner && !anchor.IsEmpty; parent = parent.Parent)
                anchor = Rectangle.Intersect(anchor, parent.RectangleToScreen(parent.ClientRectangle));
            return anchor.Width >= 24 && anchor.Height >= 10;
        }

        private static void DrawGlassItem(object sender, DrawItemEventArgs e)
        {
            if (e.Bounds.Width < 1 || e.Bounds.Height < 1) return;
            ComboBox combo = (ComboBox)sender;
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color fill = selected ? Color.FromArgb(255, 43, 51, 60) : Color.FromArgb(255, 19, 22, 26);
            using (SolidBrush brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush, e.Bounds);
            string label = e.Index >= 0 ? combo.GetItemText(combo.Items[e.Index]) : combo.Text;
            TextRenderer.DrawText(e.Graphics, label, combo.Font,
                Rectangle.Inflate(e.Bounds, -8, 0), LiquidGlassTheme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if ((e.State & DrawItemState.Focus) == DrawItemState.Focus) e.DrawFocusRectangle();
        }

        private void LayoutChildren()
        {
            if (combo == null) return;
            if (combo.IsHandleCreated && combo.DroppedDown) combo.DroppedDown = false;
            combo.Bounds = ClientRectangle;
            combo.Visible = false;
            UpdateRoundedRegion();
        }

        private static GraphicsPath RoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = Math.Max(2, Math.Min(radius * 2, Math.Min(rect.Width, rect.Height)));
            path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
            path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); LayoutChildren(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (combo != null) combo.Font = Font; }
        protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e); if (combo != null) combo.ForeColor = ForeColor; }
        protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); if (combo != null) combo.BackColor = BackColor; }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        private void UpdateRoundedRegion()
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            using (GraphicsPath path = RoundedPath(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), CornerRadius))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        public ComboBox.ObjectCollection Items { get { return combo.Items; } }
        public int SelectedIndex { get { return combo.SelectedIndex; } set { combo.SelectedIndex = value; Invalidate(); } }
        public int MaxLength { get { return combo.MaxLength; } set { combo.MaxLength = value; } }
        public object SelectedItem { get { return combo.SelectedItem; } }
        public ComboBoxStyle DropDownStyle { get { return combo.DropDownStyle; } set { combo.DropDownStyle = value; } }
        public FlatStyle FlatStyle { get { return combo.FlatStyle; } set { combo.FlatStyle = value; } }
        public bool IntegralHeight { get { return combo.IntegralHeight; } set { combo.IntegralHeight = value; } }
        public int ItemHeight { get { return combo.ItemHeight; } set { combo.ItemHeight = value; } }
        public event EventHandler SelectedIndexChanged { add { combo.SelectedIndexChanged += value; } remove { combo.SelectedIndexChanged -= value; } }

        public override string Text { get { return combo == null || combo.SelectedIndex < 0 ? base.Text : combo.GetItemText(combo.SelectedItem); } set { if (combo == null) base.Text = value; else { combo.Text = value; Invalidate(); } } }
    }

    internal sealed class GlassTextBox : UserControl
    {
        private readonly TextBox input;
        private const int CornerRadius = 11;

        public GlassTextBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.FromArgb(255, 17, 19, 23);
            ForeColor = LiquidGlassTheme.Text;
            Height = 36;
            TabStop = false;
            AccessibleRole = AccessibleRole.Text;
            input = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = BackColor,
                ForeColor = ForeColor,
                Font = Font,
                Location = new Point(12, 7),
                Width = Math.Max(20, Width - 24),
                Height = Math.Max(20, Height - 14),
                AutoSize = false
            };
            input.GotFocus += delegate { Invalidate(); };
            input.LostFocus += delegate { Invalidate(); };
            Controls.Add(input);
            LayoutInput();
        }

        public override string Text { get { return input == null ? base.Text : input.Text; } set { if (input == null) base.Text = value; else input.Text = value; } }
        public bool UseSystemPasswordChar { get { return input.UseSystemPasswordChar; } set { input.UseSystemPasswordChar = value; } }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            SoftSurfacePanel parent = Parent as SoftSurfacePanel;
            if (parent != null) parent.PaintBackgroundForChild(e.Graphics, this);
            else base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            using (GraphicsPath path = RoundedPath(bounds, CornerRadius))
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds, LiquidGlassTheme.GlassTop, BackColor, 90F))
            using (Pen edge = new Pen(input.Focused ? Color.FromArgb(220, LiquidGlassTheme.Sapphire.R, LiquidGlassTheme.Sapphire.G, LiquidGlassTheme.Sapphire.B) : LiquidGlassTheme.Stroke, input.Focused ? 1.5F : 1F))
            using (Pen sheen = new Pen(Color.FromArgb(30, 255, 255, 255)))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(edge, path);
                e.Graphics.DrawLine(sheen, bounds.Left + CornerRadius, bounds.Top + 1, bounds.Right - CornerRadius, bounds.Top + 1);
            }
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); LayoutInput(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (input != null) { input.Font = Font; LayoutInput(); } }
        protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e); if (input != null) input.ForeColor = ForeColor; }
        protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); if (input != null) input.BackColor = BackColor; }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); if (input != null) input.Enabled = Enabled; Invalidate(); }

        private void LayoutInput()
        {
            if (input == null) return;
            input.Bounds = new Rectangle(12, 6, Math.Max(20, ClientSize.Width - 24), Math.Max(20, ClientSize.Height - 12));
        }

        private static GraphicsPath RoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(rect.Width, rect.Height)));
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class UpdateOfferForm : Form
    {
        private readonly Image logo = MainForm.LoadEmbeddedBrandLogo();
        private readonly Font headingFont = new Font("Segoe UI Semibold", 19F);
        private readonly Font bodyFont = new Font("Segoe UI", 10.5F);

        internal UpdateOfferForm(AppLanguage language, Version version)
        {
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = LiquidGlassTheme.WindowRaised;
            Text = Localization.Get(language, "UpdateAvailableTitle");
            ClientSize = new Size(484, 228);

            var brand = new PictureBox { Image = logo, SizeMode = PictureBoxSizeMode.Zoom, Bounds = new Rectangle(24, 22, 52, 52) };
            var product = new Label { Text = "Network & System Monitor", UseMnemonic = false, AutoSize = true, Location = new Point(90, 19), ForeColor = LiquidGlassTheme.SecondaryText };
            var heading = new Label { Text = Localization.Format(language, "UpdateOfferVersion", version), Font = headingFont, AutoSize = true, Location = new Point(86, 38), ForeColor = LiquidGlassTheme.Text };
            var body = new Label { Text = Localization.Get(language, "UpdateAvailablePrompt"), Font = bodyFont, UseMnemonic = false, ForeColor = LiquidGlassTheme.Text, MaximumSize = new Size(ClientSize.Width - 48, 0), AutoSize = true, Location = new Point(24, 96) };
            Controls.AddRange(new Control[] { brand, product, heading, body });
            int actionTop = body.Bottom + 24;
            var install = new GlassButton { Text = Localization.Get(language, "UpdateInstall"), DialogResult = DialogResult.Yes, BackColor = LiquidGlassTheme.Sapphire, ForeColor = LiquidGlassTheme.Window, CornerRadius = 11 };
            var later = new GlassButton { Text = Localization.Get(language, "UpdateLater"), DialogResult = DialogResult.No, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText, CornerRadius = 11 };
            int right = ClientSize.Width - 24;
            foreach (GlassButton button in new[] { install, later })
            {
                int width = Math.Max(106, TextRenderer.MeasureText(button.Text, button.Font).Width + 34);
                button.SetBounds(right - width, actionTop, width, 40);
                right = button.Left - 10;
                Controls.Add(button);
            }
            ClientSize = new Size(ClientSize.Width, install.Bottom + 22);
            AcceptButton = install;
            CancelButton = later;
            ActiveControl = later;
            MouseEventHandler drag = delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(this); };
            foreach (Control surface in new Control[] { this, product, heading, brand }) surface.MouseDown += drag;
            GlassWindowEffects.Attach(this, true);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { logo.Dispose(); headingFont.Dispose(); bodyFont.Dispose(); }
        }
    }

    internal static class GlassMessageDialog
    {
        private static AppLanguage language = AppLanguage.English;

        internal static void SetLanguage(AppLanguage value) { language = value; }

        internal static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            return Show(null, text, caption, buttons, icon);
        }

        internal static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            using (GlassMessageForm dialog = new GlassMessageForm(text, caption, buttons, icon, language))
                return owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        }

        private sealed class GlassMessageForm : Form
        {
            private readonly AppLanguage language;
            private readonly DialogResult closeResult;
            private readonly Font messageFont = new Font("Segoe UI", 10.5F);

            internal GlassMessageForm(string message, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, AppLanguage selectedLanguage)
            {
                language = selectedLanguage;
                string safeCaption = String.IsNullOrWhiteSpace(caption) ? Localization.Get(language, "AppTitle") : caption;
                string safeMessage = message ?? String.Empty;
                Text = safeCaption;
                StartPosition = FormStartPosition.CenterParent;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                ShowIcon = false;
                ControlBox = false;
                MinimizeBox = false;
                MaximizeBox = false;
                BackColor = LiquidGlassTheme.Window;
                ForeColor = LiquidGlassTheme.Text;
                Font = new Font("Segoe UI", 9F);

                DialogResult safeClose = SafeCloseResult(buttons);
                closeResult = safeClose;
                Size working = GetWorkingAreaSize(Owner);
                int width = Math.Min(580, Math.Max(420, working.Width - 48));
                int messageWidth = width - 104;
                Size measured = TextRenderer.MeasureText(safeMessage, messageFont, new Size(messageWidth, Int32.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                int messageHeight = Math.Max(34, measured.Height + 2);
                int desiredHeight = 44 + Math.Max(88, messageHeight + 38) + 72;
                int height = Math.Min(desiredHeight, Math.Max(220, working.Height - 48));
                ClientSize = new Size(width, height);
                BuildContents(safeCaption, safeMessage, messageFont, messageWidth, messageHeight, buttons, icon, safeClose);

                FormClosing += delegate { if (DialogResult == DialogResult.None) DialogResult = closeResult; };
                GlassWindowEffects.Attach(this, true);
            }

            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                if (disposing) messageFont.Dispose();
            }

            private void BuildContents(string caption, string message, Font messageFont, int messageWidth, int messageHeight, MessageBoxButtons buttons, MessageBoxIcon icon, DialogResult safeClose)
            {
                TableLayoutPanel shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty };
                shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
                shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));

                Panel titleBar = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Padding = new Padding(18, 0, 8, 0), Margin = Padding.Empty };
                Label title = new Label { Text = caption, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = LiquidGlassTheme.WindowRaised, AutoEllipsis = true };
                GlassButton close = new GlassButton { Text = "×", Size = new Size(34, 30), Dock = DockStyle.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI", 15F), Cursor = Cursors.Hand, AccessibleName = Localization.Pair(language, "Close", "Închide") };
                close.Click += delegate { DialogResult = safeClose; Close(); };
                titleBar.Controls.Add(title);
                titleBar.Controls.Add(close);
                titleBar.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(this); };
                title.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(this); };
                shell.Controls.Add(titleBar, 0, 0);

                Panel body = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.Window, AutoScroll = true, Margin = Padding.Empty };
                Label glyph = new Label { Text = IconGlyph(icon), Location = new Point(22, 20), Size = new Size(38, 38), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI Semibold", 19F, FontStyle.Bold), ForeColor = IconColor(icon), BackColor = LiquidGlassTheme.Window, AccessibleName = IconName(icon, language) };
                Label text = new Label { Text = message, Location = new Point(74, 22), Size = new Size(messageWidth, messageHeight), Font = messageFont, ForeColor = LiquidGlassTheme.Text, BackColor = LiquidGlassTheme.Window, UseMnemonic = false, AutoEllipsis = false, AccessibleRole = AccessibleRole.StaticText };
                body.Controls.Add(glyph);
                body.Controls.Add(text);
                shell.Controls.Add(body, 0, 1);

                Panel footer = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 18, 14), BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
                FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft, BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
                List<GlassButton> created = CreateButtons(buttons, language);
                foreach (GlassButton button in created)
                {
                    button.Margin = new Padding(7, 0, 0, 0);
                    actions.Controls.Add(button);
                    if (button.DialogResult == PrimaryResult(buttons)) AcceptButton = button;
                    if (button.DialogResult == safeClose) CancelButton = button;
                }
                footer.Controls.Add(actions);
                shell.Controls.Add(footer, 0, 2);
                Controls.Add(shell);
            }

            private static List<GlassButton> CreateButtons(MessageBoxButtons buttons, AppLanguage language)
            {
                List<GlassButton> result = new List<GlassButton>();
                DialogResult[] values;
                switch (buttons)
                {
                    case MessageBoxButtons.OKCancel: values = new[] { DialogResult.OK, DialogResult.Cancel }; break;
                    case MessageBoxButtons.YesNo: values = new[] { DialogResult.Yes, DialogResult.No }; break;
                    case MessageBoxButtons.YesNoCancel: values = new[] { DialogResult.Yes, DialogResult.No, DialogResult.Cancel }; break;
                    case MessageBoxButtons.RetryCancel: values = new[] { DialogResult.Retry, DialogResult.Cancel }; break;
                    case MessageBoxButtons.AbortRetryIgnore: values = new[] { DialogResult.Abort, DialogResult.Retry, DialogResult.Ignore }; break;
                    default: values = new[] { DialogResult.OK }; break;
                }
                DialogResult primary = PrimaryResult(buttons);
                foreach (DialogResult value in values)
                {
                    bool isPrimary = value == primary;
                    GlassButton button = new GlassButton
                    {
                        Name = "message" + value + "Button",
                        Text = ButtonText(value, language),
                        Size = new Size(value == DialogResult.Cancel ? 108 : 96, 38),
                        DialogResult = value,
                        BackColor = isPrimary ? LiquidGlassTheme.Sapphire : LiquidGlassTheme.GlassInset,
                        ForeColor = isPrimary ? Color.FromArgb(9, 15, 24) : LiquidGlassTheme.Text,
                        Font = new Font("Segoe UI Semibold", 9F, isPrimary ? FontStyle.Bold : FontStyle.Regular),
                        Cursor = Cursors.Hand,
                        AccessibleName = ButtonText(value, language)
                    };
                    result.Add(button);
                }
                return result;
            }

            private static DialogResult PrimaryResult(MessageBoxButtons buttons)
            {
                switch (buttons)
                {
                    case MessageBoxButtons.YesNo:
                    case MessageBoxButtons.YesNoCancel: return DialogResult.Yes;
                    case MessageBoxButtons.RetryCancel: return DialogResult.Retry;
                    case MessageBoxButtons.AbortRetryIgnore: return DialogResult.Retry;
                    default: return DialogResult.OK;
                }
            }

            private static DialogResult SafeCloseResult(MessageBoxButtons buttons)
            {
                switch (buttons)
                {
                    case MessageBoxButtons.YesNo: return DialogResult.No;
                    case MessageBoxButtons.YesNoCancel:
                    case MessageBoxButtons.OKCancel:
                    case MessageBoxButtons.RetryCancel: return DialogResult.Cancel;
                    case MessageBoxButtons.AbortRetryIgnore: return DialogResult.Abort;
                    default: return DialogResult.OK;
                }
            }

            private static string ButtonText(DialogResult result, AppLanguage language)
            {
                bool ro = language == AppLanguage.Romanian;
                switch (result)
                {
                    case DialogResult.Yes: return Localization.Pair(language, "Yes", "Da");
                    case DialogResult.No: return Localization.Pair(language, "No", "Nu");
                    case DialogResult.Cancel: return Localization.Get(language, "Cancel");
                    case DialogResult.Retry: return Localization.Pair(language, "Retry", "Reîncearcă");
                    case DialogResult.Abort: return Localization.Pair(language, "Abort", "Abandonează");
                    case DialogResult.Ignore: return Localization.Pair(language, "Ignore", "Ignoră");
                    default: return ro ? "OK" : "OK";
                }
            }

            private static string IconGlyph(MessageBoxIcon icon)
            {
                if (icon == MessageBoxIcon.Warning || icon == MessageBoxIcon.Exclamation) return "!";
                if (icon == MessageBoxIcon.Error || icon == MessageBoxIcon.Hand || icon == MessageBoxIcon.Stop) return "×";
                if (icon == MessageBoxIcon.Question) return "?";
                return "i";
            }

            private static Color IconColor(MessageBoxIcon icon)
            {
                if (icon == MessageBoxIcon.Warning || icon == MessageBoxIcon.Exclamation) return LiquidGlassTheme.Warning;
                if (icon == MessageBoxIcon.Error || icon == MessageBoxIcon.Hand || icon == MessageBoxIcon.Stop) return LiquidGlassTheme.Danger;
                if (icon == MessageBoxIcon.Question) return LiquidGlassTheme.Sapphire;
                return LiquidGlassTheme.Good;
            }

            private static string IconName(MessageBoxIcon icon, AppLanguage language)
            {
                bool ro = language == AppLanguage.Romanian;
                if (icon == MessageBoxIcon.Warning || icon == MessageBoxIcon.Exclamation) return Localization.Pair(language, "Warning", "Avertisment");
                if (icon == MessageBoxIcon.Error || icon == MessageBoxIcon.Hand || icon == MessageBoxIcon.Stop) return Localization.Pair(language, "Error", "Eroare");
                if (icon == MessageBoxIcon.Question) return Localization.Pair(language, "Question", "Întrebare");
                return Localization.Pair(language, "Information", "Informație");
            }

            private static Size GetWorkingAreaSize(IWin32Window owner)
            {
                Control control = owner as Control;
                Screen screen = control != null && control.IsHandleCreated ? Screen.FromControl(control) : Screen.PrimaryScreen;
                return screen == null ? new Size(1024, 768) : screen.WorkingArea.Size;
            }
        }
    }

    internal sealed class AutoScrollWheelFilter : IMessageFilter
    {
        private const int WmMouseWheel = 0x020A;
        private readonly Dictionary<ScrollableControl, int> wheelRemainders = new Dictionary<ScrollableControl, int>();
        private readonly Dictionary<DataGridView, int> gridRemainders = new Dictionary<DataGridView, int>();

        public bool PreFilterMessage(ref Message message)
        {
            if (message.Msg != WmMouseWheel) return false;
            Point pointer = Control.MousePosition;
            Form active = Form.ActiveForm;
            DataGridView grid = active != null && active.Visible ? FindDataGridViewAt(active, pointer) : null;
            if (grid == null)
            {
                for (int i = Application.OpenForms.Count - 1; i >= 0 && grid == null; i--)
                {
                    Form form = Application.OpenForms[i];
                    if (form != active && form.Visible) grid = FindDataGridViewAt(form, pointer);
                }
            }

            // DataGridView owns a separate native scrollbar. Route wheel input to it
            // before the outer AutoScroll page gets a chance to consume the message.
            if (grid != null && grid.Rows.Count > grid.DisplayedRowCount(false))
            {
                int gridDelta = unchecked((short)((message.WParam.ToInt64() >> 16) & 0xffff));
                int wheelDelta = Math.Max(1, SystemInformation.MouseWheelScrollDelta);
                int remainder;
                gridRemainders.TryGetValue(grid, out remainder);
                int accumulated = gridDelta + remainder;
                int notches = accumulated / wheelDelta;
                gridRemainders[grid] = accumulated % wheelDelta;
                int gridLines = SystemInformation.MouseWheelScrollLines;
                if (gridLines <= 0) gridLines = 3;
                int current = Math.Max(0, grid.FirstDisplayedScrollingRowIndex);
                int visibleRows = Math.Max(1, grid.DisplayedRowCount(false));
                int maximum = Math.Max(0, grid.Rows.Count - visibleRows);
                int next = Math.Max(0, Math.Min(maximum, current - notches * gridLines));
                if (next != current)
                {
                    try { grid.FirstDisplayedScrollingRowIndex = next; return true; }
                    catch (InvalidOperationException) { return false; }
                }
            }

            int delta = unchecked((short)((message.WParam.ToInt64() >> 16) & 0xffff));
            if (delta == 0) return false;
            List<ScrollableControl> scrollables = new List<ScrollableControl>();
            if (active != null && active.Visible) FindScrollablesAt(active, pointer, scrollables);
            if (scrollables.Count == 0)
            {
                for (int i = Application.OpenForms.Count - 1; i >= 0 && scrollables.Count == 0; i--)
                {
                    Form form = Application.OpenForms[i];
                    if (form != active && form.Visible) FindScrollablesAt(form, pointer, scrollables);
                }
            }
            if (scrollables.Count == 0) return false;
            int lines = SystemInformation.MouseWheelScrollLines;
            if (lines == 0) return false;
            foreach (ScrollableControl scrollable in scrollables)
            {
                if (lines < 0) lines = Math.Max(1, scrollable.ClientSize.Height / 20);
                int remainder;
                wheelRemainders.TryGetValue(scrollable, out remainder);
                int currentY = Math.Max(0, -scrollable.AutoScrollPosition.Y);
                int maximumY = Math.Max(0, scrollable.DisplayRectangle.Height - scrollable.ClientSize.Height);
                int nextY = CalculateNextVerticalOffset(currentY, maximumY, delta, lines,
                    Math.Max(1, SystemInformation.MouseWheelScrollDelta), ref remainder);
                wheelRemainders[scrollable] = remainder;
                if (nextY == currentY) continue;
                int currentX = Math.Max(0, -scrollable.AutoScrollPosition.X);
                scrollable.AutoScrollPosition = new Point(currentX, nextY);
                return true;
            }
            return false;
        }

        internal static int CalculateNextVerticalOffset(int current, int maximum, int delta, int lines, int wheelDelta, ref int remainder)
        {
            if (delta == 0 || lines <= 0) return Math.Max(0, Math.Min(Math.Max(0, maximum), current));
            wheelDelta = Math.Max(1, wheelDelta);
            long scaledDelta = (long)delta * lines * 20 + remainder;
            int pixelDelta = (int)(scaledDelta / wheelDelta);
            remainder = (int)(scaledDelta % wheelDelta);
            return Math.Max(0, Math.Min(Math.Max(0, maximum), current - pixelDelta));
        }

        private static void FindScrollablesAt(Control control, Point pointer, List<ScrollableControl> results)
        {
            if (control == null || control.IsDisposed || !control.Visible ||
                !control.RectangleToScreen(control.ClientRectangle).Contains(pointer)) return;

            ScrollableControl candidate = control as ScrollableControl;
            if (candidate != null && (!candidate.AutoScroll ||
                (!candidate.VerticalScroll.Visible && candidate.DisplayRectangle.Height <= candidate.ClientSize.Height))) candidate = null;
            foreach (Control child in control.Controls)
                FindScrollablesAt(child, pointer, results);
            if (candidate != null) results.Add(candidate);
        }

        private static DataGridView FindDataGridViewAt(Control control, Point pointer)
        {
            if (control == null || control.IsDisposed || !control.Visible ||
                !control.RectangleToScreen(control.ClientRectangle).Contains(pointer)) return null;
            DataGridView candidate = control as DataGridView;
            foreach (Control child in control.Controls)
            {
                DataGridView nested = FindDataGridViewAt(child, pointer);
                if (nested != null) candidate = nested;
            }
            return candidate;
        }
    }

    internal static class WorkspacePageTransition
    {
        internal static Control Activate(Control activePage, Control page, Panel host, Control header, bool showHeader)
        {
            if (page == null || page.IsDisposed || host == null || host.IsDisposed || header == null || header.IsDisposed)
                return activePage;
            if (activePage == page && page.Visible && header.Visible == showHeader) return activePage;

            Control layoutParent = header.Parent;
            if (layoutParent != null) layoutParent.SuspendLayout();
            host.SuspendLayout();
            try
            {
                header.Visible = showHeader;
                if (activePage != null && !activePage.IsDisposed) activePage.Visible = false;
                page.Visible = true;
                page.BringToFront();
            }
            finally
            {
                // The workspace must first resize the fill-docked host after its
                // header changes. Then lay out that host once so its fill-docked
                // page receives the host's final bounds. Skipping this nested
                // pass leaves every page at WinForms' initial 200x100 size.
                host.ResumeLayout(layoutParent == null);
                if (layoutParent != null)
                {
                    layoutParent.ResumeLayout(true);
                    host.PerformLayout();
                }
            }
            return page;
        }
    }

    internal class LiquidBackdropPanel : Panel
    {
        public LiquidBackdropPanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = LiquidGlassTheme.Window;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            LiquidBackdropPainter.Paint(e.Graphics, ClientRectangle);
        }
    }

    internal static class LiquidBackdropPainter
    {
        private static readonly object CacheGate = new object();
        private const int MaximumCachedBackgrounds = 3;
        private static readonly Dictionary<Size, Bitmap> Backgrounds = new Dictionary<Size, Bitmap>();
        private static readonly Dictionary<Size, LinkedListNode<Size>> BackgroundOrder = new Dictionary<Size, LinkedListNode<Size>>();
        private static readonly LinkedList<Size> MostRecentlyUsed = new LinkedList<Size>();

        internal static void Paint(Graphics graphics, Rectangle bounds)
        {
            if (bounds.Width < 2 || bounds.Height < 2) return;
            lock (CacheGate)
            {
                Bitmap background;
                if (!Backgrounds.TryGetValue(bounds.Size, out background))
                {
                    background = new Bitmap(bounds.Width, bounds.Height);
                    using (Graphics imageGraphics = Graphics.FromImage(background))
                    {
                        imageGraphics.SmoothingMode = SmoothingMode.HighQuality;
                        Rectangle imageBounds = new Rectangle(Point.Empty, bounds.Size);
                        using (LinearGradientBrush baseLayer = new LinearGradientBrush(imageBounds, Color.FromArgb(255, 7, 10, 16), Color.FromArgb(255, 12, 19, 30), 28F))
                            imageGraphics.FillRectangle(baseLayer, imageBounds);
                        using (LinearGradientBrush pearlReflection = new LinearGradientBrush(imageBounds, Color.FromArgb(26, 73, 113, 176), Color.FromArgb(0, 73, 113, 176), 125F))
                            imageGraphics.FillRectangle(pearlReflection, imageBounds);
                    }
                    Backgrounds.Add(bounds.Size, background);
                    BackgroundOrder.Add(bounds.Size, MostRecentlyUsed.AddLast(bounds.Size));
                    while (Backgrounds.Count > MaximumCachedBackgrounds)
                    {
                        Size oldest = MostRecentlyUsed.First.Value;
                        MostRecentlyUsed.RemoveFirst();
                        BackgroundOrder.Remove(oldest);
                        Bitmap expired = Backgrounds[oldest];
                        Backgrounds.Remove(oldest);
                        expired.Dispose();
                    }
                }
                else
                {
                    LinkedListNode<Size> node = BackgroundOrder[bounds.Size];
                    MostRecentlyUsed.Remove(node);
                    BackgroundOrder[bounds.Size] = MostRecentlyUsed.AddLast(bounds.Size);
                }
                graphics.DrawImageUnscaled(background, bounds.Location);
            }
        }
    }

    internal sealed class BufferedWorkspacePanel : Panel
    {
        internal BufferedWorkspacePanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = LiquidGlassTheme.Window;
        }
    }

    internal sealed class StatusDotControl : Control
    {
        internal Color Color = LiquidGlassTheme.Good;

        internal StatusDotControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(2, 2, Math.Max(1, ClientSize.Width - 5), Math.Max(1, ClientSize.Height - 5));
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(42, Color)))
            using (SolidBrush dot = new SolidBrush(Color))
            using (Pen edge = new Pen(Color.FromArgb(210, Color), 1F))
            {
                e.Graphics.FillEllipse(glow, bounds);
                Rectangle core = new Rectangle(bounds.X + bounds.Width / 4, bounds.Y + bounds.Height / 4, Math.Max(1, bounds.Width / 2), Math.Max(1, bounds.Height / 2));
                e.Graphics.FillEllipse(dot, core);
                e.Graphics.DrawEllipse(edge, core);
            }
        }
    }

    internal sealed class ConnectionStatusGlow : Control
    {
        private bool connected;
        internal bool Connected { get { return connected; } set { connected = value; Invalidate(); } }

        internal ConnectionStatusGlow()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float side = Math.Min(ClientSize.Width, ClientSize.Height) * .68F;
            float x = (ClientSize.Width - side) / 2F, y = (ClientSize.Height - side) / 2F;
            Color c = connected ? LiquidGlassTheme.Good : LiquidGlassTheme.Sapphire;
            using (SolidBrush outer = new SolidBrush(Color.FromArgb(15, c)))
            using (Pen halo = new Pen(Color.FromArgb(22, c), 13F))
            using (Pen ring = new Pen(Color.FromArgb(205, c), 2F))
            using (SolidBrush core = new SolidBrush(Color.FromArgb(38, c)))
            using (Pen check = new Pen(Color.FromArgb(236, connected ? 174 : 211, connected ? 255 : 231, 255), 4F))
            {
                e.Graphics.FillEllipse(outer, x - 12, y - 12, side + 24, side + 24);
                e.Graphics.DrawEllipse(halo, x + 5, y + 5, side - 10, side - 10);
                e.Graphics.FillEllipse(core, x + 8, y + 8, side - 16, side - 16);
                e.Graphics.DrawEllipse(ring, x + 5, y + 5, side - 10, side - 10);
                if (connected)
                {
                    PointF p1 = new PointF(x + side * .30F, y + side * .52F);
                    PointF p2 = new PointF(x + side * .45F, y + side * .66F);
                    PointF p3 = new PointF(x + side * .73F, y + side * .36F);
                    e.Graphics.DrawLines(check, new[] { p1, p2, p3 });
                }
                else
                {
                    using (Pen dash = new Pen(Color.FromArgb(220, c), 3F))
                        e.Graphics.DrawArc(dash, x + side * .29F, y + side * .29F, side * .42F, side * .42F, 205, 250);
                }
            }
        }
    }

    internal sealed class SidebarWaveControl : Control
    {
        internal SidebarWaveControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Enabled = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = ClientRectangle;
            using (GraphicsPath glowPath = CreateGlowEllipse(bounds))
            using (PathGradientBrush glow = new PathGradientBrush(glowPath))
            using (Pen distant = new Pen(Color.FromArgb(42, 94, 127, 244), 2F))
            using (Pen near = new Pen(Color.FromArgb(108, 110, 151, 255), 1.4F))
            {
                glow.CenterColor = Color.FromArgb(27, 86, 124, 255);
                glow.SurroundColors = new[] { Color.FromArgb(0, 40, 72, 170) };
                e.Graphics.FillRectangle(glow, bounds);
                e.Graphics.DrawBezier(distant, -20, bounds.Height - 28, bounds.Width * .22F, bounds.Height - 44, bounds.Width * .38F, bounds.Height - 12, bounds.Width + 10, bounds.Height - 138);
                e.Graphics.DrawBezier(near, -20, bounds.Height - 22, bounds.Width * .18F, bounds.Height - 42, bounds.Width * .42F, bounds.Height - 8, bounds.Width + 10, bounds.Height - 120);
            }
        }

        private static GraphicsPath CreateGlowEllipse(Rectangle bounds)
        {
            GraphicsPath path = new GraphicsPath();
            path.AddEllipse(bounds.Left - bounds.Width / 2, bounds.Top + bounds.Height / 4, bounds.Width * 2, bounds.Height * 2);
            return path;
        }
    }

    internal sealed class SoftSurfacePanel : Panel
    {
        public Color BorderColor = LiquidGlassTheme.Stroke;
        public Color? FillTopColor;
        public Color? FillBottomColor;
        public Color? HighlightColor;
        public int CornerRadius = 22;

        public SoftSurfacePanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            PaintSurface(e.Graphics);
        }

        internal void PaintBackgroundForChild(Graphics graphics, Control child)
        {
            GraphicsState state = graphics.Save();
            try
            {
                graphics.TranslateTransform(-child.Left, -child.Top);
                using (SolidBrush baseLayer = new SolidBrush(LiquidGlassTheme.Window))
                    graphics.FillRectangle(baseLayer, ClientRectangle);
                PaintSurface(graphics);
            }
            finally { graphics.Restore(state); }
        }

        private void PaintSurface(Graphics graphics)
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(2, 2, ClientSize.Width - 5, ClientSize.Height - 6);
            Rectangle shadowBounds = new Rectangle(bounds.Left, bounds.Top + 3, bounds.Width, bounds.Height);
            using (System.Drawing.Drawing2D.GraphicsPath shadowPath = CreateSurfacePath(shadowBounds, CornerRadius))
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(82, 0, 0, 0)))
            using (System.Drawing.Drawing2D.GraphicsPath path = CreateSurfacePath(bounds, CornerRadius))
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds, FillTopColor ?? LiquidGlassTheme.GlassTop, FillBottomColor ?? LiquidGlassTheme.GlassBottom, 90F))
            using (LinearGradientBrush sheen = new LinearGradientBrush(new Rectangle(bounds.Left, bounds.Top, bounds.Width, Math.Max(2, bounds.Height / 2)), Color.FromArgb(32, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90F))
            using (Pen pen = new Pen(BorderColor, 1F))
            using (Pen highlight = new Pen(HighlightColor ?? LiquidGlassTheme.Highlight, 1F))
            using (Pen innerEdge = new Pen(Color.FromArgb(24, 255, 255, 255), 1F))
            {
                graphics.FillPath(shadow, shadowPath);
                graphics.FillPath(fill, path);
                System.Drawing.Drawing2D.GraphicsState state = graphics.Save();
                graphics.SetClip(path);
                Color accent = HighlightColor ?? LiquidGlassTheme.Highlight;
                using (Pen softGlow = new Pen(Color.FromArgb(34, accent.R, accent.G, accent.B), 11F))
                using (Pen edgeGlow = new Pen(Color.FromArgb(92, accent.R, accent.G, accent.B), 1.2F))
                {
                    float glowLeft = bounds.Left + Math.Min(CornerRadius, bounds.Width / 4);
                    float glowRight = bounds.Right - Math.Min(CornerRadius, bounds.Width / 4);
                    graphics.DrawLine(softGlow, glowLeft, bounds.Top + 1, glowRight, bounds.Top + 1);
                    graphics.DrawLine(edgeGlow, glowLeft, bounds.Top + 1, glowRight, bounds.Top + 1);
                }
                graphics.FillRectangle(sheen, bounds.Left, bounds.Top, bounds.Width, Math.Max(2, bounds.Height / 2));
                graphics.Restore(state);
                graphics.DrawPath(pen, path);
                graphics.DrawLine(highlight, bounds.Left + CornerRadius, bounds.Top + 1, bounds.Right - CornerRadius, bounds.Top + 1);
                Rectangle innerBounds = Rectangle.Inflate(bounds, -1, -1);
                using (System.Drawing.Drawing2D.GraphicsPath innerPath = CreateSurfacePath(innerBounds, Math.Max(2, CornerRadius - 1)))
                    graphics.DrawPath(innerEdge, innerPath);
            }
        }

        private static System.Drawing.Drawing2D.GraphicsPath CreateSurfacePath(Rectangle bounds, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int diameter = Math.Min(Math.Max(2, radius * 2), Math.Min(bounds.Width, bounds.Height));
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal static class DiagnosticEngine
    {
        public static string Analyze(IList<Sample> samples, AppLanguage language)
        {
            if (language == AppLanguage.Romanian) return Analyze(samples);
            if (samples == null || samples.Count == 0) return Localization.Get(language, "NoSamples");
            int wifiDrops = samples.Count(NetworkProbe.HasWifiIssue);
            int weakSignal = samples.Count(delegate(Sample s) { return IsWifiRelevantSample(s) && s.WifiSignalPercent.HasValue && s.WifiSignalPercent.Value < 35; });
            int dnsFailures = samples.Count(delegate(Sample s) { return s.DnsStatus == "AllFailed" || s.DnsStatus == "Failed" || s.DnsStatus == "Timeout"; });
            int dnsDisagreements = samples.Count(delegate(Sample s) { return s.DnsSucceeded.HasValue && s.DnsAttempted.HasValue && s.DnsSucceeded.Value > 0 && s.DnsSucceeded.Value < s.DnsAttempted.Value; });
            int gatewayFailures = samples.Count(delegate(Sample s) { return s.GatewayPingStatus != "Success" && s.GatewayPingStatus != "Unavailable" && s.GatewayPingStatus != "NoGateway"; });
            int gatewayAttempts = samples.Count(delegate(Sample s) { return s.GatewayPingStatus != "Unavailable" && s.GatewayPingStatus != "NoGateway"; });
            int outages = samples.Count(delegate(Sample s) { return ExternalSuccesses(s) == 0 && s.HttpsStatus == "AllFailed" && !s.CaptivePortalSuspected; });
            int portalSuspicions = samples.Count(delegate(Sample s) { return s.CaptivePortalSuspected; });
            int proxySamples = samples.Count(delegate(Sample s) { return s.HttpsUsedProxy; });
            int gatewaySpikes = samples.Count(delegate(Sample s) { return HasEvent(s, "GatewayLatencySpike"); });
            int internetSpikes = samples.Count(delegate(Sample s) { return HasEvent(s, "InternetLatencySpike"); });
            int httpsSuccess = samples.Sum(delegate(Sample s) { return s.HttpsSucceeded.HasValue ? s.HttpsSucceeded.Value : 0; });
            int httpsAttempts = samples.Sum(delegate(Sample s) { return s.HttpsAttempted.HasValue ? s.HttpsAttempted.Value : 0; });
            double? signal = Average(samples.Where(delegate(Sample s) { return s.WifiSignalPercent.HasValue; }).Select(delegate(Sample s) { return (double)s.WifiSignalPercent.Value; }));
            double? gateway = Average(samples.Where(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; }).Select(delegate(Sample s) { return s.GatewayLatencyMs.Value; }));
            double? internet = Average(samples.Where(delegate(Sample s) { return s.InternetLatencyMs.HasValue; }).Select(delegate(Sample s) { return s.InternetLatencyMs.Value; }));
            double? download = Average(samples.Where(delegate(Sample s) { return s.DownloadMbps.HasValue; }).Select(delegate(Sample s) { return s.DownloadMbps.Value; }));
            double? upload = Average(samples.Where(delegate(Sample s) { return s.UploadMbps.HasValue; }).Select(delegate(Sample s) { return s.UploadMbps.Value; }));
            StringBuilder b = new StringBuilder();
            b.AppendLine("NETWORK SESSION DIAGNOSIS - measured locally; transparent rules");
            b.AppendLine("Likely affected segment: " + AssessLikelySegment(samples, AppLanguage.English));
            b.AppendLine(String.Format(CultureInfo.InvariantCulture, "Period: {0} to {1}", samples[0].Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz"), samples[samples.Count - 1].Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz")));
            b.AppendLine(String.Format(CultureInfo.InvariantCulture, "Samples: {0}; nominal interval: 5 seconds", samples.Count));
            b.AppendLine("Measured average sample gap: " + Format(AverageIntervalSeconds(samples), " seconds"));
            b.AppendLine(String.Format(CultureInfo.InvariantCulture, "Measured averages: active Wi-Fi signal {0}; gateway ICMP {1}; IPv4 ICMP {2}.", Format(signal, "%"), Format(gateway, " ms"), Format(internet, " ms")));
            b.AppendLine(FormatWifiTelemetry(samples, AppLanguage.English));
            b.AppendLine(FormatWindowsEventSummary(samples, AppLanguage.English));
            b.AppendLine("Active Windows route interface: " + FormatInterfaceStats(samples, AppLanguage.English) + ". Tunnel identifies an OS tunnel-type interface; VPN products may also appear as another type. Interface indices are used only in memory.");
            b.AppendLine("Internet targets: " + FormatInternetTargetStats(samples, AppLanguage.English) + ". These independent public IP probes are logged by service name; target IPs are not stored.");
            b.AppendLine("Passive traffic on the active gateway interface: average download " + Format(download, " Mbps") + "; upload " + Format(upload, " Mbps") + ". This is current device traffic, not the connection's maximum speed.");
            b.AppendLine("Successful ICMP latency statistics: gateway " + FormatLatencyStatistics(samples.Select(delegate(Sample s) { return s.GatewayLatencyMs; }), AppLanguage.English) + "; IPv4 " + FormatLatencyStatistics(samples.Select(delegate(Sample s) { return s.InternetLatencyMs; }), AppLanguage.English) + "; IPv6 " + FormatLatencyStatistics(samples.Select(delegate(Sample s) { return s.Ipv6LatencyMs; }), AppLanguage.English) + ". Jitter is mean absolute change between consecutive successful samples.");
            b.AppendLine(FormatLoadComparison(samples, AppLanguage.English));
            b.AppendLine(); b.AppendLine("FINDINGS AND INTERPRETATION");
            int findings = 0;
            if (wifiDrops > 0) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- Wi-Fi disconnected in {0} sample(s). Windows reported the wireless interface as disconnected. This confirms a disconnect during the capture, but not its physical cause.", wifiDrops)); findings++; }
            if (weakSignal >= 3) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- Weak Wi-Fi signal: {0} samples were below 35%. Low signal can contribute to local packet loss; it does not measure radio interference.", weakSignal)); findings++; }
            if (gatewaySpikes > 0) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- Relative gateway latency spike: {0} sample(s) rose at least 50 ms or 50% above the recent baseline. A high but stable RTT is not called a spike.", gatewaySpikes)); findings++; }
            if (internetSpikes > 0) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- Relative IPv4 latency spike: {0} sample(s) rose at least 50 ms or 50% above the recent baseline. This does not identify the responsible network or server.", internetSpikes)); findings++; }
            if (gatewayAttempts >= 4 && 100.0 * gatewayFailures / gatewayAttempts >= 20.0) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- Gateway ICMP non-response: {0:0.0}% ({1}/{2} probes). This is not proof of packet loss: some routers filter or deprioritize ping replies.", 100.0 * gatewayFailures / gatewayAttempts, gatewayFailures, gatewayAttempts)); findings++; }
            if (dnsFailures > 0) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- All three test names failed to resolve in {0} DNS check(s). If IP connectivity worked at the same time, DNS becomes a stronger suspect. Windows' resolver is used, once per minute.", dnsFailures)); findings++; }
            if (dnsDisagreements > 0) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- DNS results differed across Microsoft, Google, and Cloudflare domains in {0} check(s). This may be a domain-specific issue; it does not confirm a general DNS failure.", dnsDisagreements)); findings++; }
            if (outages > 0) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- Internet interruption suspected in {0} sample(s): all IPv4/IPv6 ICMP targets and all three HTTPS endpoint checks failed together. This is evidence of broad reachability trouble, not proof of an ISP fault; firewall, proxy, captive portal, or filtering may also affect probes.", outages)); findings++; }
            int icmpOnly = samples.Count(delegate(Sample s) { return ExternalSuccesses(s) == 0 && s.HttpsStatus == "Success"; });
            if (icmpOnly > 0) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- No IPv4/IPv6 ICMP target replied in {0} sample(s), while HTTPS did. Internet access was still available; ICMP may be filtered, or the working HTTPS path may use IPv6 or a proxy.", icmpOnly)); findings++; }
            int partialHttps = samples.Count(delegate(Sample s) { return s.HttpsSucceeded.HasValue && s.HttpsAttempted.HasValue && s.HttpsSucceeded.Value > 0 && s.HttpsSucceeded.Value < s.HttpsAttempted.Value; });
            if (partialHttps > 0) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- HTTPS endpoint difference: {0} sample(s) had a mix of successful and unsuccessful endpoints. The responding endpoints confirm some HTTPS access; one failed endpoint does not mean the whole connection is degraded.", partialHttps)); findings++; }
            if (portalSuspicions > 0) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- Captive portal or HTTPS interception suspected in {0} sample(s). Multiple endpoints returned redirects or unexpected HTML; a proxy/security gateway can cause the same result, so this is not confirmation.", portalSuspicions)); findings++; }
            if (proxySamples > 0) b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- HTTPS checks used the Windows-configured proxy in {0} sample(s); this may differ from direct game traffic.", proxySamples));
            if (portalSuspicions > 0) { b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- Captive portal or HTTPS interception suspected in {0} sample(s). Multiple endpoints returned redirects or unexpected HTML; a portal is not confirmed because a proxy/security gateway can do the same.", portalSuspicions)); findings++; }
            if (proxySamples > 0) b.AppendLine(String.Format(CultureInfo.InvariantCulture, "- HTTPS checks used the Windows-configured proxy in {0} sample(s); this may differ from direct game traffic.", proxySamples));
            if (findings == 0) b.AppendLine("- No interruption or threshold-level anomaly was detected in the captured period. This cannot rule out problems outside the session.");
            b.AppendLine(); b.AppendLine("WHAT TO DO NEXT");
            if (gatewayFailures > 0 || weakSignal > 0 || wifiDrops > 0) b.AppendLine("- If the issue repeats, test near the router and compare another device on the same Wi-Fi. If both are affected, restart the router once and check its status lights.");
            if (outages > 0 && gatewayFailures == 0) b.AppendLine("- If the gateway stays reachable while all external checks fail, compare a second device and check the router/modem WAN status. Contact the ISP with the time window if multiple devices are affected.");
            if (dnsFailures > 0) b.AppendLine("- If websites fail by name while other Internet checks work, retry DNS and compare another device before changing DNS settings.");
            if (findings == 0) b.AppendLine("- If the problem returns, run the monitor during the issue and keep the generated CSV for comparison.");
            b.AppendLine();
            b.AppendLine(String.Format(CultureInfo.InvariantCulture, "Independent HTTPS checks: {0}/{1} successful. Microsoft, Google, and Cloudflare are checked at least once per minute and sooner when fewer than two IP targets reply.", httpsSuccess, httpsAttempts));
            b.AppendLine("HTTPS by endpoint: " + FormatEndpointStats(samples, true, AppLanguage.English));
            b.AppendLine("DNS by domain: " + FormatEndpointStats(samples, false, AppLanguage.English));
            b.AppendLine("Limits: ICMP may be filtered; Windows may not expose Wi-Fi signal; a firewall or proxy may block multiple endpoints. The evidence narrows the likely area but cannot by itself prove hardware failure or ISP responsibility.");
            return b.ToString();
        }

        public static string Analyze(IList<Sample> samples)
        {
            if (samples == null || samples.Count == 0)
                return "Nu exista masuratori suficiente pentru diagnostic.";

            List<string> findings = new List<string>();
            int wifiDrops = samples.Count(NetworkProbe.HasWifiIssue);
            int weakSignal = samples.Count(delegate(Sample s) { return IsWifiRelevantSample(s) && s.WifiSignalPercent.HasValue && s.WifiSignalPercent.Value < 35; });
            int dnsFailures = samples.Count(delegate(Sample s) { return s.DnsStatus == "AllFailed" || s.DnsStatus == "Failed" || s.DnsStatus == "Timeout"; });
            int dnsDisagreements = samples.Count(delegate(Sample s) { return s.DnsSucceeded.HasValue && s.DnsAttempted.HasValue && s.DnsSucceeded.Value > 0 && s.DnsSucceeded.Value < s.DnsAttempted.Value; });
            int gatewayFailures = samples.Count(delegate(Sample s)
            {
                return s.GatewayPingStatus != "Success" && s.GatewayPingStatus != "Unavailable" && s.GatewayPingStatus != "NoGateway";
            });
            int gatewayAttempts = samples.Count(delegate(Sample s)
            {
                return s.GatewayPingStatus != "Unavailable" && s.GatewayPingStatus != "NoGateway";
            });
            int internetOutages = samples.Count(delegate(Sample s)
            {
                return ExternalSuccesses(s) == 0 && s.HttpsStatus == "AllFailed" && !s.CaptivePortalSuspected;
            });
            int portalSuspicions = samples.Count(delegate(Sample s) { return s.CaptivePortalSuspected; });
            int proxySamples = samples.Count(delegate(Sample s) { return s.HttpsUsedProxy; });
            int httpsOnly = samples.Count(delegate(Sample s)
            {
                return ExternalSuccesses(s) == 0 && s.HttpsStatus == "Success";
            });
            int gatewaySpikes = samples.Count(delegate(Sample s) { return HasEvent(s, "GatewayLatencySpike"); });
            int internetSpikes = samples.Count(delegate(Sample s) { return HasEvent(s, "InternetLatencySpike"); });
            int httpsDisagreements = samples.Count(delegate(Sample s) { return s.HttpsSucceeded.HasValue && s.HttpsAttempted.HasValue && s.HttpsSucceeded.Value > 0 && s.HttpsSucceeded.Value < s.HttpsAttempted.Value; });
            int httpsSuccesses = samples.Sum(delegate(Sample s) { return s.HttpsSucceeded.HasValue ? s.HttpsSucceeded.Value : 0; });
            int httpsAttempts = samples.Sum(delegate(Sample s) { return s.HttpsAttempted.HasValue ? s.HttpsAttempted.Value : 0; });
            double gatewayLoss = gatewayAttempts == 0 ? 0 : 100.0 * gatewayFailures / gatewayAttempts;

            if (wifiDrops > 0)
                findings.Add(String.Format(CultureInfo.InvariantCulture,
                    "Wi-Fi: au fost observate {0} esantion(e) cu adaptorul deconectat. Dovada: starea interfetei Wi-Fi raportata de Windows. Incredere: ridicata pentru deconectare; cauza fizica nu poate fi stabilita doar din jurnal.", wifiDrops));

            if (weakSignal >= 3)
                findings.Add(String.Format(CultureInfo.InvariantCulture,
                    "Semnal Wi-Fi: {0} esantioane au fost sub 35%. Dovada: procentul raportat de Windows prin netsh. Incredere: medie; semnalul nu masoara interferentele radio.", weakSignal));

            if (gatewayAttempts >= 4 && gatewayLoss >= 20.0)
                findings.Add(String.Format(CultureInfo.InvariantCulture,
                    "Router: {0:0.0}% dintre probele ICMP nu au primit răspuns ({1}/{2}). Nu este dovadă directă de pierdere a traficului; unele routere filtrează ping-ul.", gatewayLoss, gatewayFailures, gatewayAttempts));

            if (gatewaySpikes > 0)
                findings.Add(String.Format(CultureInfo.InvariantCulture,
                    "Creștere bruscă a latenței locale: {0} măsurători către router au depășit mediana recentă cu cel puțin 50 ms sau 50%. Încredere medie; contează corelarea cu semnalul și evenimentele externe.", gatewaySpikes));

            if (internetSpikes > 0 && gatewaySpikes == 0)
                findings.Add(String.Format(CultureInfo.InvariantCulture,
                    "Creștere bruscă a latenței IPv4: {0} măsurători au depășit mediana recentă cu cel puțin 50 ms sau 50%, fără o creștere simultană către router. Indiciul nu identifică singur furnizorul. Încredere medie.", internetSpikes));

            if (dnsDisagreements > 0)
                findings.Add(String.Format(CultureInfo.InvariantCulture, "DNS: raspunsuri diferite intre domeniile Microsoft, Google si Cloudflare in {0} verificare(i). O singura zona DNS poate avea o problema punctuala; nu confirma o defectiune generala DNS.", dnsDisagreements));

            if (dnsFailures > 0)
                findings.Add(String.Format(CultureInfo.InvariantCulture,
                    "DNS: toate cele trei nume de test nu s-au rezolvat in {0} verificare(i). Daca ping-ul catre IP functiona in acelasi interval, problema DNS devine mai probabila. Incredere: medie; verificarea foloseste resolverul Windows si are loc o data pe minut.", dnsFailures));

            if (httpsOnly > 0)
                findings.Add(String.Format(CultureInfo.InvariantCulture,
                    "ICMP: ping-ul catre Internet a esuat in {0} esantion(e), dar HTTPS a reusit. Aceasta nu confirma o cadere de Internet; poate fi filtrare ICMP sau diferenta de traseu.", httpsOnly));

            if (httpsDisagreements > 0)
                findings.Add(String.Format(CultureInfo.InvariantCulture,
                    "Verificari HTTPS: {0} esantion(e) au avut raspunsuri diferite intre endpointurile Microsoft, Google si Cloudflare ({1}/{2} verificari HTTPS reusite in total). Un endpoint singur poate fi filtrat sau indisponibil; raspunsul partial arata ca nu exista dovada unei caderi totale.", httpsDisagreements, httpsSuccesses, httpsAttempts));

            if (portalSuspicions > 0)
                findings.Add(String.Format(CultureInfo.InvariantCulture, "Portal captiv sau interceptare HTTPS suspectata in {0} esantion(e): cel putin doua endpointuri au raspuns cu redirectionari sau HTML neasteptat. Nu este confirmare; proxy-ul sau gateway-ul de securitate poate produce acelasi rezultat.", portalSuspicions));

            if (proxySamples > 0)
                findings.Add(String.Format(CultureInfo.InvariantCulture, "Probe HTTPS prin proxy-ul configurat in Windows: {0} esantion(e). Aceste rezultate descriu calea prin proxy si pot diferi de traficul direct al jocului.", proxySamples));

            if (internetOutages > 0)
            {
                bool gatewayMostlyOkay = gatewayAttempts > 0 && gatewayLoss < 20.0;
                string likelyArea = gatewayMostlyOkay
                    ? "Routerul a răspuns în general; întreruperea pare dincolo de router sau serviciul de test."
                    : "Verifică separat legătura Wi-Fi/router; probele singure nu separă sigur routerul de furnizor.";
                findings.Add(String.Format(CultureInfo.InvariantCulture,
                    "Acces Internet suspectat intrerupt: toate tintele ICMP IPv4/IPv6 si cele trei endpointuri HTTPS au esuat impreuna in {0} esantion(e). {1} Incredere medie; firewall-ul, proxy-ul, portalul captiv sau filtrarea pot afecta probele. Verifica daca alte dispozitive au aceeasi problema.", internetOutages, likelyArea));
            }

            if (findings.Count == 0)
                findings.Add("Nu s-au detectat intreruperi sau anomalii peste praguri in perioada masurata. Asta nu exclude probleme care au aparut inainte sau dupa capturare.");

            double? averageSignal = Average(samples.Where(delegate(Sample s) { return s.WifiSignalPercent.HasValue; })
                .Select(delegate(Sample s) { return (double)s.WifiSignalPercent.Value; }));
            double? averageGateway = Average(samples.Where(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; })
                .Select(delegate(Sample s) { return s.GatewayLatencyMs.Value; }));
            double? averageInternet = Average(samples.Where(delegate(Sample s) { return s.InternetLatencyMs.HasValue; })
                .Select(delegate(Sample s) { return s.InternetLatencyMs.Value; }));
            double? averageDownload = Average(samples.Where(delegate(Sample s) { return s.DownloadMbps.HasValue; })
                .Select(delegate(Sample s) { return s.DownloadMbps.Value; }));
            double? averageUpload = Average(samples.Where(delegate(Sample s) { return s.UploadMbps.HasValue; })
                .Select(delegate(Sample s) { return s.UploadMbps.Value; }));

            StringBuilder report = new StringBuilder();
            report.AppendLine("DIAGNOSTIC LOCAL - bazat pe reguli transparente; sumarul poate primi explicatie AI separat");
            report.AppendLine("Segment probabil afectat: " + AssessLikelySegment(samples, AppLanguage.Romanian));
            report.AppendLine(String.Format(CultureInfo.InvariantCulture, "Interval: {0} - {1}",
                samples[0].Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
                samples[samples.Count - 1].Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)));
            report.AppendLine(String.Format(CultureInfo.InvariantCulture, "Esantioane: {0}; frecventa nominala: 5 secunde", samples.Count));
            report.AppendLine("Interval mediu masurat intre esantioane: " + FormatLocalized(AverageIntervalSeconds(samples), " secunde", AppLanguage.Romanian));
            report.AppendLine("Medii observate: semnal Wi-Fi {0}; router {1}; Internet {2}.".Replace("{0}", FormatLocalized(averageSignal, "%", AppLanguage.Romanian)).Replace("{1}", FormatLocalized(averageGateway, " ms", AppLanguage.Romanian)).Replace("{2}", FormatLocalized(averageInternet, " ms", AppLanguage.Romanian)));
            report.AppendLine(FormatWifiTelemetry(samples, AppLanguage.Romanian));
            report.AppendLine(FormatWindowsEventSummary(samples, AppLanguage.Romanian));
            report.AppendLine("Interfata Windows folosita pentru ruta: " + FormatInterfaceStats(samples, AppLanguage.Romanian) + ". Indexul interfetei este folosit doar temporar.");
            report.AppendLine("Tinte IP independente: " + FormatInternetTargetStats(samples, AppLanguage.Romanian) + ". Adresele IP ale tintelor nu sunt scrise in jurnal.");
            report.AppendLine("Trafic pasiv pe interfata activa: descarcare medie " + FormatLocalized(averageDownload, " Mbps", AppLanguage.Romanian) + "; incarcare " + FormatLocalized(averageUpload, " Mbps", AppLanguage.Romanian) + ". Este traficul curent al calculatorului, nu viteza maxima a abonamentului.");
            report.AppendLine("Statistici latență ICMP cu răspuns: router " + FormatLatencyStatistics(samples.Select(delegate(Sample s) { return s.GatewayLatencyMs; }), AppLanguage.Romanian) + "; Internet " + FormatLatencyStatistics(samples.Select(delegate(Sample s) { return s.InternetLatencyMs; }), AppLanguage.Romanian) + ". Variația este media variațiilor absolute între măsurătorile consecutive reușite.");
            report.AppendLine(FormatLoadComparison(samples, AppLanguage.Romanian));
            report.AppendLine();
            report.AppendLine("CONSTATARE SI INTERPRETARE");
            for (int i = 0; i < findings.Count; i++)
                report.AppendLine("- " + findings[i]);
            report.AppendLine();
            report.AppendLine(String.Format(CultureInfo.InvariantCulture, "Verificari HTTPS independente: {0}/{1} reusite. Destinatii: Microsoft, Google si Cloudflare; acestea se testeaza cand raspund mai putin de doua tinte IP.", httpsSuccesses, httpsAttempts));
            report.AppendLine("Rezultate HTTPS pe destinație: " + FormatEndpointStats(samples, true, AppLanguage.Romanian));
            report.AppendLine("Rezultate DNS pe domeniu: " + FormatEndpointStats(samples, false, AppLanguage.Romanian));
            report.AppendLine("Limite: ping-ul poate fi filtrat; semnalul poate lipsi daca Windows nu-l expune; firewall-urile/proxy-urile pot bloca mai multe endpointuri. Comparatia reduce ambiguitatea, dar nu dovedeste singura defecte hardware sau vina furnizorului.");
            return report.ToString();
        }

        internal static string AssessLikelySegment(IList<Sample> samples, AppLanguage language)
        {
            bool ro = language == AppLanguage.Romanian;
            if (samples == null || samples.Count == 0) return ro ? "Date insuficiente pentru localizare." : "Insufficient data to localize the issue.";
            int wifiDrops = samples.Count(NetworkProbe.HasWifiIssue);
            int routeChanges = samples.Count(delegate(Sample sample) { return sample.ActiveInterfaceChanged; });
            int weakSignal = samples.Count(delegate(Sample sample) { return sample.WifiSignalPercent.HasValue && sample.WifiSignalPercent.Value < 35; });
            int gatewayLossWithExternalFailure = samples.Count(delegate(Sample sample)
            {
                return IsGatewayFailure(sample) && ExternalSuccesses(sample) == 0 && sample.HttpsStatus != "Success";
            });
            int externalOutage = samples.Count(delegate(Sample sample) { return ExternalSuccesses(sample) == 0 && sample.HttpsStatus == "AllFailed" && !sample.CaptivePortalSuspected; });
            int portalSuspicions = samples.Count(delegate(Sample sample) { return sample.CaptivePortalSuspected; });
            int ipv6OnlySamples = samples.Count(delegate(Sample sample) { return ExternalSuccesses(sample) > 0 &&
                sample.InternetTargetResults != null && sample.InternetTargetResults.All(delegate(InternetTargetObservation result) { return result == null || result.Status != "Success"; }) &&
                sample.Ipv6TargetResults != null && sample.Ipv6TargetResults.Any(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; }); });
            int dnsFailureWithInternet = samples.Count(delegate(Sample sample)
            {
                return (sample.DnsStatus == "AllFailed" || sample.DnsStatus == "Failed" || sample.DnsStatus == "Timeout") &&
                    (ExternalSuccesses(sample) > 0 || sample.HttpsStatus == "Success");
            });
            int destinationDisagreement = samples.Count(delegate(Sample sample)
            {
                bool ipv4Disagrees = sample.InternetTargetResults != null &&
                    sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; }) > 1 &&
                    sample.InternetTargetResults.Any(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; }) &&
                    sample.InternetTargetResults.Any(delegate(InternetTargetObservation result) { return result != null && result.Status != "Success" && result.Status != "Unavailable"; });
                bool ipv6Disagrees = sample.Ipv6TargetResults != null &&
                    sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; }) > 1 &&
                    sample.Ipv6TargetResults.Any(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; }) &&
                    sample.Ipv6TargetResults.Any(delegate(InternetTargetObservation result) { return result != null && result.Status != "Success" && result.Status != "Unavailable"; });
                return ipv4Disagrees || ipv6Disagrees;
            });
            int gatewayAttempts = samples.Count(IsGatewayAttempt);
            int gatewayFailures = samples.Count(IsGatewayFailure);
            int upstreamLatencyOnly = samples.Count(delegate(Sample sample)
            {
                return HasEvent(sample, "InternetLatencySpike") && !HasEvent(sample, "GatewayLatencySpike");
            });

            if (wifiDrops >= 2)
                return ro ? String.Format(CultureInfo.InvariantCulture, "Wi-Fi: Windows a raportat deconectarea in {0} esantioane. Incredere ridicata doar pentru deconectarea observata; cauza ei nu este stabilita.", wifiDrops)
                    : String.Format(CultureInfo.InvariantCulture, "Wi-Fi: Windows reported a disconnect in {0} samples. High confidence only that the disconnect was observed; its cause is not established.", wifiDrops);
            if (routeChanges > 0)
                return ro ? String.Format(CultureInfo.InvariantCulture, "Ruta Windows a trecut pe alta interfata in {0} esantion(e). Verifica daca schimbarea coincide cu problema; nu identifica singura cauza. Incredere scazuta spre medie.", routeChanges)
                    : String.Format(CultureInfo.InvariantCulture, "Windows switched the active route interface in {0} sample(s). Check whether the switch coincides with the issue; it does not identify the cause by itself. Low-to-medium confidence.", routeChanges);
            if (portalSuspicions > 0)
                return ro ? String.Format(CultureInfo.InvariantCulture, "Portal captiv sau interceptare HTTPS suspectata in {0} esantioane: mai multe verificari au primit redirectionari sau HTML neasteptat. Poate fi si proxy/gateway de securitate; verifica daca apare o pagina de autentificare.", portalSuspicions)
                    : String.Format(CultureInfo.InvariantCulture, "Captive portal or HTTPS interception suspected in {0} samples: multiple checks returned redirects or unexpected HTML. A proxy/security gateway can do the same; check for a sign-in page.", portalSuspicions);
            if (ipv6OnlySamples >= 1)
                return ro ? String.Format(CultureInfo.InvariantCulture, "Accesul de test a reusit prin IPv6, dar tintele ICMP IPv4 nu au raspuns in {0} esantioane. Acest lucru nu inseamna ca internetul este cazut; un serviciu strict IPv4 poate avea alta cale.", ipv6OnlySamples)
                    : String.Format(CultureInfo.InvariantCulture, "Test access succeeded over IPv6 while the IPv4 ICMP targets did not reply in {0} samples. This does not mean the Internet is down; an IPv4-only service can follow a different path.", ipv6OnlySamples);
            if (gatewayLossWithExternalFailure >= 2)
                return ro ? String.Format(CultureInfo.InvariantCulture, "Legatura locala pana la gateway/router: gateway-ul si toate probele externe au esuat impreuna in {0} esantioane. Incredere medie; routerul poate filtra ICMP.", gatewayLossWithExternalFailure)
                    : String.Format(CultureInfo.InvariantCulture, "Local link to gateway/router: gateway and all external checks failed together in {0} samples. Medium confidence; routers may filter ICMP.", gatewayLossWithExternalFailure);
            if (dnsFailureWithInternet >= 1)
                return ro ? String.Format(CultureInfo.InvariantCulture, "DNS: internetul a raspuns, dar rezolvarea numelor a esuat in {0} verificari. Incredere medie spre ridicata pentru o problema DNS in acele momente; verificarea foloseste resolverul configurat in Windows.", dnsFailureWithInternet)
                    : String.Format(CultureInfo.InvariantCulture, "DNS: Internet checks succeeded while name resolution failed in {0} checks. Medium-to-high confidence of a DNS issue at those times; the test uses the resolver configured in Windows.", dnsFailureWithInternet);
            if (externalOutage >= 2 && gatewayAttempts > 0 && gatewayFailures < gatewayAttempts / 2)
                return ro ? String.Format(CultureInfo.InvariantCulture, "Dupa gateway: gateway-ul a raspuns, dar toate tintele IP si verificarile HTTPS au esuat impreuna in {0} esantioane. Incredere medie; filtrarea, proxy-ul sau o ruta externa pot produce acelasi rezultat.", externalOutage)
                    : String.Format(CultureInfo.InvariantCulture, "Beyond the gateway: the gateway replied, but all IP targets and HTTPS checks failed together in {0} samples. Medium confidence; filtering, a proxy, or an external route can produce the same result.", externalOutage);
            if (destinationDisagreement >= 2)
                return ro ? String.Format(CultureInfo.InvariantCulture, "Unele destinatii externe: raspunsurile tintelor au diferit in {0} esantioane, in timp ce cel putin o tinta a raspuns. Incredere scazuta; filtrarea ICMP sau trasee diferite pot explica diferenta.", destinationDisagreement)
                    : String.Format(CultureInfo.InvariantCulture, "Some external destinations: target responses differed in {0} samples while at least one target replied. Low confidence; ICMP filtering or different routes can explain the difference.", destinationDisagreement);
            if (upstreamLatencyOnly >= 2)
                return ro ? String.Format(CultureInfo.InvariantCulture, "Traseul dincolo de gateway: latența catre mai multe tinte a crescut fara crestere similara catre gateway in {0} esantioane. Incredere medie; nu identifica furnizorul sau serverul responsabil.", upstreamLatencyOnly)
                    : String.Format(CultureInfo.InvariantCulture, "Path beyond the gateway: latency to external targets rose without a similar gateway increase in {0} samples. Medium confidence; this does not identify the responsible ISP or server.", upstreamLatencyOnly);
            if (weakSignal >= 3)
                return ro ? String.Format(CultureInfo.InvariantCulture, "Legatura Wi-Fi merita verificata: semnal sub 35%% in {0} esantioane. Incredere scazuta spre medie; procentul nu masoara interferentele.", weakSignal)
                    : String.Format(CultureInfo.InvariantCulture, "The Wi-Fi link merits checking: signal was below 35%% in {0} samples. Low-to-medium confidence; this percentage does not measure interference.", weakSignal);
            if (samples.Count < 6)
                return ro ? "Date insuficiente: sunt necesare mai multe esantioane pentru a localiza o problema intermitenta." : "Insufficient data: more samples are needed to localize an intermittent issue.";
            return ro ? "Nu s-a localizat o degradare sustinuta in probele disponibile. Asta nu exclude o problema care a aparut in afara sesiunii." : "No sustained degradation was localized in the available checks. This does not rule out a problem outside the session.";
        }

        private static bool IsGatewayAttempt(Sample sample)
        {
            return sample.GatewayPingStatus != "Unavailable" && sample.GatewayPingStatus != "NoGateway" && sample.GatewayPingStatus != "NotChecked";
        }

        private static bool IsWifiRelevantSample(Sample sample)
        {
            return sample != null && (sample.WifiRelevant || String.Equals(sample.ActiveInterfaceType, "Wi-Fi", StringComparison.OrdinalIgnoreCase));
        }

        private static bool HasEvent(Sample sample, string code)
        {
            return sample != null && (sample.Events ?? "").Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Contains(code, StringComparer.Ordinal);
        }

        private static bool IsGatewayFailure(Sample sample)
        {
            return IsGatewayAttempt(sample) && sample.GatewayPingStatus != "Success";
        }

        private static int ExternalSuccesses(Sample sample)
        {
            return NetworkProbe.CountExternalSuccesses(sample);
        }

        private static int ExternalAttempts(Sample sample)
        {
            int ipv4 = sample.InternetTargetResults != null && sample.InternetTargetResults.Count > 0
                ? sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; }) :
                (sample.InternetPingStatus == "Unavailable" || sample.InternetPingStatus == "NotChecked" ? 0 : 1);
            int ipv6 = sample.Ipv6TargetResults == null ? 0 :
                sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; });
            return ipv4 + ipv6;
        }

        private static string FormatLoadComparison(IList<Sample> samples, AppLanguage language)
        {
            LoadLatencyComparison comparison = LoadLatencyAnalysis.Compare(samples);
            bool ro = language == AppLanguage.Romanian;
            if (!comparison.QuietMedianMs.HasValue || !comparison.ActiveMedianMs.HasValue)
                return ro ? "Comparatie sub activitate de retea: nu sunt suficiente esantioane in perioade linistite si active. Aplicatia nu genereaza trafic; pentru comparatie, las-o pornita in timp ce folosesti normal conexiunea."
                    : "Latency during network activity: not enough samples from both quiet and active periods. The app generates no traffic; leave it running while using the connection normally to compare periods.";
            double delta = comparison.ActiveMedianMs.Value - comparison.QuietMedianMs.Value;
            string localComparison = comparison.GatewayQuietMedianMs.HasValue && comparison.GatewayActiveMedianMs.HasValue
                ? String.Format(CultureInfo.InvariantCulture, (ro ? " Mediana routerului: {0:0.0} ms în perioade liniștite, {1:0.0} ms în perioade active." : " Gateway median: {0:0.0} ms quiet, {1:0.0} ms active."), comparison.GatewayQuietMedianMs.Value, comparison.GatewayActiveMedianMs.Value)
                : "";
            return ro
                ? String.Format(CultureInfo.InvariantCulture, "Comparatie observata (nu test controlat): mediana latenței ICMP IPv4 a fost {0:0.0} ms linistit ({1} probe) si {2:0.0} ms cand traficul acestui PC a depasit 1 Mbps ({3} probe), diferenta {4:+0.0;-0.0;0.0} ms.{5} Corelatia nu dovedeste bufferbloat si nu include traficul altor dispozitive.", comparison.QuietMedianMs.Value, comparison.QuietSamples, comparison.ActiveMedianMs.Value, comparison.ActiveSamples, delta, localComparison)
                : String.Format(CultureInfo.InvariantCulture, "Observed comparison (not a controlled test): IPv4 ICMP median was {0:0.0} ms during quiet periods ({1} samples) and {2:0.0} ms while this PC exceeded 1 Mbps traffic ({3} samples), a {4:+0.0;-0.0;0.0} ms difference.{5} Correlation does not prove bufferbloat and excludes traffic from other devices.", comparison.QuietMedianMs.Value, comparison.QuietSamples, comparison.ActiveMedianMs.Value, comparison.ActiveSamples, delta, localComparison);
        }

        private static string FormatWifiTelemetry(IList<Sample> samples, AppLanguage language)
        {
            bool ro = language == AppLanguage.Romanian;
            Sample latest = (samples ?? new List<Sample>()).LastOrDefault(delegate(Sample sample)
            {
                return sample.WifiChannel.HasValue || !String.IsNullOrWhiteSpace(sample.WifiRadioType) || sample.WifiReceiveRateMbps.HasValue || sample.WifiTransmitRateMbps.HasValue;
            });
            if (latest == null) return ro ? "Detalii radio Wi-Fi: Windows nu a expus canalul, tipul radio sau ratele linkului pentru această sesiune." : "Wi-Fi radio details: Windows did not expose channel, radio type, or link rates for this session.";
            string channel = latest.WifiChannel.HasValue ? latest.WifiChannel.Value.ToString(CultureInfo.InvariantCulture) : (ro ? "indisponibil" : "unavailable");
            string band = String.IsNullOrWhiteSpace(latest.WifiBand) ? (ro ? "indisponibilă" : "unavailable") : latest.WifiBand;
            string radio = String.IsNullOrWhiteSpace(latest.WifiRadioType) ? (ro ? "indisponibil" : "unavailable") : latest.WifiRadioType;
            string details = ro
                ? "Detalii radio Wi-Fi (ultima citire): canal " + channel + ", bandă " + band + ", radio " + radio + ", rate link recepție/transmisie " + FormatLocalized(latest.WifiReceiveRateMbps, " Mbps", language) + "/" + FormatLocalized(latest.WifiTransmitRateMbps, " Mbps", language) + ". Ratele linkului nu reprezintă viteza Internetului."
                : "Wi-Fi radio details (latest reading): channel " + channel + ", band " + band + ", radio " + radio + ", receive/transmit link rate " + Format(latest.WifiReceiveRateMbps, " Mbps") + "/" + Format(latest.WifiTransmitRateMbps, " Mbps") + ". Link rates are not Internet throughput.";
            details += ro
                ? Environment.NewLine + "Sursă și precizie: semnal — " + EvidenceSource(latest.WifiSignalSource, latest.WifiSignalPrecision, language) + "; canal — " + EvidenceSource(latest.WifiChannelSource, latest.WifiChannelPrecision, language) + "; bandă — " + EvidenceSource(latest.WifiBandSource, latest.WifiBandPrecision, language) + "; radio — " + EvidenceSource(latest.WifiRadioSource, latest.WifiRadioPrecision, language) + "; rate — " + EvidenceSource(latest.WifiRateSource, latest.WifiRatePrecision, language) + "."
                : Environment.NewLine + "Source and precision: signal — " + EvidenceSource(latest.WifiSignalSource, latest.WifiSignalPrecision, language) + "; channel — " + EvidenceSource(latest.WifiChannelSource, latest.WifiChannelPrecision, language) + "; band — " + EvidenceSource(latest.WifiBandSource, latest.WifiBandPrecision, language) + "; radio — " + EvidenceSource(latest.WifiRadioSource, latest.WifiRadioPrecision, language) + "; link rate — " + EvidenceSource(latest.WifiRateSource, latest.WifiRatePrecision, language) + ".";
            return details;
        }

        private static string EvidenceSource(string source, string precision, AppLanguage language)
        {
            bool ro = language == AppLanguage.Romanian;
            if (String.IsNullOrWhiteSpace(source)) return ro ? "date indisponibile din Windows" : "Windows did not expose this value";
            return source + "; " + (precision ?? (ro ? "precizie nedeterminată" : "precision not reported"));
        }

        private static string FormatWindowsEventSummary(IList<Sample> samples, AppLanguage language)
        {
            bool ro = language == AppLanguage.Romanian;
            Dictionary<string, int> totals = new Dictionary<string, int>(StringComparer.Ordinal);
            string[] tracked = new string[] { "WindowsWifiConnected", "WindowsWifiDisconnected", "WindowsWifiConnectFailed", "WindowsDnsTimeout", "WindowsDhcpIssue", "WindowsInterfaceDisconnected", "WindowsInterfaceConnected" };
            foreach (Sample sample in samples ?? new List<Sample>())
            foreach (string entry in (sample.Events ?? "").Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = entry.LastIndexOf(':');
                string key = separator > 0 ? entry.Substring(0, separator) : entry;
                int count = 1;
                if (!tracked.Contains(key) || (separator > 0 && !Int32.TryParse(entry.Substring(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out count))) continue;
                if (!totals.ContainsKey(key)) totals[key] = 0;
                totals[key] += count;
            }
            string access = Localization.Get(language, WindowsNetworkEvents.AccessStatusKey(WindowsNetworkEvents.EnabledThisSession,
                WindowsNetworkEvents.AccessDeniedThisSession, WindowsNetworkEvents.ReadableThisSession));
            List<string> summary = totals.OrderBy(delegate(KeyValuePair<string, int> item) { return item.Key; })
                .Select(delegate(KeyValuePair<string, int> item) { return Localization.Event(language, item.Key + ":" + item.Value.ToString(CultureInfo.InvariantCulture)); }).ToList();
            List<WindowsEventObservation> timeline = (samples ?? new List<Sample>()).SelectMany(delegate(Sample sample) { return sample.WindowsEventMarkers ?? new List<WindowsEventObservation>(); })
                .Where(delegate(WindowsEventObservation item) { return item != null; })
                .OrderBy(delegate(WindowsEventObservation item) { return item.Timestamp; }).ToList();
            string timelineText = timeline.Count == 0 ? (ro ? " Nu au fost găsite evenimente Windows relevante în interval." : " No relevant Windows event was found in the interval.")
                : " " + (ro ? "Cronologie Windows: " : "Windows event timeline: ") + String.Join("; ", timeline.Select(delegate(WindowsEventObservation item)
                {
                    return item.Timestamp.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture) + " " + Localization.Event(language, item.Category) + " (ID " + item.EventId.ToString(CultureInfo.InvariantCulture) + ", " + item.ChannelCategory + ")";
                }).ToArray()) + ".";
            return access + (summary.Count == 0 ? timelineText : " " + (ro ? "Număr observat pe categorii: " : "Observed category totals: ") + String.Join("; ", summary.ToArray()) + "." + timelineText);
        }

        private static double? Average(IEnumerable<double> values)
        {
            List<double> list = values.ToList();
            if (list.Count == 0) return null;
            return list.Average();
        }

        private static string FormatLatencyStatistics(IEnumerable<double?> values, AppLanguage language)
        {
            LatencyStatistics stats = LatencyStatistics.Calculate(values);
            if (stats.Count == 0) return Localization.Get(language, "NoValue") + " (" + Localization.Get(language, "NoSuccessfulSamples") + ")";
            return String.Format(CultureInfo.InvariantCulture, "{0} {1:0.0}, {2} {3:0.0}, {4} {5:0.0}, {6} {7:0.0} ms, {8} {9}",
                Localization.Get(language, "Minimum"),
                stats.Minimum.Value, Localization.Get(language, "Median"), stats.Median.Value,
                Localization.Get(language, "P95"), stats.P95.Value, Localization.Get(language, "Maximum"), stats.Maximum.Value, Localization.Get(language, "Jitter"),
                stats.Jitter.HasValue ? stats.Jitter.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : Localization.Get(language, "NoValue"));
        }

        private static string FormatInterfaceStats(IList<Sample> samples, AppLanguage language)
        {
            string[] types = new string[] { "Wi-Fi", "Ethernet", "Tunnel", "Other", "Unavailable" };
            return String.Join(", ", types.Select(delegate(string type)
            {
                int count = samples.Count(delegate(Sample sample) { return String.Equals(sample.ActiveInterfaceType ?? "Unavailable", type, StringComparison.OrdinalIgnoreCase); });
                string displayType = language == AppLanguage.Romanian
                    ? type == "Tunnel" ? "Tunel" : type == "Other" ? "Alt tip" : type == "Unavailable" ? "Indisponibil" : type
                    : type;
                return displayType + " " + count.ToString(CultureInfo.InvariantCulture);
            }).ToArray());
        }

        private static string FormatInternetTargetStats(IList<Sample> samples, AppLanguage language)
        {
            string[] names = new string[] { "Cloudflare", "Google", "Quad9", "Cloudflare IPv6", "Google IPv6", "Quad9 IPv6" };
            List<string> formatted = new List<string>();
            foreach (string name in names)
            {
                int attempted = 0;
                int succeeded = 0;
                List<double?> latency = new List<double?>();
                foreach (Sample sample in samples)
                {
                    IList<InternetTargetObservation> targets = name.EndsWith("IPv6", StringComparison.Ordinal)
                        ? sample.Ipv6TargetResults : sample.InternetTargetResults;
                    if (targets == null) continue;
                    foreach (InternetTargetObservation result in targets.Where(delegate(InternetTargetObservation item) { return item != null && item.Name == name; }))
                    {
                        if (result.Status == "Unavailable") continue;
                        attempted++;
                        if (result.Status == "Success")
                        {
                            succeeded++;
                            latency.Add(result.LatencyMs);
                        }
                    }
                }
                LatencyStatistics stats = LatencyStatistics.Calculate(latency);
                formatted.Add(name + " " + succeeded.ToString(CultureInfo.InvariantCulture) + "/" + attempted.ToString(CultureInfo.InvariantCulture) +
                    (stats.Median.HasValue ? ", " + Localization.Get(language, "Median") + " " + stats.Median.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : ""));
            }
            return String.Join("; ", formatted.ToArray());
        }

        private static string FormatEndpointStats(IList<Sample> samples, bool https, AppLanguage language)
        {
            string[] hosts = https
                ? new string[] { "www.msftconnecttest.com", "www.google.com", "cp.cloudflare.com" }
                : new string[] { "www.microsoft.com", "www.google.com", "www.cloudflare.com" };
            List<string> output = new List<string>();
            foreach (string host in hosts)
            {
                int attempted = 0;
                int successful = 0;
                foreach (Sample sample in samples)
                {
                    string details = https ? sample.HttpsEndpointResults : sample.DnsEndpointResults;
                    if (String.IsNullOrEmpty(details) || details == "NotNeeded" || details == "NotChecked") continue;
                    foreach (string item in details.Split(';'))
                    {
                        int equals = item.IndexOf('=');
                        if (equals < 0 || !String.Equals(item.Substring(0, equals), host, StringComparison.OrdinalIgnoreCase)) continue;
                        attempted++;
                        string result = item.Substring(equals + 1);
                        if (result.StartsWith("Success", StringComparison.Ordinal)) successful++;
                    }
                }
                output.Add(host + " " + successful.ToString(CultureInfo.InvariantCulture) + "/" + attempted.ToString(CultureInfo.InvariantCulture));
            }
            return String.Join(", ", output.ToArray()) + (language == AppLanguage.Romanian ? " (reușite/încercări)" : " (success/attempts)");
        }

        private static double? AverageIntervalSeconds(IList<Sample> samples)
        {
            if (samples == null || samples.Count < 2) return null;
            double total = 0;
            for (int i = 1; i < samples.Count; i++)
                total += (samples[i].Timestamp - samples[i - 1].Timestamp).TotalSeconds;
            return total / (samples.Count - 1);
        }

        private static string Format(double? value, string suffix)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) + suffix : "n/a";
        }

        private static string FormatLocalized(double? value, string suffix, AppLanguage language)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) + suffix : Localization.Get(language, "NoValue");
        }
    }

    internal static class ReportExportFormatter
    {
        internal static string BuildPreview(string report, IList<Sample> samples, bool discloseWifiIdentifiers, AppLanguage language)
        {
            string value = report ?? String.Empty;
            if (!discloseWifiIdentifiers) return value;
            Sample latest = (samples ?? new List<Sample>()).LastOrDefault(delegate(Sample item)
            {
                return item != null && (!String.IsNullOrWhiteSpace(item.WifiSsid) || !String.IsNullOrWhiteSpace(item.WifiBssid));
            });
            if (latest == null) return value;
            bool ro = language == AppLanguage.Romanian;
            return value + Environment.NewLine + Environment.NewLine +
                (ro ? "Identificatori Wi-Fi dezvăluiți la cererea utilizatorului:" : "Wi-Fi identifiers disclosed at the user's request:") + Environment.NewLine +
                "SSID: " + (latest.WifiSsid ?? String.Empty) + Environment.NewLine + "BSSID: " + (latest.WifiBssid ?? String.Empty);
        }
    }

    internal static class CsvLogger
    {
        private const long MaxBytes = 10L * 1024L * 1024L;
        private const int RetainedRotatedFiles = 10;
        private const string CsvHeader = "TimestampLocal,WifiState,WifiSignalPercent,WifiChannel,WifiBand,WifiRadioType,WifiReceiveRateMbps,WifiTransmitRateMbps,WifiSignalSource,WifiSignalPrecision,WifiChannelSource,WifiChannelPrecision,WifiBandSource,WifiBandPrecision,WifiRadioSource,WifiRadioPrecision,WifiRateSource,WifiRatePrecision,ActiveInterfaceType,GatewayPingStatus,GatewayLatencyMs,GatewayIcmpNonResponsePctRolling60s,InternetPingStatus,InternetIpv4LatencyMs,InternetIpv4IcmpNonResponsePctRolling60s,InternetIpv4Targets,InternetIpv4TargetsSucceeded,InternetIpv4TargetsAttempted,InternetIpv6LatencyMs,InternetIpv6Targets,InternetIpv6TargetsSucceeded,InternetIpv6TargetsAttempted,HttpsStatus,HttpsLatencyMs,HttpsEndpoints,HttpsSucceeded,HttpsAttempted,HttpsUsedWindowsProxy,CaptivePortalSuspected,DnsStatus,DnsLatencyMs,DnsEndpoints,DnsSucceeded,DnsAttempted,Connectivity,Events,WindowsEventAccess,WindowsEventMarkers,NetworkDownloadMbps,NetworkUploadMbps";
        private static readonly object Gate = new object();
        public static readonly string LogDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetworkMonitor", "Logs");
        public static readonly string CsvPath = Path.Combine(LogDirectory, "connection-monitor-app.csv");

        public static void Write(Sample sample)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(LogDirectory);
                RotateIfNeeded();
                EnsureCsvSchema();
                if (!File.Exists(CsvPath))
                    File.WriteAllText(CsvPath, CsvHeader + "\r\n", Encoding.UTF8);
                File.AppendAllText(CsvPath, FormatSampleRow(sample) + "\r\n", Encoding.UTF8);
            }
        }

        internal static string FormatSampleRow(Sample sample)
        {
            string[] cells = new string[]
                {
                    sample.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture),
                    sample.WifiState,
                    sample.WifiSignalPercent.HasValue ? sample.WifiSignalPercent.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.WifiChannel.HasValue ? sample.WifiChannel.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.WifiBand,
                    sample.WifiRadioType,
                    Number(sample.WifiReceiveRateMbps),
                    Number(sample.WifiTransmitRateMbps),
                    sample.WifiSignalSource,
                    sample.WifiSignalPrecision,
                    sample.WifiChannelSource,
                    sample.WifiChannelPrecision,
                    sample.WifiBandSource,
                    sample.WifiBandPrecision,
                    sample.WifiRadioSource,
                    sample.WifiRadioPrecision,
                    sample.WifiRateSource,
                    sample.WifiRatePrecision,
                    sample.ActiveInterfaceType,
                    sample.GatewayPingStatus,
                    Number(sample.GatewayLatencyMs),
                    Number(sample.GatewayLossPct),
                    sample.InternetPingStatus,
                    Number(sample.InternetLatencyMs),
                    Number(sample.InternetLossPct),
                    NetworkProbe.FormatInternetTargets(sample.InternetTargetResults, sample.Ipv6TargetResults, AppLanguage.English),
                    sample.InternetTargetSucceeded.HasValue ? sample.InternetTargetSucceeded.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.InternetTargetAttempted.HasValue ? sample.InternetTargetAttempted.Value.ToString(CultureInfo.InvariantCulture) : "",
                    Number(sample.Ipv6LatencyMs),
                    NetworkProbe.FormatInternetTargets(sample.Ipv6TargetResults, AppLanguage.English),
                    sample.Ipv6TargetResults == null ? "" : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; }).ToString(CultureInfo.InvariantCulture),
                    sample.Ipv6TargetResults == null ? "" : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status != "Unavailable"; }).ToString(CultureInfo.InvariantCulture),
                    sample.HttpsStatus,
                    Number(sample.HttpsLatencyMs),
                    sample.HttpsEndpointResults,
                    sample.HttpsSucceeded.HasValue ? sample.HttpsSucceeded.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.HttpsAttempted.HasValue ? sample.HttpsAttempted.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.HttpsUsedProxy ? "true" : "false",
                    sample.CaptivePortalSuspected ? "true" : "false",
                    sample.DnsStatus,
                    Number(sample.DnsLatencyMs),
                    sample.DnsEndpointResults,
                    sample.DnsSucceeded.HasValue ? sample.DnsSucceeded.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.DnsAttempted.HasValue ? sample.DnsAttempted.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.Connectivity,
                    sample.Events,
                    sample.WindowsEventAccess,
                    String.Join(";", (sample.WindowsEventMarkers ?? new List<WindowsEventObservation>()).Select(delegate(WindowsEventObservation item)
                    {
                        return item.Timestamp.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) + "|" + item.Category + "|" + item.ChannelCategory + "|" + item.EventId.ToString(CultureInfo.InvariantCulture);
                    }).ToArray()),
                    Number(sample.DownloadMbps),
                    Number(sample.UploadMbps)
                };
            return String.Join(",", cells.Select(CsvEscape).ToArray());
        }

        private static void RotateIfNeeded()
        {
            if (!File.Exists(CsvPath) || new FileInfo(CsvPath).Length < MaxBytes) return;
            File.Move(CsvPath, GetRotatedPath());
            RetainRotatedFiles();
        }

        internal static bool HeaderMatches(string line) { return String.Equals((line ?? "").TrimStart('\uFEFF'), CsvHeader, StringComparison.Ordinal); }
        internal static int CsvColumnCount { get { return CsvHeader.Split(',').Length; } }

        private static void EnsureCsvSchema()
        {
            if (!File.Exists(CsvPath)) return;
            string header;
            using (StreamReader reader = new StreamReader(CsvPath, Encoding.UTF8, true)) header = reader.ReadLine();
            if (HeaderMatches(header)) return;
            File.Move(CsvPath, GetRotatedPath());
            RetainRotatedFiles();
        }

        private static string GetRotatedPath()
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            string rotated = Path.Combine(LogDirectory, "connection-monitor-app-" + stamp + ".csv");
            int index = 1;
            while (File.Exists(rotated)) rotated = Path.Combine(LogDirectory, "connection-monitor-app-" + stamp + "-" + (index++).ToString(CultureInfo.InvariantCulture) + ".csv");
            return rotated;
        }

        private static void RetainRotatedFiles()
        {
            List<FileInfo> older = Directory.GetFiles(LogDirectory, "connection-monitor-app-*.csv")
                .Select(delegate(string path) { return new FileInfo(path); })
                .OrderByDescending(delegate(FileInfo file) { return file.LastWriteTimeUtc; })
                .Skip(RetainedRotatedFiles).ToList();
            foreach (FileInfo file in older)
            {
                try { file.Delete(); } catch { }
            }
        }

        private static string Number(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "";
        }

        private static string CsvEscape(string value)
        {
            if (value == null) return "";
            if (value.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }

    internal sealed class ResponsiveFontScaleController : IDisposable
    {
        private readonly Form form;
        private readonly Size referenceClientSize;
        private readonly Dictionary<Control, Font> referenceFonts = new Dictionary<Control, Font>();
        private readonly Dictionary<Control, Font> appliedFonts = new Dictionary<Control, Font>();
        private readonly System.Windows.Forms.Timer resizeDebounce;
        private bool disposed;

        internal ResponsiveFontScaleController(Form form)
        {
            if (form == null) throw new ArgumentNullException("form");
            this.form = form;
            referenceClientSize = form.ClientSize;
            CaptureFonts(form);
            resizeDebounce = new System.Windows.Forms.Timer { Interval = 140 };
            resizeDebounce.Tick += delegate { resizeDebounce.Stop(); ApplyScale(); };
            form.Resize += FormResized;
        }

        private void CaptureFonts(Control parent)
        {
            foreach (Control control in parent.Controls)
            {
                referenceFonts[control] = control.Font;
                CaptureFonts(control);
            }
        }

        private void FormResized(object sender, EventArgs e)
        {
            if (disposed || form.IsDisposed) return;
            resizeDebounce.Stop();
            resizeDebounce.Start();
        }

        private void ApplyScale()
        {
            if (disposed || form.IsDisposed || referenceClientSize.Width < 1 || referenceClientSize.Height < 1) return;
            double widthRatio = (double)form.ClientSize.Width / referenceClientSize.Width;
            double heightRatio = (double)form.ClientSize.Height / referenceClientSize.Height;
            float scale = (float)Math.Sqrt(Math.Max(0.01, widthRatio * heightRatio));
            scale = Math.Max(0.85F, Math.Min(1.12F, scale));

            foreach (KeyValuePair<Control, Font> entry in referenceFonts)
            {
                Control control = entry.Key;
                if (control.IsDisposed || entry.Value == null) continue;
                float size = Math.Max(7.5F, Math.Min(24F, entry.Value.Size * scale));
                Font current;
                if (appliedFonts.TryGetValue(control, out current) && Math.Abs(current.Size - size) < 0.05F) continue;
                Font scaled = new Font(entry.Value.FontFamily, size, entry.Value.Style, entry.Value.Unit, entry.Value.GdiCharSet, entry.Value.GdiVerticalFont);
                control.Font = scaled;
                if (appliedFonts.TryGetValue(control, out current)) current.Dispose();
                appliedFonts[control] = scaled;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            form.Resize -= FormResized;
            resizeDebounce.Stop();
            resizeDebounce.Dispose();
            foreach (KeyValuePair<Control, Font> entry in appliedFonts)
            {
                if (!entry.Key.IsDisposed && referenceFonts.ContainsKey(entry.Key)) entry.Key.Font = referenceFonts[entry.Key];
                entry.Value.Dispose();
            }
            appliedFonts.Clear();
            referenceFonts.Clear();
        }
    }

    internal sealed class MainForm : Form
    {
        private const int MaximumRetainedSessionSamples = 24 * 60 * 60 / 5;
        private const int SessionSamplePruneBatch = 256;
        private readonly GlassButton startStopButton;
        private readonly GlassButton openLogsButton;
        private readonly GlassButton connectionHistoryButton;
        private readonly GlassButton copyReportButton;
        private readonly GlassButton routeTraceButton;
        private readonly GlassButton loadLatencyButton;
        private readonly GlassButton aiButton;
        private readonly GlassButton disconnectAiButton;
        private readonly GlassButton aiSettingsButton;
        private readonly GlassButton appSettingsButton;
        private readonly Label statusLabel;
        private readonly Label wifiLabel;
        private readonly Label signalLabel;
        private readonly Label gatewayLabel;
        private readonly Label internetLabel;
        private readonly Label internetDetailTitle;
        private readonly Label internetDetailLabel;
        private readonly Label dnsLabel;
        private readonly Label downloadLabel;
        private readonly Label uploadLabel;
        private readonly DataGridView grid;
        private readonly LatencyChartPanel latencyChart;
        private readonly ConnectionRoutePanel routePanel;
        private readonly TextBox diagnosisBox;
        private readonly GlassComboBox languageSelector;
        private readonly Label headingLabel;
        private readonly Label headerSubtitle;
        private readonly Label heroEyebrow;
        private readonly Label metricHeading;
        private readonly Label metricNote;
        private readonly Label activityTitle;
        private readonly Label footerLabel;
        private readonly UpdateProgressStrip updateProgress;
        private readonly Label aiStatusLabel;
        private readonly SoftSurfacePanel diagnosisGroup;
        private readonly Label diagnosisHeading;
        private readonly GlassButton diagnosisCloseButton;
        private readonly SoftSurfacePanel aiExplanationGroup;
        private readonly Label aiExplanationHeading;
        private readonly TextBox aiExplanationBox;
        private readonly GlassButton aiExplanationCloseButton;
        private readonly Label overviewSummary;
        private readonly Label viewTitle;
        private readonly Label sidebarBrandTitle;
        private readonly GlassButton monitorViewButton;
        private readonly GlassButton reportViewButton;
        private readonly GlassButton speedTestViewButton;
        private readonly GlassButton systemViewButton;
        private readonly GlassButton memoryViewButton;
        private readonly GlassButton cleanupViewButton;
        private readonly GlassButton gameBoosterViewButton;
        private readonly Panel monitorPage;
        private readonly AutoScrollWheelFilter scrollWheelFilter;
        private readonly ResponsiveFontScaleController responsiveFontScaler;
        private readonly Panel reportPage;
        private readonly SpeedTestPage speedTestPage;
        private readonly SystemHealthPage systemPage;
        private readonly MemoryManagementPage memoryPage;
        private readonly TemporaryCleanupPage cleanupPage;
        private readonly GameBoosterPage gameBoosterPage;
        private readonly ConnectionHistoryPage connectionHistoryPage;
        private readonly Panel viewHost;
        private readonly Panel overviewHeader;
        private Control activeWorkspacePage;
        private readonly Panel monitorStack;
        private readonly Panel settingsPage;
        private readonly GlassButton settingsViewButton;
        private readonly Label settingsHeading;
        private readonly Label settingsSubtitle;
        private readonly Label settingsActionsTitle;
        private readonly Label overviewMonitoringText;
        private readonly Panel overviewMonitoringPill;
        private readonly StatusDotControl overviewMonitoringDot;
        private readonly ConnectionStatusGlow connectionGlow;
        private readonly TableLayoutPanel metricsLayout;
        private readonly Label wifiTitle;
        private readonly Label signalTitle;
        private readonly Label gatewayTitle;
        private readonly Label internetTitle;
        private readonly Label dnsTitle;
        private readonly Label downloadTitle;
        private readonly Label uploadTitle;
        private readonly Label reportIntro;
        private readonly Label reportEyebrow;
        private AppLanguage language = AppLanguage.English;
        private bool deferLanguageChange;
        private bool connectionAlertsEnabled = true;
        private readonly ConnectionAlertTracker connectionAlertTracker = new ConnectionAlertTracker();
        private readonly object samplesGate = new object();
        private readonly List<Sample> samples = new List<Sample>();
        private bool sessionSamplesTruncated;
        private DateTimeOffset? lastMonitorSampleRendered;
        private System.Threading.Timer timer;
        private int sampling;
        private long lastStartStopActionTicks;
        private volatile bool monitoring;
        private bool exitCleanupInProgress;
        private bool exitCleanupCompleted;
        private bool awaitingInitialSample;
        private DateTimeOffset nextDnsCheck;
        private bool updateCheckStarted;
        private bool updateInstallStarted;
        private UpdateProgressStage updateProgressStage;
        private Version updateProgressVersion;
        private System.Windows.Forms.Timer updateCheckTimer;
        private UpdateManifest pendingUpdate;
        private Version lastPromptedUpdateVersion;
        private Version lastMonitoringNoticeVersion;
        private bool reportPreparing;
        private bool reportReady;
        private bool aiSignInInProgress;
        private bool aiDisconnectInProgress;
        private bool aiAnalysisInProgress;
        private bool routeTraceInProgress;
        private bool loadLatencyInProgress;
        private DateTime lastOpenLogsLaunchUtc = DateTime.MinValue;
        private readonly List<LoadLatencySessionMarker> loadLatencyMarkers = new List<LoadLatencySessionMarker>();
        private string reportAiExplanation;
        private string reportAiProvider;
        private string reportAiFailureDetails;
        private bool reportAiDismissed;
        private bool reportAiAttempted;
        private bool reportAiFailed;
        private AppLanguage reportAiLanguage = AppLanguage.English;

        public MainForm(bool enableGameBoosterMonitoring = true)
        {
            language = LoadPreferredLanguage();
            GlassMessageDialog.SetLanguage(language);
            EnsureDefaultStartupSetting();
            connectionAlertsEnabled = IsConnectionAlertsEnabled();
            try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }
            Text = Localization.Get(language, "AppTitle") + " · v" + AppVersion.Current;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(Math.Min(980, Math.Max(640, workArea.Width - 40)), Math.Min(700, Math.Max(540, workArea.Height - 40)));
            ClientSize = new Size(Math.Min(1480, Math.Max(MinimumSize.Width, workArea.Width - 40)), Math.Min(940, Math.Max(MinimumSize.Height, workArea.Height - 40)));
            Font = new Font("Segoe UI", 9F);
            BackColor = LiquidGlassTheme.Window;

            TableLayoutPanel appShell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty, Padding = Padding.Empty };
            appShell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18F));
            appShell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 82F));
            appShell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            Controls.Add(appShell);
            Panel navigation = new Panel { Name = "AppNavigationSidebar", Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            appShell.Controls.Add(navigation, 0, 0);
            TableLayoutPanel navigationLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty, Padding = Padding.Empty };
            navigationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            navigationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 168F));
            navigationLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            navigationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            navigation.Controls.Add(navigationLayout);
            Panel navigationHeader = new Panel { Name = "AppNavigationHeader", Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            Panel navigationMenu = new Panel { Name = "AppNavigationMenu", Dock = DockStyle.Fill, AutoScroll = true, AutoScrollMargin = new Size(0, 8), BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            Panel navigationFooter = new Panel { Name = "AppNavigationFooter", Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            navigationLayout.Controls.Add(navigationHeader, 0, 0);
            navigationLayout.Controls.Add(navigationMenu, 0, 1);
            navigationLayout.Controls.Add(navigationFooter, 0, 2);
            Panel workspace = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.Window };
            appShell.Controls.Add(workspace, 1, 0);

            PictureBox brandLogo = new PictureBox { Name = "AppBrandLogo", Location = new Point(0, 10), Size = new Size(84, 84), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent, Image = LoadEmbeddedBrandLogo() };
            navigationHeader.Controls.Add(brandLogo);
            sidebarBrandTitle = new Label { Name = "AppBrandTitle", Text = "Network & System\nMonitor", Location = new Point(12, 96), Size = new Size(Math.Max(120, navigationHeader.ClientSize.Width - 24), 42), Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter, ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
            navigationHeader.Controls.Add(sidebarBrandTitle);
            Panel brandRule = new Panel { Name = "AppSidebarDivider", Location = new Point(20, 151), Size = new Size(Math.Max(120, navigationHeader.ClientSize.Width - 40), 1), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = LiquidGlassTheme.Stroke };
            navigationHeader.Controls.Add(brandRule);
            Label versionLabel = new Label { Name = "AppVersion", Text = "v" + AppVersion.Current, AutoSize = true, Location = new Point(28, 27), ForeColor = LiquidGlassTheme.MutedText, Font = new Font("Segoe UI", 9F) };
            navigationFooter.Controls.Add(versionLabel);
            SidebarWaveControl sidebarWave = new SidebarWaveControl { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised };
            navigationFooter.Controls.Add(sidebarWave);
            sidebarWave.SendToBack();
            versionLabel.BringToFront();

            overviewHeader = new LiquidBackdropPanel { Name = "OverviewHeader", Dock = DockStyle.Top, Height = 132, BackColor = LiquidGlassTheme.WindowRaised, Padding = new Padding(28, 12, 24, 0) };
            workspace.Controls.Add(overviewHeader);

            headingLabel = new Label { Text = Localization.Get(language, "Heading"), Font = new Font("Segoe UI Semibold", 25F, FontStyle.Bold), AutoSize = true, Location = new Point(30, 21), ForeColor = LiquidGlassTheme.Text };
            overviewHeader.Controls.Add(headingLabel);
            headerSubtitle = new Label { Text = Localization.Get(language, "HeaderSubtitle"), Font = new Font("Segoe UI", 11F), AutoSize = true, Location = new Point(32, 63), ForeColor = LiquidGlassTheme.SecondaryText };
            overviewHeader.Controls.Add(headerSubtitle);

            languageSelector = new GlassComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Size = new Size(180, 32) };
            PopulateLanguageOptions(languageSelector, language);
            languageSelector.SelectedIndex = (int)language;
            languageSelector.SelectedIndexChanged += LanguageChanged;

            overviewMonitoringPill = new Panel { Size = new Size(174, 42), Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(0, 76), BackColor = Color.Transparent };
            overviewHeader.Controls.Add(overviewMonitoringPill);
            overviewMonitoringDot = new StatusDotControl { Location = new Point(18, 15), Size = new Size(14, 14), Color = LiquidGlassTheme.SecondaryText };
            overviewMonitoringPill.Controls.Add(overviewMonitoringDot);
            overviewMonitoringText = new Label { Location = new Point(42, 6), Size = new Size(122, 30), Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Good, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, BackColor = Color.Transparent };
            overviewMonitoringPill.Controls.Add(overviewMonitoringText);
            overviewMonitoringPill.Paint += delegate(object sender, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(1, 1, overviewMonitoringPill.Width - 3, overviewMonitoringPill.Height - 3);
                Color statusColor = monitoring ? LiquidGlassTheme.Good : Color.FromArgb(120, 139, 158);
                using (GraphicsPath path = BuildRoundedPath(r, 18))
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(30, statusColor)))
                using (Pen edge = new Pen(Color.FromArgb(135, statusColor))) { e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(edge, path); }
            };
            overviewHeader.Resize += delegate { overviewMonitoringPill.Location = new Point(Math.Max(20, overviewHeader.ClientSize.Width - overviewMonitoringPill.Width - 30), 76); };
            overviewMonitoringPill.Location = new Point(Math.Max(20, overviewHeader.ClientSize.Width - overviewMonitoringPill.Width - 30), 76);

            routeTraceButton = CreateToolbarButton(Localization.Get(language, "RouteTraceButton"), 132);
            routeTraceButton.Click += RouteTraceClicked;
            loadLatencyButton = CreateToolbarButton(Localization.Get(language, "LoadButton"), 156);
            loadLatencyButton.Click += LoadLatencyClicked;
            openLogsButton = CreateToolbarButton(Localization.Get(language, "OpenLogs"), 118);
            openLogsButton.Click += OpenLogsClicked;
            connectionHistoryButton = CreateToolbarButton(Localization.Get(language, "HistoryOpen"), 124);
            connectionHistoryButton.Click += delegate { ShowConnectionHistoryView(); };
            copyReportButton = CreateToolbarButton(Localization.Get(language, "CopyReport"), 132);
            copyReportButton.Click += CopyReportClicked;
            aiSettingsButton = CreateToolbarButton(Localization.Get(language, "AISettings"), 170);
            aiSettingsButton.Click += AiSettingsClicked;
            appSettingsButton = CreateToolbarButton(language == AppLanguage.Romanian ? "Setări aplicație" : "App settings", 170);
            appSettingsButton.Click += AppSettingsClicked;
            aiButton = CreateToolbarButton(Localization.Get(language, "ContinueChatGPT"), 184);
            aiButton.Click += AiButtonClicked;
            disconnectAiButton = CreateToolbarButton(Localization.Get(language, "DisconnectChatGPT"), 142);
            disconnectAiButton.Click += DisconnectAiClicked;
            aiStatusLabel = new Label { AutoSize = false, Size = new Size(240, 30), TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.5F), ForeColor = Color.FromArgb(111, 118, 128), Margin = new Padding(6, 4, 0, 0), AutoEllipsis = true };

            viewTitle = new Label { Text = Localization.Pair(language, "WORKSPACE", "PAGINI"), AutoSize = true, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), ForeColor = LiquidGlassTheme.MutedText, Location = new Point(22, 12) };
            navigationMenu.Controls.Add(viewTitle);
            monitorViewButton = CreateNavigationButton("⌂   " + Localization.Get(language, "MonitorOverview"));
            monitorViewButton.Location = new Point(12, 40);
            monitorViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            monitorViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            monitorViewButton.Click += delegate { ShowMonitorView(); };
            navigationMenu.Controls.Add(monitorViewButton);
            reportViewButton = CreateNavigationButton("◎   " + Localization.Get(language, "NetworkTab"));
            reportViewButton.Location = new Point(12, 101);
            reportViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            reportViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            reportViewButton.Click += delegate { ShowReportView(); };
            navigationMenu.Controls.Add(reportViewButton);
            speedTestViewButton = CreateNavigationButton("∿   " + Localization.Get(language, "LatencyTab"));
            speedTestViewButton.Location = new Point(12, 162);
            speedTestViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            speedTestViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            speedTestViewButton.Click += delegate { ShowSpeedTestView(); };
            navigationMenu.Controls.Add(speedTestViewButton);
            systemViewButton = CreateNavigationButton("▣   " + Localization.Get(language, "SystemTab"));
            systemViewButton.Location = new Point(12, 223);
            systemViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            systemViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            systemViewButton.Click += delegate { ShowSystemView(); };
            navigationMenu.Controls.Add(systemViewButton);
            memoryViewButton = CreateNavigationButton("▦   " + Localization.Get(language, "MemoryTab"));
            memoryViewButton.Location = new Point(12, 284);
            memoryViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            memoryViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            memoryViewButton.Click += delegate { ShowMemoryView(); };
            navigationMenu.Controls.Add(memoryViewButton);
            cleanupViewButton = CreateNavigationButton("♲   " + Localization.Get(language, "CleanupTab"));
            cleanupViewButton.Location = new Point(12, 345);
            cleanupViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            cleanupViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            cleanupViewButton.Click += delegate { ShowCleanupView(); };
            navigationMenu.Controls.Add(cleanupViewButton);
            gameBoosterViewButton = CreateNavigationButton("🎮   " + Localization.Get(language, "GameBoosterTab"));
            gameBoosterViewButton.Location = new Point(12, 406);
            gameBoosterViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            gameBoosterViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gameBoosterViewButton.Click += delegate { ShowGameBoosterView(); };
            navigationMenu.Controls.Add(gameBoosterViewButton);
            settingsViewButton = CreateNavigationButton("⚙   " + Localization.Get(language, "SettingsTab"));
            settingsViewButton.Location = new Point(12, 467);
            settingsViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            settingsViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            settingsViewButton.Click += delegate { ShowSettingsView(); };
            navigationMenu.Controls.Add(settingsViewButton);
            navigation.Resize += delegate
            {
                brandLogo.Width = 84;
                brandLogo.Height = 84;
                brandLogo.Left = (navigationHeader.ClientSize.Width - brandLogo.Width) / 2;
                sidebarBrandTitle.Width = Math.Max(120, navigationHeader.ClientSize.Width - 24);
                sidebarBrandTitle.Left = (navigationHeader.ClientSize.Width - sidebarBrandTitle.Width) / 2;
                brandRule.Width = Math.Max(120, navigationHeader.ClientSize.Width - 40);
                foreach (GlassButton button in new[] { monitorViewButton, reportViewButton, speedTestViewButton, systemViewButton, memoryViewButton, cleanupViewButton, gameBoosterViewButton, settingsViewButton }) button.Width = Math.Max(130, navigationMenu.ClientSize.Width - 24);
            };
            brandLogo.Width = 84;
            brandLogo.Height = 84;
            brandLogo.Left = (navigationHeader.ClientSize.Width - brandLogo.Width) / 2;
            sidebarBrandTitle.Width = Math.Max(120, navigationHeader.ClientSize.Width - 24);
            sidebarBrandTitle.Left = (navigationHeader.ClientSize.Width - sidebarBrandTitle.Width) / 2;

            footerLabel = new Label { Text = Localization.Get(language, "Footer") + " · v" + AppVersion.Current, Dock = DockStyle.Bottom, Height = 28, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(26, 0, 0, 0), ForeColor = LiquidGlassTheme.MutedText, BackColor = LiquidGlassTheme.WindowRaised, Font = new Font("Segoe UI", 8F) };
            workspace.Controls.Add(footerLabel);
            updateProgress = new UpdateProgressStrip();
            workspace.Controls.Add(updateProgress);

            viewHost = new BufferedWorkspacePanel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.Window };
            workspace.Controls.Add(viewHost);
            viewHost.BringToFront();

            monitorPage = new LiquidBackdropPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = LiquidGlassTheme.Window };
            scrollWheelFilter = new AutoScrollWheelFilter();
            Application.AddMessageFilter(scrollWheelFilter);
            updateCheckTimer = new System.Windows.Forms.Timer { Interval = 30 * 60 * 1000 };
            updateCheckTimer.Tick += delegate { CheckForUpdatesOnStartup(); };
            reportPage = new LiquidBackdropPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = LiquidGlassTheme.Window, Visible = false };
            speedTestPage = new SpeedTestPage() { Visible = false };
            memoryPage = new MemoryManagementPage() { Visible = false };
            memoryPage.SetNetworkAlertsEnabled(connectionAlertsEnabled);
            systemPage = new SystemHealthPage(memoryPage.NotificationIcon, memoryPage) { Visible = false };
            memoryPage.NotificationIcon.DoubleClick += delegate { systemPage.ShowPerformanceWidget(); };
            cleanupPage = new TemporaryCleanupPage() { Visible = false };
            systemPage.CleanupBusy = delegate { return cleanupPage.IsBusy; };
            systemPage.DiskCleaned += delegate(CleanupCategory category, ReviewedCleanupResult result) { cleanupPage.ApplyCleanupResult(new[] { category }, result); };
            gameBoosterPage = new GameBoosterPage(enableGameBoosterMonitoring) { Visible = false };
            systemPage.UsageUpdated += delegate(double? cpu, double? gpu) { gameBoosterPage.ObserveHardware(cpu, gpu, memoryPage.CurrentUsagePercent); };
            gameBoosterPage.GameSessionChanged += OnGameBoosterSessionChanged;
            OnGameBoosterSessionChanged(gameBoosterPage.Active);
            connectionHistoryPage = new ConnectionHistoryPage(delegate { ShowReportView(); }, language) { Visible = false };
            settingsPage = new LiquidBackdropPanel { Name = "SettingsPage", Dock = DockStyle.Fill, AutoScroll = true, BackColor = LiquidGlassTheme.Window, Visible = false };
            viewHost.Controls.Add(monitorPage);
            viewHost.Controls.Add(reportPage);
            viewHost.Controls.Add(speedTestPage);
            viewHost.Controls.Add(systemPage);
            viewHost.Controls.Add(memoryPage);
            viewHost.Controls.Add(cleanupPage);
            viewHost.Controls.Add(gameBoosterPage);
            viewHost.Controls.Add(connectionHistoryPage);
            viewHost.Controls.Add(settingsPage);

            settingsHeading = new Label { Text = Localization.Get(language, "SettingsHeading"), AutoSize = true, Font = new Font("Segoe UI Semibold", 25F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, Location = new Point(28, 24) };
            settingsSubtitle = new Label { Text = Localization.Get(language, "SettingsSubtitle"), AutoSize = true, Font = new Font("Segoe UI", 11F), ForeColor = LiquidGlassTheme.SecondaryText, Location = new Point(30, 67) };
            settingsPage.Controls.Add(settingsHeading);
            settingsPage.Controls.Add(settingsSubtitle);
            SoftSurfacePanel settingsSurface = new SoftSurfacePanel { Name = "SettingsPreferences", Location = new Point(22, 118), Size = new Size(800, 210), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 22, Padding = new Padding(18) };
            settingsPage.Controls.Add(settingsSurface);
            settingsActionsTitle = new Label { Text = Localization.Get(language, "SettingsActionsTitle"), AutoSize = true, Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, Location = new Point(20, 17) };
            settingsSurface.Controls.Add(settingsActionsTitle);
            SoftSurfacePanel aiSettingsCard = new SoftSurfacePanel { Name = "AISettingsCard", Location = new Point(18, 56), Size = new Size(360, 112), CornerRadius = 18, BackColor = LiquidGlassTheme.GlassInset };
            SoftSurfacePanel appSettingsCard = new SoftSurfacePanel { Name = "AppSettingsCard", Location = new Point(396, 56), Size = new Size(360, 112), CornerRadius = 18, BackColor = LiquidGlassTheme.GlassInset };
            settingsSurface.Controls.Add(aiSettingsCard);
            settingsSurface.Controls.Add(appSettingsCard);
            aiSettingsCard.Controls.Add(aiSettingsButton);
            appSettingsCard.Controls.Add(appSettingsButton);
            aiSettingsButton.Size = new Size(320, 48);
            aiSettingsButton.Location = new Point(20, 32);
            aiSettingsButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            appSettingsButton.Size = new Size(320, 48);
            appSettingsButton.Location = new Point(20, 32);
            appSettingsButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            settingsSurface.Resize += delegate
            {
                bool compact = settingsSurface.ClientSize.Width < 680;
                settingsSurface.Height = compact ? 290 : 210;
                if (compact)
                {
                    int cardWidth = Math.Max(280, settingsSurface.ClientSize.Width - 36);
                    aiSettingsCard.Location = new Point(18, 54);
                    aiSettingsCard.Size = new Size(cardWidth, 96);
                    appSettingsCard.Location = new Point(18, 160);
                    appSettingsCard.Size = new Size(cardWidth, 96);
                    aiSettingsButton.Location = new Point(16, 24);
                    aiSettingsButton.Size = new Size(cardWidth - 32, 48);
                    appSettingsButton.Location = new Point(16, 24);
                    appSettingsButton.Size = new Size(cardWidth - 32, 48);
                }
                else
                {
                    int gap = 18;
                    int cardWidth = Math.Max(220, (settingsSurface.ClientSize.Width - 36 - gap) / 2);
                    aiSettingsCard.Location = new Point(18, 56);
                    aiSettingsCard.Size = new Size(cardWidth, 112);
                    appSettingsCard.Location = new Point(18 + cardWidth + gap, 56);
                    appSettingsCard.Size = new Size(cardWidth, 112);
                    aiSettingsButton.Location = new Point(16, 32);
                    aiSettingsButton.Size = new Size(cardWidth - 32, 48);
                    appSettingsButton.Location = new Point(16, 32);
                    appSettingsButton.Size = new Size(cardWidth - 32, 48);
                }
            };
            settingsPage.Resize += delegate
            {
                int surfaceWidth = Math.Max(360, settingsPage.ClientSize.Width - 44);
                settingsSurface.Size = new Size(surfaceWidth, surfaceWidth < 680 ? 290 : 210);
                settingsHeading.MaximumSize = new Size(Math.Max(240, surfaceWidth), 0);
                settingsSubtitle.MaximumSize = new Size(Math.Max(240, surfaceWidth), 0);
            };

            monitorStack = new Panel { Location = new Point(24, 18), Height = 950, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.Transparent };
            monitorPage.Controls.Add(monitorStack);
            monitorPage.Resize += delegate { monitorStack.Width = Math.Max(500, monitorPage.ClientSize.Width - 48 - (monitorPage.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0)); };
            monitorStack.Width = ClientSize.Width - 60;

            SoftSurfacePanel hero = new SoftSurfacePanel { Location = new Point(0, 0), Size = new Size(monitorStack.Width, 138), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(24), FillTopColor = Color.FromArgb(255, 24, 39, 62), FillBottomColor = Color.FromArgb(255, 9, 15, 26), HighlightColor = Color.FromArgb(62, 132, 190, 255) };
            monitorStack.Controls.Add(hero);
            connectionGlow = new ConnectionStatusGlow { Location = new Point(27, 16), Size = new Size(106, 106) };
            hero.Controls.Add(connectionGlow);
            Panel heroDivider = new Panel { Location = new Point(158, 28), Size = new Size(1, 82), BackColor = Color.FromArgb(75, 201, 211, 221) };
            hero.Controls.Add(heroDivider);
            heroEyebrow = new Label { Text = Localization.Get(language, "ConnectionStatus"), AutoSize = true, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), ForeColor = Color.FromArgb(170, 179, 190, 202), Location = new Point(186, 20), Visible = false };
            hero.Controls.Add(heroEyebrow);
            statusLabel = new Label { Text = Localization.Get(language, "Stopped"), AutoSize = true, Font = new Font("Segoe UI Semibold", 23F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, Location = new Point(186, 34), AutoEllipsis = true };
            hero.Controls.Add(statusLabel);
            overviewSummary = new Label { Text = Localization.Get(language, "InitialMonitoringSummary"), Location = new Point(188, 78), Size = new Size(680, 34), Font = new Font("Segoe UI", 10F), ForeColor = LiquidGlassTheme.SecondaryText, AutoEllipsis = true };
            hero.Controls.Add(overviewSummary);
            startStopButton = CreatePrimaryButton(Localization.Get(language, "Start"), 192, 48);
            startStopButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            startStopButton.Click += StartStopClicked;
            hero.Controls.Add(startStopButton);
            hero.Resize += delegate { startStopButton.Location = new Point(Math.Max(24, hero.ClientSize.Width - startStopButton.Width - 26), 45); overviewSummary.Width = Math.Max(240, hero.ClientSize.Width - startStopButton.Width - 250); statusLabel.MaximumSize = new Size(Math.Max(260, hero.ClientSize.Width - startStopButton.Width - 250), 42); };
            startStopButton.Location = new Point(Math.Max(24, hero.ClientSize.Width - startStopButton.Width - 26), 45);

            SoftSurfacePanel metricSurface = new SoftSurfacePanel { Location = new Point(0, 154), Size = new Size(monitorStack.Width, 160), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(12) };
            monitorStack.Controls.Add(metricSurface);
            metricHeading = new Label { Text = Localization.Get(language, "MetricHeading"), AutoSize = true, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), ForeColor = Color.FromArgb(170, 179, 190, 202), Location = new Point(18, 12), Visible = false };
            metricSurface.Controls.Add(metricHeading);
            metricsLayout = new TableLayoutPanel { Location = new Point(8, 8), Size = new Size(metricSurface.Width - 16, 110), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, ColumnCount = 4, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(0) };
            for (int i = 0; i < 4; i++) metricsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            metricsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            metricSurface.Controls.Add(metricsLayout);
            metricSurface.Resize += delegate { metricsLayout.Width = Math.Max(400, metricSurface.ClientSize.Width - 16); metricsLayout.Height = Math.Max(100, metricSurface.ClientSize.Height - 42); metricNote.Width = metricSurface.ClientSize.Width - 32; };
            gatewayTitle = AddDashboardMetric(metricsLayout, 0, Localization.Get(language, "MetricGateway"), out gatewayLabel);
            internetTitle = AddDashboardMetric(metricsLayout, 1, "Internet", out internetLabel, Localization.Get(language, "MetricLatency"), out internetDetailLabel, out internetDetailTitle);
            dnsTitle = AddDashboardMetric(metricsLayout, 2, "DNS", out dnsLabel, "Wi-Fi · " + Localization.Get(language, "MetricSignal"), out wifiLabel, out signalTitle);
            downloadTitle = AddDashboardMetric(metricsLayout, 3, Localization.Get(language, "MetricDownload"), out downloadLabel, Localization.Get(language, "MetricUpload"), out uploadLabel, out uploadTitle);
            wifiTitle = null;
            signalLabel = wifiLabel;
            metricNote = new Label { Text = Localization.Get(language, "MetricProbeNote"), Location = new Point(20, 126), Size = new Size(metricSurface.ClientSize.Width - 40, 20), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, TextAlign = ContentAlignment.MiddleLeft, ForeColor = LiquidGlassTheme.MutedText, Font = new Font("Segoe UI", 8F), AutoEllipsis = true };
            metricSurface.Controls.Add(metricNote);

            SoftSurfacePanel routeSurface = new SoftSurfacePanel { Location = new Point(0, 326), Size = new Size(monitorStack.Width, 112), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(12, 8, 12, 8), CornerRadius = 22, FillTopColor = Color.FromArgb(255, 19, 32, 51), FillBottomColor = Color.FromArgb(255, 8, 14, 25), BorderColor = Color.FromArgb(105, 103, 140, 191), HighlightColor = Color.FromArgb(45, LiquidGlassTheme.Sapphire.R, LiquidGlassTheme.Sapphire.G, LiquidGlassTheme.Sapphire.B) };
            monitorStack.Controls.Add(routeSurface);
            routePanel = new ConnectionRoutePanel { Dock = DockStyle.Fill };
            routeSurface.Controls.Add(routePanel);

            SoftSurfacePanel chartSurface = new SoftSurfacePanel { Location = new Point(0, 450), Size = new Size(monitorStack.Width, 248), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(12), CornerRadius = 22, FillTopColor = Color.FromArgb(255, 18, 30, 48), FillBottomColor = Color.FromArgb(255, 7, 12, 22), BorderColor = Color.FromArgb(110, 102, 137, 185), HighlightColor = Color.FromArgb(42, LiquidGlassTheme.Sapphire.R, LiquidGlassTheme.Sapphire.G, LiquidGlassTheme.Sapphire.B) };
            monitorStack.Controls.Add(chartSurface);
            latencyChart = new LatencyChartPanel { Location = new Point(10, 10), Size = new Size(chartSurface.Width - 20, 220), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Language = language, BackColor = LiquidGlassTheme.WindowRaised };
            chartSurface.Controls.Add(latencyChart);
            chartSurface.Resize += delegate { latencyChart.Width = Math.Max(300, chartSurface.ClientSize.Width - 20); latencyChart.Height = Math.Max(160, chartSurface.ClientSize.Height - 20); };

            SoftSurfacePanel activitySurface = new SoftSurfacePanel { Location = new Point(0, 710), Size = new Size(monitorStack.Width, 224), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(16), CornerRadius = 22, FillTopColor = Color.FromArgb(255, 20, 32, 51), FillBottomColor = Color.FromArgb(255, 8, 14, 25), BorderColor = Color.FromArgb(105, 105, 139, 184), HighlightColor = Color.FromArgb(38, LiquidGlassTheme.Good.R, LiquidGlassTheme.Good.G, LiquidGlassTheme.Good.B) };
            monitorStack.Controls.Add(activitySurface);
            activityTitle = new Label { Text = Localization.Get(language, "ActivityTitle"), AutoSize = true, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), ForeColor = Color.FromArgb(104, 112, 124), Location = new Point(18, 12) };
            activitySurface.Controls.Add(activityTitle);
            grid = new DataGridView { Location = new Point(12, 36), Size = new Size(activitySurface.Width - 24, 190), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = LiquidGlassTheme.WindowRaised, BorderStyle = BorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, GridColor = Color.FromArgb(48, 62, 82), EnableHeadersVisualStyles = false };
                grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(29, 33, 39);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = LiquidGlassTheme.MutedText;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold);
                grid.DefaultCellStyle.BackColor = Color.FromArgb(17, 20, 24);
            grid.DefaultCellStyle.ForeColor = LiquidGlassTheme.Text;
                grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(42, 51, 62);
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            grid.RowTemplate.Height = 29;
            grid.Columns.Add("time", Localization.Get(language, "Time"));
            grid.Columns.Add("wifi", "Wi-Fi");
            grid.Columns.Add("signal", Localization.Get(language, "GridSignal"));
            grid.Columns.Add("gateway", Localization.Get(language, "GridGateway"));
            grid.Columns.Add("internet", "Internet");
            grid.Columns.Add("targets", Localization.Get(language, "GridTargets"));
            grid.Columns.Add("dns", Localization.Get(language, "GridDNS"));
            grid.Columns.Add("state", Localization.Get(language, "State"));
            grid.Columns.Add("events", Localization.Get(language, "Events"));
            grid.Columns[0].FillWeight = 65;
            grid.Columns[1].FillWeight = 70;
            grid.Columns[2].FillWeight = 55;
            grid.Columns[3].FillWeight = 72;
            grid.Columns[4].FillWeight = 100;
            grid.Columns[5].FillWeight = 100;
            grid.Columns[6].FillWeight = 62;
            grid.Columns[7].FillWeight = 62;
            grid.Columns[8].FillWeight = 130;
            activitySurface.Controls.Add(grid);
            activitySurface.Resize += delegate { grid.Width = Math.Max(400, activitySurface.ClientSize.Width - 24); grid.Height = Math.Max(100, activitySurface.ClientSize.Height - 48); };

            reportEyebrow = new Label { Text = Localization.Get(language, "NetworkTab").ToUpperInvariant(), AutoSize = true, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), ForeColor = Color.FromArgb(150, 177, 200, 228), Location = new Point(28, 24) };
            reportPage.Controls.Add(reportEyebrow);
            reportIntro = new Label { Text = Localization.Get(language, "NetworkViewTitle"), AutoSize = true, Font = new Font("Segoe UI Semibold", 21F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, Location = new Point(28, 45) };
            reportPage.Controls.Add(reportIntro);
            FlowLayoutPanel networkActions = new FlowLayoutPanel { Name = "NetworkTools", Location = new Point(24, 88), Size = new Size(Math.Max(420, reportPage.ClientSize.Width - 48), 112), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, WrapContents = true, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent, Padding = Padding.Empty };
            networkActions.Controls.Add(routeTraceButton);
            networkActions.Controls.Add(loadLatencyButton);
            networkActions.Controls.Add(openLogsButton);
            networkActions.Controls.Add(connectionHistoryButton);
            networkActions.Controls.Add(copyReportButton);
            networkActions.Controls.Add(aiButton);
            networkActions.Controls.Add(disconnectAiButton);
            networkActions.Controls.Add(aiStatusLabel);
            reportPage.Controls.Add(networkActions);
            diagnosisGroup = new SoftSurfacePanel { Name = "LocalDiagnosis", Location = new Point(24, 214), Size = new Size(reportPage.ClientSize.Width - 48, 260), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(20), HighlightColor = Color.FromArgb(42, LiquidGlassTheme.Good.R, LiquidGlassTheme.Good.G, LiquidGlassTheme.Good.B) };
            reportPage.Controls.Add(diagnosisGroup);
            diagnosisHeading = new Label { Text = language == AppLanguage.Romanian ? "DOVEZI ȘI PAȘI URMĂTORI" : "EVIDENCE & NEXT STEPS", Location = new Point(24, 20), Size = new Size(diagnosisGroup.ClientSize.Width - 132, 22), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), ForeColor = Color.FromArgb(94, 103, 116), AutoEllipsis = true };
            diagnosisGroup.Controls.Add(diagnosisHeading);
            diagnosisCloseButton = new GlassButton { Text = Localization.Get(language, "Close"), Size = new Size(72, 30), Location = new Point(diagnosisGroup.ClientSize.Width - 82, 12), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 8.5F), Cursor = Cursors.Hand };
            diagnosisCloseButton.Click += delegate { diagnosisGroup.Visible = false; };
            diagnosisGroup.Controls.Add(diagnosisCloseButton);
            diagnosisBox = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Location = new Point(22, 52), Size = new Size(diagnosisGroup.ClientSize.Width - 44, diagnosisGroup.ClientSize.Height - 74), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 9.5F), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText, Text = Localization.Get(language, "InitialDiagnosis") + Environment.NewLine + Environment.NewLine + Localization.Get(language, "AIDataNotice") };
            diagnosisGroup.Controls.Add(diagnosisBox);
            aiExplanationGroup = new SoftSurfacePanel { Name = "AIExplanation", Location = new Point(24, diagnosisGroup.Bottom + 18), Size = new Size(reportPage.ClientSize.Width - 48, 330), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(20), Visible = false, HighlightColor = Color.FromArgb(42, LiquidGlassTheme.ChartViolet.R, LiquidGlassTheme.ChartViolet.G, LiquidGlassTheme.ChartViolet.B) };
            reportPage.Controls.Add(aiExplanationGroup);
            aiExplanationHeading = new Label { Location = new Point(24, 18), Size = new Size(aiExplanationGroup.ClientSize.Width - 104, 24), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, AutoEllipsis = true };
            aiExplanationGroup.Controls.Add(aiExplanationHeading);
            aiExplanationCloseButton = new GlassButton { Text = Localization.Get(language, "Close"), Size = new Size(72, 30), Location = new Point(aiExplanationGroup.ClientSize.Width - 82, 12), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 8.5F), Cursor = Cursors.Hand };
            aiExplanationCloseButton.Click += delegate { reportAiDismissed = true; UpdateAiExplanationPanel(); };
            aiExplanationGroup.Controls.Add(aiExplanationCloseButton);
            aiExplanationBox = new TextBox { Multiline = true, ReadOnly = true, WordWrap = true, ScrollBars = ScrollBars.Vertical, Location = new Point(22, 52), Size = new Size(aiExplanationGroup.ClientSize.Width - 44, aiExplanationGroup.ClientSize.Height - 74), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 10F), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText };
            aiExplanationGroup.Controls.Add(aiExplanationBox);
            reportPage.Resize += delegate
            {
                int pageWidth = Math.Max(340, reportPage.ClientSize.Width - 48);
                diagnosisGroup.Width = pageWidth;
                aiExplanationGroup.Width = pageWidth;
                aiExplanationGroup.Top = diagnosisGroup.Bottom + 18;
                diagnosisHeading.Width = Math.Max(160, diagnosisGroup.ClientSize.Width - 132);
            };

            footerLabel.Text = Localization.Get(language, "Footer") + " · v" + AppVersion.Current;
            aiStatusLabel.Text = Localization.Get(language, CurrentAiStatusKey());
            disconnectAiButton.Enabled = ChatGptPlanClient.IsConnected;
            ApplyLanguage();
            GlassMessageDialog.SetLanguage(language);
            LiquidGlassTheme.ApplyTree(this, startStopButton);
            GlassWindowEffects.Attach(this, false);
            Shown += delegate { GlassWindowEffects.ApplyDarkScrollbars(this); CheckForUpdatesOnStartup(); updateCheckTimer.Start(); systemPage.ShowPerformanceWidget(); };
            FormClosing += MainFormClosing;
            responsiveFontScaler = new ResponsiveFontScaleController(this);
            FormClosed += delegate { responsiveFontScaler.Dispose(); if (brandLogo.Image != null) brandLogo.Image.Dispose(); Application.RemoveMessageFilter(scrollWheelFilter); updateCheckTimer.Stop(); updateCheckTimer.Dispose(); };
            ShowMonitorView();
        }

        private void CheckForUpdatesOnStartup()
        {
            if (updateCheckStarted) return;
            updateCheckStarted = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateManifest update = null;
                try { update = AutoUpdater.CheckForUpdate(); }
                catch { }
                SafeBeginInvoke(delegate
                {
                    updateCheckStarted = false;
                    if (IsDisposed || update == null || updateInstallStarted) return;
                    pendingUpdate = update;
                    if (monitoring)
                    {
                        if (lastMonitoringNoticeVersion == null || lastMonitoringNoticeVersion != update.Version)
                        {
                            lastMonitoringNoticeVersion = update.Version;
                            GlassMessageDialog.Show(this, Localization.Get(language, "UpdateDuringMonitoring"), Localization.Get(language, "UpdateAvailableTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        return;
                    }
                    OfferPendingUpdate();
                });
            });
        }

        private void OfferPendingUpdate()
        {
            if (monitoring || updateInstallStarted || pendingUpdate == null) return;
            UpdateManifest update = pendingUpdate;
            pendingUpdate = null;
            if (lastPromptedUpdateVersion != null && lastPromptedUpdateVersion == update.Version) return;
            lastPromptedUpdateVersion = update.Version;
            OfferUpdate(update);
        }

        private void OfferUpdate(UpdateManifest update)
        {
            if (IsDisposed || update == null) return;
            if (monitoring)
            {
                pendingUpdate = update;
                GlassMessageDialog.Show(this, Localization.Get(language, "UpdateDuringMonitoring"), Localization.Get(language, "UpdateAvailableTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var offer = new UpdateOfferForm(language, update.Version))
                if (offer.ShowDialog(this) != DialogResult.Yes) return;
            if (updateInstallStarted) return;
            updateInstallStarted = true;
            startStopButton.Enabled = loadLatencyButton.Enabled = false;
            updateProgressVersion = update.Version;
            SetUpdateProgress(UpdateProgressStage.Downloading);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string staged = AutoUpdater.DownloadAndExtract(update, stage => SafeBeginInvoke(delegate
                    {
                        if (!IsDisposed && updateInstallStarted && updateProgressStage == UpdateProgressStage.Downloading)
                            SetUpdateProgress(stage);
                    }));
                    SafeBeginInvoke(delegate
                    {
                        if (IsDisposed) return;
                        try
                        {
                            AutoUpdater.StartApplyAndExit(staged, Process.GetCurrentProcess().Id, Application.ExecutablePath);
                            SetUpdateProgress(UpdateProgressStage.Restarting);
                            Close();
                        }
                        catch (Exception ex)
                        {
                            ShowUpdateFailure(update, ex);
                        }
                    });
                }
                catch (Exception ex)
                {
                    SafeBeginInvoke(delegate
                    {
                        if (IsDisposed) return;
                        ShowUpdateFailure(update, ex);
                    });
                }
            });
        }

        private void SetUpdateProgress(UpdateProgressStage stage)
        {
            updateProgressStage = stage;
            updateProgress.Render(language, updateProgressStage, updateProgressVersion);
        }

        private void ShowUpdateFailure(UpdateManifest update, Exception error)
        {
            updateInstallStarted = false;
            pendingUpdate = update;
            lastPromptedUpdateVersion = null;
            SetUpdateProgress(UpdateProgressStage.Hidden);
            startStopButton.Enabled = !awaitingInitialSample && !reportPreparing;
            loadLatencyButton.Enabled = !loadLatencyInProgress && !reportPreparing;
            GlassMessageDialog.Show(this, Localization.Format(language, "UpdateFailed", error.Message),
                Localization.Get(language, "UpdateFailureTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void LanguageChanged(object sender, EventArgs e)
        {
            if (deferLanguageChange) return;
            language = LanguageFromIndex(languageSelector.SelectedIndex);
            GlassMessageDialog.SetLanguage(language);
            ApplyLanguage();
        }

        private static AppLanguage LanguageFromIndex(int index)
        {
            AppLanguage[] languages = new[] { AppLanguage.English, AppLanguage.Romanian, AppLanguage.French, AppLanguage.Spanish, AppLanguage.Italian, AppLanguage.German, AppLanguage.Portuguese };
            return index >= 0 && index < languages.Length ? languages[index] : AppLanguage.English;
        }

        private static void PopulateLanguageOptions(GlassComboBox selector, AppLanguage displayLanguage)
        {
            selector.Items.Clear();
            selector.Items.Add(Localization.Get(displayLanguage, "English"));
            selector.Items.Add(Localization.Get(displayLanguage, "Romanian"));
            selector.Items.Add(Localization.Get(displayLanguage, "French"));
            selector.Items.Add(Localization.Get(displayLanguage, "Spanish"));
            selector.Items.Add(Localization.Get(displayLanguage, "Italian"));
            selector.Items.Add(Localization.Get(displayLanguage, "German"));
            selector.Items.Add(Localization.Get(displayLanguage, "Portuguese"));
        }

        private void RefreshLanguageSelector()
        {
            bool wasDeferred = deferLanguageChange;
            deferLanguageChange = true;
            try
            {
                PopulateLanguageOptions(languageSelector, language);
                languageSelector.SelectedIndex = (int)language;
            }
            finally { deferLanguageChange = wasDeferred; }
        }

        private void ApplyLanguage()
        {
            List<Sample> copy;
            lock (samplesGate) copy = new List<Sample>(samples);
            Sample latest = copy.Count == 0 ? null : copy[copy.Count - 1];

            Text = Localization.Get(language, "AppTitle") + " · v" + AppVersion.Current;
            headingLabel.Text = Localization.Get(language, "Heading");
            routePanel.SetSample(latest, language);
            headerSubtitle.Text = Localization.Get(language, "HeaderSubtitle");
            startStopButton.Text = Localization.Get(language, monitoring ? (awaitingInitialSample ? "StartingMonitoring" : "Stop") : (copy.Count > 0 ? "Restart" : "Start"));
            startStopButton.Enabled = !awaitingInitialSample && !updateInstallStarted && !reportPreparing;
            startStopButton.BackColor = monitoring && !awaitingInitialSample ? LiquidGlassTheme.Danger : LiquidGlassTheme.Sapphire;
            startStopButton.ForeColor = Color.FromArgb(9, 15, 24);
            openLogsButton.Text = Localization.Get(language, "OpenLogs");
            connectionHistoryButton.Text = Localization.Get(language, "HistoryOpen");
            copyReportButton.Text = Localization.Get(language, "CopyReport");
            routeTraceButton.Text = Localization.Get(language, "RouteTraceButton");
            loadLatencyButton.Text = Localization.Get(language, "LoadButton");
            loadLatencyButton.Enabled = !loadLatencyInProgress && !reportPreparing && !updateInstallStarted;
            aiButton.Text = Localization.Get(language, "ContinueChatGPT");
            aiSettingsButton.Text = Localization.Get(language, "AISettings");
            appSettingsButton.Text = Localization.Pair(language, "App settings", "Setări aplicație");
            disconnectAiButton.Text = Localization.Get(language, "DisconnectChatGPT");
            aiStatusLabel.Text = Localization.Get(language, aiSignInInProgress ? "AISigningIn" : aiDisconnectInProgress ? "AIDisconnecting" : aiAnalysisInProgress ? "AIAnalyzingStatus" : CurrentAiStatusKey());
            aiButton.Enabled = !aiSignInInProgress && !aiDisconnectInProgress;
            disconnectAiButton.Enabled = ChatGptPlanClient.IsConnected && !aiSignInInProgress && !aiDisconnectInProgress;
            updateProgress.Render(language, updateProgressStage, updateProgressVersion);
            if (routeTraceInProgress) statusLabel.Text = Localization.Get(language, "RouteTraceRunning");
            else if (reportPreparing) statusLabel.Text = Localization.Get(language, "Stopping");
            else if (reportReady) statusLabel.Text = Localization.Get(language, "SessionAnalyzed");
            else if (monitoring && latest != null) statusLabel.Text = ConnectivityLabel(latest.Connectivity, language);
            else statusLabel.Text = Localization.Get(language, monitoring ? "Running" : "Stopped");
            statusLabel.ForeColor = monitoring ? LiquidGlassTheme.Good : (reportReady ? LiquidGlassTheme.Sapphire : LiquidGlassTheme.Text);
            connectionGlow.Connected = monitoring && latest != null && (latest.Connectivity == "Connected" || latest.Connectivity == "Degraded");
            UpdateOverviewMonitoringPill();
            heroEyebrow.Text = Localization.Get(language, "ConnectionStatus");
            metricHeading.Text = Localization.Get(language, "MetricHeading");
            metricNote.Text = Localization.Get(language, "MetricProbeNote");
            activityTitle.Text = Localization.Get(language, "ActivityTitle");
            SetMetricTitle(wifiTitle, language == AppLanguage.Romanian ? "Wi-Fi" : "Wi-Fi");
            SetMetricTitle(signalTitle, Localization.Get(language, "MetricSignal"));
            SetMetricTitle(gatewayTitle, Localization.Get(language, "MetricGateway"));
            SetMetricTitle(internetTitle, language == AppLanguage.Romanian ? "Internet" : "Internet");
            SetMetricTitle(internetDetailTitle, Localization.Get(language, "MetricLatency"));
            SetMetricTitle(dnsTitle, language == AppLanguage.Romanian ? "DNS" : "DNS");
            SetMetricTitle(downloadTitle, Localization.Get(language, "MetricDownload"));
            SetMetricTitle(uploadTitle, Localization.Get(language, "MetricUpload"));
            viewTitle.Text = Localization.Pair(language, "WORKSPACE", "PAGINI");
            sidebarBrandTitle.Text = "Network & System\nMonitor";
            monitorViewButton.Text = "⌂   " + Localization.Get(language, "MonitorOverview");
            reportViewButton.Text = "◎   " + Localization.Get(language, "NetworkTab");
            speedTestViewButton.Text = "∿   " + Localization.Get(language, "LatencyTab");
            systemViewButton.Text = "▣   " + Localization.Get(language, "SystemTab");
            memoryViewButton.Text = Localization.Get(language, "MemoryTab");
            cleanupViewButton.Text = Localization.Get(language, "CleanupTab");
            settingsViewButton.Text = "⚙   " + Localization.Get(language, "SettingsTab");
            gameBoosterViewButton.Text = "🎮   " + Localization.Get(language, "GameBoosterTab");
            gameBoosterPage.Localize(language);
            settingsHeading.Text = Localization.Get(language, "SettingsHeading");
            settingsSubtitle.Text = Localization.Get(language, "SettingsSubtitle");
            settingsActionsTitle.Text = Localization.Get(language, "SettingsActionsTitle");
            RefreshLanguageSelector();
            memoryPage.Language = language;
            cleanupPage.Language = language;
            connectionHistoryPage.Language = language;
            reportEyebrow.Text = Localization.Get(language, "NetworkTab").ToUpperInvariant();
            reportIntro.Text = Localization.Get(language, "NetworkViewTitle");
            overviewSummary.Text = reportPreparing
                ? Localization.Get(language, "ReportPreparing")
                : reportReady
                    ? Localization.Format(language, "SessionReportReadySummary", copy.Count)
                    : monitoring && latest != null
                        ? NextStepSummary(latest, language)
                        : monitoring
                            ? Localization.Get(language, "MonitoringSummary")
                            : copy.Count > 0
                                ? Localization.Get(language, "SessionStoppedSummary")
                                : Localization.Get(language, "InitialMonitoringSummary");
            diagnosisHeading.Text = Localization.Pair(language, "EVIDENCE & NEXT STEPS", "DOVEZI ȘI PAȘI URMĂTORI");
            diagnosisCloseButton.Text = Localization.Get(language, "Close");
            footerLabel.Text = Localization.Get(language, "Footer") + " · v" + AppVersion.Current;
            latencyChart.Language = language;
            speedTestPage.Language = language;
            systemPage.Language = language;
            grid.Columns[0].HeaderText = Localization.Get(language, "Time");
            grid.Columns[1].HeaderText = Localization.Get(language, "GridWiFi");
            grid.Columns[2].HeaderText = Localization.Get(language, "GridSignal");
            grid.Columns[3].HeaderText = Localization.Get(language, "GridGateway");
            grid.Columns[4].HeaderText = Localization.Get(language, "GridInternet");
            grid.Columns[5].HeaderText = Localization.Get(language, "GridTargets");
            grid.Columns[6].HeaderText = Localization.Get(language, "GridDNS");
            grid.Columns[7].HeaderText = Localization.Get(language, "State");
            grid.Columns[8].HeaderText = Localization.Get(language, "Events");
            RebuildSampleGrid(copy);
            if (samples.Count == 0)
            {
                ResetMetrics();
                diagnosisBox.Text = Localization.Get(language, "InitialDiagnosis") + Environment.NewLine + Environment.NewLine + Localization.Get(language, "AIDataNotice");
            }
            else
            {
                UpdateMetricValues(copy[copy.Count - 1]);
                if (reportPreparing) diagnosisBox.Text = Localization.Get(language, "ReportPreparing");
                else if (reportReady) diagnosisBox.Text = BuildLocalizedLocalReport(copy);
                else if (!monitoring) diagnosisBox.Text = DiagnosticEngine.Analyze(copy, language) + Environment.NewLine + Environment.NewLine +
                    Localization.Get(language, "AIDataNotice");
            }
            aiExplanationCloseButton.Text = Localization.Get(language, "Close");
            UpdateAiExplanationPanel();
            Invalidate(true);
            if (IsHandleCreated) Update();
        }

        private void RebuildSampleGrid(IList<Sample> values)
        {
            if (grid == null) return;
            grid.SuspendLayout();
            try
            {
                grid.Rows.Clear();
                foreach (object[] row in FormatSampleGridRows(values, language))
                {
                    int rowIndex = grid.Rows.Add(row);
                    DataGridViewRow added = grid.Rows[rowIndex];
                    foreach (DataGridViewCell cell in added.Cells)
                        if (cell.Value != null) cell.ToolTipText = Convert.ToString(cell.Value, CultureInfo.CurrentCulture);
                }
            }
            finally { grid.ResumeLayout(); }
        }

        internal static List<object[]> FormatSampleGridRows(IList<Sample> values, AppLanguage language)
        {
            List<object[]> rows = new List<object[]>();
            if (values == null) return rows;
            int first = Math.Max(0, values.Count - 1000);
            for (int i = values.Count - 1; i >= first; i--) rows.Add(FormatSampleGridRow(values[i], language));
            return rows;
        }

        internal static object[] FormatSampleGridRow(Sample sample, AppLanguage language)
        {
            string gateway = FormatProbe(sample.GatewayLatencyMs, sample.GatewayPingStatus, language);
            string internet = FormatInternetProbe(sample, language);
            string signal = sample.WifiSignalPercent.HasValue
                ? sample.WifiSignalPercent.Value.ToString(CultureInfo.InvariantCulture) + "%"
                : Localization.Get(language, "NoValue");
            string noReply = Localization.Get(language, "IcmpNoReply");
            string[] events = (sample.Events ?? String.Empty).Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(delegate(string code) { return Localization.Event(language, code); }).ToArray();
            return new object[]
            {
                sample.Timestamp.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                Localization.Status(language, sample.WifiState),
                signal,
                gateway + " / " + noReply + Format(sample.GatewayLossPct) + "%",
                internet + " / IPv4 " + noReply + Format(sample.InternetLossPct) + "%",
                NetworkProbe.FormatInternetTargets(sample.InternetTargetResults, sample.Ipv6TargetResults, language),
                Localization.Status(language, sample.DnsStatus),
                Localization.Status(language, sample.Connectivity),
                String.Join("; ", events)
            };
        }

        private string BuildLocalizedReport(IList<Sample> values)
        {
            string report = BuildLocalizedLocalReport(values);
            if (reportAiAttempted)
            {
                if (reportAiFailed)
                    report += Environment.NewLine + Localization.Get(language, "AIFailedPrefix") +
                        (String.IsNullOrWhiteSpace(reportAiFailureDetails) ? String.Empty : Environment.NewLine + reportAiFailureDetails);
                else if (!String.IsNullOrWhiteSpace(reportAiExplanation))
                {
                    report += Environment.NewLine + Localization.Get(language, "AIExplanationHeader") + " (" + reportAiProvider + ")";
                    if (reportAiLanguage != language)
                        report += " " + Localization.Format(language, "AIExplanationLanguageNote", Localization.Get(reportAiLanguage, reportAiLanguage == AppLanguage.Romanian ? "Romanian" : "English"));
                    report += Environment.NewLine + reportAiExplanation;
                }
            }
            else report += Environment.NewLine + Localization.Get(language, "AIDataNotice");
            return report;
        }

        private string BuildLocalizedLocalReport(IList<Sample> values)
        {
            string report = DiagnosticEngine.Analyze(values, language);
            List<LoadLatencySessionMarker> markers;
            bool truncated;
            lock (samplesGate)
            {
                markers = new List<LoadLatencySessionMarker>(loadLatencyMarkers);
                truncated = sessionSamplesTruncated;
            }
            if (truncated)
                report += Environment.NewLine + Environment.NewLine + Localization.Pair(language,
                    "Only about the most recent 24 hours are included in this report; the complete CSV log remains available.",
                    "Raportul include doar ultimele 24 de ore; jurnalul CSV complet rămâne disponibil.");
            string loadTimeline = LoadLatencyTestPolicy.FormatTimeline(markers, language);
            if (!String.IsNullOrEmpty(loadTimeline)) report += Environment.NewLine + Environment.NewLine + loadTimeline;
            return report;
        }

        private void UpdateAiExplanationPanel()
        {
            bool visible = reportAiAttempted && !reportAiDismissed && reportReady;
            aiExplanationGroup.Visible = visible;
            if (!visible) return;
            aiExplanationCloseButton.Text = Localization.Get(language, "Close");
            aiExplanationHeading.Text = Localization.Get(language, "AIExplanationHeader") +
                (String.IsNullOrWhiteSpace(reportAiProvider) ? String.Empty : " · " + reportAiProvider);
            if (aiAnalysisInProgress)
                aiExplanationBox.Text = Localization.Get(language, "AIAnalyzingStatus");
            else if (reportAiFailed)
                aiExplanationBox.Text = Localization.Get(language, "AIFailedPrefix") +
                    (String.IsNullOrWhiteSpace(reportAiFailureDetails) ? String.Empty : Environment.NewLine + reportAiFailureDetails);
            else
            {
                string text = reportAiExplanation ?? String.Empty;
                if (!String.IsNullOrWhiteSpace(text) && reportAiLanguage != language)
                    text += Environment.NewLine + Environment.NewLine + Localization.Format(language, "AIExplanationLanguageNote", Localization.Get(reportAiLanguage, reportAiLanguage == AppLanguage.Romanian ? "Romanian" : "English"));
                aiExplanationBox.Text = text;
            }
        }

        private static GlassButton CreateToolbarButton(string text, int width)
        {
            return new GlassButton { Text = text, Size = new Size(width, 34), Margin = new Padding(0, 0, 8, 0), BackColor = LiquidGlassTheme.GlassInset, ForeColor = Color.FromArgb(255, 244, 246, 250), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), Cursor = Cursors.Hand };
        }

        internal static Image LoadEmbeddedBrandLogo()
        {
            using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("NetworkMonitorApp.BrandLogo.png"))
            {
                if (stream == null) throw new InvalidOperationException("The embedded application brand image is missing.");
                using (Image source = Image.FromStream(stream)) return new Bitmap(source);
            }
        }

        private static GlassButton CreatePrimaryButton(string text, int width, int height)
        {
            return new GlassButton { Text = text, Size = new Size(width, height), BackColor = LiquidGlassTheme.Sapphire, ForeColor = Color.FromArgb(9, 15, 24), Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold), Cursor = Cursors.Hand };
        }

        private static GlassButton CreateNavigationButton(string text)
        {
            return new GlassButton { Text = text, Size = new Size(102, 34), CornerRadius = 14, TextLeftAligned = true, BackColor = LiquidGlassTheme.NavigationInactive, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI", 10F), Cursor = Cursors.Hand };
        }

        private static Label AddDashboardMetric(TableLayoutPanel layout, int column, string title, out Label value)
        {
            Label unusedTitle;
            Label unusedValue;
            return AddDashboardMetric(layout, column, title, out value, null, out unusedValue, out unusedTitle);
        }

        private static Label AddDashboardMetric(TableLayoutPanel layout, int column, string title, out Label value, string secondaryTitle, out Label secondaryValue, out Label secondaryCaption)
        {
            Color[] accents = { LiquidGlassTheme.Good, LiquidGlassTheme.Sapphire, LiquidGlassTheme.ChartViolet, Color.FromArgb(117, 204, 255) };
            SoftSurfacePanel card = new SoftSurfacePanel { Dock = DockStyle.Fill, Margin = new Padding(6), CornerRadius = 20, Padding = new Padding(12, 8, 10, 7), FillTopColor = Color.FromArgb(255, 25, 39, 62), FillBottomColor = Color.FromArgb(255, 9, 15, 27), BorderColor = Color.FromArgb(125, 111, 143, 191), HighlightColor = Color.FromArgb(58, accents[column % accents.Length].R, accents[column % accents.Length].G, accents[column % accents.Length].B) };
            DashboardGlyph icon = new DashboardGlyph(column, accents[column % accents.Length]) { Location = new Point(12, 34), Size = new Size(40, 40) };
            card.Controls.Add(icon);
            Label caption = new Label { Text = title, Location = new Point(60, 12), Size = new Size(240, 17), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), ForeColor = LiquidGlassTheme.SecondaryText, AutoEllipsis = true };
            value = new Label { Text = "—", Location = new Point(60, 28), Size = new Size(240, 30), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 20F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, AutoEllipsis = true };
            card.Controls.Add(caption);
            card.Controls.Add(value);
            secondaryCaption = null;
            secondaryValue = null;
            if (!String.IsNullOrWhiteSpace(secondaryTitle))
            {
                secondaryCaption = new Label { Text = secondaryTitle, Location = new Point(60, 67), Size = new Size(240, 13), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 7.8F), ForeColor = LiquidGlassTheme.MutedText, AutoEllipsis = true };
                secondaryValue = new Label { Text = "—", Location = new Point(60, 78), Size = new Size(240, 16), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = LiquidGlassTheme.SecondaryText, AutoEllipsis = true };
                card.Controls.Add(secondaryCaption);
                card.Controls.Add(secondaryValue);
            }
            layout.Controls.Add(card, column, 0);
            Label primaryValue = value;
            Label subCaption = secondaryCaption;
            Label subValue = secondaryValue;
            card.Resize += delegate { int textWidth = Math.Max(42, card.ClientSize.Width - 78); caption.Width = textWidth; primaryValue.Width = textWidth; if (subCaption != null) { subCaption.Width = textWidth; subValue.Width = textWidth; } };
            return caption;
        }

        private static GraphicsPath BuildRoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static Label AddMetricCell(TableLayoutPanel layout, int column, int row, string title, out Label value)
        {
            SoftSurfacePanel card = new SoftSurfacePanel { Dock = DockStyle.Fill, Margin = new Padding(5), CornerRadius = 16, BorderColor = LiquidGlassTheme.Stroke, Padding = new Padding(11, 5, 8, 4) };
            Label caption = new Label { Text = title, Dock = DockStyle.Top, Height = 20, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.MutedText, AutoEllipsis = true };
            value = new Label { Text = "—", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, AutoEllipsis = true };
            card.Controls.Add(value);
            card.Controls.Add(caption);
            layout.Controls.Add(card, column, row);
            return caption;
        }

        private static void SetMetricTitle(Label label, string text)
        {
            if (label != null) label.Text = text;
        }

        private void ResetMetrics()
        {
            string noValue = Localization.Get(language, "NoValue");
            wifiLabel.Text = noValue;
            gatewayLabel.Text = noValue;
            internetLabel.Text = noValue;
            internetDetailLabel.Text = noValue;
            dnsLabel.Text = noValue;
            downloadLabel.Text = noValue;
            uploadLabel.Text = noValue;
            routePanel.SetSample(null, language);
        }

        private void UpdateMetricValues(Sample sample)
        {
            wifiLabel.Text = Localization.Status(language, sample.WifiState) + " · " + (sample.WifiSignalPercent.HasValue ? sample.WifiSignalPercent.Value.ToString(CultureInfo.InvariantCulture) + "%" : Localization.Get(language, "NoValue"));
            gatewayLabel.Text = FormatProbe(sample.GatewayLatencyMs, sample.GatewayPingStatus, language);
            internetLabel.Text = FormatInternetCardValue(sample, language);
            internetDetailLabel.Text = FormatInternetCardDetail(sample, language);
            Sample dnsSample = sample;
            if (sample.DnsStatus == "NotChecked")
            {
                lock (samplesGate)
                    dnsSample = samples.LastOrDefault(delegate(Sample item) { return item.DnsStatus != "NotChecked" && item.DnsStatus != "Unavailable"; }) ?? sample;
            }
            dnsLabel.Text = Localization.Status(language, dnsSample.DnsStatus);
            downloadLabel.Text = sample.DownloadMbps.HasValue ? Format(sample.DownloadMbps) + " Mbps" : Localization.Get(language, "NoValue");
            uploadLabel.Text = sample.UploadMbps.HasValue ? Format(sample.UploadMbps) + " Mbps" : Localization.Get(language, "NoValue");
            routePanel.SetSample(sample, language, dnsSample);
            gatewayLabel.ForeColor = sample.GatewayLatencyMs.HasValue ? LiquidGlassTheme.Text : LiquidGlassTheme.MutedText;
            internetLabel.ForeColor = NetworkProbe.CountExternalSuccesses(sample) > 0 || sample.HttpsStatus == "Success" ? LiquidGlassTheme.Good : LiquidGlassTheme.Danger;
            dnsLabel.ForeColor = dnsSample.DnsStatus == "AllFailed" ? LiquidGlassTheme.Danger : LiquidGlassTheme.Text;
        }

        private void ShowMonitorView()
        {
            ActivateWorkspacePage(monitorPage, true);
            SynchronizeMonitorView();
            StyleNavigationButton(monitorViewButton, true);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void SynchronizeMonitorView()
        {
            if (!monitorPage.Visible) return;
            List<Sample> snapshot;
            lock (samplesGate) snapshot = new List<Sample>(samples);
            if (snapshot.Count == 0) return;

            Sample latest = snapshot[snapshot.Count - 1];
            if (lastMonitorSampleRendered.HasValue && lastMonitorSampleRendered.Value == latest.Timestamp) return;

            UpdateMetricValues(latest);
            statusLabel.Text = ConnectivityLabel(latest.Connectivity, language);
            overviewSummary.Text = NextStepSummary(latest, language);
            RebuildSampleGrid(snapshot);
            latencyChart.SetSamples(snapshot);
            lastMonitorSampleRendered = latest.Timestamp;
        }

        private void ShowReportView()
        {
            ActivateWorkspacePage(reportPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, true);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowSpeedTestView()
        {
            ActivateWorkspacePage(speedTestPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, true);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowMemoryView()
        {
            ActivateWorkspacePage(memoryPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, true);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowCleanupView()
        {
            ActivateWorkspacePage(cleanupPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, true);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowSystemView()
        {
            ActivateWorkspacePage(systemPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
            StyleNavigationButton(systemViewButton, true);
        }

        private void ShowGameBoosterView()
        {
            ActivateWorkspacePage(gameBoosterPage, false);
            foreach (GlassButton button in new[] { monitorViewButton, reportViewButton, speedTestViewButton, systemViewButton, memoryViewButton, cleanupViewButton, settingsViewButton }) StyleNavigationButton(button, false);
            StyleNavigationButton(gameBoosterViewButton, true);
        }

        private void OnGameBoosterSessionChanged(bool active)
        {
            memoryPage.GameSessionActive = active;
            systemPage.GameBoosterActive = active;
        }

        private void ShowSettingsView()
        {
            ActivateWorkspacePage(settingsPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, true);
            StyleNavigationButton(systemViewButton, false);
        }

        private void ShowConnectionHistoryView()
        {
            ActivateWorkspacePage(connectionHistoryPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, true);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
            connectionHistoryPage.Reload();
        }

        private void ActivateWorkspacePage(Control page, bool showOverviewHeader)
        {
            activeWorkspacePage = WorkspacePageTransition.Activate(activeWorkspacePage, page, viewHost, overviewHeader, showOverviewHeader);
        }

        private static void StyleNavigationButton(GlassButton button, bool active)
        {
            button.BackColor = active ? LiquidGlassTheme.NavigationActive : LiquidGlassTheme.NavigationInactive;
            button.ForeColor = active ? Color.White : LiquidGlassTheme.SecondaryText;
        }

        private void UpdateOverviewMonitoringPill()
        {
            string key = monitoring ? (awaitingInitialSample ? "StartingMonitoring" : "Monitoring") : "StoppedShort";
            Color color = monitoring ? (awaitingInitialSample ? LiquidGlassTheme.Sapphire : LiquidGlassTheme.Good) : LiquidGlassTheme.SecondaryText;
            overviewMonitoringText.Text = Localization.Get(language, key);
            overviewMonitoringText.ForeColor = color;
            overviewMonitoringDot.Color = color;
            overviewMonitoringDot.Invalidate();
            overviewMonitoringPill.Invalidate();
        }

        private void StartStopClicked(object sender, EventArgs e)
        {
            if (loadLatencyInProgress) return;
            long now = Stopwatch.GetTimestamp();
            if (!MonitoringSessionPolicy.ShouldAcceptToggle(lastStartStopActionTicks, now, Stopwatch.Frequency, SystemInformation.DoubleClickTime)) return;
            lastStartStopActionTicks = now;
            if (!monitoring)
                StartMonitoring();
            else if (MonitoringSessionPolicy.CanStop(monitoring, !awaitingInitialSample))
                StopMonitoring();
        }

        private void LoadLatencyClicked(object sender, EventArgs e)
        {
            if (loadLatencyInProgress || reportPreparing || updateInstallStarted) return;

            loadLatencyInProgress = true;
            loadLatencyButton.Enabled = false;
            startStopButton.Enabled = false;
            copyReportButton.Enabled = false;
            routeTraceButton.Enabled = false;
            openLogsButton.Enabled = false;
            aiButton.Enabled = false;
            aiSettingsButton.Enabled = false;
            disconnectAiButton.Enabled = false;
            languageSelector.Enabled = false;
            monitorViewButton.Enabled = false;
            reportViewButton.Enabled = false;
            speedTestViewButton.Enabled = false;
            bool resumeMonitoring = monitoring && timer != null;
            bool sessionMarkerStarted = false;
            string outcome = "not-started";
            try
            {
                Func<Task<bool>> beforeStart = async delegate()
                {
                    if (!resumeMonitoring) return true;
                    if (timer != null) timer.Change(Timeout.Infinite, Timeout.Infinite);
                    statusLabel.Text = Localization.Get(language, "LoadPreparing");
                    int wait = 0;
                    while (Interlocked.CompareExchange(ref sampling, 0, 0) != 0 && wait < 30000)
                    {
                        await Task.Delay(100);
                        wait += 100;
                    }
                    if (Interlocked.CompareExchange(ref sampling, 0, 0) != 0 || IsDisposed) return false;
                    lock (samplesGate) loadLatencyMarkers.Add(new LoadLatencySessionMarker { Timestamp = DateTimeOffset.Now, Kind = "start", Outcome = "running" });
                    sessionMarkerStarted = true;
                    return true;
                };

                using (LoadLatencyTestDialog dialog = new LoadLatencyTestDialog(language, beforeStart))
                {
                    dialog.ShowDialog(this);
                    if (dialog.Result != null) outcome = dialog.Result.Outcome;
                }
            }
            catch
            {
                outcome = "unavailable";
                GlassMessageDialog.Show(this, Localization.Get(language, "LoadRuntimeUnavailable"), Localization.Get(language, "LoadTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            finally
            {
                if (resumeMonitoring && sessionMarkerStarted)
                {
                    lock (samplesGate) loadLatencyMarkers.Add(new LoadLatencySessionMarker { Timestamp = DateTimeOffset.Now, Kind = "end", Outcome = outcome });
                }
                if (resumeMonitoring && monitoring && timer != null) timer.Change(5000, 5000);
                loadLatencyInProgress = false;
                if (!IsDisposed)
                {
                    ApplyLanguage();
                    if (!monitoring) startStopButton.Enabled = !reportPreparing && !updateInstallStarted;
                    copyReportButton.Enabled = reportReady;
                    routeTraceButton.Enabled = !routeTraceInProgress;
                    loadLatencyButton.Enabled = !reportPreparing && !updateInstallStarted;
                    openLogsButton.Enabled = true;
                    aiSettingsButton.Enabled = true;
                    aiButton.Enabled = !aiSignInInProgress && !aiDisconnectInProgress;
                    disconnectAiButton.Enabled = ChatGptPlanClient.IsConnected && !aiSignInInProgress && !aiDisconnectInProgress;
                    languageSelector.Enabled = true;
                    monitorViewButton.Enabled = true;
                    reportViewButton.Enabled = true;
                    speedTestViewButton.Enabled = true;
                    if (monitoring) statusLabel.Text = Localization.Get(language, "Running");
                }
            }
        }

        private void AiButtonClicked(object sender, EventArgs e)
        {
            DialogResult consent = GlassMessageDialog.Show(this, Localization.Get(language, "AIConsentPrompt"),
                Localization.Get(language, "AIConsentTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (consent != DialogResult.Yes) return;
            aiSignInInProgress = true;
            aiButton.Enabled = false;
            disconnectAiButton.Enabled = false;
            aiStatusLabel.Text = Localization.Get(language, "AISigningIn");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string message = null;
                bool success = false;
                try { message = ChatGptPlanClient.Connect(); success = true; }
                catch (Exception exception) { message = exception.Message; }
                SafeBeginInvoke(delegate
                {
                    aiSignInInProgress = false;
                    aiButton.Enabled = true;
                    disconnectAiButton.Enabled = ChatGptPlanClient.IsConnected;
                    aiStatusLabel.Text = Localization.Get(language, CurrentAiStatusKey());
                    if (success) GlassMessageDialog.Show(this, Localization.Get(language, "AIConnectSuccess"), Localization.Get(language, "AIConnectedStatus"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else GlassMessageDialog.Show(this, Localization.Get(language, "AIConnectFailure"), Localization.Get(language, "AIUnavailable"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
            });
        }

        private void AiSettingsClicked(object sender, EventArgs e)
        {
            using (AiProviderSettingsForm dialog = new AiProviderSettingsForm(language))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    aiStatusLabel.Text = Localization.Get(language, CurrentAiStatusKey());
                }
            }
        }

        private string CurrentAiStatusKey()
        {
            if (AiProviderClient.IsConfigured) return "AIProviderReady";
            return ChatGptPlanClient.IsConnected ? "AIConnectedStatus" : "AINotConnectedStatus";
        }

        private void DisconnectAiClicked(object sender, EventArgs e)
        {
            aiDisconnectInProgress = true;
            aiButton.Enabled = false;
            disconnectAiButton.Enabled = false;
            aiStatusLabel.Text = Localization.Get(language, "AIDisconnecting");
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool disconnected = true;
                try { ChatGptPlanClient.Disconnect(); }
                catch { disconnected = false; }
                SafeBeginInvoke(delegate
                {
                    aiDisconnectInProgress = false;
                    aiButton.Enabled = true;
                    aiStatusLabel.Text = Localization.Get(language, CurrentAiStatusKey());
                    GlassMessageDialog.Show(this, Localization.Get(language, disconnected ? "AIDisconnectSuccess" : "AIRevocationNote"), Localization.Get(language, "DisconnectChatGPT"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            });
        }

        private void StartMonitoring()
        {
            DialogResult eventConsent = GlassMessageDialog.Show(this, Localization.Get(language, "CollectWindowsEventsPrompt"),
                Localization.Get(language, "AppTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            bool collectWindowsEvents = eventConsent == DialogResult.Yes;
            lock (samplesGate) { samples.Clear(); loadLatencyMarkers.Clear(); sessionSamplesTruncated = false; }
            lastMonitorSampleRendered = null;
            reportPreparing = false;
            reportReady = false;
            reportAiAttempted = false;
            reportAiFailed = false;
            reportAiExplanation = null;
            reportAiProvider = null;
            reportAiFailureDetails = null;
            reportAiDismissed = false;
            diagnosisGroup.Visible = true;
            grid.Rows.Clear();
            latencyChart.SetSamples(new List<Sample>());
            diagnosisBox.Clear();
            ResetMetrics();
            connectionAlertTracker.ResetEpisode();
            nextDnsCheck = DateTimeOffset.MinValue;
            monitoring = true;
            awaitingInitialSample = true;
            startStopButton.Enabled = false;
            startStopButton.Text = Localization.Get(language, "StartingMonitoring");
            startStopButton.BackColor = LiquidGlassTheme.Sapphire;
            statusLabel.ForeColor = LiquidGlassTheme.Good;
            statusLabel.Text = Localization.Get(language, "Running");
            overviewSummary.Text = Localization.Get(language, "ActiveMonitoringSummary");
            UpdateOverviewMonitoringPill();
            ShowMonitorView();
            WindowsNetworkEvents.BeginSession(DateTimeOffset.Now, collectWindowsEvents);
            WifiTelemetryReader.BeginSession();
            timer = new System.Threading.Timer(SampleTick, null, 0, 5000);
        }

        private void StopMonitoring()
        {
            monitoring = false;
            awaitingInitialSample = false;
            UpdateOverviewMonitoringPill();
            reportPreparing = true;
            reportReady = false;
            reportAiAttempted = false;
            reportAiFailed = false;
            reportAiExplanation = null;
            reportAiProvider = null;
            reportAiFailureDetails = null;
            reportAiDismissed = false;
            if (timer != null)
            {
                timer.Dispose();
                timer = null;
            }
            startStopButton.Enabled = false;
            statusLabel.Text = Localization.Get(language, "Stopping");
            statusLabel.ForeColor = LiquidGlassTheme.MutedText;
            overviewSummary.Text = Localization.Get(language, "ReportPreparing");

            // Show a local report from the samples already collected immediately. The current
            // network probe may still be finishing; its final sample is merged below.
            List<Sample> initialCopy;
            lock (samplesGate) initialCopy = new List<Sample>(samples);
            AppLanguage reportLanguage = language;
            DiagnosticEngine.Analyze(initialCopy, reportLanguage);
            reportPreparing = false;
            reportReady = true;
            reportAiAttempted = false;
            reportAiFailed = false;
            reportAiExplanation = null;
            reportAiProvider = null;
            aiAnalysisInProgress = false;
            ApplyLanguage();
            ShowReportView();
            startStopButton.Enabled = false;
            loadLatencyButton.Enabled = false;

            ThreadPool.QueueUserWorkItem(delegate
            {
                int wait = 0;
                while (Interlocked.CompareExchange(ref sampling, 0, 0) != 0 && wait < 12000)
                {
                    Thread.Sleep(100);
                    wait += 100;
                }

                List<Sample> copy;
                lock (samplesGate) copy = new List<Sample>(samples);
                string report = DiagnosticEngine.Analyze(copy, reportLanguage);
                AiProviderSettings alternativeProvider = AiProviderClient.Load();
                bool explainWithAlternative = alternativeProvider.Provider != AiProvider.None;
                bool explainWithChatGpt = !explainWithAlternative && ChatGptPlanClient.IsConnected;
                SafeBeginInvoke(delegate
                {
                    reportPreparing = false;
                    reportReady = true;
                    reportAiAttempted = explainWithAlternative || explainWithChatGpt;
                    reportAiFailed = false;
                    reportAiExplanation = null;
                    reportAiFailureDetails = null;
                    reportAiProvider = null;
                    aiAnalysisInProgress = explainWithAlternative || explainWithChatGpt;
                    if (copy.Count > 0) UpdateMetricValues(copy[copy.Count - 1]);
                    diagnosisBox.Text = BuildLocalizedLocalReport(copy);
                    ApplyLanguage();
                    ShowReportView();
                    startStopButton.Enabled = true;
                    loadLatencyButton.Enabled = true;
                });
                string explanation = null;
                string providerName = null;
                string failureDetails = null;
                bool explanationFailed = false;
                if (explainWithChatGpt || explainWithAlternative)
                {
                    SafeBeginInvoke(delegate { aiStatusLabel.Text = Localization.Get(language, "AIAnalyzingStatus"); });
                    try
                    {
                        explanation = explainWithChatGpt ? ChatGptPlanClient.Explain(copy, reportLanguage) : AiProviderClient.Explain(copy, reportLanguage);
                        providerName = explainWithChatGpt ? "ChatGPT" : alternativeProvider.Provider.ToString();
                        report += Environment.NewLine + Localization.Format(reportLanguage, "AIExplanationHeader") + " (" + providerName + ")" + Environment.NewLine + explanation;
                    }
                    catch (Exception error)
                    {
                        explanationFailed = true;
                        failureDetails = error.Message;
                        report += Environment.NewLine + Localization.Get(reportLanguage, "AIFailedPrefix") + Environment.NewLine + failureDetails;
                    }
                }
                else
                    report += Environment.NewLine + Localization.Get(reportLanguage, "AIDataNotice");
                SafeBeginInvoke(delegate
                {
                    reportPreparing = false;
                    reportReady = true;
                    reportAiAttempted = explainWithAlternative || explainWithChatGpt;
                    reportAiFailed = explanationFailed;
                    reportAiExplanation = explanation;
                    reportAiProvider = providerName;
                    reportAiFailureDetails = failureDetails;
                    reportAiLanguage = reportLanguage;
                    aiAnalysisInProgress = false;
                    startStopButton.Enabled = true;
                    copyReportButton.Enabled = true;
                    ShowReportView();
                    ApplyLanguage();
                    OfferPendingUpdate();
                });
            });
        }

        private void SampleTick(object state)
        {
            if (!monitoring || Interlocked.Exchange(ref sampling, 1) != 0) return;
            Sample sample = null;
            try
            {
                DateTimeOffset now = DateTimeOffset.Now;
                bool checkDns = now >= nextDnsCheck;
                if (checkDns) nextDnsCheck = now.AddSeconds(60);

                List<Sample> previous;
                lock (samplesGate)
                    previous = samples.Skip(Math.Max(0, samples.Count - NetworkProbe.LatencySpikeHistorySamples)).ToList();
                sample = NetworkProbe.Capture(previous, now, checkDns);
                AppendSessionSample(sample);
                CsvLogger.Write(sample);
            }
            catch
            {
                sample = new Sample();
                sample.Timestamp = DateTimeOffset.Now;
                sample.WifiState = "Unavailable";
                sample.GatewayPingStatus = "Unavailable";
                sample.InternetPingStatus = "Unavailable";
                sample.HttpsStatus = "Unavailable";
                sample.DnsStatus = "Unavailable";
                sample.Connectivity = "Degraded";
                sample.Events = "ProbeError";
                AppendSessionSample(sample);
                try { CsvLogger.Write(sample); } catch { }
            }
            finally
            {
                Interlocked.Exchange(ref sampling, 0);
            }

            if (sample != null && monitoring)
            {
                Sample captured = sample;
                SafeBeginInvoke(delegate { AddSampleToUi(captured); });
            }
        }

        private void AppendSessionSample(Sample sample)
        {
            lock (samplesGate)
            {
                samples.Add(sample);
                if (samples.Count > MaximumRetainedSessionSamples)
                {
                    int remove = Math.Min(SessionSamplePruneBatch, samples.Count);
                    samples.RemoveRange(0, remove);
                    sessionSamplesTruncated = true;
                }
            }
        }

        private void AddSampleToUi(Sample sample)
        {
            gameBoosterPage.ObserveNetwork(sample);
            if (awaitingInitialSample && monitoring)
            {
                awaitingInitialSample = false;
                startStopButton.Text = Localization.Get(language, "Stop");
                startStopButton.BackColor = LiquidGlassTheme.Danger;
                startStopButton.Enabled = true;
                UpdateOverviewMonitoringPill();
            }
            if (monitorPage.Visible)
            {
                UpdateMetricValues(sample);
                statusLabel.Text = ConnectivityLabel(sample.Connectivity, language);
                overviewSummary.Text = NextStepSummary(sample, language);
                grid.Rows.Insert(0, FormatSampleGridRow(sample, language));
                if (grid.Rows.Count > 1000) grid.Rows.RemoveAt(grid.Rows.Count - 1);
                List<Sample> chartSamples;
                lock (samplesGate) chartSamples = samples.Skip(Math.Max(0, samples.Count - 60)).ToList();
                latencyChart.SetSamples(chartSamples);
                lastMonitorSampleRendered = sample.Timestamp;
            }
            ConnectionAlertKind alert = connectionAlertTracker.Observe(sample.Connectivity, sample.Timestamp, connectionAlertsEnabled);
            if (alert == ConnectionAlertKind.OutageStarted)
                memoryPage.ShowConnectionAlert(Localization.Get(language, "ConnectionAlertOutageTitle"), Localization.Get(language, "ConnectionAlertOutageBody"));
            else if (alert == ConnectionAlertKind.Recovered)
                memoryPage.ShowConnectionAlert(Localization.Get(language, "ConnectionAlertRecoveredTitle"), Localization.Get(language, "ConnectionAlertRecoveredBody"));
        }

        private static string ConnectivityLabel(string connectivity, AppLanguage language)
        {
            bool ro = language == AppLanguage.Romanian;
            if (connectivity == "OutageSuspected") return ro ? "Conexiune întreruptă — verifică traseul" : "Connection interruption suspected";
            if (connectivity == "Degraded") return ro ? "Conexiune cu probleme" : "Connection needs attention";
            if (connectivity == "Partial") return ro ? "Răspuns parțial — verificările diferă" : "Partial reachability — checks disagree";
            return ro ? "Conexiune disponibilă" : "Connection available";
        }

        private static string NextStepSummary(Sample sample, AppLanguage language)
        {
            bool ro = language == AppLanguage.Romanian;
            string events = sample.Events ?? "";
            if (sample.Connectivity == "OutageSuspected")
                return ro ? "Nu au răspuns probele externe și HTTPS. Verifică dacă dispozitivele conectate la aceeași rețea au aceeași problemă." : "External targets and HTTPS did not respond. Check whether other devices on this network have the same issue.";
            if (sample.CaptivePortalSuspected)
                return ro ? "Răspunsurile HTTPS sugerează o redirecționare sau interceptare. Verifică autentificarea în rețea; indiciul nu confirmă un portal captiv." : "HTTPS responses suggest redirection or interception. Check network sign-in; this clue does not confirm a captive portal.";
            if (events.IndexOf("DNSFailure", StringComparison.Ordinal) >= 0)
                return ro ? "DNS nu a rezolvat toate numele de test. Dacă probele către IP răspund, verifică DNS-ul sau VPN-ul." : "DNS did not resolve every test name. If IP probes respond, check DNS or VPN settings.";
            if (sample.Connectivity == "Partial")
                return ro ? "Unele verificări răspund, altele nu. Lasă monitorul pornit pentru a vedea dacă diferența se repetă." : "Some checks respond and others do not. Keep monitoring to see whether the difference repeats.";
            if (sample.Connectivity == "Degraded")
                return ro ? "A apărut un indiciu de degradare. Păstrează monitorizarea până când problema se reproduce sau trece." : "A degradation clue was observed. Keep monitoring until the issue repeats or passes.";
            return ro ? "Probe independente către Internet au răspuns. Continuă monitorizarea dacă problema apare intermitent." : "Independent Internet checks responded. Keep monitoring if the issue is intermittent.";
        }

        private static string FormatProbe(double? latency, string status, AppLanguage language)
        {
            return latency.HasValue ? latency.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : Localization.Status(language, status);
        }

        internal static string FormatInternetCardValue(Sample sample, AppLanguage language)
        {
            if (sample.InternetTargetSucceeded.HasValue && sample.InternetTargetAttempted.HasValue)
                return sample.InternetTargetSucceeded.Value.ToString(CultureInfo.InvariantCulture) + "/" + sample.InternetTargetAttempted.Value.ToString(CultureInfo.InvariantCulture) + " " + Localization.Get(language, "MetricTargetsShort");
            if (sample.HttpsStatus == "Success") return Localization.Get(language, "Connected");
            return FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
        }

        internal static string FormatInternetCardDetail(Sample sample, AppLanguage language)
        {
            string median = FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
            int attempted = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status != "Unavailable"; });
            int succeeded = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; });
            string ipv6 = attempted == 0 ? "IPv6 " + Localization.Get(language, "NoValue") : "IPv6 " + succeeded.ToString(CultureInfo.InvariantCulture) + "/" + attempted.ToString(CultureInfo.InvariantCulture);
            return median + " · " + ipv6;
        }

        private static string FormatInternetProbe(Sample sample, AppLanguage language)
        {
            if (sample.InternetTargetSucceeded.HasValue && sample.InternetTargetAttempted.HasValue)
            {
                int ipv6Attempted = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status != "Unavailable"; });
                int ipv6Succeeded = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; });
                string median = Localization.Get(language, "Median");
                string noValue = Localization.Get(language, "NoValue");
                string v4 = sample.InternetTargetSucceeded.Value.ToString(CultureInfo.InvariantCulture) + "/" + sample.InternetTargetAttempted.Value.ToString(CultureInfo.InvariantCulture) +
                    " IPv4; " + median + " " + FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
                string v6 = ipv6Attempted == 0 ? "IPv6 " + noValue : "IPv6 " + ipv6Succeeded.ToString(CultureInfo.InvariantCulture) + "/" + ipv6Attempted.ToString(CultureInfo.InvariantCulture) +
                    "; " + median + " " + FormatProbe(sample.Ipv6LatencyMs, sample.Ipv6LatencyMs.HasValue ? "Success" : "Unavailable", language);
                return v4 + "; " + v6;
            }
            return FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
        }

        private static string Format(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "n/a";
        }

        private void OpenLogsClicked(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            if (!ShouldLaunchLogs(now, ref lastOpenLogsLaunchUtc)) return;
            try
            {
                Directory.CreateDirectory(CsvLogger.LogDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + CsvLogger.LogDirectory + "\"") { UseShellExecute = true });
            }
                    catch (Exception)
            {
                        GlassMessageDialog.Show(Localization.Get(language, "OpenLogsError"), Localization.Get(language, "AppTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        internal static bool ShouldLaunchLogs(DateTime nowUtc, ref DateTime lastLaunchUtc)
        {
            if ((nowUtc - lastLaunchUtc).TotalMilliseconds < 1200) return false;
            lastLaunchUtc = nowUtc;
            return true;
        }

        private void RouteTraceClicked(object sender, EventArgs e)
        {
            DialogResult confirmation = GlassMessageDialog.Show(this, Localization.Get(language, "RouteTraceConfirmPrompt"),
                Localization.Get(language, "RouteTraceConfirmTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (confirmation != DialogResult.Yes) return;
            routeTraceInProgress = true;
            routeTraceButton.Enabled = false;
            statusLabel.Text = Localization.Get(language, "RouteTraceRunning");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string result;
                try { result = RouteTrace.Run(language); }
                catch (Exception) { result = Localization.Get(language, "RouteTraceError"); }
                SafeBeginInvoke(delegate
                {
                    routeTraceInProgress = false;
                    routeTraceButton.Enabled = true;
                    ApplyLanguage();
                    ShowRouteTraceResult(result);
                });
            });
        }

        private void ShowRouteTraceResult(string result)
        {
            List<RouteTraceHop> hops = RouteTrace.ParseHops(result);
            string target = RouteTrace.SelectedTarget;
            string summary = RouteTrace.Summarize(hops, target, language);
            bool reachedTarget = hops.Count > 0 && hops[hops.Count - 1].Responded &&
                !String.IsNullOrWhiteSpace(hops[hops.Count - 1].Address) &&
                hops[hops.Count - 1].Address.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0;
            bool anyResponse = hops.Any(delegate(RouteTraceHop hop) { return hop.Responded; });
            using (Form dialog = new Form())
            {
                dialog.Text = Localization.Get(language, "RouteTraceDialogTitle") + " - " + target;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.None;
                dialog.Size = new Size(930, 660);
                dialog.MinimumSize = new Size(740, 520);
                dialog.BackColor = LiquidGlassTheme.Window;
                dialog.Font = new Font("Segoe UI", 9F);

                TableLayoutPanel layout = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    BackColor = LiquidGlassTheme.Window,
                    Padding = new Padding(12),
                    ColumnCount = 1,
                    RowCount = 5
                };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
                dialog.Controls.Add(layout);

                Panel titleBar = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Padding = new Padding(18, 8, 10, 4) };
                Label title = new Label
                {
                    Text = Localization.Get(language, "RouteTraceDialogTitle"),
                    Location = new Point(16, 6),
                    Size = new Size(610, 27),
                    Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold),
                    ForeColor = LiquidGlassTheme.Text,
                    AutoEllipsis = true
                };
                Label subtitle = new Label
                {
                    Text = Localization.Format(language, "RouteTraceSubtitle", target),
                    Location = new Point(18, 34),
                    Size = new Size(610, 19),
                    Font = new Font("Segoe UI", 8.5F),
                    ForeColor = LiquidGlassTheme.MutedText,
                    AutoEllipsis = true
                };
                GlassButton titleClose = new GlassButton
                {
                    Text = "×",
                    Size = new Size(38, 38),
                    Anchor = AnchorStyles.Top | AnchorStyles.Right,
                    BackColor = LiquidGlassTheme.GlassInset,
                    ForeColor = LiquidGlassTheme.Text,
                    Font = new Font("Segoe UI", 16F),
                    Cursor = Cursors.Hand
                };
                titleClose.Location = new Point(Math.Max(18, titleBar.ClientSize.Width - 52), 9);
                titleBar.Resize += delegate { titleClose.Location = new Point(Math.Max(18, titleBar.ClientSize.Width - 52), 9); };
                titleClose.Click += delegate { dialog.Close(); };
                titleBar.Controls.Add(title);
                titleBar.Controls.Add(subtitle);
                titleBar.Controls.Add(titleClose);
                titleBar.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                title.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                subtitle.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                layout.Controls.Add(titleBar, 0, 0);

                SoftSurfacePanel privacy = new SoftSurfacePanel
                {
                    Dock = DockStyle.Fill,
                    CornerRadius = 15,
                    BorderColor = LiquidGlassTheme.Stroke,
                    Padding = new Padding(16, 8, 16, 8),
                    Margin = new Padding(0, 5, 0, 4)
                };
                Label privacyText = new Label
                {
                    Dock = DockStyle.Fill,
                    Text = Localization.Get(language, "RouteTracePrivacyNote"),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    Font = new Font("Segoe UI", 9F),
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true
                };
                privacy.Controls.Add(privacyText);
                layout.Controls.Add(privacy, 0, 1);

                SoftSurfacePanel summaryCard = new SoftSurfacePanel
                {
                    Dock = DockStyle.Fill,
                    CornerRadius = 16,
                    BorderColor = LiquidGlassTheme.Stroke,
                    Padding = new Padding(15, 8, 15, 7),
                    Margin = new Padding(0, 3, 0, 4)
                };
                Label stateDot = new Label
                {
                    Text = "●",
                    Location = new Point(15, 20),
                    Size = new Size(20, 22),
                    Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                    ForeColor = reachedTarget ? LiquidGlassTheme.Good : (anyResponse ? LiquidGlassTheme.Warning : LiquidGlassTheme.MutedText),
                    TextAlign = ContentAlignment.MiddleCenter
                };
                Label summaryLabel = new Label
                {
                    Text = summary,
                    Location = new Point(42, 11),
                    Size = new Size(650, 27),
                    Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold),
                    ForeColor = LiquidGlassTheme.Text,
                    AutoEllipsis = true
                };
                Label hopCount = new Label
                {
                    Text = Localization.Get(language, "RouteTraceHopCount") + "  ·  " + hops.Count.ToString(CultureInfo.InvariantCulture),
                    Location = new Point(43, 38),
                    Size = new Size(420, 17),
                    Font = new Font("Segoe UI", 8F),
                    ForeColor = LiquidGlassTheme.MutedText,
                    AutoEllipsis = true
                };
                summaryCard.Controls.Add(stateDot);
                summaryCard.Controls.Add(summaryLabel);
                summaryCard.Controls.Add(hopCount);
                layout.Controls.Add(summaryCard, 0, 2);

                SoftSurfacePanel resultsCard = new SoftSurfacePanel
                {
                    Dock = DockStyle.Fill,
                    CornerRadius = 18,
                    BorderColor = LiquidGlassTheme.Stroke,
                    Padding = new Padding(10),
                    Margin = new Padding(0, 3, 0, 4)
                };
                DataGridView grid = new DataGridView
                {
                    Dock = DockStyle.Fill,
                    BorderStyle = BorderStyle.None,
                    BackgroundColor = LiquidGlassTheme.WindowRaised,
                    GridColor = Color.FromArgb(55, 74, 103),
                    RowHeadersVisible = false,
                    ColumnHeadersVisible = true,
                    EnableHeadersVisualStyles = false,
                    ColumnHeadersHeight = 38,
                    ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                    RowTemplate = { Height = 36 },
                    AllowUserToAddRows = false,
                    AllowUserToDeleteRows = false,
                    AllowUserToResizeRows = false,
                    AllowUserToResizeColumns = false,
                    ReadOnly = true,
                    MultiSelect = false,
                    SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                    AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
                    ScrollBars = ScrollBars.Vertical,
                    Font = new Font("Segoe UI", 9F),
                    CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                    ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                    DefaultCellStyle = new DataGridViewCellStyle
                    {
                        BackColor = LiquidGlassTheme.WindowRaised,
                        ForeColor = LiquidGlassTheme.Text,
                        SelectionBackColor = Color.FromArgb(255, 43, 51, 60),
                        SelectionForeColor = LiquidGlassTheme.Text,
                        Padding = new Padding(8, 2, 8, 2)
                    },
                    AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(255, 15, 22, 35), ForeColor = LiquidGlassTheme.Text, SelectionBackColor = Color.FromArgb(255, 43, 51, 60), SelectionForeColor = LiquidGlassTheme.Text }
                };
                grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(255, 17, 26, 42);
                grid.ColumnHeadersDefaultCellStyle.ForeColor = LiquidGlassTheme.SecondaryText;
                grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold);
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "hop", HeaderText = Localization.Get(language, "RouteTraceColumnHop"), Width = 62, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "probe1", HeaderText = Localization.Get(language, "RouteTraceColumnProbe1"), Width = 92, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "probe2", HeaderText = Localization.Get(language, "RouteTraceColumnProbe2"), Width = 92, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "probe3", HeaderText = Localization.Get(language, "RouteTraceColumnProbe3"), Width = 92, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "address", HeaderText = Localization.Get(language, "RouteTraceColumnAddress"), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 120, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "response", HeaderText = Localization.Get(language, "RouteTraceColumnResponse"), Width = 112, SortMode = DataGridViewColumnSortMode.NotSortable });
                foreach (RouteTraceHop hop in hops)
                {
                    int row = grid.Rows.Add(hop.Number.ToString(CultureInfo.InvariantCulture), hop.Probe1, hop.Probe2, hop.Probe3,
                        String.IsNullOrWhiteSpace(hop.Address) ? "—" : hop.Address,
                        Localization.Get(language, hop.Responded ? "RouteTraceResponded" : "RouteTraceNoReply"));
                    grid.Rows[row].Cells[5].Style.ForeColor = hop.Responded ? LiquidGlassTheme.Good : LiquidGlassTheme.Warning;
                    if (!hop.Responded) grid.Rows[row].DefaultCellStyle.ForeColor = LiquidGlassTheme.MutedText;
                }
                grid.ClearSelection();
                Label emptyState = new Label
                {
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = LiquidGlassTheme.WindowRaised,
                    Font = new Font("Segoe UI", 9.5F),
                    Padding = new Padding(24),
                    AutoEllipsis = true,
                    Text = Localization.Get(language, "RouteTraceSummaryUnavailable")
                };
                grid.Visible = hops.Count > 0;
                emptyState.Visible = hops.Count == 0;
                resultsCard.Controls.Add(grid);
                resultsCard.Controls.Add(emptyState);
                layout.Controls.Add(resultsCard, 0, 3);

                Panel footer = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
                Label localLabel = new Label
                {
                    Text = Localization.Get(language, "RouteTraceLocalFooter"),
                    Location = new Point(8, 18),
                    Size = new Size(590, 24),
                    ForeColor = LiquidGlassTheme.MutedText,
                    Font = new Font("Segoe UI", 8F),
                    AutoEllipsis = true
                };
                GlassButton close = new GlassButton
                {
                    Text = Localization.Get(language, "RouteTraceClose"),
                    Size = new Size(112, 38),
                    Anchor = AnchorStyles.Top | AnchorStyles.Right,
                    BackColor = LiquidGlassTheme.Sapphire,
                    ForeColor = Color.FromArgb(9, 15, 24),
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    DialogResult = DialogResult.OK
                };
                close.Location = new Point(Math.Max(8, footer.ClientSize.Width - close.Width - 6), 5);
                footer.Resize += delegate
                {
                    close.Location = new Point(Math.Max(8, footer.ClientSize.Width - close.Width - 6), 5);
                    localLabel.Width = Math.Max(80, close.Left - localLabel.Left - 14);
                };
                footer.Controls.Add(localLabel);
                footer.Controls.Add(close);
                layout.Controls.Add(footer, 0, 4);

                dialog.AcceptButton = close;
                dialog.CancelButton = close;
                GlassWindowEffects.Attach(dialog, true);
                dialog.ShowDialog(this);
            }
        }

        private void CopyReportClicked(object sender, EventArgs e)
        {
            if (String.IsNullOrWhiteSpace(diagnosisBox.Text)) return;
            bool ro = language == AppLanguage.Romanian;
            using (Form dialog = new Form())
            {
                dialog.Text = ro ? "Previzualizare raport" : "Report preview";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.Size = new Size(840, 660);
                dialog.MinimumSize = new Size(640, 480);
                dialog.BackColor = LiquidGlassTheme.Window;
                dialog.ForeColor = LiquidGlassTheme.Text;
                dialog.Font = new Font("Segoe UI", 9F);

                Label privacy = new Label
                {
                    Text = ro ? "Raportul rămâne pe acest PC până alegi Copiază sau Exportă. Identificatorii sunt ascunși implicit." : "The report stays on this PC until you choose Copy or Export. Identifiers are hidden by default.",
                    Dock = DockStyle.Top, Height = 42, Padding = new Padding(14, 12, 14, 4), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = LiquidGlassTheme.Window
                };
                CheckBox disclose = new CheckBox
                {
                    Text = ro ? "Include SSID și BSSID în raport" : "Include Wi-Fi SSID and BSSID in the report",
                    Dock = DockStyle.Top, Height = 34, Padding = new Padding(14, 3, 4, 3), ForeColor = LiquidGlassTheme.Text, BackColor = LiquidGlassTheme.Window
                };
                TextBox preview = new TextBox
                {
                    Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
                    WordWrap = false, BackColor = LiquidGlassTheme.Opaque(LiquidGlassTheme.GlassInset), ForeColor = LiquidGlassTheme.Text,
                    Font = new Font("Consolas", 9F), BorderStyle = BorderStyle.FixedSingle
                };
                Panel actions = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(12), BackColor = LiquidGlassTheme.Window };
                GlassButton cancel = CreateNavigationButton(ro ? "Închide" : "Close");
                GlassButton export = CreateNavigationButton(ro ? "Exportă…" : "Export…");
                GlassButton copy = CreatePrimaryButton(ro ? "Copiază" : "Copy", 112, 34);
                Label copyStatus = new Label { Location = new Point(12, 17), Size = new Size(240, 22), ForeColor = LiquidGlassTheme.MutedText, BackColor = LiquidGlassTheme.Window, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
                cancel.DialogResult = DialogResult.Cancel;
                cancel.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                export.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                copy.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                actions.Controls.Add(cancel); actions.Controls.Add(export); actions.Controls.Add(copy);
                Action refreshPreview = delegate
                {
                    List<Sample> session;
                    lock (samplesGate) session = new List<Sample>(samples);
                    preview.Text = ReportExportFormatter.BuildPreview(reportReady ? BuildLocalizedReport(session) : diagnosisBox.Text, session, disclose.Checked, language);
                };
                disclose.CheckedChanged += delegate { refreshPreview(); };
                refreshPreview();
                actions.Resize += delegate
                {
                    cancel.Location = new Point(actions.ClientSize.Width - cancel.Width, 8);
                    export.Location = new Point(cancel.Left - export.Width - 8, 8);
                    copy.Location = new Point(export.Left - copy.Width - 8, 8);
                    copyStatus.Width = Math.Max(0, copy.Left - copyStatus.Left - 12);
                };
                copy.Click += delegate
                {
                    try
                    {
                        Clipboard.SetText(preview.Text);
                        copyStatus.Text = ro ? "Raportul a fost copiat." : "Report copied.";
                        copyStatus.ForeColor = LiquidGlassTheme.Good;
                    }
                    catch (Exception ex)
                    {
                        copyStatus.Text = ex.Message;
                        copyStatus.ForeColor = LiquidGlassTheme.Danger;
                    }
                };
                export.Click += delegate
                {
                    using (SaveFileDialog save = new SaveFileDialog { Filter = "Text report (*.txt)|*.txt", DefaultExt = "txt", AddExtension = true, FileName = "network-diagnostic-report.txt", Title = ro ? "Exportă raportul" : "Export report" })
                    {
                        if (save.ShowDialog(dialog) != DialogResult.OK) return;
                        try { File.WriteAllText(save.FileName, preview.Text, new UTF8Encoding(true)); }
                        catch (Exception ex) { copyStatus.Text = ex.Message; copyStatus.ForeColor = LiquidGlassTheme.Danger; }
                    }
                };
                actions.Controls.Add(copyStatus);
                dialog.Controls.Add(preview); dialog.Controls.Add(actions); dialog.Controls.Add(disclose); dialog.Controls.Add(privacy);
                dialog.CancelButton = cancel;
                GlassWindowEffects.Attach(dialog, true);
                dialog.ShowDialog(this);
            }
        }

        private void MainFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!exitCleanupCompleted && IsAutomaticCleanupOnExitEnabled())
            {
                e.Cancel = true;
                if (exitCleanupInProgress) return;
                exitCleanupInProgress = true;
                monitoring = false;
                if (updateCheckTimer != null) updateCheckTimer.Stop();
                if (timer != null) { timer.Dispose(); timer = null; }
                ShowAutomaticCleanupBeforeExit();
                return;
            }
            monitoring = false;
            if (updateCheckTimer != null) updateCheckTimer.Stop();
            if (timer != null)
            {
                timer.Dispose();
                timer = null;
            }
        }

        private void ShowAutomaticCleanupBeforeExit()
        {
            Form progress = new Form
            {
                Text = Localization.Get(language, "AppTitle"), FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(520, 250),
                MinimizeBox = false, MaximizeBox = false, ControlBox = false, ShowIcon = false, ShowInTaskbar = false,
                BackColor = LiquidGlassTheme.Window, ForeColor = LiquidGlassTheme.Text,
                Font = new Font("Segoe UI", 9F), Padding = new Padding(0)
            };
            TableLayoutPanel shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty, Padding = Padding.Empty };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));

            Panel titleBar = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Padding = new Padding(18, 0, 8, 0), Margin = Padding.Empty };
            Label caption = new Label { Text = Localization.Get(language, "AppTitle"), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = LiquidGlassTheme.SecondaryText, BackColor = LiquidGlassTheme.WindowRaised, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), AutoEllipsis = true };
            GlassButton close = new GlassButton { Text = "×", Size = new Size(34, 30), Dock = DockStyle.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI", 15F), Cursor = Cursors.Hand, AccessibleName = Localization.Get(language, "Close") };
            titleBar.Controls.Add(caption);
            titleBar.Controls.Add(close);
            titleBar.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(progress); };
            caption.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(progress); };

            Panel body = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty };
            Panel accent = new Panel { BackColor = LiquidGlassTheme.Good, Location = new Point(0, 0), Size = new Size(3, 150), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left };
            Label eyebrow = new Label { Text = Localization.Pair(language, "SYSTEM TASK", "SARCINĂ DE SISTEM"), Location = new Point(24, 12), Size = new Size(450, 16), ForeColor = LiquidGlassTheme.Good, BackColor = LiquidGlassTheme.Window, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold) };
            Label heading = new Label { Text = GetExitCleanupText("title"), Location = new Point(24, 31), Size = new Size(460, 28), ForeColor = LiquidGlassTheme.Text, BackColor = LiquidGlassTheme.Window, Font = new Font("Segoe UI Semibold", 14F, FontStyle.Bold), AutoEllipsis = true };
            Label message = new Label { Text = GetExitCleanupText("working"), Location = new Point(25, 68), Size = new Size(470, 32), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = LiquidGlassTheme.Window, AutoEllipsis = true };
            PearlProgressTrack bar = new PearlProgressTrack { Location = new Point(25, 106), Size = new Size(470, 16), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            Label privacy = new Label { Text = GetExitCleanupText("privacy"), Location = new Point(25, 128), Size = new Size(470, 16), ForeColor = LiquidGlassTheme.MutedText, BackColor = LiquidGlassTheme.Window, Font = new Font("Segoe UI", 8F), AutoEllipsis = true };
            body.Controls.Add(accent);
            body.Controls.Add(eyebrow);
            body.Controls.Add(heading);
            body.Controls.Add(message);
            body.Controls.Add(bar);
            body.Controls.Add(privacy);

            Panel footer = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 9, 16, 9), BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            GlassButton cancel = new GlassButton { Text = GetExitCleanupText("cancel"), Size = new Size(112, 38), CornerRadius = 14, BackColor = LiquidGlassTheme.GlassInset, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            footer.Controls.Add(cancel);
            footer.Resize += delegate { cancel.Location = new Point(Math.Max(0, footer.ClientSize.Width - footer.Padding.Right - cancel.Width), (footer.ClientSize.Height - cancel.Height) / 2); };

            shell.Controls.Add(titleBar, 0, 0);
            shell.Controls.Add(body, 0, 1);
            shell.Controls.Add(footer, 0, 2);
            progress.Controls.Add(shell);
            accent.BringToFront();
            CancellationTokenSource cancellation = new CancellationTokenSource();
            bool workerFinished = false;
            cancel.AccessibleName = GetExitCleanupText("cancel");
            MethodInvoker requestCancellation = delegate
            {
                if (workerFinished || cancellation.IsCancellationRequested) return;
                cancel.Enabled = false;
                close.Enabled = false;
                message.Text = GetExitCleanupText("cancelling");
                cancellation.Cancel();
            };
            cancel.Click += delegate { requestCancellation(); };
            close.Click += delegate { requestCancellation(); };
            progress.FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (workerFinished) return;
                args.Cancel = true;
                requestCancellation();
            };
            progress.CancelButton = cancel;
            GlassWindowEffects.Attach(progress, true);

            Task.Run(delegate
            {
                try
                {
                    cleanupPage.CleanAutomaticOnExit(cancellation.Token, delegate(string phase)
                    {
                        if (progress.IsDisposed || !progress.IsHandleCreated) return;
                        string text = GetExitCleanupText(phase);
                        try { progress.BeginInvoke((MethodInvoker)delegate { if (!progress.IsDisposed) message.Text = text; }); }
                        catch (InvalidOperationException) { }
                    });
                }
                catch (OperationCanceledException) { }
                catch { }
            }).ContinueWith(delegate
            {
                if (IsDisposed || !IsHandleCreated) { cancellation.Dispose(); return; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        workerFinished = true;
                        exitCleanupCompleted = true;
                        cancellation.Dispose();
                        progress.Close();
                        BeginInvoke((MethodInvoker)Close);
                    });
                }
                catch { cancellation.Dispose(); }
            });
            progress.ShowDialog(this);
            progress.Dispose();
        }

        private string GetExitCleanupText(string key)
        {
            int index = key == "title" ? 0 : key == "working" ? 1 : key == "cancelling" ? 2 : key == "cancel" ? 3 : key == "user-temp" ? 4 : key == "browser-cache" ? 5 : key == "complete" ? 6 : key == "privacy" ? 7 : 3;
            string english = new[] { "Automatic cleanup on exit", "Cleaning eligible temporary files…", "Stopping safely…", "Cancel", "Cleaning user temporary files…", "Checking browser temporary cache…", "Cleanup finished.", "Only eligible temporary files are removed." }[index];
            string[] romanian = { "Curățare automată la închidere", "Se curăță fișierele temporare eligibile…", "Se oprește în siguranță…", "Anulează", "Se curăță fișierele temporare ale utilizatorului…", "Se verifică memoria cache temporară a browserului…", "Curățarea s-a încheiat.", "Sunt eliminate doar fișierele temporare eligibile." };
            string[] french = { "Nettoyage automatique à la fermeture", "Nettoyage des fichiers temporaires concernés…", "Arrêt en toute sécurité…", "Annuler", "Nettoyage des fichiers temporaires utilisateur…", "Vérification du cache temporaire du navigateur…", "Nettoyage terminé.", "Seuls les fichiers temporaires éligibles sont supprimés." };
            string[] spanish = { "Limpieza automática al cerrar", "Limpiando archivos temporales aplicables…", "Deteniendo de forma segura…", "Cancelar", "Limpiando archivos temporales del usuario…", "Comprobando la caché temporal del navegador…", "Limpieza completada.", "Solo se eliminan archivos temporales aptos." };
            string[] italian = { "Pulizia automatica alla chiusura", "Pulizia dei file temporanei idonei…", "Arresto sicuro in corso…", "Annulla", "Pulizia dei file temporanei utente…", "Verifica della cache temporanea del browser…", "Pulizia completata.", "Vengono rimossi solo i file temporanei idonei." };
            string[] german = { "Automatische Bereinigung beim Beenden", "Zulässige temporäre Dateien werden bereinigt…", "Sicheres Beenden…", "Abbrechen", "Benutzer-Temporärdateien werden bereinigt…", "Browser-Cache wird überprüft…", "Bereinigung abgeschlossen.", "Es werden nur geeignete temporäre Dateien entfernt." };
            string[] portuguese = { "Limpeza automática ao fechar", "Limpando ficheiros temporários elegíveis…", "A parar em segurança…", "Cancelar", "Limpando ficheiros temporários do utilizador…", "A verificar a cache temporária do navegador…", "Limpeza concluída.", "Só são removidos ficheiros temporários elegíveis." };
            if (language == AppLanguage.Romanian) return romanian[index];
            if (language == AppLanguage.French) return french[index];
            if (language == AppLanguage.Spanish) return spanish[index];
            if (language == AppLanguage.Italian) return italian[index];
            if (language == AppLanguage.German) return german[index];
            if (language == AppLanguage.Portuguese) return portuguese[index];
            return english;
        }

        private static void EnsureDefaultStartupSetting()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\NetworkSystemMonitor"))
                {
                    if (settings == null || Convert.ToInt32(settings.GetValue("StartupConfigured", 0), CultureInfo.InvariantCulture) != 0) return;
                    SetRunAtWindowsStartup(true);
                    settings.SetValue("StartupConfigured", 1, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        private static AppLanguage LoadPreferredLanguage()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor", false))
                {
                    string saved = settings == null ? null : settings.GetValue("Language") as string;
                    AppLanguage parsed;
                    if (Enum.TryParse<AppLanguage>(saved, true, out parsed) && Enum.IsDefined(typeof(AppLanguage), parsed)) return parsed;
                }
            }
            catch { }
            return AppLanguage.English;
        }

        private static void SavePreferredLanguage(AppLanguage selectedLanguage)
        {
            using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\NetworkSystemMonitor"))
            {
                if (settings == null) throw new InvalidOperationException("Could not open the current user's application settings.");
                settings.SetValue("Language", selectedLanguage.ToString(), RegistryValueKind.String);
            }
        }

        private static bool IsRunAtWindowsStartupEnabled()
        {
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    string command = run == null ? null : run.GetValue("NetworkSystemMonitor") as string;
                    return !String.IsNullOrWhiteSpace(command) && command.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        private static void SetRunAtWindowsStartup(bool enabled)
        {
            using (RegistryKey run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            {
                if (run == null) throw new InvalidOperationException("Could not open the current user's startup settings.");
                if (enabled) run.SetValue("NetworkSystemMonitor", "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
                else run.DeleteValue("NetworkSystemMonitor", false);
            }
        }

        private static bool IsAutomaticCleanupOnExitEnabled()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor", false))
                {
                    int value = settings == null ? 1 : Convert.ToInt32(settings.GetValue("AutoCleanupOnExit", 1), CultureInfo.InvariantCulture);
                    return AutomaticCleanupPolicy.ShouldRunOnExit(value);
                }
            }
            catch { return true; }
        }

        private static bool IsConnectionAlertsEnabled()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor", false))
                {
                    int value = settings == null ? 1 : Convert.ToInt32(settings.GetValue("ConnectionAlertsEnabled", 1), CultureInfo.InvariantCulture);
                    return value != 0;
                }
            }
            catch { return true; }
        }

        private void AppSettingsClicked(object sender, EventArgs e)
        {
            bool ro = language == AppLanguage.Romanian;
            using (Form dialog = new Form())
            {
                dialog.Name = "ApplicationSettingsDialog";
                dialog.Text = Localization.Get(language, "ApplicationSettings");
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.None;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.ClientSize = new Size(620, 535);
                dialog.Font = new Font("Segoe UI", 9F);
                dialog.BackColor = LiquidGlassTheme.Window;
                Panel titleBar = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = LiquidGlassTheme.WindowRaised };
                Panel accent = new Panel { Dock = DockStyle.Top, Height = 2, BackColor = LiquidGlassTheme.Good };
                Label title = new Label { Text = dialog.Text, Location = new Point(22, 1), Size = new Size(520, 50), ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 13F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
                title.MouseDown += delegate(object titleSender, MouseEventArgs dragEvent) { if (dragEvent.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                GlassButton close = new GlassButton { Text = "×", Size = new Size(36, 34), Location = new Point(570, 9), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 14F), DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Top | AnchorStyles.Right };
                titleBar.Controls.Add(title); titleBar.Controls.Add(close); dialog.Controls.Add(titleBar); dialog.Controls.Add(accent);

                SoftSurfacePanel preferences = new SoftSurfacePanel
                {
                    Name = "AppSettingsSurface",
                    Location = new Point(18, 68),
                    Size = new Size(584, 390),
                    CornerRadius = 22,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    Padding = new Padding(18)
                };
                dialog.Controls.Add(preferences);
                Label languageLabel = new Label
                {
                    Text = Localization.Get(language, "Language"),
                    Location = new Point(22, 15),
                    Size = new Size(520, 22),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(languageLabel);

                bool previousDeferred = deferLanguageChange;
                int previousLanguageIndex = languageSelector.SelectedIndex;
                deferLanguageChange = true;
                PopulateLanguageOptions(languageSelector, language);
                languageSelector.SelectedIndex = (int)language;
                languageSelector.Location = new Point(22, 42);
                languageSelector.Size = new Size(260, 36);
                languageSelector.BackColor = LiquidGlassTheme.Opaque(LiquidGlassTheme.GlassInset);
                languageSelector.ForeColor = LiquidGlassTheme.Text;
                languageSelector.Name = "ApplicationLanguageSelector";
                languageSelector.AccessibleName = Localization.Get(language, "Language");
                preferences.Controls.Add(languageSelector);

                Panel divider = new Panel { Location = new Point(22, 91), Size = new Size(540, 1), BackColor = LiquidGlassTheme.Stroke, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
                preferences.Controls.Add(divider);
                CheckBox startup = new CheckBox
                {
                    Text = Localization.Get(language, "StartWithWindows"),
                    Checked = IsRunAtWindowsStartupEnabled(),
                    AutoSize = false,
                    Location = new Point(22, 108),
                    Size = new Size(540, 30),
                    ForeColor = LiquidGlassTheme.Text,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(startup);
                CheckBox cleanupOnExit = new CheckBox
                {
                    Text = Localization.Get(language, "CleanTemporaryFilesOnExit"),
                    Checked = IsAutomaticCleanupOnExitEnabled(),
                    AutoSize = false,
                    Location = new Point(22, 150),
                    Size = new Size(540, 34),
                    ForeColor = LiquidGlassTheme.Text,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(cleanupOnExit);
                Label cleanupInfo = new Label
                {
                    Text = Localization.Get(language, "CleanTemporaryFilesOnExitDetails"),
                    Location = new Point(48, 184),
                    Size = new Size(506, 54),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = Color.Transparent,
                    AutoEllipsis = true
                };
                preferences.Controls.Add(cleanupInfo);
                CheckBox connectionAlerts = new CheckBox
                {
                    Text = Localization.Get(language, "ConnectionAlertsEnabled"),
                    Checked = IsConnectionAlertsEnabled(),
                    AutoSize = false,
                    Location = new Point(22, 245),
                    Size = new Size(540, 40),
                    ForeColor = LiquidGlassTheme.Text,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(connectionAlerts);
                Label connectionAlertsInfo = new Label
                {
                    Text = Localization.Get(language, "ConnectionAlertsDetails"),
                    Location = new Point(48, 287),
                    Size = new Size(506, 70),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = Color.Transparent,
                    AutoEllipsis = true
                };
                preferences.Controls.Add(connectionAlertsInfo);
                GlassButton save = new GlassButton { Text = Localization.Get(language, "Save"), Size = new Size(112, 38), Location = new Point(356, 477), BackColor = LiquidGlassTheme.Sapphire, ForeColor = Color.FromArgb(9, 15, 24), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), DialogResult = DialogResult.OK, Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
                GlassButton cancel = new GlassButton { Text = Localization.Get(language, "Cancel"), Size = new Size(112, 38), Location = new Point(480, 477), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 9F), DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
                dialog.Controls.Add(save);
                dialog.Controls.Add(cancel);
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;
                GlassWindowEffects.Attach(dialog, true);
                DialogResult result = DialogResult.Cancel;
                try { result = dialog.ShowDialog(this); }
                finally
                {
                    if (result != DialogResult.OK) languageSelector.SelectedIndex = previousLanguageIndex;
                    if (languageSelector.Parent == preferences) preferences.Controls.Remove(languageSelector);
                    deferLanguageChange = previousDeferred;
                }
                if (result == DialogResult.OK)
                {
                    try
                    {
                        SetRunAtWindowsStartup(startup.Checked);
                        using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\NetworkSystemMonitor"))
                        {
                            if (settings != null)
                            {
                                settings.SetValue("StartupConfigured", 1, RegistryValueKind.DWord);
                                settings.SetValue("AutoCleanupOnExit", cleanupOnExit.Checked ? 1 : 0, RegistryValueKind.DWord);
                                settings.SetValue("ConnectionAlertsEnabled", connectionAlerts.Checked ? 1 : 0, RegistryValueKind.DWord);
                            }
                        }
                        SavePreferredLanguage(LanguageFromIndex(languageSelector.SelectedIndex));
                        connectionAlertsEnabled = connectionAlerts.Checked;
                        connectionAlertTracker.ResetEpisode();
                        memoryPage.SetNetworkAlertsEnabled(connectionAlertsEnabled);
                        language = LanguageFromIndex(languageSelector.SelectedIndex);
                        GlassMessageDialog.SetLanguage(language);
                        ApplyLanguage();
                    }
                    catch (Exception ex)
                    {
                        GlassMessageDialog.Show(this, (ro ? "Nu am putut salva setările aplicației: " : "Could not save application settings: ") + ex.Message,
                            ro ? "Setări aplicație" : "Application settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void SafeBeginInvoke(MethodInvoker action)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(action);
            }
            catch { }
        }
    }

    internal static class MonitoringSessionPolicy
    {
        internal static bool CanStop(bool isMonitoring, bool initialSampleCaptured)
        {
            return isMonitoring && initialSampleCaptured;
        }

        internal static bool ShouldAcceptToggle(long previousActionTicks, long currentActionTicks, long frequency, int doubleClickMilliseconds)
        {
            if (previousActionTicks <= 0 || currentActionTicks < previousActionTicks || frequency <= 0) return true;
            double minimumInterval = frequency * Math.Max(0, doubleClickMilliseconds) / 1000.0;
            return currentActionTicks - previousActionTicks >= minimumInterval;
        }
    }

    internal enum ConnectionAlertKind { None, OutageStarted, Recovered }

    internal sealed class ConnectionAlertTracker
    {
        private static readonly TimeSpan MaximumSampleGap = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan OutageNotificationCooldown = TimeSpan.FromMinutes(5);
        private DateTimeOffset? previousSample;
        private DateTimeOffset? lastOutageNotification;
        private int outageStreak;
        private int recoveryStreak;
        private bool outageActive;
        private bool outageNotificationSent;

        internal ConnectionAlertKind Observe(string state, DateTimeOffset timestamp, bool enabled)
        {
            if (!enabled) { ResetEpisode(); lastOutageNotification = null; return ConnectionAlertKind.None; }
            if (previousSample.HasValue && (timestamp <= previousSample.Value || timestamp - previousSample.Value > MaximumSampleGap))
            {
                outageStreak = 0;
                recoveryStreak = 0;
            }
            previousSample = timestamp;
            if (String.Equals(state, "OutageSuspected", StringComparison.OrdinalIgnoreCase))
            {
                outageStreak++;
                recoveryStreak = 0;
                if (!outageActive && outageStreak >= 2)
                {
                    outageActive = true;
                    TimeSpan sinceLastAlert = lastOutageNotification.HasValue ? timestamp - lastOutageNotification.Value : OutageNotificationCooldown;
                    outageNotificationSent = !lastOutageNotification.HasValue || sinceLastAlert < TimeSpan.Zero || sinceLastAlert >= OutageNotificationCooldown;
                    if (outageNotificationSent)
                    {
                        lastOutageNotification = timestamp;
                        return ConnectionAlertKind.OutageStarted;
                    }
                }
                return ConnectionAlertKind.None;
            }
            outageStreak = 0;
            bool normal = String.Equals(state, "Connected", StringComparison.OrdinalIgnoreCase) || String.Equals(state, "OK", StringComparison.OrdinalIgnoreCase);
            if (!normal)
            {
                recoveryStreak = 0;
                return ConnectionAlertKind.None;
            }
            if (!outageActive) { recoveryStreak = 0; return ConnectionAlertKind.None; }
            recoveryStreak++;
            if (recoveryStreak < 2) return ConnectionAlertKind.None;
            bool notifyRecovery = outageNotificationSent;
            outageActive = false;
            outageNotificationSent = false;
            recoveryStreak = 0;
            return notifyRecovery ? ConnectionAlertKind.Recovered : ConnectionAlertKind.None;
        }

        internal void ResetEpisode()
        {
            previousSample = null;
            outageStreak = 0;
            recoveryStreak = 0;
            outageActive = false;
            outageNotificationSent = false;
        }
    }

    internal static class SelfTests
    {
        private static void VerifyInstalledGameDiscovery(List<string> results)
        {
            string root = Path.Combine(Path.GetTempPath(), "NSM-GameCatalog-Test-" + Guid.NewGuid().ToString("N"));
            string apps = Path.Combine(root, "steamapps");
            string game = Path.Combine(apps, "common", "Fixture Game");
            string executable = Path.Combine(game, "FixtureGame.exe");
            string gameInfo = Path.Combine(game, "game_info.xml");
            try
            {
                Directory.CreateDirectory(game);
                File.WriteAllBytes(executable, new byte[0]);
                string escapedRoot = root.Replace("\\", "\\\\");
                string library = "\"libraryfolders\" { \"0\" { \"path\" \"" + escapedRoot +
                    "\" \"apps\" { \"123\" \"456\" } } // comment\n \"1\" \"D:\\\\Games\" }";
                string[] paths = InstalledGameCatalog.SteamLibraryPaths(library).ToArray();
                InstalledGame steam = InstalledGameCatalog.ParseSteamGame(
                    "\"AppState\" { \"appid\" \"123\" \"name\" \"Fixture Game\" \"installdir\" \"Fixture Game\" }", apps);
                bool steamPass = paths.Length == 2 && paths.Contains(root, StringComparer.OrdinalIgnoreCase) &&
                    paths.Contains(@"D:\Games", StringComparer.OrdinalIgnoreCase) &&
                    steam != null && steam.Source == "Steam" && steam.Name == "Fixture Game" &&
                    steam.DirectoryPath == game && steam.Executable == null &&
                    InstalledGameCatalog.ParseSteamGame("\"AppState\" { \"installdir\" \"..\" }", apps) == null &&
                    !InstalledGameCatalog.SteamLibraryPaths("\"libraryfolders\" { \"0\" {").Any();
                results.Add((steamPass ? "PASS" : "FAIL") + " | Steam discovery | current and legacy library layouts, metadata, traversal and malformed input");

                var serializer = new JavaScriptSerializer();
                var epicData = new Dictionary<string, object>
                {
                    { "DisplayName", "Fixture Game" }, { "InstallLocation", game },
                    { "LaunchExecutable", "FixtureGame.exe" }, { "AppCategories", new[] { "games" } }
                };
                InstalledGame epic = InstalledGameCatalog.ParseEpicGame(serializer.Serialize(epicData));
                epicData["AppCategories"] = new[] { "addons" };
                bool epicPass = epic != null && epic.Source == "Epic" && epic.Executable == executable &&
                    InstalledGameCatalog.ParseEpicGame(serializer.Serialize(epicData)) == null;
                epicData["AppCategories"] = new[] { "games" };
                epicData["bIsIncompleteInstall"] = true;
                epicPass = epicPass && InstalledGameCatalog.ParseEpicGame(serializer.Serialize(epicData)) == null;
                results.Add((epicPass ? "PASS" : "FAIL") + " | Epic discovery | executable metadata, add-ons and incomplete installs");

                InstalledGame gog = InstalledGameCatalog.ParseGogGame("Fixture Game", game, executable);
                bool gogPass = gog != null && gog.Source == "GOG" && gog.Executable == executable &&
                    InstalledGameCatalog.ExecutableInDirectory(game, @"..\outside.exe") == null &&
                    InstalledGameCatalog.ExecutableInDirectory(game, game + " Other\\outside.exe") == null &&
                    InstalledGameCatalog.ExecutableInDirectory(game, @"\\host\share\other.exe") == null &&
                    !InstalledGameCatalog.IsGameExecutableCandidate(Path.Combine(game, "GameLaunchHelper.exe"), null);
                results.Add((gogPass ? "PASS" : "FAIL") + " | GOG discovery and executable boundaries | local game binaries stay in their installation and launch helpers are excluded");

                byte[] marker = new byte[] { 82, 71, 66, 88, 2, 0, 0, 0 }
                    .Concat(Encoding.Unicode.GetBytes("Custom\\XboxGames\0..\\Outside\0")).ToArray();
                string config = "<Game><ShellVisuals DefaultDisplayName=\"ms-resource:Name\"/><ExecutableList>" +
                    "<Executable Name=\"ignored.exe\" IsDevOnly=\"true\"/><Executable Name=\"FixtureGame.exe\" TargetDeviceFamily=\"PC\"/>" +
                    "</ExecutableList></Game>";
                InstalledGame xbox = InstalledGameCatalog.ParseXboxGame(config, game, "Fixture Xbox Game");
                bool xboxPass = InstalledGameCatalog.XboxFolderNames(marker).SequenceEqual(new[] { @"Custom\XboxGames" }) &&
                    xbox != null && xbox.Source == "Xbox" && xbox.Name == "Fixture Xbox Game" && xbox.Executable == executable;
                bool dtdRejected = false;
                try { InstalledGameCatalog.ParseXboxGame("<!DOCTYPE Game [<!ENTITY x SYSTEM 'file:///C:/test'>]><Game>&x;</Game>", game, "Fixture"); }
                catch (System.Xml.XmlException) { dtdRejected = true; }
                results.Add((xboxPass && dtdRejected ? "PASS" : "FAIL") + " | Xbox discovery | custom content roots, desktop executables and safe XML parsing");

                InstalledGame battle = InstalledGameCatalog.ParseBattleNetGame("Fixture Blizzard Game", game, "\"" + executable + "\",0",
                    "\"C:\\Battle.net\\Battle.net.exe\" --uid=fixture --uninstall");
                bool battlePass = battle != null && battle.Source == "Battle.net" && battle.Executable == executable &&
                    InstalledGameCatalog.ParseBattleNetGame("Battle.net", game, executable, @"C:\Battle.net\Battle.net.exe --uid=client") == null &&
                    InstalledGameCatalog.ParseBattleNetGame("Fixture", game, executable, @"C:\Other\Uninstall.exe --uid=fixture") == null;
                results.Add((battlePass ? "PASS" : "FAIL") + " | Battle.net discovery | reads only game installation records and rejects the launcher and unrelated uninstall commands");

                string wgc = "<protocol><application><games_manager><games><game><working_dir>" +
                    System.Security.SecurityElement.Escape(game) + "</working_dir></game></games></games_manager></application></protocol>";
                InstalledGame wargaming = InstalledGameCatalog.ParseWargamingGame("<protocol><game><id>WOT.EU</id></game></protocol>", game);
                bool wargamingPass = InstalledGameCatalog.WargamingLocations(wgc).SequenceEqual(new[] { game }) &&
                    wargaming != null && wargaming.Source == "Wargaming" && wargaming.Name == "World of Tanks";
                results.Add((wargamingPass ? "PASS" : "FAIL") + " | Wargaming discovery | reads registered game folders and product identity");

                File.WriteAllText(gameInfo, "<protocol><game><id>WOT.EU</id></game></protocol>");
                string legacyGame = Path.Combine(game, "WorldOfTanks.exe");
                string architectureGame = Path.Combine(game, @"win64\WorldOfTanks.exe");
                string anotherInstall = Path.Combine(apps, @"Another Game\win64\WorldOfTanks.exe");
                string[] variants = InstalledGameCatalog.ProfileExecutablePaths(legacyGame);
                bool profileMigration = variants.Length == 3 && GameBoosterPage.Matches(variants[0], architectureGame) &&
                    variants.Any(variant => GameBoosterPage.Matches(variant, legacyGame)) &&
                    !variants.Any(variant => GameBoosterPage.Matches(variant, anotherInstall)) &&
                    InstalledGameCatalog.ProfileExecutablePaths(anotherInstall).SequenceEqual(new[] { anotherInstall });
                File.WriteAllText(gameInfo, "<protocol><game><id>WOWS.EU</id></game></protocol>");
                profileMigration = profileMigration && InstalledGameCatalog.ProfileExecutablePaths(legacyGame).SequenceEqual(new[] { legacyGame });
                results.Add((profileMigration ? "PASS" : "FAIL") + " | legacy Wargaming profile resolution | accepts verified architecture variants from the same installation only");
            }
            catch (Exception ex)
            {
                results.Add("FAIL | installed game discovery fixtures | " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (File.Exists(executable)) File.Delete(executable);
                if (File.Exists(gameInfo)) File.Delete(gameInfo);
                foreach (string directory in new[] { game, Path.GetDirectoryName(game), apps, root })
                    if (Directory.Exists(directory)) Directory.Delete(directory);
            }
        }

        private static bool VerifyUpdateProgressStrip()
        {
            using (var strip = new UpdateProgressStrip())
            {
                var version = new Version(2, 3, 10);
                foreach (AppLanguage language in Enum.GetValues(typeof(AppLanguage)))
                    foreach (int width in new[] { 260, 440, 960 })
                    {
                        strip.Width = width;
                        var messages = new HashSet<string>();
                        foreach (UpdateProgressStage stage in new[] { UpdateProgressStage.Downloading, UpdateProgressStage.Verifying, UpdateProgressStage.Restarting })
                        {
                            strip.Render(language, stage, version);
                            if (!strip.Visible) return false;
                            Label[] labels = strip.Controls.OfType<Label>().OrderBy(label => label.Top).ToArray();
                            if (labels.Length != 2 || !labels[0].Text.Contains(version.ToString()) || !messages.Add(labels[1].Text)) return false;
                            if (labels.Any(label => label.AutoEllipsis || label.Height < label.GetPreferredSize(new Size(label.Width, 0)).Height)) return false;
                            if (labels[0].Bottom > labels[1].Top || strip.Controls.Cast<Control>().Any(child => !strip.ClientRectangle.Contains(child.Bounds)))
                                return false;
                        }
                        strip.Render(language, UpdateProgressStage.Hidden, version);
                        if (strip.Visible) return false;
                    }
                return true;
            }
        }

        private static bool VerifyGameBoosterLayout()
        {
            using (var page = new GameBoosterPage(false))
            {
                page.Localize(AppLanguage.Romanian);
                foreach (int width in new[] { 1175, 420, 325, 1175 })
                {
                    page.Size = new Size(width, 700);
                    page.PerformLayout();
                    var content = page.Controls["GameBoosterContent"];
                    content.PerformLayout();
                    if (content.Right > page.ClientSize.Width) return false;
                    foreach (string name in new[] { "GameBoosterProfiles", "GameBoosterSession", "GameBoosterBenchmark" })
                    {
                        Control card = content.Controls[name];
                        card.PerformLayout();
                        if (card.Right > content.ClientSize.Width - 19 || card.Width < 200) return false;
                        if (card.Controls.Cast<Control>().Any(child => child.Visible && (child.Right > card.ClientSize.Width || child.Bottom > card.ClientSize.Height)))
                            return false;
                    }
                    Control remove = content.Controls["GameBoosterProfiles"].Controls["RemoveGameProfile"];
                    if (remove.Width < 80 || remove.Top != (width < 430 ? 144 : 98)) return false;
                }
                return true;
            }
        }

        private static bool VerifyBenchmarkModeSelection()
        {
            using (var page = new GameBoosterPage(false))
            {
                var card = page.Controls["GameBoosterContent"].Controls["GameBoosterBenchmark"];
                var selector = (GlassComboBox)card.Controls["BenchmarkMode"];
                var comparison = (GlassButton)card.Controls["ShowGameComparison"];
                var measure = (GlassButton)card.Controls["MeasureCurrentGame"];
                page.Localize(AppLanguage.Romanian);
                if (selector.Visible || !measure.Visible || selector.SelectedIndex != (int)BenchmarkMode.Reference) return false;
                var active = typeof(GameBoosterPage).GetProperty("Active", BindingFlags.Instance | BindingFlags.NonPublic);
                active.GetSetMethod(true).Invoke(page, new object[] { true });
                var readConfiguration = typeof(GameBoosterPage).GetMethod("ReadBenchmarkConfiguration", BindingFlags.Instance | BindingFlags.NonPublic);
                object current = readConfiguration.Invoke(page, null);
                if (current == null || (BenchmarkMode)current.GetType().GetField("Mode", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(current) != BenchmarkMode.Current)
                    return false;
                active.GetSetMethod(true).Invoke(page, new object[] { false });
                if (PresentMonCapture.IsSupported) comparison.PerformClick();
                if (PresentMonCapture.IsSupported && !selector.Visible) return false;
                selector.SelectedIndex = (int)BenchmarkMode.PowerPlan;
                foreach (AppLanguage language in Enum.GetValues(typeof(AppLanguage)))
                {
                    page.Localize(language);
                    if (selector.Items.Count != 3 || selector.SelectedIndex != (int)BenchmarkMode.PowerPlan ||
                        selector.Items.Cast<string>().Distinct().Count() != 3 || String.IsNullOrWhiteSpace(selector.AccessibleName)) return false;
                }
                foreach (int width in new[] { 1175, 420, 325 })
                {
                    page.Size = new Size(width, 700);
                    page.PerformLayout();
                    if (card.Controls.Cast<Control>().Any(child => child.Visible && !card.ClientRectangle.Contains(child.Bounds))) return false;
                }
                if (PresentMonCapture.IsSupported)
                {
                    comparison.PerformClick();
                    if (selector.Visible || !measure.Visible) return false;
                }
            }

            foreach (BenchmarkMode mode in Enum.GetValues(typeof(BenchmarkMode)))
                foreach (BenchmarkMode boost in new[] { BenchmarkMode.Priority, BenchmarkMode.PowerPlan })
                    foreach (bool saved in new[] { false, true })
                        if (GameBoosterPage.IsBoostRequested(null, boost, saved) != saved ||
                            GameBoosterPage.IsBoostRequested(mode, boost, saved) != (mode == boost)) return false;
            return true;
        }

        private static bool VerifyGlassComboPopupBounds()
        {
            // The profile selector in the reported layout exceeded the window by hundreds of pixels.
            Rectangle owner = new Rectangle(34, 37, 1480, 941);
            Rectangle oversized = new Rectangle(343, 194, 1820, 28);
            Rectangle below = GlassWindowEffects.FitComboPopup(oversized, owner, 26);
            if (below != new Rectangle(343, 222, 1171, 26) || !owner.Contains(below)) return false;

            Rectangle secondaryMonitor = new Rectangle(-1130, 100, 800, 700);
            Rectangle lowSelector = new Rectangle(-1100, 760, 420, 32);
            Rectangle above = GlassWindowEffects.FitComboPopup(lowSelector, secondaryMonitor, 148);
            if (above != new Rectangle(-1100, 612, 420, 148) || !secondaryMonitor.Contains(above)) return false;

            Rectangle smallOwner = new Rectangle(100, 100, 230, 94);
            Rectangle clipped = GlassWindowEffects.FitComboPopup(new Rectangle(90, 125, 250, 28), smallOwner, 160);
            return clipped == new Rectangle(100, 153, 230, 41) && smallOwner.Contains(clipped) &&
                GlassWindowEffects.FitComboPopup(new Rectangle(400, 400, 80, 20), smallOwner, 60).IsEmpty &&
                GlassWindowEffects.FitComboPopup(smallOwner, smallOwner, 30).IsEmpty;
        }

        private static bool VerifyWidgetGameBoosterIndicator()
        {
            foreach (bool batteryAvailable in new[] { false, true })
            {
                int width = batteryAvailable ? PerformanceWidgetForm.CompactWidth : PerformanceWidgetForm.CompactWidthWithoutBattery;
                using (var widget = new CompactPerformanceWidgetSurface { Size = new Size(width, 58) })
                using (var idle = new Bitmap(width, 58))
                using (var active = new Bitmap(width, 58))
                {
                    if (batteryAvailable) widget.SetBattery(100);
                    Rectangle indicator = widget.GameBoosterIndicatorBounds();
                    Point indicatorPoint = new Point(indicator.Right - 1, indicator.Height / 2);
                    if (indicator.Width != CompactPerformanceWidgetSurface.GameBoosterIndicatorWidth ||
                        widget.IsOptimizeButton(indicatorPoint) || widget.IsCloseButton(indicatorPoint) ||
                        !widget.IsOptimizeButton(new Point(indicator.Right, indicator.Height / 2))) return false;
                    widget.DrawToBitmap(idle, widget.ClientRectangle);
                    widget.SetGameBoosterActive(true);
                    widget.DrawToBitmap(active, widget.ClientRectangle);
                    int newGreenPixels = 0;
                    for (int x = indicator.Left; x < indicator.Right; x++)
                    {
                        for (int y = indicator.Top; y < indicator.Bottom; y++)
                        {
                            Color on = active.GetPixel(x, y), off = idle.GetPixel(x, y);
                            if (on.G > 150 && on.G - Math.Max(on.R, on.B) > 30 && off.G < on.G) newGreenPixels++;
                        }
                    }
                    if (!widget.GameBoosterActive || newGreenPixels < 10) return false;
                    widget.SetGameBoosterActive(false);
                    if (widget.GameBoosterActive) return false;
                }
            }
            foreach (AppLanguage language in Enum.GetValues(typeof(AppLanguage)))
            {
                string activeLabel = Localization.Get(language, "WidgetGameBoosterActive");
                string inactiveLabel = Localization.Get(language, "WidgetGameBoosterInactive");
                if (String.IsNullOrWhiteSpace(activeLabel) || activeLabel == inactiveLabel ||
                    activeLabel == "WidgetGameBoosterActive" || inactiveLabel == "WidgetGameBoosterInactive") return false;
            }
            return true;
        }

        private static GameBenchmarkRun[] MakeBenchmarkRuns(BenchmarkMode mode, params double[] metrics)
        {
            var runs = new GameBenchmarkRun[metrics.Length / 2];
            for (int i = 0; i < runs.Length; i++)
                runs[i] = new GameBenchmarkRun { Mode = mode, Context = "sample", Fps = metrics[i * 2], P99 = metrics[i * 2 + 1] };
            return runs;
        }

        private static string VerifyGamePriorityRoundTrip()
        {
            using (Process self = Process.GetCurrentProcess())
            using (var handle = GameBoosterPage.ProcessPath.OpenForPriority(self.Id))
            {
                if (handle.IsInvalid || !GameBoosterPage.Matches(self.MainModule.FileName, GameBoosterPage.ProcessPath.Read(handle)))
                    return "FAIL";
                ProcessPriorityClass original = GameBoosterPage.ProcessPath.GetPriorityClass(handle);
                if (original == 0) return "FAIL";
                if (!GameBoosterPage.CanPromotePriority(original)) return "SKIP";
                if (!GameBoosterPage.ProcessPath.SetPriorityClass(handle, ProcessPriorityClass.AboveNormal)) return "FAIL";
                bool raised;
                bool restored;
                try
                {
                    raised = GameBoosterPage.ProcessPath.GetPriorityClass(handle) == ProcessPriorityClass.AboveNormal;
                }
                finally
                {
                    restored = GameBoosterPage.ProcessPath.SetPriorityClass(handle, original);
                }
                return raised && restored && GameBoosterPage.ProcessPath.GetPriorityClass(handle) == original ? "PASS" : "FAIL";
            }
        }

        public static int Run(string outputPath)
        {
            List<string> results = new List<string>();
            bool blocked = TemporaryCleanupPage.MayBeRunning(new[] { "test" }, name => { throw new UnauthorizedAccessException(); });
            results.Add((blocked ? "PASS" : "FAIL") + " | cleanup preserves files when process state is unknown");
            using (Process current = Process.GetCurrentProcess())
            {
                long ticks = current.StartTime.ToUniversalTime().Ticks;
                bool identity = MemoryManagementPage.MatchesCreationTime(current.Handle, ticks) && !MemoryManagementPage.MatchesCreationTime(current.Handle, ticks + 1);
                results.Add((identity ? "PASS" : "FAIL") + " | RAM trim verifies identity on the actual process handle");
            }
            using (Process self = Process.GetCurrentProcess())
            {
                string executable = GameBoosterPage.ProcessPath.Read(self.Id);
                var paths = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
                var detected = GameBoosterPage.ScanGames(new[] { executable }, paths, 0, null);
                var tracked = GameBoosterPage.ScanGames(new[] { executable }, paths, detected.ProcessId, detected.Executable);
                string unrelated = Path.Combine(Path.GetTempPath(), Path.GetFileName(executable));
                var rejected = GameBoosterPage.ScanGames(new[] { unrelated }, paths, 0, null);
                bool valid = detected.ProcessId == self.Id && tracked.ProcessId == self.Id && rejected.ProcessId == 0;
                results.Add((valid ? "PASS" : "FAIL") + " | game detection, active session and same-name path rejection");
            }
            bool confirmLanguages = Enum.GetValues(typeof(AppLanguage)).Cast<AppLanguage>().All(lang =>
                lang == AppLanguage.English || Localization.Pair(lang, "Confirm force stop", "Confirmă oprirea forțată") != "Confirm force stop");
            results.Add((confirmLanguages ? "PASS" : "FAIL") + " | force stop confirmation available in seven languages");
            bool upgrade = AutoUpdater.IsUpgrade(new Version("2.3.15.0"), new Version("2.3.16")) &&
                !AutoUpdater.IsUpgrade(new Version("2.3.15"), new Version("2.3.15.0")) &&
                !AutoUpdater.IsUpgrade(new Version("2.3.16"), new Version("2.3.15"));
            results.Add((upgrade ? "PASS" : "FAIL") + " | updater compares installed and staged product versions");
            string fixture = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "NetworkMonitor-update-test-" + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string target = Path.Combine(fixture, "old"), staged = Path.Combine(fixture, "next");
                File.WriteAllText(target, "old"); File.WriteAllText(staged, "next");
                try { AutoUpdater.ReplaceAndRestart(target, staged, exe => { throw new IOException("test"); }); } catch (IOException) { }
                bool restored = File.ReadAllText(target) == "old";
                bool launched = false;
                AutoUpdater.ReplaceAndRestart(target, staged, exe => launched = File.ReadAllText(exe) == "next");
                results.Add((restored && launched ? "PASS" : "FAIL") + " | staged replacement and rollback in an isolated folder");
            }
            finally { Directory.Delete(fixture, true); }
            using (StringReader oversized = new StringReader(new string('x', 500)))
            {
                bool limited = !NetworkProbe.MatchesConnectTest(oversized) && oversized.Peek() == 'x' &&
                    NetworkProbe.MatchesConnectTest(new StringReader("Microsoft Connect Test\r\n"));
                results.Add((limited ? "PASS" : "FAIL") + " | connectivity probe reads a bounded response");
            }
            string diskFixture = Path.Combine(Path.GetTempPath(), "NSM-DiskTest-" + Guid.NewGuid().ToString("N"));
            string cache = Path.Combine(diskFixture, "stremio-cache");
            string video = Path.Combine(cache, "chunk");
            string keep = Path.Combine(diskFixture, "keep.txt");
            Directory.CreateDirectory(cache);
            try
            {
                File.WriteAllBytes(video, new byte[512]);
                File.WriteAllBytes(keep, new byte[16]);
                string copyDir = Path.Combine(diskFixture, "second");
                string copy = Path.Combine(copyDir, "chunk");
                Directory.CreateDirectory(copyDir);
                bool ranked;
                try
                {
                    File.Copy(video, copy);
                    var inventory = new DuplicateInventory();
                    inventory.Read(diskFixture, CancellationToken.None, null);
                    results.Add((inventory.FilesHashed == 2 ? "PASS" : "FAIL") + " | duplicate scan skips payload with unique length");
                    ranked = inventory.Groups.Count == 2 && inventory.Groups.All(g => g.Count == 2 && g[0].Bytes == 512);
                    var changed = new byte[512];
                    changed[0] = 1;
                    File.WriteAllBytes(copy, changed);
                    var different = new DuplicateInventory();
                    different.Read(diskFixture, CancellationToken.None, null);
                    ranked &= different.Groups.Count == 0;
                }
                finally { File.Delete(copy); Directory.Delete(copyDir); }
                var entry = new CleanupFileCandidate { Root = cache, Path = keep, Length = 16, LastWriteUtc = File.GetLastWriteTimeUtc(keep), CutoffUtc = DateTime.UtcNow.AddMinutes(1) };
                bool outsideKept = !TemporaryCleanupPage.DeleteReviewedFile(entry);
                entry.Path = video;
                entry.LastWriteUtc = File.GetLastWriteTimeUtc(video);
                bool changedKept = !TemporaryCleanupPage.DeleteReviewedFile(entry);
                entry.Length = 512;
                bool deleted = TemporaryCleanupPage.DeleteReviewedFile(entry);
                results.Add((ranked && outsideKept && changedKept && deleted && File.Exists(keep) && !File.Exists(video) &&
                    !AutomaticCleanupPolicy.IsCategoryEligible("stremio-cache", false) ? "PASS" : "FAIL") + " | duplicate files, complete folder contents and reviewed manual cache cleanup");
            }
            finally { File.Delete(video); File.Delete(keep); Directory.Delete(cache); Directory.Delete(diskFixture); }
            string discoveryFixture = Path.Combine(Path.GetTempPath(), "NSM-Discovery-" + Guid.NewGuid().ToString("N"));
            string mockLocal = Path.Combine(discoveryFixture, "Profil Élodie", "Local");
            string redirected = Path.Combine(discoveryFixture, "Redirected", "Tmp");
            string firefoxCache = Path.Combine(mockLocal, "Mozilla", "Firefox", "Profiles", "random.default", "cache2");
            string shaderCache = Path.Combine(mockLocal, "D3DSCache");
            try
            {
                foreach (string directory in new[] { redirected, firefoxCache, shaderCache })
                {
                    Directory.CreateDirectory(directory);
                    string file = Path.Combine(directory, "old-cache");
                    File.WriteAllText(file, "cache");
                    File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-10));
                }
                File.WriteAllText(Path.Combine(redirected, "recent"), "keep");
                string root = Path.GetPathRoot(discoveryFixture);
                bool appFilesPreserved = true;
                foreach (string appFolder in new[] { "xlog_logitech", "LGHUB", "DiscordPTB" })
                {
                    string appDir = Directory.CreateDirectory(Path.Combine(redirected, appFolder)).FullName;
                    string appFile = Path.Combine(appDir, "settings.db");
                    File.WriteAllText(appFile, "fixture");
                    File.SetLastWriteTimeUtc(appFile, DateTime.UtcNow.AddDays(-10));
                    var reviewed = new CleanupFileCandidate { Path = appFile, Root = redirected, Length = 7,
                        LastWriteUtc = File.GetLastWriteTimeUtc(appFile), CutoffUtc = DateTime.UtcNow.AddDays(-1) };
                    appFilesPreserved &= !TemporaryCleanupPage.DeleteReviewedFile(reviewed) && File.Exists(appFile);
                }
                results.Add((appFilesPreserved ? "PASS" : "FAIL") + " | Logitech and Discord data protected even inside redirected TEMP");
                string unknownRoot = Directory.CreateDirectory(Path.Combine(mockLocal, "Temp", "UnlistedApp", "profile")).FullName;
                string unknownFile = Path.Combine(unknownRoot, "preferences.tmp");
                File.WriteAllText(unknownFile, "keep preferences");
                File.SetLastWriteTimeUtc(unknownFile, DateTime.UtcNow.AddYears(-1));
                var detected = TemporaryCleanupPage.FindDiskCandidates(root, mockLocal, false, false, CancellationToken.None, null);
                var closed = detected.Select(c => c.Id).OrderBy(id => id).SequenceEqual(new[] { "browser-cache", "directx" }) &&
                    detected.All(c => c.Files.Count == 1 && c.Files[0].Length == 5);
                results.Add((detected.All(c => c.Files.All(f => f.Path != unknownFile)) && File.Exists(unknownFile) &&
                    !AutomaticCleanupPolicy.IsCategoryEligible("user-temp", false) ? "PASS" : "FAIL") + " | unknown application preferences in shared TEMP never selected");
                var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
                if (!String.IsNullOrEmpty(docs))
                    results.Add((TemporaryCleanupPage.ProtectedTempLocation(Path.Combine(docs, "Temp")) ? "PASS" : "FAIL") +
                        " | redirected TEMP inside personal documents excluded");
                using (var page = new TemporaryCleanupPage())
                {
                    var snapshot = detected.First(c => c.Id == "directx");
                    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    var catalog = (List<CleanupCategory>)typeof(TemporaryCleanupPage).GetField("categories", flags).GetValue(page);
                    var target = catalog.First(c => c.Id == snapshot.Id);
                    target.Files.AddRange(snapshot.Files);
                    target.Selected.Checked = true;
                    var result = TemporaryCleanupPage.DeleteCategoryFiles(new[] { snapshot }, snapshot.Files);
                    page.ApplyCleanupResult(new[] { snapshot }, result);
                    var preview = (TextBox)typeof(TemporaryCleanupPage).GetField("previewText", flags).GetValue(page);
                    results.Add((result.DeletedPaths.Count == snapshot.Files.Count && result.Freed == 5 && !target.Selected.Checked &&
                        target.Files.Count == 0 && !target.PreviewButton.Enabled && preview.Text == result.Summary(page.Language)
                        ? "PASS" : "FAIL") + " | one-step cleanup reconciles selection, result and stale preview");
                }
                string downloads = TemporaryCleanupPage.DownloadsPath();
                results.Add((!String.IsNullOrEmpty(downloads) && TemporaryCleanupPage.ProtectedTempLocation(Path.Combine(downloads, "Temp"))
                    ? "PASS" : "FAIL") + " | redirected TEMP inside Windows Downloads excluded");

                string nested = Path.Combine(redirected, "Temp");
                Directory.CreateDirectory(nested);
                string single = Path.Combine(nested, "one.tmp");
                File.WriteAllText(single, "test");
                File.SetLastWriteTimeUtc(single, DateTime.UtcNow.AddDays(-3));
                var once = detected.First(c => c.Id == "browser-cache").Files;
                var stopped = new AutomaticCleanupResult();
                TemporaryCleanupPage.DeleteAutomaticFiles(true, once, CancellationToken.None, stopped, delegate { return true; });
                results.Add((stopped.DeletedFiles == 0 && stopped.SkippedBrowserCategories == 1 && File.Exists(once[0].Path) ? "PASS" : "FAIL") +
                    " | browser opened after scan preserves cache");
                results.Add((TemporaryCleanupPage.LimitNotice(49999, AppLanguage.Romanian).Length == 0 &&
                    TemporaryCleanupPage.LimitNotice(50000, AppLanguage.Romanian).Contains("Limită") ? "PASS" : "FAIL") + " | scan limit visible at threshold");
                var open = TemporaryCleanupPage.FindDiskCandidates(root, mockLocal, true, false, CancellationToken.None, null);

                string otherDrive = String.Equals(root, @"D:\", StringComparison.OrdinalIgnoreCase) ? @"C:\" : @"D:\";
                var other = TemporaryCleanupPage.FindDiskCandidates(otherDrive, mockLocal, false, false, CancellationToken.None, null);
                results.Add((closed && open.All(c => !c.IsBrowserCategory) && detected.All(c => c.Id != "user-temp") && other.Count == 0 ? "PASS" : "FAIL") +
                    " | disk cleanup discovery with relocated profile, redirected temp, Firefox, missing optional software, and volume selection");
            }
            finally { if (Directory.Exists(discoveryFixture)) Directory.Delete(discoveryFixture, true); }
            bool cleanupBulkSelection = false;
            try
            {
                using (TemporaryCleanupPage cleanupPage = new TemporaryCleanupPage())
                {
                    System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    System.Reflection.FieldInfo selectField = typeof(TemporaryCleanupPage).GetField("selectAllCheckBox", flags);
                    System.Reflection.FieldInfo categoriesField = typeof(TemporaryCleanupPage).GetField("categories", flags);
                    CheckBox selectAll = selectField == null ? null : selectField.GetValue(cleanupPage) as CheckBox;
                    List<CleanupCategory> cleanupCategories = categoriesField == null ? null : categoriesField.GetValue(cleanupPage) as List<CleanupCategory>;
                    if (selectAll != null && cleanupCategories != null && cleanupCategories.Count > 0)
                    {
                        selectAll.Checked = true;
                        bool allChecked = cleanupCategories.All(delegate(CleanupCategory category) { return category.Selected.Checked == (!category.ConfirmCookies && !category.ConfirmHistory); });
                        selectAll.Checked = false;
                        bool allUnchecked = cleanupCategories.All(delegate(CleanupCategory category) { return !category.Selected.Checked; });
                        cleanupBulkSelection = allChecked && allUnchecked;
                    }
                }
            }
            catch { }
            results.Add((cleanupBulkSelection ? "PASS" : "FAIL") + " | cleanup select/deselect all | " + (cleanupBulkSelection ? "master control updates every cleanup category in both directions" : "bulk category selection did not complete"));
            int wheelRemainder = 0;
            int partialWheelDown = AutoScrollWheelFilter.CalculateNextVerticalOffset(100, 500, -30, 3, 120, ref wheelRemainder);
            int partialWheelUp = AutoScrollWheelFilter.CalculateNextVerticalOffset(partialWheelDown, 500, 30, 3, 120, ref wheelRemainder);
            int wheelAtBottom = AutoScrollWheelFilter.CalculateNextVerticalOffset(495, 500, -120, 3, 120, ref wheelRemainder);
            bool scrollWheelRouting = partialWheelDown == 115 && partialWheelUp == 100 && wheelAtBottom == 500;
            results.Add((scrollWheelRouting ? "PASS" : "FAIL") + " | scroll wheel routing | " + (scrollWheelRouting ? "partial wheel deltas scroll smoothly and offsets clamp to the content range" : "wheel delta or scroll boundary mismatch"));
            bool versionAndBranding = AppVersion.Current == typeof(MainForm).Assembly.GetName().Version.ToString(3) &&
                typeof(MainForm).Assembly.GetName().Version.Major == 2 &&
                Localization.Get(AppLanguage.English, "AppTitle") == "Network & System Monitor" &&
                Localization.Get(AppLanguage.Romanian, "AppTitle") == "Network & System Monitor";
            results.Add((versionAndBranding ? "PASS" : "FAIL") + " | product identity | " + (versionAndBranding ? "application version and localized product title match the CPU/GPU usage and expanded system details" : "version or product title mismatch"));
            bool gpuCounterQuery = HardwareUsagePolicy.GpuEngineQuery.IndexOf("Name", StringComparison.OrdinalIgnoreCase) >= 0 && HardwareUsagePolicy.GpuEngineQuery.IndexOf("UtilizationPercentage", StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((gpuCounterQuery ? "PASS" : "FAIL") + " | GPU counter query fields | " + (gpuCounterQuery ? "reads adapter engine names and utilization values required for aggregation" : "GPU engine names are not selected"));
            bool systemLabels = Localization.Get(AppLanguage.English, "SystemHealthTitle") == "System health" && Localization.Get(AppLanguage.English, "SystemGraphics") == "GRAPHICS" && Localization.Get(AppLanguage.Romanian, "SystemGraphics") == "PLACĂ VIDEO";
            results.Add((systemLabels ? "PASS" : "FAIL") + " | system page core labels | " + (systemLabels ? "English and Romanian health headings resolve to display text" : "system page localization key missing"));
            AppLanguage[] systemLanguages = new[] { AppLanguage.French, AppLanguage.Spanish, AppLanguage.Italian, AppLanguage.German, AppLanguage.Portuguese };
            bool systemGroupTranslations = systemLanguages.All(delegate(AppLanguage item)
            {
                return Localization.Pair(item, "Core components", "Componente principale") != "Core components" &&
                    Localization.Pair(item, "Connectivity", "Conectivitate") != "Connectivity" &&
                    Localization.Pair(item, "Ports & peripherals", "Porturi și periferice") != "Ports & peripherals";
            });
            results.Add((systemGroupTranslations ? "PASS" : "FAIL") + " | system configuration section translations | " + (systemGroupTranslations ? "hardware sections are translated in all five additional languages" : "a system configuration section is missing a translation"));
            bool hardwareAlertRules =
                HardwareAlertPolicy.DiskSeverity(null, 100L * 1024 * 1024 * 1024, true) == 0 &&
                HardwareAlertPolicy.DiskSeverity(4L * 1024 * 1024 * 1024, 100L * 1024 * 1024 * 1024, true) == 2 &&
                HardwareAlertPolicy.DiskSeverity(10L * 1024 * 1024 * 1024, 100L * 1024 * 1024 * 1024, true) == 1 &&
                HardwareAlertPolicy.DiskSeverity(20L * 1024 * 1024 * 1024, 100L * 1024 * 1024 * 1024, true) == 0 &&
                HardwareAlertPolicy.DiskSeverity(1L * 1024 * 1024 * 1024, 100L * 1024 * 1024 * 1024, false) == 2 &&
                HardwareAlertPolicy.ShouldNotify(0, 1, DateTime.MinValue, DateTime.UtcNow, TimeSpan.FromMinutes(30)) &&
                !HardwareAlertPolicy.ShouldNotify(1, 1, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(2), TimeSpan.FromMinutes(30)) &&
                HardwareAlertPolicy.ShouldNotify(1, 2, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(2), TimeSpan.FromMinutes(30)) &&
                !HardwareAlertPolicy.ShouldNotify(2, 1, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(40), TimeSpan.FromMinutes(30));
            results.Add((hardwareAlertRules ? "PASS" : "FAIL") + " | disk space alert policy | " + (hardwareAlertRules ? "disk warning/critical thresholds and notification cooldown behave as specified" : "disk alert policy boundary mismatch"));
            double? gpuEnginePeak = HardwareUsagePolicy.AggregateGpuEngineUsage(new[]
            {
                new KeyValuePair<string, double>("pid_1_luid_A_phys_0_eng_0_engtype_3D", 30),
                new KeyValuePair<string, double>("pid_2_luid_A_phys_0_eng_0_engtype_3D", 45),
                new KeyValuePair<string, double>("pid_1_luid_A_phys_0_eng_1_engtype_Copy", 60),
                new KeyValuePair<string, double>("pid_1_luid_B_phys_0_eng_0_engtype_3D", 10)
            });
            bool gpuUsageAggregation = gpuEnginePeak.HasValue && gpuEnginePeak.Value == 75 &&
                HardwareUsagePolicy.AggregateGpuEngineUsage(new[] { new KeyValuePair<string, double>("pid_1_luid_A_phys_0_eng_0_engtype_3D", 80), new KeyValuePair<string, double>("pid_2_luid_A_phys_0_eng_0_engtype_3D", 80) }).Value == 100 &&
                !HardwareUsagePolicy.AggregateGpuEngineUsage(new[] { new KeyValuePair<string, double>("x", Double.NaN), new KeyValuePair<string, double>("y", Double.PositiveInfinity), new KeyValuePair<string, double>("z", -1), new KeyValuePair<string, double>("w", 101) }).HasValue &&
                !HardwareUsagePolicy.AggregateGpuEngineUsage(new KeyValuePair<string, double>[0]).HasValue;
            results.Add((gpuUsageAggregation ? "PASS" : "FAIL") + " | GPU engine utilization aggregation | " + (gpuUsageAggregation ? "aggregates utilization across processes on each physical engine, caps at 100%, and selects the busiest engine" : "GPU utilization aggregation mismatch"));
            bool systemPageLocalization = Localization.Get(AppLanguage.English, "SystemTab") == "System" && Localization.Get(AppLanguage.Romanian, "SystemTab") == "Sistem";
            results.Add((systemPageLocalization ? "PASS" : "FAIL") + " | system module navigation localization | " + (systemPageLocalization ? "system page has English and Romanian navigation labels" : "system page navigation translation missing"));
            bool additionalLanguages = Localization.Get(AppLanguage.French, "MonitorOverview") == "Vue d’ensemble" &&
                Localization.Get(AppLanguage.Spanish, "MonitorOverview") == "Resumen" &&
                Localization.Get(AppLanguage.Italian, "MonitorOverview") == "Panoramica" &&
                Localization.Get(AppLanguage.German, "MonitorOverview") == "Übersicht" &&
                Localization.Get(AppLanguage.Portuguese, "MonitorOverview") == "Visão geral" &&
                Localization.Get(AppLanguage.French, "NetworkTab") == "Réseau" &&
                Localization.Get(AppLanguage.Spanish, "LatencyTab") == "Latencia" &&
                Localization.Get(AppLanguage.Italian, "SettingsTab") == "Impostazioni" &&
                Localization.Get(AppLanguage.German, "SettingsTab") == "Einstellungen" &&
                Localization.Get(AppLanguage.Portuguese, "SettingsHeading") == "Definições" &&
                Localization.Get(AppLanguage.French, "UpdateAvailableTitle") == "Mise à jour disponible" &&
                Localization.Get(AppLanguage.German, "UpdateAvailableTitle") == "Update verfügbar";
            results.Add((additionalLanguages ? "PASS" : "FAIL") + " | additional UI languages | " + (additionalLanguages ? "French, Spanish, Italian, German, and European Portuguese translate key navigation and update messages" : "additional language resource missing or incorrect"));
            bool cleanupTranslations = Localization.Pair(AppLanguage.French, "Select all", "Selectează tot") != "Select all" &&
                Localization.Pair(AppLanguage.Spanish, "Deselect all", "Deselectează tot") != "Deselect all" &&
                Localization.Pair(AppLanguage.Italian, "Confirm cookie deletion", "Confirmă ștergerea cookie-urilor") != "Confirm cookie deletion" &&
                Localization.Pair(AppLanguage.German, "Confirm history deletion", "Confirmă ștergerea istoricului") != "Confirm history deletion" &&
                Localization.Pair(AppLanguage.Portuguese, "Confirm cleanup", "Confirmă curățarea") != "Confirm cleanup" &&
                Localization.Text(AppLanguage.French, "Close open browsers and rescan before cleanup. Nothing was deleted.") != "Close open browsers and rescan before cleanup. Nothing was deleted." &&
                Localization.Text(AppLanguage.Spanish, "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.") != "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.";
            string cleanupTranslationDetails = String.Join(",", new[]
            {
                (Localization.Pair(AppLanguage.French, "Select all", "RO") != "Select all").ToString(),
                (Localization.Pair(AppLanguage.Spanish, "Deselect all", "RO") != "Deselect all").ToString(),
                (Localization.Pair(AppLanguage.Italian, "Confirm cookie deletion", "RO") != "Confirm cookie deletion").ToString(),
                (Localization.Pair(AppLanguage.German, "Confirm history deletion", "RO") != "Confirm history deletion").ToString(),
                (Localization.Pair(AppLanguage.Portuguese, "Confirm cleanup", "RO") != "Confirm cleanup").ToString(),
                (Localization.Text(AppLanguage.French, "Close all open browsers and rescan before cleanup. Nothing was deleted.") != "Close all open browsers and rescan before cleanup. Nothing was deleted.").ToString(),
                (Localization.Text(AppLanguage.Spanish, "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.") != "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.").ToString()
            });
            cleanupTranslations = cleanupTranslationDetails == "True,True,True,True,True,True,True";
            results.Add((cleanupTranslations ? "PASS" : "FAIL") + " | cleanup safety translations | " + (cleanupTranslations ? "translated" : cleanupTranslationDetails));
            bool widgetFormatting = PerformanceWidgetFormatting.FormatPercent(118.0) == "100%" &&
                PerformanceWidgetFormatting.FormatPercent(null) == "—" &&
                PerformanceWidgetFormatting.FormatRate(125.0) == "1Kbps" &&
                PerformanceWidgetFormatting.FormatRate(125000.0) == "1Mbps" &&
                PerformanceWidgetFormatting.FormatRate(-1.0) == "—";
            results.Add((widgetFormatting ? "PASS" : "FAIL") + " | compact performance widget values | " + (widgetFormatting ? "CPU/GPU/RAM percentages and network bit rates are formatted safely" : "widget values or rate units are incorrect"));
            bool widgetUsesOpaqueSurface = typeof(PerformanceWidgetForm).GetNestedType("WidgetUsageBar", BindingFlags.Instance | BindingFlags.NonPublic) == null;
            try
            {
                using (CompactPerformanceWidgetSurface widgetSurface = new CompactPerformanceWidgetSurface())
                {
                    MethodInfo getStyle = typeof(Control).GetMethod("GetStyle", BindingFlags.Instance | BindingFlags.NonPublic);
                    bool supportsTransparentBackColor = getStyle != null && (bool)getStyle.Invoke(widgetSurface, new object[] { ControlStyles.SupportsTransparentBackColor });
                    widgetUsesOpaqueSurface = widgetUsesOpaqueSurface && !supportsTransparentBackColor && widgetSurface.BackColor.A == 255;
                }
            }
            catch { widgetUsesOpaqueSurface = false; }
            results.Add((widgetUsesOpaqueSurface ? "PASS" : "FAIL") + " | widget opens without transparency exception | " + (widgetUsesOpaqueSurface ? "the compact widget paints on an opaque custom surface" : "the widget surface enables unsupported transparent backgrounds"));
            bool pearlWidgetChrome = false;
            try
            {
                PearlWidgetMenuColorTable colors = new PearlWidgetMenuColorTable();
                pearlWidgetChrome = typeof(PearlWidgetMenuRenderer).IsSubclassOf(typeof(ToolStripProfessionalRenderer)) &&
                    colors.ToolStripDropDownBackground.R < 40 && colors.MenuItemSelected.R > colors.ToolStripDropDownBackground.R &&
                    colors.MenuItemSelected.G > colors.ToolStripDropDownBackground.G;
                using (PearlProgressTrack progressTrack = new PearlProgressTrack { Size = new Size(240, 18) })
                using (Bitmap rendered = new Bitmap(240, 18)) progressTrack.DrawToBitmap(rendered, new Rectangle(0, 0, 240, 18));
            }
            catch { pearlWidgetChrome = false; }
            results.Add((pearlWidgetChrome ? "PASS" : "FAIL") + " | black-pearl popup and progress styling | " + (pearlWidgetChrome ? "widget menu palette and custom progress surface initialize and paint" : "premium popup or progress renderer failed to initialize"));
            bool widgetCloseHitTest = false;
            try
            {
                using (CompactPerformanceWidgetSurface widgetSurface = new CompactPerformanceWidgetSurface())
                {
                    widgetSurface.Size = new Size(322, 58);
                    widgetCloseHitTest = widgetSurface.IsCloseButton(new Point(widgetSurface.Width - 12, widgetSurface.Height / 2)) && !widgetSurface.IsCloseButton(new Point(18, widgetSurface.Height / 2));
                }
            }
            catch { }
            results.Add((widgetCloseHitTest ? "PASS" : "FAIL") + " | visible widget close control | " + (widgetCloseHitTest ? "the X hit area is separate from the drag area" : "the widget close hit-test overlaps its metrics or misses the X"));
            bool widgetOptimizeHitTest = false;
            try
            {
                using (CompactPerformanceWidgetSurface widgetSurface = new CompactPerformanceWidgetSurface())
                {
                    widgetSurface.Size = new Size(422, 58);
                    Point optimizeCenter = new Point(widgetSurface.Width - CompactPerformanceWidgetSurface.CloseButtonWidth - CompactPerformanceWidgetSurface.OptimizeButtonWidth / 2 - 8, widgetSurface.Height / 2);
                    widgetOptimizeHitTest = widgetSurface.IsOptimizeButton(optimizeCenter) && !widgetSurface.IsCloseButton(optimizeCenter) &&
                        !widgetSurface.IsOptimizeButton(new Point(18, widgetSurface.Height / 2)) && widgetSurface.IsCloseButton(new Point(widgetSurface.Width - 12, widgetSurface.Height / 2)) &&
                        typeof(MemoryManagementPage).GetMethod("OptimizeFromWidget", BindingFlags.Instance | BindingFlags.NonPublic) != null;
                }
            }
            catch { widgetOptimizeHitTest = false; }
            results.Add((widgetOptimizeHitTest ? "PASS" : "FAIL") + " | widget memory optimization action | " + (widgetOptimizeHitTest ? "the RAM optimization button has a distinct hit area and calls the existing memory optimizer" : "widget optimization action is missing or overlaps the close control"));
            bool widgetGameBooster = false;
            try { widgetGameBooster = VerifyWidgetGameBoosterIndicator(); }
            catch { }
            results.Add((widgetGameBooster ? "PASS" : "FAIL") + " | widget Game Booster indicator | paints both states with and without a battery, leaves both buttons separate and localizes the status");
            bool gameProfileMatching = GameBoosterPage.Matches(@"C:\Games\WorldOfTanks\WorldOfTanks.exe", @"c:\games\worldoftanks\worldoftanks.EXE") && !GameBoosterPage.Matches(@"C:\Games\WorldOfTanks\WorldOfTanks.exe", @"D:\Other\WorldOfTanks.exe") && !GameBoosterPage.Matches(null, @"C:\Games\game.exe");
            results.Add((gameProfileMatching ? "PASS" : "FAIL") + " | game profile process matching | configured executable path is matched case-insensitively and rejects a different install path");
            List<string> normalizedGameProfiles = GameBoosterPage.NormalizeProfiles(new[] { @"C:\Games\A.exe", @"c:\games\a.EXE", "", @"C:\Games\readme.txt" });
            bool gameProfiles = normalizedGameProfiles.Count == 1 && String.Equals(normalizedGameProfiles[0], @"C:\Games\A.exe", StringComparison.OrdinalIgnoreCase);
            results.Add((gameProfiles ? "PASS" : "FAIL") + " | multiple game profile validation | de-duplicates paths case-insensitively and rejects non-executable entries");
            VerifyInstalledGameDiscovery(results);
            bool gameBoosterLayout = VerifyGameBoosterLayout();
            results.Add((gameBoosterLayout ? "PASS" : "FAIL") + " | Game Booster layout | panels and the Remove button stay inside the viewport when shrinking and expanding");
            bool benchmarkModeSelection = VerifyBenchmarkModeSelection();
            results.Add((benchmarkModeSelection ? "PASS" : "FAIL") + " | game benchmark mode selection | one-click capture uses current settings, and optional comparison controls fit when expanded");
            bool updateProgressStrip = VerifyUpdateProgressStrip();
            results.Add((updateProgressStrip ? "PASS" : "FAIL") + " | update progress strip | localized stage text fits from compact to wide windows");
            bool comboPopupBounds = VerifyGlassComboPopupBounds();
            results.Add((comboPopupBounds ? "PASS" : "FAIL") + " | selector popup bounds | wide, compact and secondary-monitor lists stay inside the owning window");
            bool boostDefaults = GameBoosterPage.ResolveBoostSetting(null) && GameBoosterPage.ResolveBoostSetting(1) &&
                !GameBoosterPage.ResolveBoostSetting(0) && !GameBoosterPage.ResolveBoostSetting("invalid");
            results.Add((boostDefaults ? "PASS" : "FAIL") + " | default Game Booster options | both options default to enabled and explicit opt-outs are preserved");
            bool gamePriorityPolicy = GameBoosterPage.CanPromotePriority(ProcessPriorityClass.Normal) && GameBoosterPage.CanPromotePriority(ProcessPriorityClass.BelowNormal) &&
                !GameBoosterPage.CanPromotePriority(ProcessPriorityClass.Idle) && !GameBoosterPage.CanPromotePriority(ProcessPriorityClass.AboveNormal) &&
                !GameBoosterPage.CanPromotePriority(ProcessPriorityClass.High) && !GameBoosterPage.CanPromotePriority(ProcessPriorityClass.RealTime);
            results.Add((gamePriorityPolicy ? "PASS" : "FAIL") + " | game priority boost policy | only Normal or BelowNormal can be temporarily raised; elevated and Idle priorities remain unchanged");
            string priorityRoundTrip = VerifyGamePriorityRoundTrip();
            results.Add(priorityRoundTrip + " | native game priority round trip | exercises only the running self-test process");
            bool powerPlanRestorePolicy = GameBoosterPage.ShouldRestorePowerPlan(new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"), new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")) &&
                !GameBoosterPage.ShouldRestorePowerPlan(new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"), new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"));
            results.Add((powerPlanRestorePolicy ? "PASS" : "FAIL") + " | temporary game power plan restore policy | restores only while the app's temporary plan is still active, preserving a user-changed plan");
            Guid originalScheme = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
            bool powerRecoveryRecord = GameBoosterPage.ParsePowerRecovery(originalScheme.ToString("D")) == originalScheme &&
                GameBoosterPage.ParsePowerRecovery("unknown") == null &&
                GameBoosterPage.ParsePowerRecovery("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c") == null &&
                GameBoosterPage.ParsePowerRecovery(Guid.Empty.ToString("D")) == null;
            results.Add((powerRecoveryRecord ? "PASS" : "FAIL") + " | game power plan recovery record | reads a saved previous plan and rejects invalid or temporary plan values");
            string[] boosterTabNames = Enum.GetValues(typeof(AppLanguage)).Cast<AppLanguage>().Select(delegate(AppLanguage value) { return Localization.Get(value, "GameBoosterTab"); }).ToArray();
            bool boosterNavigationLocalized = boosterTabNames.Length == 7 && boosterTabNames.All(delegate(string value) { return !String.IsNullOrWhiteSpace(value); }) && boosterTabNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 7;
            results.Add((boosterNavigationLocalized ? "PASS" : "FAIL") + " | Game Booster navigation localization | all seven app languages have a distinct non-empty module label");
            double frameInterval;
            double p95 = PresentMonCapture.HistogramPercentile(new long[] { 0, 1, 0, 1, 1 }, 3, .95);
            bool frameTimingParsing = PresentMonCapture.TryParseFrameInterval(new[] { "60.000" }, 0, out frameInterval) && Math.Abs(frameInterval - 60.0) < .001 &&
                !PresentMonCapture.TryParseFrameInterval(new[] { "0" }, 0, out frameInterval) &&
                !PresentMonCapture.TryParseFrameInterval(new[] { "1001" }, 0, out frameInterval) && Math.Abs(p95 - .4) < .001;
            results.Add((frameTimingParsing ? "PASS" : "FAIL") + " | game frame timing metrics | parses bounded invariant-culture frame intervals and computes p95 correctly");
            PresentStreamStatistics streams = new PresentStreamStatistics();
            streams.Add("0x1234", 10);
            streams.Add("0x2345", 100);
            streams.Add("0x1234", 30);
            FrameMetrics mainStream = streams.Snapshot();
            bool separatePresentStreams = mainStream.Frames == 2 && Math.Abs(mainStream.AverageFps - 50) < .001 &&
                Math.Abs(mainStream.P95FrameTimeMs - 30) < .001;
            results.Add((separatePresentStreams ? "PASS" : "FAIL") + " | separate game swap-chain metrics | average and p95 use the stream with the most measured presents");
            PresentStreamStatistics benchmarkFrames = new PresentStreamStatistics();
            benchmarkFrames.Add("0x1234", 1505);
            bool longDisplayFrame = Math.Abs(benchmarkFrames.Snapshot().P99FrameTimeMs - 1510) < .001 &&
                PresentMonCapture.TryParseFrameInterval(new[] { "1505" }, 0, out frameInterval, true) &&
                !PresentMonCapture.TryParseFrameInterval(new[] { "NA" }, 0, out frameInterval, true);
            results.Add((longDisplayFrame ? "PASS" : "FAIL") + " | displayed-frame benchmark | keeps long displayed intervals and rejects non-displayed frames");
            GameBenchmarkRun[] referenceRuns = MakeBenchmarkRuns(BenchmarkMode.Reference, 60, 16, 59, 17, 61, 18);
            GameBenchmarkRun[] clearImprovement = MakeBenchmarkRuns(BenchmarkMode.Priority, 65, 14, 64, 13, 66, 14);
            GameBenchmarkRun[] mixed = MakeBenchmarkRuns(BenchmarkMode.Priority, 65, 20, 64, 22, 66, 21);
            GameBenchmarkRun[] overlapping = MakeBenchmarkRuns(BenchmarkMode.Priority, 60, 17, 61, 15, 62, 16);
            GameBenchmarkRun decodedRun = GameBenchmarkRun.Parse(referenceRuns[0].Serialize());
            bool benchmarkComparison =
                GameBenchmarkRun.Compare(referenceRuns, clearImprovement) == BenchmarkOutcome.Better &&
                GameBenchmarkRun.Compare(clearImprovement, referenceRuns) == BenchmarkOutcome.Worse &&
                GameBenchmarkRun.Compare(referenceRuns, mixed) == BenchmarkOutcome.Mixed &&
                GameBenchmarkRun.Compare(referenceRuns, overlapping) == BenchmarkOutcome.NoClearChange &&
                GameBenchmarkRun.Compare(referenceRuns, clearImprovement.Take(2).ToArray()) == BenchmarkOutcome.NeedMoreRuns &&
                decodedRun != null && decodedRun.Mode == BenchmarkMode.Reference && decodedRun.Context == "sample" &&
                Math.Abs(decodedRun.Fps - 60) < .001 && Math.Abs(decodedRun.P99 - 16) < .001 &&
                GameBenchmarkRun.Parse("1|sample|NaN|10") == null;
            results.Add((benchmarkComparison ? "PASS" : "FAIL") + " | game benchmark comparison | requires three runs, accounts for variation and rejects corrupted summaries");
            bool workspaceSwitchFillsHost = false;
            try
            {
                using (Panel workspace = new Panel { Size = new Size(800, 600) })
                using (Panel header = new Panel { Dock = DockStyle.Top, Height = 100 })
                using (Panel host = new Panel { Dock = DockStyle.Fill })
                using (Panel oldPage = new Panel { Dock = DockStyle.Fill })
                using (Panel newPage = new Panel { Dock = DockStyle.Fill, Visible = false })
                {
                    workspace.Controls.Add(host);
                    workspace.Controls.Add(header);
                    host.Controls.Add(oldPage);
                    host.Controls.Add(newPage);
                    workspace.PerformLayout();
                    host.PerformLayout();
                    Control active = WorkspacePageTransition.Activate(oldPage, newPage, host, header, false);
                    workspaceSwitchFillsHost = active == newPage && !header.Visible && !oldPage.Visible && newPage.Visible &&
                        newPage.Bounds == host.ClientRectangle && host.ClientSize.Width > 500 && host.ClientSize.Height > 300;
                }
            }
            catch { workspaceSwitchFillsHost = false; }
            results.Add((workspaceSwitchFillsHost ? "PASS" : "FAIL") + " | workspace navigation fills page host | " + (workspaceSwitchFillsHost ? "switch hides the old page, recalculates the parent layout, and stretches the new page to the full content area" : "the selected page remained undersized or the header layout did not update"));
            bool bufferedWorkspaceBackground = false;
            try
            {
                using (LiquidBackdropPanel page = new LiquidBackdropPanel())
                using (BufferedWorkspacePanel host = new BufferedWorkspacePanel())
                using (Bitmap target = new Bitmap(320, 180))
                using (Graphics graphics = Graphics.FromImage(target))
                {
                    MethodInfo getStyle = typeof(Control).GetMethod("GetStyle", BindingFlags.Instance | BindingFlags.NonPublic);
                    bool pageBuffered = getStyle != null && (bool)getStyle.Invoke(page, new object[] { ControlStyles.OptimizedDoubleBuffer });
                    bool hostBuffered = getStyle != null && (bool)getStyle.Invoke(host, new object[] { ControlStyles.OptimizedDoubleBuffer });
                    Rectangle bounds = new Rectangle(0, 0, target.Width, target.Height);
                    LiquidBackdropPainter.Paint(graphics, bounds);
                    FieldInfo backgroundField = typeof(LiquidBackdropPainter).GetField("Backgrounds", BindingFlags.Static | BindingFlags.NonPublic);
                    Dictionary<Size, Bitmap> backgrounds = backgroundField == null ? null : backgroundField.GetValue(null) as Dictionary<Size, Bitmap>;
                    Bitmap firstBackground = backgrounds != null && backgrounds.ContainsKey(bounds.Size) ? backgrounds[bounds.Size] : null;
                    LiquidBackdropPainter.Paint(graphics, bounds);
                    Bitmap secondBackground = backgrounds != null && backgrounds.ContainsKey(bounds.Size) ? backgrounds[bounds.Size] : null;
                    bufferedWorkspaceBackground = pageBuffered && hostBuffered && firstBackground != null && Object.ReferenceEquals(firstBackground, secondBackground);
                }
            }
            catch { bufferedWorkspaceBackground = false; }
            results.Add((bufferedWorkspaceBackground ? "PASS" : "FAIL") + " | buffered page transitions and cached backdrop | " + (bufferedWorkspaceBackground ? "workspace and page use double buffering; repeated page paints reuse the rendered background" : "workspace buffering or background cache is missing"));
            bool resizeScalingIsDebounced = typeof(ResponsiveFontScaleController).GetField("resizeDebounce", BindingFlags.Instance | BindingFlags.NonPublic) != null &&
                typeof(ResponsiveFontScaleController).GetMethod("ScaleChildren", BindingFlags.Instance | BindingFlags.NonPublic) == null;
            results.Add((resizeScalingIsDebounced ? "PASS" : "FAIL") + " | responsive resize workload | " + (resizeScalingIsDebounced ? "font scaling is debounced and anchored control geometry is left to WinForms" : "resize path still recursively scales every child"));
            bool overviewMetricValuesVisible = false;
            try
            {
                using (TableLayoutPanel layout = new TableLayoutPanel { Size = new Size(800, 108), ColumnCount = 4, RowCount = 2, Padding = Padding.Empty })
                {
                    for (int i = 0; i < 4; i++) layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
                    layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
                    layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
                    List<Label> values = new List<Label>();
                    for (int row = 0; row < 2; row++)
                        for (int column = 0; column < 4; column++)
                        {
                            Label value;
                            MainForm.AddMetricCell(layout, column, row, "Metric", out value);
                            values.Add(value);
                        }
                    layout.CreateControl();
                    layout.PerformLayout();
                    foreach (Control cell in layout.Controls) cell.PerformLayout();
                    overviewMetricValuesVisible = values.All(delegate(Label value) { return value.Text == "—" && value.Height >= 14; });
                }
            }
            catch { }
            results.Add((overviewMetricValuesVisible ? "PASS" : "FAIL") + " | overview metric card value layout | " + (overviewMetricValuesVisible ? "both dashboard rows reserve enough height for the displayed values" : "metric values are clipped by their card rows"));
            bool helperImageSizePolicy = MemoryAdminHelperClient.IsValidHelperImageLength(11776) &&
                MemoryAdminHelperClient.IsValidHelperImageLength(4096) && !MemoryAdminHelperClient.IsValidHelperImageLength(4095) &&
                MemoryAdminHelperClient.IsValidHelperImageLength(8L * 1024 * 1024) && !MemoryAdminHelperClient.IsValidHelperImageLength(8L * 1024 * 1024 + 1);
            results.Add((helperImageSizePolicy ? "PASS" : "FAIL") + " | elevated helper image validation | " + (helperImageSizePolicy ? "accepts the compiled helper size and rejects out-of-range images" : "helper image size policy mismatch"));
            bool productIconValid = false;
            string productIconDetails = "icon not checked";
            try
            {
                string iconPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "assets", "NetworkMonitor.ico"));
                using (BinaryReader iconReader = new BinaryReader(File.OpenRead(iconPath)))
                {
                    ushort reserved = iconReader.ReadUInt16();
                    ushort type = iconReader.ReadUInt16();
                    ushort count = iconReader.ReadUInt16();
                    HashSet<int> sizes = new HashSet<int>();
                    bool entriesValid = reserved == 0 && type == 1 && count == 7;
                    for (int i = 0; i < count; i++)
                    {
                        int width = iconReader.ReadByte();
                        int height = iconReader.ReadByte();
                        iconReader.ReadBytes(2);
                        ushort planes = iconReader.ReadUInt16();
                        ushort bitsPerPixel = iconReader.ReadUInt16();
                        uint byteCount = iconReader.ReadUInt32();
                        uint offset = iconReader.ReadUInt32();
                        int size = width == 0 ? 256 : width;
                        sizes.Add(size);
                        entriesValid = entriesValid && height == width && planes == 1 && bitsPerPixel == 32 && byteCount > 0 && offset >= 6 + (16 * count) && offset + byteCount <= iconReader.BaseStream.Length;
                    }
                    int[] requiredIconSizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
                    productIconValid = entriesValid && requiredIconSizes.All(delegate(int size) { return sizes.Contains(size); });
                    productIconDetails = "reserved=" + reserved + ", type=" + type + ", frames=" + count + ", sizes=" + String.Join(",", sizes.OrderBy(delegate(int size) { return size; }).Select(delegate(int size) { return size.ToString(CultureInfo.InvariantCulture); }).ToArray());
                }
            }
            catch (Exception ex) { productIconDetails = ex.GetType().Name + ": " + ex.Message; }
            results.Add((productIconValid ? "PASS" : "FAIL") + " | multi-resolution product icon | " + (productIconValid ? "ICO directory contains valid 32-bit frames for 16–256 px" : productIconDetails));
            DateTime cleanupCutoff = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
            bool automaticCleanupPolicy =
                AutomaticCleanupPolicy.ShouldRunOnExit(1) &&
                !AutomaticCleanupPolicy.ShouldRunOnExit(0) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("user-temp", true) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("user-temp", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("browser-cache", true) &&
                AutomaticCleanupPolicy.IsCategoryEligible("browser-cache", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("browser-cookies", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("browser-history", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("unknown", false) &&
                AutomaticCleanupPolicy.IsOldEnough(cleanupCutoff.AddTicks(-1), cleanupCutoff) &&
                !AutomaticCleanupPolicy.IsOldEnough(cleanupCutoff, cleanupCutoff) &&
                !AutomaticCleanupPolicy.IsOldEnough(cleanupCutoff.AddTicks(1), cleanupCutoff);
            results.Add((automaticCleanupPolicy ? "PASS" : "FAIL") + " | automatic exit cleanup safety policy | " + (automaticCleanupPolicy ? "only approved temp/cache categories qualify, browser cache waits for browsers to close, and age cutoff is strict" : "automatic cleanup eligibility or age boundary mismatch"));
            bool settingsTranslations = new[] { AppLanguage.English, AppLanguage.Romanian, AppLanguage.French, AppLanguage.Spanish, AppLanguage.Italian, AppLanguage.German, AppLanguage.Portuguese }.All(delegate(AppLanguage item)
            {
                return !String.IsNullOrWhiteSpace(Localization.Get(item, "StartWithWindows")) &&
                    !String.IsNullOrWhiteSpace(Localization.Get(item, "CleanTemporaryFilesOnExit")) &&
                    !String.IsNullOrWhiteSpace(Localization.Get(item, "CleanTemporaryFilesOnExitDetails"));
            });
            results.Add((settingsTranslations ? "PASS" : "FAIL") + " | startup and exit-cleanup settings labels | " + (settingsTranslations ? "all seven supported languages have translated labels and cleanup details" : "a settings translation is missing"));
            DateTime memoryNow = new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Local);
            bool memoryPolicy = !MemoryOptimizerPolicy.ShouldOptimize(false, 5, 15, memoryNow.AddSeconds(-40), memoryNow, null, 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 15, 15, memoryNow.AddSeconds(-40), memoryNow, null, 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-29), memoryNow, null, 5, false) &&
                MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-30), memoryNow, null, 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-40), memoryNow, memoryNow.AddMinutes(-4), 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-40), memoryNow, null, 5, true) &&
                MemoryOptimizerPolicy.CanTrimProcess(123, 999, 456, "ordinaryapp") &&
                !MemoryOptimizerPolicy.CanTrimProcess(123, 999, 456, "svchost") &&
                !MemoryOptimizerPolicy.CanTrimProcess(456, 999, 456, "ordinaryapp") &&
                !MemoryOptimizerPolicy.CanTrimProcess(999, 999, 456, "ordinaryapp");
            results.Add((memoryPolicy ? "PASS" : "FAIL") + " | memory optimizer policy | " + (memoryPolicy ? "sustained threshold, cooldown, fullscreen pause, and protected-process exclusions enforced" : "memory optimizer policy mismatch"));
            WifiTelemetry parsedWifi = WifiTelemetryReader.Parse("Signal : 87%\r\nRadio type : 802.11ax\r\nChannel : 44\r\nBand : 5 GHz\r\nReceive rate (Mbps) : 1201\r\nTransmit rate (Mbps) : 960\r\nBSSID : AA-BB-CC-DD-EE-FF\r\nSSID : PrivateNetwork");
            bool wifiTelemetryParsing = parsedWifi.SignalPercent == 87 && parsedWifi.Channel == 44 && parsedWifi.Band == "5 GHz" &&
                parsedWifi.RadioType == "802.11ax" && parsedWifi.ReceiveRateMbps == 1201 && parsedWifi.TransmitRateMbps == 960;
            WifiTelemetry selectedWifi = WifiTelemetryReader.Parse("Name : Wi-Fi\r\nSignal : 30%\r\nChannel : 6\r\n\r\nName : Wi-Fi 2\r\nSignal : 87%\r\nChannel : 44\r\n", "Wi-Fi 2");
            wifiTelemetryParsing = wifiTelemetryParsing && selectedWifi.SignalPercent == 87 && selectedWifi.Channel == 44 && selectedWifi.Band == null &&
                WifiTelemetryReader.Parse("Channel : 999").Channel == null && WifiTelemetryReader.Parse("Signal : 120%").SignalPercent == null;
            results.Add((wifiTelemetryParsing ? "PASS" : "FAIL") + " | Wi-Fi telemetry parsing | " + (wifiTelemetryParsing ? "signal, channel, band and link rates parsed without storing BSSID/SSID" : "parsed Wi-Fi telemetry mismatch"));
            bool nativeWifiRules = NativeWifiReader.BandFromCenterFrequencyKHz(2437000) == "2.4 GHz" &&
                NativeWifiReader.BandFromCenterFrequencyKHz(5180000) == "5 GHz" &&
                NativeWifiReader.BandFromCenterFrequencyKHz(5975000) == "6 GHz" &&
                NativeWifiReader.BandFromCenterFrequencyKHz(0) == null &&
                NativeWifiReader.PhyName(10) == "802.11ax / HE" && NativeWifiReader.PhyName(11) == "802.11be / EHT" &&
                NativeWifiReader.PhyName(999) == null;
            results.Add((nativeWifiRules ? "PASS" : "FAIL") + " | native Wi-Fi frequency and PHY interpretation | " + (nativeWifiRules ? "band uses native frequency, not an ambiguous channel; unknown values stay unavailable" : "native frequency/PHY mapping mismatch"));
            LoadLatencyRequestBudget loadBudget = new LoadLatencyRequestBudget();
            Uri downloadRequest = new Uri(LoadLatencyTestPolicy.Origin + "/__down?bytes=" + LoadLatencyTestPolicy.DownloadBytesPerRequest.ToString(CultureInfo.InvariantCulture));
            bool boundedDownload = LoadLatencyTestPolicy.TryReserve(downloadRequest, "GET", 0, loadBudget) &&
                LoadLatencyTestPolicy.TryReserve(downloadRequest, "GET", 0, loadBudget) &&
                !LoadLatencyTestPolicy.TryReserve(downloadRequest, "GET", 0, loadBudget);
            Uri uploadRequest = new Uri(LoadLatencyTestPolicy.Origin + "/__up?bytes=" + LoadLatencyTestPolicy.UploadBytesPerRequest.ToString(CultureInfo.InvariantCulture));
            bool boundedUpload = LoadLatencyTestPolicy.TryReserve(uploadRequest, "POST", LoadLatencyTestPolicy.UploadBytesPerRequest, loadBudget) &&
                LoadLatencyTestPolicy.TryReserve(uploadRequest, "POST", LoadLatencyTestPolicy.UploadBytesPerRequest, loadBudget) &&
                !LoadLatencyTestPolicy.TryReserve(uploadRequest, "POST", LoadLatencyTestPolicy.UploadBytesPerRequest, loadBudget);
            bool loadTargetGuard = !LoadLatencyTestPolicy.TryReserve(new Uri("https://example.com/__down?bytes=8388608"), "GET", 0, new LoadLatencyRequestBudget()) &&
                !LoadLatencyTestPolicy.TryReserve(new Uri(LoadLatencyTestPolicy.Origin + "/__results?bytes=0"), "GET", 0, new LoadLatencyRequestBudget()) &&
                !LoadLatencyTestPolicy.TryReserve(downloadRequest, "POST", 0, new LoadLatencyRequestBudget()) &&
                !LoadLatencyTestPolicy.TryReserve(uploadRequest, "POST", 1, new LoadLatencyRequestBudget()) &&
                loadBudget.PayloadBytes == LoadLatencyTestPolicy.MaximumPayloadBytes;
            LoadLatencyRequestBudget zeroBudget = new LoadLatencyRequestBudget();
            bool boundedZeroRequests = true;
            for (int i = 0; i < LoadLatencyTestPolicy.MaximumZeroByteRequests; i++)
                boundedZeroRequests = boundedZeroRequests && LoadLatencyTestPolicy.TryReserve(new Uri(LoadLatencyTestPolicy.Origin + "/__down?bytes=0"), "GET", 0, zeroBudget);
            boundedZeroRequests = boundedZeroRequests && !LoadLatencyTestPolicy.TryReserve(new Uri(LoadLatencyTestPolicy.Origin + "/__down?bytes=0"), "GET", 0, zeroBudget);
            bool loadBudgetRules = boundedDownload && boundedUpload && loadTargetGuard && boundedZeroRequests &&
                LoadLatencyTestPolicy.MaximumPayloadBytes == 24 * 1024 * 1024 && LoadLatencyTestPolicy.MaximumDurationSeconds == 60;
            results.Add((loadBudgetRules ? "PASS" : "FAIL") + " | loaded-latency destination and traffic budget | " + (loadBudgetRules ? "only documented Cloudflare endpoints, fixed transfer sizes/counts, 24 MiB payload and zero-byte probes capped" : "loaded-latency request policy did not enforce its bounds"));
            DateTime logClickTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            DateTime lastLogLaunch = DateTime.MinValue;
            bool firstLogClick = MainForm.ShouldLaunchLogs(logClickTime, ref lastLogLaunch);
            bool duplicateLogClick = MainForm.ShouldLaunchLogs(logClickTime.AddMilliseconds(150), ref lastLogLaunch);
            bool laterLogClick = MainForm.ShouldLaunchLogs(logClickTime.AddMilliseconds(1300), ref lastLogLaunch);
            bool logLaunchDebounce = firstLogClick && !duplicateLogClick && laterLogClick;
            results.Add((logLaunchDebounce ? "PASS" : "FAIL") + " | open-logs click debounce | " + (logLaunchDebounce ? "a double click launches Explorer once; a later intentional click still works" : "duplicate Explorer launch was not suppressed"));
            string loadModule = LoadLatencyTestPolicy.BuildModule(AppLanguage.English);
            string loadModuleRo = LoadLatencyTestPolicy.BuildModule(AppLanguage.Romanian);
            bool loadPrivacy = loadModule.Contains("logAimApiUrl:null") && loadModule.Contains("logMeasurementApiUrl:null") &&
                loadModule.Contains("connect-src 'self'") && LoadLatencyTestPolicy.BootstrapUri == LoadLatencyTestPolicy.Origin + "/robots.txt" && loadModule.Contains("redirect:'error'") &&
                loadModule.Contains("measurements:[{type:'latency',numPackets:10}") &&
                loadModule.Contains("event.data==='cancel'") && loadModule.Contains("event.data==='start'") && loadModule.Contains("send('ready')") &&
                loadModule.Contains("engine.pause()") && loadModule.Contains("policy.durationSeconds*1000") &&
                loadModule.Contains("bandwidthAbortRequestDuration:policy.requestAbortMs") && loadModule.Contains("engine.onError=") && loadModule.Contains("send('progress'") &&
                LoadLatencyTestPolicy.GetConfirmation(AppLanguage.English).Contains("No account, API key, or payment") &&
                LoadLatencyTestPolicy.GetConfirmation(AppLanguage.Romanian).Contains("Nu cere cont, cheie API sau plată") &&
                loadModuleRo.Contains("rezultatele nu sunt păstrate de aplicație") && !loadModule.Contains("fetch('https://") &&
                !loadModule.Contains("send('results')");
            bool loadStartsOnlyOnExplicitStart = loadModule.Contains("if(event.data==='start'&&engine&&!done&&!started)") &&
                loadModule.Contains("send('ready');");
            bool loadDialogControls = false;
            string loadDialogControlDetails = "not inspected";
            try
            {
                bool startCallbackCalled = false;
                using (LoadLatencyTestDialog dialog = new LoadLatencyTestDialog(AppLanguage.English, delegate()
                {
                    startCallbackCalled = true;
                    return Task.FromResult(true);
                }))
                {
                    Control[] startControls = dialog.Controls.Find("loadStartButton", true);
                    Control[] cancelControls = dialog.Controls.Find("loadCancelButton", true);
                    loadDialogControls = startControls.Length == 1 && cancelControls.Length == 1 && startControls[0].Enabled && cancelControls[0].Enabled &&
                        startControls[0].Text == Localization.Get(AppLanguage.English, "LoadStartButton") &&
                        cancelControls[0].Text == Localization.Get(AppLanguage.English, "LoadCancel") && !startCallbackCalled;
                    loadDialogControls = loadDialogControls && !startCallbackCalled;
                    loadDialogControlDetails = "start=" + startControls.Length + ", cancel=" + cancelControls.Length + ", callback=" + startCallbackCalled;
                }
            }
            catch { loadDialogControls = false; }
            bool loadDisclosureLocalized = LoadLatencyTestPolicy.GetDisclosure(AppLanguage.Romanian).Contains("Cloudflare") &&
                !LoadLatencyTestPolicy.GetDisclosure(AppLanguage.Romanian).EndsWith("Continui?", StringComparison.Ordinal) &&
                LoadLatencyTestPolicy.GetDisclosure(AppLanguage.English).Contains("your Internet plan may count the traffic");
            bool loadPreflightSafe = loadStartsOnlyOnExplicitStart && loadDialogControls && loadDisclosureLocalized;
            results.Add((loadPreflightSafe ? "PASS" : "FAIL") + " | loaded-latency preflight UI | " +
                (loadPreflightSafe ? "native localized Start and Cancel controls; closing before Start sends no test traffic" : "preflight controls, start gate, or disclosure missing (gate=" + loadStartsOnlyOnExplicitStart + ", controls=" + loadDialogControls + ", details=" + loadDialogControlDetails + ", disclosure=" + loadDisclosureLocalized + ")"));
            List<LoadLatencySessionMarker> loadMarkers = new List<LoadLatencySessionMarker>
            {
                new LoadLatencySessionMarker { Timestamp = DateTimeOffset.Parse("2026-01-02T03:04:05Z", CultureInfo.InvariantCulture), Kind = "start", Outcome = "running" },
                new LoadLatencySessionMarker { Timestamp = DateTimeOffset.Parse("2026-01-02T03:05:05Z", CultureInfo.InvariantCulture), Kind = "end", Outcome = "cancelled" }
            };
            string loadTimeline = LoadLatencyTestPolicy.FormatTimeline(loadMarkers, AppLanguage.English);
            bool loadTimelineSafe = loadTimeline.Contains("ordinary probes were paused") && loadTimeline.Contains("cancelled") &&
                !loadTimeline.Contains("Mbps") && !loadTimeline.Contains("ms") && !loadTimeline.Contains("bytes");
            results.Add((loadPrivacy && loadTimelineSafe ? "PASS" : "FAIL") + " | loaded-latency disclosure, no result upload, and report separation | " + (loadPrivacy && loadTimelineSafe ? "both languages disclose provider traffic and app payment/account requirements; report retains interval markers only" : "loaded-latency privacy/language/timeline regression"));
            Sample wifiPrivacySample = BaseSample();
            wifiPrivacySample.WifiSsid = "PrivateNetwork-DoNotExport";
            wifiPrivacySample.WifiBssid = "AA-BB-CC-DD-EE-FF";
            wifiPrivacySample.WifiSignalSource = "Windows Native Wi-Fi API";
            wifiPrivacySample.WifiSignalPrecision = "Driver-reported percentage";
            string wifiPrivacyCsv = CsvLogger.FormatSampleRow(wifiPrivacySample);
            bool wifiIdentifiersExcluded = !wifiPrivacyCsv.Contains(wifiPrivacySample.WifiSsid) && !wifiPrivacyCsv.Contains(wifiPrivacySample.WifiBssid) &&
                wifiPrivacyCsv.Contains(wifiPrivacySample.WifiSignalSource) && wifiPrivacyCsv.Contains(wifiPrivacySample.WifiSignalPrecision);
            results.Add((wifiIdentifiersExcluded ? "PASS" : "FAIL") + " | Wi-Fi telemetry CSV provenance and identifier exclusion | " + (wifiIdentifiersExcluded ? "source and precision export without SSID/BSSID" : "Wi-Fi export privacy/provenance mismatch"));
            bool eventMapping = WindowsNetworkEvents.Classify("Microsoft-Windows-WLAN-AutoConfig/Operational", "Microsoft-Windows-WLAN-AutoConfig", 8003) == "WindowsWifiDisconnected" &&
                WindowsNetworkEvents.Classify("System", "Microsoft-Windows-DNS-Client", 1014) == "WindowsDnsTimeout" &&
                WindowsNetworkEvents.Classify("Microsoft-Windows-Dhcp-Client/Operational", "Microsoft-Windows-Dhcp-Client", 1001, 2) == "WindowsDhcpIssue" &&
                WindowsNetworkEvents.Classify("System", "Microsoft-Windows-NDIS", 10400, 3) == "WindowsAdapterReset" &&
                WindowsNetworkEvents.Classify("Microsoft-Windows-Dhcp-Client/Operational", "Microsoft-Windows-Dhcp-Client", 1001, 4) == null &&
                WindowsNetworkEvents.Classify("System", "UnrelatedProvider", 9999) == null;
            results.Add((eventMapping ? "PASS" : "FAIL") + " | Windows event classification and filtering | " + (eventMapping ? "known WLAN/DNS categories retained; unrelated IDs ignored" : "event classification mismatch"));
            WindowsNetworkEvents.BeginSession(DateTimeOffset.Now);
            List<string> readableWindowsEvents = WindowsNetworkEvents.Capture(DateTimeOffset.Now);
            bool eventReaderSafe = readableWindowsEvents.All(delegate(string value) { return Regex.IsMatch(value, @"^Windows[A-Za-z]+:\d+$", RegexOptions.CultureInvariant); });
            results.Add((eventReaderSafe ? "PASS" : "FAIL") + " | Windows event log read-only fallback | " + (eventReaderSafe ? (WindowsNetworkEvents.ReadableThisSession ? "accessible channels return categories only" : "unavailable channels degrade gracefully without admin") : "unexpected event payload shape"));
            bool eventPermissionStates = WindowsNetworkEvents.AccessStatusKey(false, false, false) == "WindowsEventAccessNotConsented" &&
                WindowsNetworkEvents.AccessStatusKey(true, true, false) == "WindowsEventAccessDenied" &&
                WindowsNetworkEvents.AccessStatusKey(true, false, false) == "WindowsEventAccessUnavailable" &&
                WindowsNetworkEvents.AccessStatusKey(true, false, true) == "WindowsEventAccessReadable";
            results.Add((eventPermissionStates ? "PASS" : "FAIL") + " | event consent and permission reporting | " + (eventPermissionStates ? "not-consented, denied, unavailable, and readable are distinct" : "event access states collapsed"));
            bool newEventLocalization = Localization.Event(AppLanguage.English, "WindowsWifiDisconnected:2").Contains("Wi-Fi disconnected ×2") &&
                Localization.Event(AppLanguage.Romanian, "WifiAccessPointChanged").Contains("Punctul de acces Wi-Fi s-a schimbat");
            results.Add((newEventLocalization ? "PASS" : "FAIL") + " | new diagnostic event localization | " + (newEventLocalization ? "English and Romanian strings render event categories" : "new event translation missing"));
            bool aiDataDisclosure = Localization.Get(AppLanguage.English, "AIDataNotice").Contains("counts by Windows event category") &&
                Localization.Get(AppLanguage.English, "AIConsentPrompt").Contains("does not send raw CSV") &&
                Localization.Get(AppLanguage.Romanian, "AIDataNotice").Contains("numarul pe categorii de evenimente Windows") &&
                Localization.Get(AppLanguage.Romanian, "AIConsentPrompt").Contains("BSSID") &&
                !Localization.Get(AppLanguage.English, "AIConsentPrompt").Contains("event message contents");
            results.Add((aiDataDisclosure ? "PASS" : "FAIL") + " | AI data disclosure for new evidence | " + (aiDataDisclosure ? "both languages disclose aggregate Wi-Fi/event fields and excluded identifiers" : "AI data consent notice omits new aggregate fields"));
            bool stopGate = !MonitoringSessionPolicy.CanStop(true, false) &&
                MonitoringSessionPolicy.CanStop(true, true) && !MonitoringSessionPolicy.CanStop(false, true);
            bool duplicateClickGate = MonitoringSessionPolicy.ShouldAcceptToggle(0, 100, 1000, 500) &&
                !MonitoringSessionPolicy.ShouldAcceptToggle(1000, 1400, 1000, 500) &&
                MonitoringSessionPolicy.ShouldAcceptToggle(1000, 1600, 1000, 500);
            results.Add((stopGate && duplicateClickGate ? "PASS" : "FAIL") + " | monitoring start cannot immediately stop into an empty diagnosis | " +
                (stopGate && duplicateClickGate ? "first sample gate and double-click debounce prevent an empty report" : "startup protection mismatch"));
            Test(results, "healthy window", HealthyWindow(), "Nu s-au detectat intreruperi");
            Test(results, "wifi disconnect", WindowWith(delegate(Sample s) { s.WifiState = "Disconnected"; }), "Wi-Fi");
            Test(results, "weak signal", WindowWith(delegate(Sample s) { s.WifiSignalPercent = 20; }), "Semnal Wi-Fi");
            IList<Sample> windowsEvidence = WindowWith(delegate(Sample s)
            {
                s.WifiChannel = 44; s.WifiBand = "5 GHz"; s.WifiRadioType = "802.11ax"; s.WifiReceiveRateMbps = 1201; s.WifiTransmitRateMbps = 960;
                s.Events = "WindowsWifiDisconnected:1;WindowsDhcpIssue:2;WifiAccessPointChanged";
            });
            string windowsEvidenceReport = DiagnosticEngine.Analyze(windowsEvidence, AppLanguage.English);
            string windowsEvidenceRomanian = DiagnosticEngine.Analyze(windowsEvidence, AppLanguage.Romanian);
            bool windowsEvidenceReported = windowsEvidenceReport.Contains("channel 44") && windowsEvidenceReport.Contains("Windows log: Wi-Fi disconnected ×6") &&
                windowsEvidenceReport.Contains("Windows logs:") && windowsEvidenceRomanian.Contains("canal 44") && windowsEvidenceRomanian.Contains("Jurnal Windows: Wi-Fi deconectat ×6");
            results.Add((windowsEvidenceReported ? "PASS" : "FAIL") + " | Wi-Fi and Windows evidence report | " + (windowsEvidenceReported ? "radio details and event categories appear in English and Romanian" : "channel=" + windowsEvidenceReport.Contains("channel 44") + ", count=" + windowsEvidenceReport.Contains("Windows log: Wi-Fi disconnected ×6") + ", access=" + windowsEvidenceReport.Contains("Windows logs:") + ", roChannel=" + windowsEvidenceRomanian.Contains("canal 44") + ", roCount=" + windowsEvidenceRomanian.Contains("Jurnal Windows: Wi-Fi deconectat ×6")));
            Test(results, "gateway ICMP non-response", WindowWith(delegate(Sample s) { s.GatewayPingStatus = "TimedOut"; s.GatewayLatencyMs = null; }), "probele ICMP nu au primit răspuns");
            Test(results, "all independent probes fail", WindowWith(delegate(Sample s) { s.InternetPingStatus = "TimedOut"; s.HttpsStatus = "AllFailed"; s.HttpsSucceeded = 0; s.HttpsAttempted = 3; }), "toate tintele ICMP IPv4/IPv6 si cele trei endpointuri HTTPS au esuat impreuna");
            Test(results, "one HTTPS endpoint fails but others work", WindowWith(delegate(Sample s) { s.InternetPingStatus = "TimedOut"; s.HttpsStatus = "Success"; s.HttpsSucceeded = 2; s.HttpsAttempted = 3; }), "nu confirma o cadere de Internet");
            Test(results, "dns failure", WindowWith(delegate(Sample s) { s.DnsStatus = "Failed"; }), "DNS");
            Test(results, "all DNS names fail", WindowWith(delegate(Sample s) { s.DnsStatus = "AllFailed"; s.DnsSucceeded = 0; s.DnsAttempted = 3; }), "toate cele trei nume de test");
            Test(results, "partial DNS results", WindowWith(delegate(Sample s) { s.DnsSucceeded = 2; s.DnsAttempted = 3; }), "raspunsuri diferite");
            Test(results, "per endpoint breakdown", WindowWith(delegate(Sample s) { s.HttpsEndpointResults = "www.msftconnecttest.com=Timeout;www.google.com=Success@24ms;cp.cloudflare.com=Failed"; s.HttpsAttempted = 3; s.HttpsSucceeded = 1; }), "www.google.com 6/6");
            Test(results, "icmp filtered but https works", WindowWith(delegate(Sample s) { s.InternetPingStatus = "Unavailable"; s.HttpsStatus = "Success"; }), "nu confirma o cadere de Internet");
            IList<Sample> gatewaySpikeWindow = HealthyWindow().Cast<Sample>().ToList();
            for (int i = 0; i < gatewaySpikeWindow.Count; i++) gatewaySpikeWindow[i].GatewayLatencyMs = i == gatewaySpikeWindow.Count - 1 ? 180 : 8;
            gatewaySpikeWindow[gatewaySpikeWindow.Count - 1].Events = String.Join(";", NetworkProbe.FindSampleEvents(gatewaySpikeWindow[gatewaySpikeWindow.Count - 1],
                gatewaySpikeWindow.Take(gatewaySpikeWindow.Count - 1).ToList()));
            Test(results, "gateway latency spike relative to recent baseline", gatewaySpikeWindow, "Creștere bruscă a latenței locale");
            ProbeResult majorityTargets = NetworkProbe.AggregateInternetTargets(new InternetTargetObservation[]
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                new InternetTargetObservation { Name = "Google", Status = "Success", LatencyMs = 40 },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            });
            bool majorityTargetAggregation = majorityTargets.Status == "Success" && majorityTargets.LatencyMs == 30;
            results.Add((majorityTargetAggregation ? "PASS" : "FAIL") + " | multi-target majority and median | " + (majorityTargetAggregation ? "2/3 targets reachable; median latency selected" : "target aggregation mismatch"));
            ProbeResult oneTarget = NetworkProbe.AggregateInternetTargets(new InternetTargetObservation[]
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 18 },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            });
            ProbeResult noTargets = NetworkProbe.AggregateInternetTargets(new InternetTargetObservation[]
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            });
            bool targetFailureStates = oneTarget.Status == "Partial" && oneTarget.LatencyMs == 18 && noTargets.Status == "AllFailed" && !noTargets.LatencyMs.HasValue;
            results.Add((targetFailureStates ? "PASS" : "FAIL") + " | partial and total target failure | " + (targetFailureStates ? "single target stays reachable; all-failed stays distinct" : "target failure classification mismatch"));
            Sample filteredTarget = BaseSample();
            filteredTarget.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                new InternetTargetObservation { Name = "Google", Status = "Success", LatencyMs = 24 },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            filteredTarget.Events = "InternetTargetDisagreement";
            Sample oneTargetNoHttps = BaseSample();
            oneTargetNoHttps.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            oneTargetNoHttps.HttpsStatus = "AllFailed";
            oneTargetNoHttps.Events = "InternetTargetDisagreement";
            Sample allUnavailable = BaseSample();
            allUnavailable.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            allUnavailable.HttpsStatus = "AllFailed";
            bool connectivityConsensus = NetworkProbe.DetermineConnectivity(filteredTarget) == "Partial" &&
                NetworkProbe.DetermineConnectivity(oneTargetNoHttps) == "Partial" && NetworkProbe.DetermineConnectivity(allUnavailable) == "OutageSuspected";
            results.Add((connectivityConsensus ? "PASS" : "FAIL") + " | endpoint disagreement and outage states | " + (connectivityConsensus ? "partial endpoint reachability is separated from suspected total outage" : "connectivity consensus mismatch"));
            IList<Sample> differingTargets = WindowWith(delegate(Sample s)
            {
                s.InternetPingStatus = "Success";
                s.InternetTargetResults = new List<InternetTargetObservation>
                {
                    new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                    new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Quad9", Status = "Success", LatencyMs = 24 }
                };
            });
            bool destinationFinding = DiagnosticEngine.AssessLikelySegment(differingTargets, AppLanguage.English).IndexOf("Some external destinations", StringComparison.Ordinal) >= 0;
            results.Add((destinationFinding ? "PASS" : "FAIL") + " | destination-specific response disagreement | " + (destinationFinding ? "does not mislabel a single filtered target as full outage" : "destination disagreement not diagnosed"));
            IList<Sample> upstreamOutage = WindowWith(delegate(Sample s)
            {
                s.InternetPingStatus = "AllFailed";
                s.InternetTargetResults = new List<InternetTargetObservation>
                {
                    new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
                };
                s.HttpsStatus = "AllFailed";
            });
            bool upstreamFinding = DiagnosticEngine.AssessLikelySegment(upstreamOutage, AppLanguage.English).IndexOf("Beyond the gateway", StringComparison.Ordinal) >= 0;
            results.Add((upstreamFinding ? "PASS" : "FAIL") + " | gateway-isolated external outage | " + (upstreamFinding ? "gateway success separates upstream-path suspicion" : "upstream segment not identified"));
            IList<Sample> localOutage = WindowWith(delegate(Sample s)
            {
                s.GatewayPingStatus = "TimedOut";
                s.GatewayLatencyMs = null;
                s.InternetPingStatus = "AllFailed";
                s.InternetTargetResults = new List<InternetTargetObservation>
                {
                    new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
                };
                s.HttpsStatus = "AllFailed";
            });
            bool localFinding = DiagnosticEngine.AssessLikelySegment(localOutage, AppLanguage.English).IndexOf("Local link to gateway", StringComparison.Ordinal) >= 0;
            results.Add((localFinding ? "PASS" : "FAIL") + " | local gateway-correlated outage | " + (localFinding ? "classifies the first failing segment as local" : "local segment not identified"));
            IList<Sample> routeSwitch = WindowWith(delegate(Sample s) { s.ActiveInterfaceChanged = true; });
            bool routeSwitchFinding = DiagnosticEngine.AssessLikelySegment(routeSwitch, AppLanguage.English).IndexOf("switched the active route interface", StringComparison.Ordinal) >= 0;
            results.Add((routeSwitchFinding ? "PASS" : "FAIL") + " | active route switch diagnosis | " + (routeSwitchFinding ? "notes route transitions without inferring cause" : "route switch not surfaced"));
            IList<Sample> dnsOnly = WindowWith(delegate(Sample s) { s.DnsStatus = "AllFailed"; s.InternetPingStatus = "Success"; });
            bool dnsFinding = DiagnosticEngine.AssessLikelySegment(dnsOnly, AppLanguage.English).IndexOf("DNS", StringComparison.Ordinal) >= 0;
            results.Add((dnsFinding ? "PASS" : "FAIL") + " | DNS failure while external IP remains reachable | " + (dnsFinding ? "separates name resolution from IP reachability" : "DNS segment not identified"));
            bool traceArgumentsSafe = RouteTrace.BuildArguments() == "/d /4 /h 8 /w 350 1.1.1.1" &&
                RouteTrace.BuildArguments(true) == "/d /6 /h 8 /w 350 2606:4700:4700::1111" &&
                RouteTrace.SelectIpv6Route(false, true) && !RouteTrace.SelectIpv6Route(true, true);
            results.Add((traceArgumentsSafe ? "PASS" : "FAIL") + " | bounded route trace arguments | " + (traceArgumentsSafe ? "fixed target; eight hops; 350 ms per probe" : "route trace options changed"));
            string traceFixture = "Tracing route to 1.1.1.1 over a maximum of 8 hops\r\n  1    1 ms    2 ms    3 ms  192.168.1.1\r\n  2     *       *       *     Request timed out.\r\n  3    8 ms    9 ms   10 ms  1.1.1.1\r\nTrace complete.";
            List<RouteTraceHop> parsedTrace = RouteTrace.ParseHops(traceFixture);
            bool traceParser = parsedTrace.Count == 3 && parsedTrace[0].Responded && parsedTrace[0].Address == "192.168.1.1" &&
                !parsedTrace[1].Responded && String.IsNullOrEmpty(parsedTrace[1].Address) && parsedTrace[2].Responded &&
                RouteTrace.Summarize(parsedTrace, "1.1.1.1", AppLanguage.English) == Localization.Get(AppLanguage.English, "RouteTraceSummaryReached");
            results.Add((traceParser ? "PASS" : "FAIL") + " | route trace hop parsing | " + (traceParser ? "latencies, addresses, and unanswered hops are separated" : "route trace rows were not parsed correctly"));
            List<RouteTraceHop> partialTrace = RouteTrace.ParseHops("  1    2 ms    3 ms    4 ms  192.168.1.1\r\n  2     *       *       *     Request timed out.");
            string partialTraceSummary = RouteTrace.Summarize(partialTrace, "1.1.1.1", AppLanguage.English);
            bool partialTraceIsCautious = partialTrace.Count == 2 && partialTraceSummary.IndexOf("not reached", StringComparison.OrdinalIgnoreCase) >= 0 &&
                partialTraceSummary.IndexOf("outage", StringComparison.OrdinalIgnoreCase) < 0;
            results.Add((partialTraceIsCautious ? "PASS" : "FAIL") + " | route trace partial result interpretation | " + (partialTraceIsCautious ? "timeouts are described without claiming an outage" : "partial trace was overinterpreted"));
            List<RouteTraceHop> noReplyTrace = RouteTrace.ParseHops("  1     *       *       *     Request timed out.");
            bool noReplyTraceIsCautious = noReplyTrace.Count == 1 &&
                RouteTrace.Summarize(noReplyTrace, "1.1.1.1", AppLanguage.Romanian) == Localization.Get(AppLanguage.Romanian, "RouteTraceSummaryNoReplies") &&
                RouteTrace.Summarize(new List<RouteTraceHop>(), "1.1.1.1", AppLanguage.English) == Localization.Get(AppLanguage.English, "RouteTraceSummaryUnavailable");
            results.Add((noReplyTraceIsCautious ? "PASS" : "FAIL") + " | route trace no-response and empty states | " + (noReplyTraceIsCautious ? "both states are explained without a false outage diagnosis" : "route trace empty-state handling mismatch"));
            bool interfaceTypes = NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Wireless80211) == "Wi-Fi" &&
                NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Ethernet) == "Ethernet" &&
                NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Tunnel) == "Tunnel" &&
                NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Loopback) == "Other";
            results.Add((interfaceTypes ? "PASS" : "FAIL") + " | active interface categories | " + (interfaceTypes ? "Wi-Fi, Ethernet, and other types distinguished without names" : "interface type mapping mismatch"));
            Sample ethernetWifiOff = BaseSample(); ethernetWifiOff.ActiveInterfaceType = "Ethernet"; ethernetWifiOff.WifiRelevant = false; ethernetWifiOff.WifiState = "Disconnected";
            ethernetWifiOff.Events = String.Join(";", NetworkProbe.FindSampleEvents(ethernetWifiOff, new List<Sample>()));
            bool ethernetIgnoresWifi = !NetworkProbe.HasWifiIssue(ethernetWifiOff) &&
                DiagnosticEngine.Analyze(new List<Sample> { ethernetWifiOff }).IndexOf("adaptorul deconectat", StringComparison.OrdinalIgnoreCase) < 0 &&
                NetworkProbe.DetermineConnectivity(ethernetWifiOff) == "OK";
            results.Add((ethernetIgnoresWifi ? "PASS" : "FAIL") + " | Ethernet with Wi-Fi disconnected | " + (ethernetIgnoresWifi ? "inactive Wi-Fi is not diagnosed as the active fault" : "inactive Wi-Fi created a false finding"));
            Sample wifiDisconnected = BaseSample(); wifiDisconnected.WifiState = "Disconnected"; wifiDisconnected.ActiveInterfaceType = "Wi-Fi"; wifiDisconnected.WifiRelevant = true;
            wifiDisconnected.Events = String.Join(";", NetworkProbe.FindSampleEvents(wifiDisconnected, new List<Sample>()));
            bool activeWifiRecognized = NetworkProbe.HasWifiIssue(wifiDisconnected) && wifiDisconnected.Events.Contains("WiFiDisconnected") &&
                NetworkProbe.DetermineConnectivity(wifiDisconnected) == "Degraded";
            results.Add((activeWifiRecognized ? "PASS" : "FAIL") + " | active Wi-Fi disconnect | " + (activeWifiRecognized ? "disconnect affects status only when Wi-Fi is the active route" : "active Wi-Fi disconnect not diagnosed"));
            Sample partialHttps = BaseSample(); partialHttps.HttpsStatus = "Success"; partialHttps.HttpsSucceeded = 2; partialHttps.HttpsAttempted = 3; partialHttps.Events = "HTTPSProbeDisagreement";
            bool partialHttpsIsPartial = NetworkProbe.DetermineConnectivity(partialHttps) == "Partial";
            results.Add((partialHttpsIsPartial ? "PASS" : "FAIL") + " | one HTTPS endpoint fails, others succeed | " + (partialHttpsIsPartial ? "reports partial endpoint evidence, not degraded Internet" : "partial HTTPS was overclassified"));
            Sample gatewayPingFiltered = BaseSample(); gatewayPingFiltered.GatewayPingStatus = "TimedOut"; gatewayPingFiltered.Events = "GatewayUnreachable";
            bool gatewayFilterIsNotOutage = NetworkProbe.DetermineConnectivity(gatewayPingFiltered) == "OK";
            results.Add((gatewayFilterIsNotOutage ? "PASS" : "FAIL") + " | gateway ICMP filtered but Internet works | " + (gatewayFilterIsNotOutage ? "gateway ping alone does not lower Internet status" : "gateway ICMP was overinterpreted"));
            Sample ipv6Only = BaseSample();
            ipv6Only.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            ipv6Only.InternetPingStatus = "AllFailed"; ipv6Only.InternetLatencyMs = null;
            ipv6Only.Ipv6TargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare IPv6", Status = "Success", LatencyMs = 31 },
                new InternetTargetObservation { Name = "Google IPv6", Status = "Success", LatencyMs = 35 },
                new InternetTargetObservation { Name = "Quad9 IPv6", Status = "Unavailable" }
            };
            ipv6Only.Ipv6LatencyMs = 33;
            ipv6Only.Events = String.Join(";", NetworkProbe.FindSampleEvents(ipv6Only, new List<Sample>()));
            bool ipv6Reachable = NetworkProbe.CountExternalSuccesses(ipv6Only) == 2 &&
                NetworkProbe.DetermineConnectivity(ipv6Only) == "OK" &&
                DiagnosticEngine.Analyze(new List<Sample> { ipv6Only }).Contains("Cloudflare IPv6");
            results.Add((ipv6Reachable ? "PASS" : "FAIL") + " | IPv6-only Internet reachability | " + (ipv6Reachable ? "IPv6 success prevents a false total outage" : "IPv6 reachability was lost or mislabeled"));
            bool scheduledHttps = NetworkProbe.ShouldCheckHttps(true, 3) && NetworkProbe.ShouldCheckHttps(false, 0) &&
                !NetworkProbe.ShouldCheckHttps(false, 2);
            results.Add((scheduledHttps ? "PASS" : "FAIL") + " | periodic HTTPS verification | " + (scheduledHttps ? "HTTPS runs every DNS interval and sooner on weak IP evidence" : "HTTPS schedule mismatch"));
            bool portalResponse = NetworkProbe.ClassifyUnexpectedHttpsResponse(302, "text/html", false) == "PortalOrIntercept" &&
                NetworkProbe.ClassifyUnexpectedHttpsResponse(200, "text/html; charset=utf-8", false) == "PortalOrIntercept" &&
                NetworkProbe.ClassifyUnexpectedHttpsResponse(200, "text/plain", false) == "HTTP_200" &&
                NetworkProbe.ClassifyUnexpectedHttpsResponse(204, "", true) == "Success";
            results.Add((portalResponse ? "PASS" : "FAIL") + " | captive portal/interception response classification | " + (portalResponse ? "redirect/HTML flagged as a clue without treating it as success" : "HTTP response classification mismatch"));
            bool portalConsensus = NetworkProbe.IsCaptivePortalSuspected(new ProbeResult[]
            {
                new ProbeResult { Status = "PortalOrIntercept" },
                new ProbeResult { Status = "PortalOrIntercept" },
                new ProbeResult { Status = "HTTP_403" }
            }) && !NetworkProbe.IsCaptivePortalSuspected(new ProbeResult[] { new ProbeResult { Status = "PortalOrIntercept" }, new ProbeResult { Status = "Success" } });
            Sample portalSample = BaseSample(); portalSample.InternetTargetResults = null; portalSample.InternetPingStatus = "AllFailed";
            portalSample.HttpsStatus = "AllFailed"; portalSample.CaptivePortalSuspected = true; portalSample.Events = "CaptivePortalSuspected";
            portalConsensus = portalConsensus && NetworkProbe.DetermineConnectivity(portalSample) == "Degraded" &&
                DiagnosticEngine.AssessLikelySegment(new List<Sample> { portalSample }, AppLanguage.Romanian).IndexOf("Portal captiv", StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((portalConsensus ? "PASS" : "FAIL") + " | portal needs multiple independent indications | " + (portalConsensus ? "single endpoint is not enough; portal is separated from total outage" : "portal evidence was over/under-classified"));
            bool proxyDetection = NetworkProbe.IsUsingProxy(new WebProxy("http://127.0.0.1:8888"), new Uri("https://example.com/")) &&
                !NetworkProbe.IsUsingProxy(new WebProxy(), new Uri("https://example.com/"));
            results.Add((proxyDetection ? "PASS" : "FAIL") + " | system proxy use detection | " + (proxyDetection ? "records only proxy use, not its address" : "proxy mode detection mismatch"));
            bool relativeSpike = NetworkProbe.IsLatencySpike(220, new double?[] { 78, 82, 80, 79 }) &&
                !NetworkProbe.IsLatencySpike(180, new double?[] { 178, 181, 179, 180 }) &&
                !NetworkProbe.IsLatencySpike(180, new double?[] { 25, 27 });
            results.Add((relativeSpike ? "PASS" : "FAIL") + " | relative latency spike baseline | " + (relativeSpike ? "detects a jump, not a stable high RTT or a short baseline" : "relative latency classification mismatch"));
            Sample ipv6Unavailable = BaseSample();
            ipv6Unavailable.InternetPingStatus = "AllFailed";
            ipv6Unavailable.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            ipv6Unavailable.Ipv6TargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare IPv6", Status = "Unavailable" },
                new InternetTargetObservation { Name = "Google IPv6", Status = "Unavailable" },
                new InternetTargetObservation { Name = "Quad9 IPv6", Status = "Unavailable" }
            };
            bool unsupportedIpv6IsNotLoss = NetworkProbe.CountExternalSuccesses(ipv6Unavailable) == 0 &&
                !ipv6Unavailable.Ipv6TargetResults.Any(delegate(InternetTargetObservation result) { return result.Status != "Unavailable"; }) &&
                NetworkProbe.Ipv6SockAddrSize() == 28;
            results.Add((unsupportedIpv6IsNotLoss ? "PASS" : "FAIL") + " | IPv6 unavailable and sockaddr layout | " + (unsupportedIpv6IsNotLoss ? "unsupported IPv6 targets are excluded; Windows sockaddr layout is correct" : "IPv6 unavailable status or native layout mismatch"));
            List<Sample> loadWindow = new List<Sample>();
            for (int i = 0; i < 6; i++)
            {
                Sample quiet = BaseSample(); quiet.DownloadMbps = 0.1; quiet.UploadMbps = 0.1; quiet.InternetLatencyMs = 20; loadWindow.Add(quiet);
                Sample active = BaseSample(); active.DownloadMbps = 5.0; active.UploadMbps = 0.1; active.InternetLatencyMs = 100; loadWindow.Add(active);
            }
            LoadLatencyComparison loadComparison = LoadLatencyAnalysis.Compare(loadWindow);
            bool loadCorrelation = loadComparison.QuietSamples == 6 && loadComparison.ActiveSamples == 6 && loadComparison.QuietMedianMs == 20 && loadComparison.ActiveMedianMs == 100;
            results.Add((loadCorrelation ? "PASS" : "FAIL") + " | passive quiet-vs-active latency comparison | " + (loadCorrelation ? "medians split by this PC's observed traffic; no generated test traffic" : "load correlation mismatch"));
            bool loadReportCaveat = DiagnosticEngine.Analyze(loadWindow, AppLanguage.English).IndexOf("not a controlled test", StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((loadReportCaveat ? "PASS" : "FAIL") + " | load comparison limits | " + (loadReportCaveat ? "clearly labels correlation as observational" : "missing observational limitation"));
            bool englishReport = DiagnosticEngine.Analyze(HealthyWindow(), AppLanguage.English).IndexOf("NETWORK SESSION DIAGNOSIS", StringComparison.Ordinal) >= 0;
            results.Add((englishReport ? "PASS" : "FAIL") + " | English report | " + (englishReport ? "default report language available" : "English report missing"));
            string romanianReport = DiagnosticEngine.Analyze(HealthyWindow(), AppLanguage.Romanian);
            bool romanianUi = Localization.Get(AppLanguage.Romanian, "ContinueChatGPT") == "Continuă cu ChatGPT" &&
                Localization.Get(AppLanguage.Romanian, "Romanian") == "Română" &&
                Localization.Get(AppLanguage.Romanian, "MetricGateway") == "Router" &&
                Localization.Get(AppLanguage.Romanian, "NoValue") == "—" &&
                Localization.Get(AppLanguage.Romanian, "MetricHeading") != Localization.Get(AppLanguage.English, "MetricHeading");
            results.Add((romanianUi ? "PASS" : "FAIL") + " | Romanian UI labels | " + (romanianUi ? "previously hardcoded controls now have Romanian labels" : "one or more Romanian labels are missing"));
            bool toolbarLabelsRomanian = Localization.Get(AppLanguage.Romanian, "RouteTraceButton") == "Testează ruta" &&
                Localization.Get(AppLanguage.Romanian, "LoadButton") == "Latență sub sarcină" &&
                Localization.Get(AppLanguage.Romanian, "OpenLogs") == "Deschide jurnalele" &&
                Localization.Get(AppLanguage.Romanian, "CopyReport") == "Copiază diagnosticul" &&
                Localization.Get(AppLanguage.Romanian, "AISettings") == "Setări AI" &&
                Localization.Get(AppLanguage.Romanian, "ContinueChatGPT") == "Continuă cu ChatGPT" &&
                Localization.Get(AppLanguage.Romanian, "DisconnectChatGPT") == "Deconectează ChatGPT";
            results.Add((toolbarLabelsRomanian ? "PASS" : "FAIL") + " | Romanian toolbar action labels | " + (toolbarLabelsRomanian ? "all visible actions have Romanian labels" : "one or more toolbar labels are untranslated"));
            Sample localizedRowSample = BaseSample();
            localizedRowSample.WifiState = "Disconnected";
            localizedRowSample.DnsStatus = "Failed";
            localizedRowSample.Connectivity = "Degraded";
            localizedRowSample.Events = "WiFiDisconnected;DNSFailure";
            List<object[]> englishGridRows = MainForm.FormatSampleGridRows(new List<Sample> { localizedRowSample }, AppLanguage.English);
            List<object[]> romanianGridRows = MainForm.FormatSampleGridRows(new List<Sample> { localizedRowSample }, AppLanguage.Romanian);
            bool historicalGridRowsRelocalize = englishGridRows.Count == 1 && romanianGridRows.Count == 1 &&
                Convert.ToString(englishGridRows[0][1]) == "Disconnected" && Convert.ToString(romanianGridRows[0][1]) == "Deconectat" &&
                Convert.ToString(englishGridRows[0][8]).Contains("DNS failure") && Convert.ToString(romanianGridRows[0][8]).Contains("Esec DNS") &&
                Convert.ToString(englishGridRows[0][8]) != Convert.ToString(romanianGridRows[0][8]);
            results.Add((historicalGridRowsRelocalize ? "PASS" : "FAIL") + " | historical activity rows relocalize | " + (historicalGridRowsRelocalize ? "existing samples can be rendered in either selected language" : "sample rows retain their original language"));
            bool customControlsInvalidateOnLocalizationChange = false;
            try
            {
                bool buttonInvalidated = false;
                bool chartInvalidated = false;
                using (GlassButton button = new GlassButton())
                {
                    IntPtr buttonHandle = button.Handle;
                    button.Invalidated += delegate { buttonInvalidated = true; };
                    button.Text = Localization.Get(AppLanguage.Romanian, "OpenLogs");
                }
                using (LatencyChartPanel chart = new LatencyChartPanel())
                {
                    IntPtr chartHandle = chart.Handle;
                    chart.Invalidated += delegate { chartInvalidated = true; };
                    chart.Language = AppLanguage.Romanian;
                }
                customControlsInvalidateOnLocalizationChange = buttonInvalidated && chartInvalidated;
            }
            catch { customControlsInvalidateOnLocalizationChange = false; }
            results.Add((customControlsInvalidateOnLocalizationChange ? "PASS" : "FAIL") + " | instant custom-control localization repaint | " + (customControlsInvalidateOnLocalizationChange ? "button text and chart invalidate immediately" : "a custom control did not request repaint"));
            bool updateManifestValid = false;
            bool updateManifestRejectsBadHash = false;
            try
            {
                UpdateManifest parsedUpdate = AutoUpdater.ParseManifest("{\"version\":\"1.2.3\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"}");
                updateManifestValid = parsedUpdate.Version == new Version(1, 2, 3) && parsedUpdate.Sha256.Length == 64;
                try { AutoUpdater.ParseManifest("{\"version\":\"1.2.3\",\"sha256\":\"not-a-hash\"}"); }
                catch (InvalidDataException) { updateManifestRejectsBadHash = true; }
            }
            catch { }
            bool updateMetadataValidation = updateManifestValid && updateManifestRejectsBadHash;
            results.Add((updateMetadataValidation ? "PASS" : "FAIL") + " | updater manifest validation | " + (updateMetadataValidation ? "semantic version and SHA-256 checked; malformed hash rejected" : "manifest validation mismatch"));
            Uri trustedReleaseUri, trustedRawUri, untrustedUpdateUri;
            bool updaterReleaseRouting = AutoUpdater.IsTrustedUpdateUrl(AutoUpdater.GetPackageUrl(new Version(2, 1, 0)), out trustedReleaseUri) &&
                trustedReleaseUri.AbsolutePath == "/Lexod24/network-monitor-diagnostic/releases/download/v2.1.0/NetworkMonitor-Portable.zip" &&
                AutoUpdater.IsTrustedUpdateUrl("https://raw.githubusercontent.com/Lexod24/network-monitor-diagnostic/main/update.json", out trustedRawUri) &&
                !AutoUpdater.IsTrustedUpdateUrl("https://github.com/attacker/example/releases/download/v2.1.0/NetworkMonitor-Portable.zip", out untrustedUpdateUri) &&
                !AutoUpdater.IsTrustedUpdateUrl("http://github.com/Lexod24/network-monitor-diagnostic/releases/download/v2.1.0/NetworkMonitor-Portable.zip", out untrustedUpdateUri);
            results.Add((updaterReleaseRouting ? "PASS" : "FAIL") + " | updater release asset routing | " + (updaterReleaseRouting ? "portable updates use this repository's HTTPS release asset; only the update manifest uses its trusted raw source" : "release asset URL or HTTPS host validation mismatch"));
            byte[] hashInput = Encoding.ASCII.GetBytes("abc");
            string knownHash;
            using (MemoryStream hashStream = new MemoryStream(hashInput)) knownHash = AutoUpdater.ComputeSha256(hashStream);
            bool updateHashCorrect = knownHash == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
            results.Add((updateHashCorrect ? "PASS" : "FAIL") + " | updater SHA-256 verification | " + (updateHashCorrect ? "matches the published standard test vector" : "SHA-256 mismatch"));
            string[] untranslatedReportLabels = new string[] { "gateway", " median ", "jitter", "n/a", "success/attempts", "no successful samples" }
                .Where(delegate(string englishText) { return romanianReport.IndexOf(englishText, StringComparison.OrdinalIgnoreCase) >= 0; }).ToArray();
            bool romanianReportLocalized = untranslatedReportLabels.Length == 0;
            results.Add((romanianReportLocalized ? "PASS" : "FAIL") + " | Romanian report localization | " + (romanianReportLocalized ? "statistics and endpoint summaries do not leak English labels" : "untranslated labels: " + String.Join(", ", untranslatedReportLabels)));
            string romanianLoadReport = DiagnosticEngine.Analyze(loadWindow, AppLanguage.Romanian);
            string[] untranslatedLoadLabels = new string[] { "gateway", " median ", "jitter", "n/a", "success/attempts", "no successful samples" }
                .Where(delegate(string englishText) { return romanianLoadReport.IndexOf(englishText, StringComparison.OrdinalIgnoreCase) >= 0; }).ToArray();
            bool romanianLoadLocalized = untranslatedLoadLabels.Length == 0 && romanianLoadReport.Contains("Mediana routerului");
            results.Add((romanianLoadLocalized ? "PASS" : "FAIL") + " | Romanian load comparison localization | " + (romanianLoadLocalized ? "active and quiet period labels are Romanian" : "untranslated load report text: " + String.Join(", ", untranslatedLoadLabels)));
            bool pkce = ChatGptPlanClient.CreateCodeChallenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk") == "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
            results.Add((pkce ? "PASS" : "FAIL") + " | PKCE S256 | " + (pkce ? "RFC challenge vector matches" : "challenge mismatch"));
            bool loopbackCallback = false;
            string loopbackError = "";
            try { loopbackCallback = ChatGptPlanClient.SelfTestLoopbackCallback(); }
            catch (Exception exception) { loopbackError = exception.Message; }
            results.Add((loopbackCallback ? "PASS" : "FAIL") + " | OAuth loopback callback | " + (loopbackCallback ? "local callback received and parsed" : "local callback failed: " + loopbackError));
            bool pendingClientIdRetained = ChatGptPlanClient.ResolveIssuedClientId(null, "issued-client", "new-callback-client") == "issued-client" &&
                ChatGptPlanClient.ResolveIssuedClientId("saved-client", "pending-client", "callback-client") == "saved-client";
            results.Add((pendingClientIdRetained ? "PASS" : "FAIL") + " | OAuth client registration retry | " + (pendingClientIdRetained ? "saved registration ID wins on retry" : "retry registration ID selection failed"));
            string invalidGrantMessage = ChatGptPlanClient.BuildSignInFailureMessage("invalid_grant", "exchanging the authorization code", "(HTTP 400; OAuth error: invalid_grant)");
            bool actionableInvalidGrant = invalidGrantMessage.IndexOf("fresh sign-in", StringComparison.OrdinalIgnoreCase) >= 0 &&
                invalidGrantMessage.IndexOf("kept", StringComparison.OrdinalIgnoreCase) >= 0 &&
                invalidGrantMessage.IndexOf("expired or was already used", StringComparison.OrdinalIgnoreCase) < 0;
            results.Add((actionableInvalidGrant ? "PASS" : "FAIL") + " | OAuth invalid_grant recovery | " + (actionableInvalidGrant ? "retry guidance preserves registration" : "invalid_grant retry guidance missing"));
            bool requestIdSanitized = ChatGptPlanClient.SanitizeRequestId("req_ABC-123") == "req_ABC-123" &&
                ChatGptPlanClient.SanitizeRequestId("req_ABC;secret") == null;
            results.Add((requestIdSanitized ? "PASS" : "FAIL") + " | OAuth request ID display | " + (requestIdSanitized ? "safe request IDs retained; other text rejected" : "request ID sanitization failed"));
            TestOidc(results);
            IList<Sample> privacySamples = HealthyWindow();
            privacySamples[0].Ipv6TargetResults = new List<InternetTargetObservation> { new InternetTargetObservation { Name = "Cloudflare IPv6", Status = "Success" } };
            privacySamples[0].WifiChannel = 44; privacySamples[0].WifiBand = "5 GHz"; privacySamples[0].WifiRadioType = "802.11ax";
            privacySamples[0].WifiReceiveRateMbps = 1201; privacySamples[0].WifiTransmitRateMbps = 960;
            privacySamples[0].Events = "WindowsWifiDisconnected:2;WindowsDhcpIssue:1;WifiAccessPointChanged;MyPrivateWifi;WindowsRawMessage:secret";
            string summary = ChatGptPlanClient.BuildAggregatedSummary(privacySamples, AppLanguage.English);
            bool sanitized = summary.IndexOf("192.0.2.45", StringComparison.Ordinal) < 0 && summary.IndexOf("MyPrivateWifi", StringComparison.Ordinal) < 0 &&
                summary.IndexOf("1.1.1.1", StringComparison.Ordinal) < 0 && summary.IndexOf("8.8.8.8", StringComparison.Ordinal) < 0 &&
                summary.IndexOf("2606:4700:4700::1111", StringComparison.Ordinal) < 0 && summary.IndexOf("AA-BB-CC-DD-EE-FF", StringComparison.Ordinal) < 0 &&
                summary.IndexOf("WindowsRawMessage", StringComparison.Ordinal) < 0 && summary.Contains("WindowsWifiDisconnected:2") && summary.Contains("wifi_channel=44");
            results.Add((sanitized ? "PASS" : "FAIL") + " | AI summary privacy | " + (sanitized ? "no raw network identifiers" : "raw identifier present"));
            privacySamples[privacySamples.Count - 1].WifiSsid = "Private Test Network";
            privacySamples[privacySamples.Count - 1].WifiBssid = "AA-BB-CC-DD-EE-FF";
            string reportPreviewDefault = ReportExportFormatter.BuildPreview("base report", privacySamples, false, AppLanguage.English);
            string reportPreviewDisclosed = ReportExportFormatter.BuildPreview("base report", privacySamples, true, AppLanguage.English);
            bool reportPrivacyGate = reportPreviewDefault == "base report" && reportPreviewDisclosed.Contains("Private Test Network") && reportPreviewDisclosed.Contains("AA-BB-CC-DD-EE-FF");
            results.Add((reportPrivacyGate ? "PASS" : "FAIL") + " | report export identifier disclosure | " + (reportPrivacyGate ? "identifiers hidden by default and revealed only by explicit preview choice" : "report identifier disclosure policy failed"));
            Dictionary<string, object> aiPayload = ChatGptPlanClient.CreateResponsesPayload("test-model",
                new Dictionary<string, object> { { "role", "developer" }, { "content", "instructions" } },
                new Dictionary<string, object> { { "role", "user" }, { "content", summary } });
            bool noStoreStreaming = aiPayload.ContainsKey("store") && aiPayload["store"].Equals(false) && aiPayload.ContainsKey("stream") && aiPayload["stream"].Equals(true);
            results.Add((noStoreStreaming ? "PASS" : "FAIL") + " | Responses privacy flags | " + (noStoreStreaming ? "store=false and stream=true" : "required request flags missing"));
            bool aiEndpoints = AiProviderClient.GetEndpoint(AiProvider.Ollama) == "http://127.0.0.1:11434/api/chat" &&
                AiProviderClient.GetEndpoint(AiProvider.Gemini).StartsWith("https://generativelanguage.googleapis.com/", StringComparison.Ordinal) &&
                AiProviderClient.GetEndpoint(AiProvider.Groq) == "https://api.groq.com/openai/v1/chat/completions";
            results.Add((aiEndpoints ? "PASS" : "FAIL") + " | alternate AI provider endpoints | " + (aiEndpoints ? "local Ollama and HTTPS cloud providers configured" : "provider endpoint mismatch"));
            bool aiPrompt = AiProviderClient.BuildPrompt("aggregate-only-test", AppLanguage.Romanian).StartsWith("Explain this network-monitoring report in plain Romanian.", StringComparison.Ordinal) &&
                AiProviderClient.BuildPrompt("aggregate-only-test", AppLanguage.English).Contains("aggregate-only-test");
            results.Add((aiPrompt ? "PASS" : "FAIL") + " | alternate AI prompt language and report | " + (aiPrompt ? "language and aggregated report included" : "prompt content mismatch"));
            bool rejectsMissingCloudKey = false;
            try { AiProviderClient.Validate(new AiProviderSettings { Provider = AiProvider.Groq, Model = "test-model", ApiKey = "" }); }
            catch (InvalidOperationException) { rejectsMissingCloudKey = true; }
            bool acceptsOllamaWithoutKey = true;
            try { AiProviderClient.Validate(new AiProviderSettings { Provider = AiProvider.Ollama, Model = "qwen3:4b", ApiKey = "" }); }
            catch { acceptsOllamaWithoutKey = false; }
            bool providerValidation = rejectsMissingCloudKey && acceptsOllamaWithoutKey;
            results.Add((providerValidation ? "PASS" : "FAIL") + " | alternate AI credential validation | " + (providerValidation ? "cloud key required; local Ollama key not required" : "provider credential validation failed"));
            bool aiResponseParsing = AiProviderClient.ParseOllamaResponse("{\"message\":{\"content\":\"local answer\"}}") == "local answer" &&
                AiProviderClient.ParseGeminiResponse("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"gemini answer\"}]}}]}") == "gemini answer" &&
                AiProviderClient.ParseOpenAiCompatibleResponse("{\"choices\":[{\"message\":{\"content\":\"groq answer\"}}]}") == "groq answer";
            results.Add((aiResponseParsing ? "PASS" : "FAIL") + " | alternate AI response parsing | " + (aiResponseParsing ? "Ollama, Gemini, and Groq response shapes parsed" : "provider response parsing mismatch"));
            bool dpapiSettingsRoundTrip = false;
            try
            {
                string testSettings = "{\"provider\":\"Groq\",\"apiKey\":\"test-secret\"}";
                byte[] protectedSettings = AiProviderClient.ProtectSettings(testSettings);
                dpapiSettingsRoundTrip = Encoding.UTF8.GetString(protectedSettings) != testSettings && AiProviderClient.UnprotectSettings(protectedSettings) == testSettings;
            }
            catch { dpapiSettingsRoundTrip = false; }
            results.Add((dpapiSettingsRoundTrip ? "PASS" : "FAIL") + " | AI settings DPAPI protection | " + (dpapiSettingsRoundTrip ? "per-user encrypted settings round trip" : "settings encryption round trip failed"));
            LatencyStatistics latencyStats = LatencyStatistics.Calculate(new double?[] { 10, 20, null, 40, 50 });
            bool robustLatencyStats = latencyStats.Count == 4 && latencyStats.Minimum == 10 && latencyStats.Median == 30 && latencyStats.P95 == 50 && latencyStats.Maximum == 50 && latencyStats.Jitter == 10;
            results.Add((robustLatencyStats ? "PASS" : "FAIL") + " | latency percentile and jitter calculations | " + (robustLatencyStats ? "median/p95 and gap-aware jitter match known values" : "latency statistics mismatch"));
            string statsReport = DiagnosticEngine.Analyze(new List<Sample> { HealthyWindow()[0], HealthyWindow()[1] }, AppLanguage.English);
            bool reportIncludesStats = statsReport.IndexOf("median", StringComparison.OrdinalIgnoreCase) >= 0 && statsReport.IndexOf("p95", StringComparison.OrdinalIgnoreCase) >= 0 && statsReport.IndexOf("jitter", StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((reportIncludesStats ? "PASS" : "FAIL") + " | local report latency statistics | " + (reportIncludesStats ? "percentiles and jitter included" : "latency statistics missing"));
            bool rateCalculation = NetworkProbe.CalculateMegabitsPerSecond(2000000, 1000000, 1) == 8.0 &&
                !NetworkProbe.CalculateMegabitsPerSecond(100, 200, 1).HasValue &&
                !NetworkProbe.CalculateMegabitsPerSecond(200, 100, 0).HasValue;
            results.Add((rateCalculation ? "PASS" : "FAIL") + " | passive network traffic rates | " + (rateCalculation ? "Mbps conversion and counter resets handled" : "traffic rate calculation mismatch"));
            bool csvSchema = CsvLogger.HeaderMatches("\uFEFF" + "TimestampLocal,WifiState,WifiSignalPercent,WifiChannel,WifiBand,WifiRadioType,WifiReceiveRateMbps,WifiTransmitRateMbps,WifiSignalSource,WifiSignalPrecision,WifiChannelSource,WifiChannelPrecision,WifiBandSource,WifiBandPrecision,WifiRadioSource,WifiRadioPrecision,WifiRateSource,WifiRatePrecision,ActiveInterfaceType,GatewayPingStatus,GatewayLatencyMs,GatewayIcmpNonResponsePctRolling60s,InternetPingStatus,InternetIpv4LatencyMs,InternetIpv4IcmpNonResponsePctRolling60s,InternetIpv4Targets,InternetIpv4TargetsSucceeded,InternetIpv4TargetsAttempted,InternetIpv6LatencyMs,InternetIpv6Targets,InternetIpv6TargetsSucceeded,InternetIpv6TargetsAttempted,HttpsStatus,HttpsLatencyMs,HttpsEndpoints,HttpsSucceeded,HttpsAttempted,HttpsUsedWindowsProxy,CaptivePortalSuspected,DnsStatus,DnsLatencyMs,DnsEndpoints,DnsSucceeded,DnsAttempted,Connectivity,Events,WindowsEventAccess,WindowsEventMarkers,NetworkDownloadMbps,NetworkUploadMbps") &&
                !CsvLogger.HeaderMatches("TimestampLocal,WifiState,Events");
            Sample csvPrivacy = BaseSample();
            csvPrivacy.InternetTargetResults = new List<InternetTargetObservation> { new InternetTargetObservation { Name = "Cloudflare", Status = "Success" } };
            csvPrivacy.Ipv6TargetResults = new List<InternetTargetObservation> { new InternetTargetObservation { Name = "Cloudflare IPv6", Status = "Success" } };
            string csvRow = CsvLogger.FormatSampleRow(csvPrivacy);
            csvSchema = csvSchema && CsvLogger.CsvColumnCount == csvRow.Split(',').Length &&
                csvRow.IndexOf("1.1.1.1", StringComparison.Ordinal) < 0 && csvRow.IndexOf("2606:4700:4700::1111", StringComparison.Ordinal) < 0 &&
                csvRow.IndexOf("PrivateNetwork", StringComparison.Ordinal) < 0 && csvRow.IndexOf("AA-BB-CC-DD-EE-FF", StringComparison.Ordinal) < 0;
            results.Add((csvSchema ? "PASS" : "FAIL") + " | CSV schema migration guard | " + (csvSchema ? "new schema recognized; old file will be rotated intact" : "CSV schema guard failed"));

            DateTimeOffset historyStart = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            List<ConnectionIncident> groupedHistory = ConnectionHistoryReader.BuildIncidents(new ConnectionHistorySample[]
            {
                new ConnectionHistorySample { Timestamp = historyStart.AddSeconds(10), State = "OK" },
                new ConnectionHistorySample { Timestamp = historyStart.AddSeconds(5), State = "Degraded", Events = "DNSFailure" },
                new ConnectionHistorySample { Timestamp = historyStart, State = "OutageSuspected", GatewayMs = 12 }
            });
            bool historyGroupsRecovery = groupedHistory.Count == 1 && groupedHistory[0].State == "OutageSuspected" && groupedHistory[0].Samples == 2 && groupedHistory[0].RecoveredAt == historyStart.AddSeconds(10);
            results.Add((historyGroupsRecovery ? "PASS" : "FAIL") + " | connection history episode grouping | " + (historyGroupsRecovery ? "consecutive degraded/outage samples combine and close on a normal sample" : "episode grouping or recovery boundary mismatch"));
            List<ConnectionIncident> historyGap = ConnectionHistoryReader.BuildIncidents(new ConnectionHistorySample[]
            {
                new ConnectionHistorySample { Timestamp = historyStart, State = "OutageSuspected" },
                new ConnectionHistorySample { Timestamp = historyStart.AddSeconds(45), State = "Degraded" }
            });
            bool gapSplitsHistory = historyGap.Count == 2 && historyGap[1].HasDataGap && !historyGap[1].RecoveredAt.HasValue;
            results.Add((gapSplitsHistory ? "PASS" : "FAIL") + " | connection history monitoring gaps | " + (gapSplitsHistory ? "long gaps split episodes without claiming recovery" : "a monitoring gap was treated as continuous connectivity"));
            bool historyCsv = false;
            string historyTestDirectory = Path.Combine(Path.GetTempPath(), "NetworkMonitor-History-Test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(historyTestDirectory);
                string historyCsvPath = Path.Combine(historyTestDirectory, "connection-monitor-app.csv");
                string historyCsvText = "Events,Connectivity,TimestampLocal,GatewayLatencyMs,InternetIpv4LatencyMs,DnsStatus,WifiState\r\n\"DNSFailure, note \"\"quoted\"\"\",Degraded,2026-01-01 00:00:00.000 +00:00,7.5,,AllFailed,Connected\r\n,OK,2026-01-01 00:00:05.000 +00:00,4.0,12.0,Success,Connected\r\n";
                File.WriteAllText(historyCsvPath, historyCsvText, new UTF8Encoding(true));
                ConnectionHistoryData historyData = ConnectionHistoryReader.Load(historyTestDirectory);
                historyCsv = historyData.FilesRead == 1 && historyData.SamplesRead == 2 && historyData.Incidents.Count == 1 && historyData.Incidents[0].Events.Contains("DNSFailure, note \"quoted\"") && historyData.Incidents[0].RecoveredAt.HasValue;
            }
            catch { historyCsv = false; }
            finally { try { if (Directory.Exists(historyTestDirectory)) Directory.Delete(historyTestDirectory, true); } catch { } }
            results.Add((historyCsv ? "PASS" : "FAIL") + " | connection history CSV compatibility | " + (historyCsv ? "reordered columns and quoted commas/quotes are parsed; only local episode records are created" : "CSV parser failed on a valid quoted record"));

            DateTimeOffset alertStart = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            ConnectionAlertTracker alertTracker = new ConnectionAlertTracker();
            bool alertDebounced = alertTracker.Observe("OutageSuspected", alertStart, true) == ConnectionAlertKind.None &&
                alertTracker.Observe("OutageSuspected", alertStart.AddSeconds(5), true) == ConnectionAlertKind.OutageStarted &&
                alertTracker.Observe("OutageSuspected", alertStart.AddSeconds(10), true) == ConnectionAlertKind.None;
            results.Add((alertDebounced ? "PASS" : "FAIL") + " | connection alert outage debounce | " + (alertDebounced ? "requires two consecutive suspected-outage samples and emits once per episode" : "single or repeated samples were announced incorrectly"));
            bool alertRecovery = alertTracker.Observe("Connected", alertStart.AddSeconds(15), true) == ConnectionAlertKind.None &&
                alertTracker.Observe("Connected", alertStart.AddSeconds(20), true) == ConnectionAlertKind.Recovered &&
                alertTracker.Observe("Connected", alertStart.AddSeconds(25), true) == ConnectionAlertKind.None;
            results.Add((alertRecovery ? "PASS" : "FAIL") + " | connection alert recovery debounce | " + (alertRecovery ? "recovery requires two normal samples and emits once" : "recovery alert threshold mismatch"));
            ConnectionAlertTracker gapTracker = new ConnectionAlertTracker();
            ConnectionAlertKind gapFirst = gapTracker.Observe("OutageSuspected", alertStart, true);
            ConnectionAlertKind gapSecond = gapTracker.Observe("OutageSuspected", alertStart.AddSeconds(31), true);
            ConnectionAlertKind gapThird = gapTracker.Observe("OutageSuspected", alertStart.AddSeconds(36), true);
            ConnectionAlertKind gapRecoveryFirst = gapTracker.Observe("Connected", alertStart.AddSeconds(41), true);
            ConnectionAlertKind gapRecoverySecond = gapTracker.Observe("Connected", alertStart.AddSeconds(46), true);
            bool alertGapAndCooldown = gapFirst == ConnectionAlertKind.None && gapSecond == ConnectionAlertKind.None && gapThird == ConnectionAlertKind.OutageStarted &&
                gapRecoveryFirst == ConnectionAlertKind.None && gapRecoverySecond == ConnectionAlertKind.Recovered;
            ConnectionAlertKind cooldownFirst = gapTracker.Observe("OutageSuspected", alertStart.AddSeconds(50), true);
            ConnectionAlertKind cooldownSecond = gapTracker.Observe("OutageSuspected", alertStart.AddSeconds(55), true);
            alertGapAndCooldown = alertGapAndCooldown && cooldownFirst == ConnectionAlertKind.None && cooldownSecond == ConnectionAlertKind.None;
            results.Add((alertGapAndCooldown ? "PASS" : "FAIL") + " | connection alert gap and cooldown | " + (alertGapAndCooldown ? "long sample gaps reset the streak and repeated outages inside cooldown do not spam" : "gap=" + gapFirst + "/" + gapSecond + "/" + gapThird + ", recovery=" + gapRecoveryFirst + "/" + gapRecoverySecond + ", cooldown=" + cooldownFirst + "/" + cooldownSecond));
            AppLanguage[] alertLanguages = new[] { AppLanguage.English, AppLanguage.Romanian, AppLanguage.French, AppLanguage.Spanish, AppLanguage.Italian, AppLanguage.German, AppLanguage.Portuguese };
            bool alertLocalization = alertLanguages.All(delegate(AppLanguage item)
            {
                return Localization.Get(item, "ConnectionAlertsEnabled") != "ConnectionAlertsEnabled" &&
                    Localization.Get(item, "ConnectionAlertsDetails") != "ConnectionAlertsDetails" &&
                    Localization.Get(item, "ConnectionAlertOutageTitle") != "ConnectionAlertOutageTitle" &&
                    Localization.Get(item, "ConnectionAlertRecoveredTitle") != "ConnectionAlertRecoveredTitle" &&
                    Localization.Get(item, "ApplicationSettings") != "ApplicationSettings";
            });
            results.Add((alertLocalization ? "PASS" : "FAIL") + " | connection alerts localization | " + (alertLocalization ? "settings and interruption/recovery notifications are translated in all seven app languages" : "a connection-alert translation is missing"));

            bool speedProviderPolicy = SpeedTestProviderCatalog.All.Count == 4 &&
                SpeedTestProviderCatalog.Find("Ookla") != null && SpeedTestProviderCatalog.Find("Netograf") != null &&
                SpeedTestProviderCatalog.Find("DIGI") != null && SpeedTestProviderCatalog.Find("Vodafone") != null &&
                SpeedTestProviderCatalog.All.All(delegate(SpeedTestProvider provider) { Uri uri; return Uri.TryCreate(provider.Url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps; }) &&
                SpeedTestNavigationPolicy.IsAllowedTopLevelUri(SpeedTestProviderCatalog.Find("DIGI"), "https://speedcheck-b.rcs-rds.ro/") &&
                !SpeedTestNavigationPolicy.IsAllowedTopLevelUri(SpeedTestProviderCatalog.Find("DIGI"), "http://www.digi.ro/") &&
                !SpeedTestNavigationPolicy.IsAllowedTopLevelUri(SpeedTestProviderCatalog.Find("Ookla"), "https://example.com/");
            bool speedFallbackPolicy = SpeedTestNavigationPolicy.ShouldFallback(false, 0) &&
                SpeedTestNavigationPolicy.ShouldFallback(true, 404) &&
                SpeedTestNavigationPolicy.ShouldFallback(true, 500) &&
                !SpeedTestNavigationPolicy.ShouldFallback(true, 200) &&
                !SpeedTestNavigationPolicy.ShouldFallback(true, 302);
            bool speedPageLocalization = Localization.Get(AppLanguage.English, "SpeedTab") == "Speed test" &&
                Localization.Get(AppLanguage.Romanian, "SpeedTab") == "Test de viteză" &&
                Localization.Get(AppLanguage.Romanian, "SpeedDisclosure").IndexOf("nu citește și nu salvează rezultatele", StringComparison.OrdinalIgnoreCase) >= 0 &&
                Localization.Get(AppLanguage.English, "SpeedDisclosure").IndexOf("does not read or save results", StringComparison.OrdinalIgnoreCase) >= 0 &&
                Localization.Get(AppLanguage.Romanian, "SpeedDisclosure").IndexOf("se șterge la închiderea aplicației", StringComparison.OrdinalIgnoreCase) >= 0 &&
                Localization.Get(AppLanguage.English, "SpeedDisclosure").IndexOf("removed when the app closes", StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((speedProviderPolicy ? "PASS" : "FAIL") + " | speed provider and HTTPS navigation policy | " + (speedProviderPolicy ? "four fixed providers, HTTPS-only, provider hosts allowlisted" : "provider catalog or navigation allowlist mismatch"));
            results.Add((speedFallbackPolicy ? "PASS" : "FAIL") + " | speed-page error and browser-fallback policy | " + (speedFallbackPolicy ? "navigation errors and HTTP 4xx/5xx offer fallback; successful responses do not" : "fallback classification mismatch"));
            results.Add((speedPageLocalization ? "PASS" : "FAIL") + " | speed-test notices and localization | " + (speedPageLocalization ? "English and Romanian disclose traffic, provider processing, no result storage, and no AI transfer" : "speed-test translations or privacy notice missing"));

            bool speedPageStartup = false;
            string speedPageStartupDetails = "not run";
            try
            {
                using (MainForm form = new MainForm(false))
                {
                    SpeedTestPage page = (SpeedTestPage)typeof(MainForm).GetField("speedTestPage", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                    FieldInfo webViewField = typeof(SpeedTestPage).GetField("webView", BindingFlags.Instance | BindingFlags.NonPublic);
                    GlassComboBox providerSelector = (GlassComboBox)typeof(SpeedTestPage).GetField("providerSelector", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page);
                    GlassButton fallbackButton = (GlassButton)typeof(SpeedTestPage).GetField("browserButton", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page);
                    MemoryManagementPage memoryPage = (MemoryManagementPage)typeof(MainForm).GetField("memoryPage", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                    GlassButton adminHelperButton = (GlassButton)typeof(MemoryManagementPage).GetField("adminHelperButton", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(memoryPage);
                    GlassComboBox languageSelector = (GlassComboBox)typeof(MainForm).GetField("languageSelector", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                    bool noStartupWebView = webViewField.GetValue(page) == null;
                    languageSelector.SelectedIndex = 1;
                    bool romanian = page.Controls.OfType<Label>().Any(delegate(Label label) { return label.Text == "Test de viteză"; });
                    bool memoryHelperRomanian = adminHelperButton.Text == "Pornește helperul Admin";
                    languageSelector.SelectedIndex = 0;
                    bool english = page.Controls.OfType<Label>().Any(delegate(Label label) { return label.Text == "Speed test"; });
                    bool memoryHelperEnglish = adminHelperButton.Text == "Start Admin helper";
                    providerSelector.SelectedIndex = 2;
                    page.ApplyNavigationResult(false, 0);
                    bool errorShowsFallback = fallbackButton.Enabled;
                    page.ApplyNavigationResult(true, 200);
                    bool fallbackAvailableAfterLoad = fallbackButton.Enabled;
                    bool historyRemoved = typeof(MainForm).GetField("historyPage", BindingFlags.Instance | BindingFlags.NonPublic) == null && typeof(SpeedTestPage).GetField("historyButton", BindingFlags.Instance | BindingFlags.NonPublic) == null;
                    bool providerUsesGlassStyle = providerSelector.GetType() == typeof(GlassComboBox) && providerSelector.Items.Count == SpeedTestProviderCatalog.All.Count;
                    speedPageStartup = noStartupWebView && romanian && english && memoryHelperRomanian && memoryHelperEnglish && errorShowsFallback && fallbackAvailableAfterLoad && historyRemoved && providerUsesGlassStyle;
                    speedPageStartupDetails = "webview=" + noStartupWebView + ", ro=" + romanian + ", en=" + english + ", memoryHelperRo=" + memoryHelperRomanian + ", memoryHelperEn=" + memoryHelperEnglish + ", errorFallback=" + errorShowsFallback + ", fallbackAfterLoad=" + fallbackAvailableAfterLoad + ", historyRemoved=" + historyRemoved + ", providerStyle=" + providerUsesGlassStyle;
                }
            }
            catch (Exception ex) { speedPageStartup = false; speedPageStartupDetails = ex.GetType().Name + ": " + ex.Message; }
            results.Add((speedPageStartup ? "PASS" : "FAIL") + " | speed page startup, language switch, and history removal | " + (speedPageStartup ? "only the provider test remains; language switches and browser fallback work" : speedPageStartupDetails));

            bool dashboardRedesign = false;
            string dashboardRedesignDetails = "not run";
            try
            {
                using (MainForm form = new MainForm(false))
                {
                    BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    Panel overview = (Panel)typeof(MainForm).GetField("overviewHeader", flags).GetValue(form);
                    Panel settings = (Panel)typeof(MainForm).GetField("settingsPage", flags).GetValue(form);
                    GlassButton aiSettings = (GlassButton)typeof(MainForm).GetField("aiSettingsButton", flags).GetValue(form);
                    GlassButton appSettings = (GlassButton)typeof(MainForm).GetField("appSettingsButton", flags).GetValue(form);
                    SoftSurfacePanel settingsSurface = settings.Controls.Find("SettingsPreferences", true).OfType<SoftSurfacePanel>().FirstOrDefault();
                    settings.Size = new Size(500, 500);
                    settings.PerformLayout();
                SoftSurfacePanel aiSettingsCard = settings.Controls.Find("AISettingsCard", true).OfType<SoftSurfacePanel>().FirstOrDefault();
                SoftSurfacePanel appSettingsCard = settings.Controls.Find("AppSettingsCard", true).OfType<SoftSurfacePanel>().FirstOrDefault();
                bool compactSettingsFit = settingsSurface != null && aiSettingsCard != null && appSettingsCard != null && settingsSurface.Height >= 260 && aiSettings.Bottom <= aiSettingsCard.ClientSize.Height && appSettings.Bottom <= appSettingsCard.ClientSize.Height;
                    settings.Size = new Size(1200, 700);
                    settings.PerformLayout();
                bool wideSettingsFit = settingsSurface != null && aiSettingsCard != null && appSettingsCard != null && settingsSurface.Right <= settings.ClientSize.Width && aiSettingsCard.Right <= settingsSurface.ClientSize.Width && appSettingsCard.Right <= settingsSurface.ClientSize.Width && aiSettings.Right <= aiSettingsCard.ClientSize.Width && appSettings.Right <= appSettingsCard.ClientSize.Width;
                    Panel report = (Panel)typeof(MainForm).GetField("reportPage", flags).GetValue(form);
                    ConnectionHistoryPage connectionHistory = (ConnectionHistoryPage)typeof(MainForm).GetField("connectionHistoryPage", flags).GetValue(form);
                    Panel system = (Panel)typeof(MainForm).GetField("systemPage", flags).GetValue(form);
                    TableLayoutPanel metricGrid = (TableLayoutPanel)typeof(MainForm).GetField("metricsLayout", flags).GetValue(form);
                    GlassButton routeAction = (GlassButton)typeof(MainForm).GetField("routeTraceButton", flags).GetValue(form);
                    GlassButton loadLatencyAction = (GlassButton)typeof(MainForm).GetField("loadLatencyButton", flags).GetValue(form);
                    GlassButton systemAction = (GlassButton)typeof(MainForm).GetField("systemViewButton", flags).GetValue(form);
                    GlassComboBox languagePicker = (GlassComboBox)typeof(MainForm).GetField("languageSelector", flags).GetValue(form);
                    Label internetCardValue = (Label)typeof(MainForm).GetField("internetLabel", flags).GetValue(form);
                    Label internetCardDetail = (Label)typeof(MainForm).GetField("internetDetailLabel", flags).GetValue(form);
                    FlowLayoutPanel networkActions = report.Controls["NetworkTools"] as FlowLayoutPanel;
                    GlassButton openLogs = (GlassButton)typeof(MainForm).GetField("openLogsButton", flags).GetValue(form);
                    GlassButton openHistory = (GlassButton)typeof(MainForm).GetField("connectionHistoryButton", flags).GetValue(form);
                    GlassButton copyDiagnosis = (GlassButton)typeof(MainForm).GetField("copyReportButton", flags).GetValue(form);
                    GlassButton continueAi = (GlassButton)typeof(MainForm).GetField("aiButton", flags).GetValue(form);
                    GlassButton disconnectAi = (GlassButton)typeof(MainForm).GetField("disconnectAiButton", flags).GetValue(form);
                    Label aiStatus = (Label)typeof(MainForm).GetField("aiStatusLabel", flags).GetValue(form);
                    bool networkActionsPlaced = networkActions != null && routeAction.Parent == networkActions && loadLatencyAction.Parent == networkActions && openLogs.Parent == networkActions && openHistory.Parent == networkActions && copyDiagnosis.Parent == networkActions && continueAi.Parent == networkActions && disconnectAi.Parent == networkActions && aiStatus.Parent == networkActions;
                    bool preferencesPlaced = aiSettings.Parent == aiSettingsCard && appSettings.Parent == appSettingsCard && aiSettingsCard.Parent == settingsSurface && appSettingsCard.Parent == settingsSurface && settingsSurface.Parent == settings && compactSettingsFit && wideSettingsFit;
                    bool languagePlacedInAppSettings = languagePicker.Parent == null && !settings.Controls.Find("Language", true).Any() && typeof(MainForm).GetMethod("AppSettingsClicked", flags) != null;
                    Panel sidebarMenu = form.Controls.Find("AppNavigationSidebar", true).OfType<Panel>().FirstOrDefault();
                    Panel scrollableSidebarMenu = form.Controls.Find("AppNavigationMenu", true).OfType<Panel>().FirstOrDefault();
                    bool systemHasSidebarTab = systemAction.Parent != null && systemAction.Parent.Name == "AppNavigationMenu" && sidebarMenu != null && scrollableSidebarMenu != null && scrollableSidebarMenu.AutoScroll;
                    GlassButton networkTab = (GlassButton)typeof(MainForm).GetField("reportViewButton", flags).GetValue(form);
                    GlassButton latencyTab = (GlassButton)typeof(MainForm).GetField("speedTestViewButton", flags).GetValue(form);
                    bool latencyFollowsNetwork = networkTab.Bottom <= latencyTab.Top && latencyTab.Bottom <= systemAction.Top &&
                        networkTab.Parent.GetNextControl(networkTab, true) == latencyTab && latencyTab.Parent.GetNextControl(latencyTab, true) == systemAction;
                    results.Add((latencyFollowsNetwork ? "PASS" : "FAIL") + " | sidebar navigation | Network, Latency, System in visual and keyboard order");
                    bool metricTextFits = internetCardValue.Bottom <= 60 && internetCardDetail.Bottom <= 95;
                    Sample metricSample = new Sample { InternetTargetSucceeded = 3, InternetTargetAttempted = 3, InternetLatencyMs = 13, InternetPingStatus = "Success" };
                    bool internetMetricIsConcise = MainForm.FormatInternetCardValue(metricSample, AppLanguage.English) == "3/3 targets" && MainForm.FormatInternetCardDetail(metricSample, AppLanguage.English).Contains("13.0 ms");
                    bool fourAcross = metricGrid.ColumnCount == 4 && metricGrid.RowCount == 1 && metricGrid.Controls.Count == 4;
                    MethodInfo showReport = typeof(MainForm).GetMethod("ShowReportView", flags);
                    MethodInfo showOverview = typeof(MainForm).GetMethod("ShowMonitorView", flags);
                    MethodInfo showSettings = typeof(MainForm).GetMethod("ShowSettingsView", flags);
                    MethodInfo showSystem = typeof(MainForm).GetMethod("ShowSystemView", flags);
                    MethodInfo showHistory = typeof(MainForm).GetMethod("ShowConnectionHistoryView", flags);
                    MethodInfo getControlState = typeof(Control).GetMethod("GetState", BindingFlags.Instance | BindingFlags.NonPublic);
                    showReport.Invoke(form, null);
                    bool headerHiddenOnNetwork = !(bool)getControlState.Invoke(overview, new object[] { 2 }) && (bool)getControlState.Invoke(report, new object[] { 2 });
                    showOverview.Invoke(form, null);
                    bool overviewHeaderRestored = (bool)getControlState.Invoke(overview, new object[] { 2 });
                    showSettings.Invoke(form, null);
                    bool settingsVisible = (bool)getControlState.Invoke(settings, new object[] { 2 }) && preferencesPlaced;
                    showSystem.Invoke(form, null);
                    bool systemAccessible = (bool)getControlState.Invoke(system, new object[] { 2 }) && !(bool)getControlState.Invoke(settings, new object[] { 2 }) && !(bool)getControlState.Invoke(overview, new object[] { 2 });
                    showHistory.Invoke(form, null);
                    bool historyInNetwork = (bool)getControlState.Invoke(connectionHistory, new object[] { 2 }) && !(bool)getControlState.Invoke(report, new object[] { 2 }) && !(bool)getControlState.Invoke(overview, new object[] { 2 }) && openHistory.Parent == networkActions;
                    showReport.Invoke(form, null);
                    bool historyReturnsToNetwork = (bool)getControlState.Invoke(report, new object[] { 2 }) && !(bool)getControlState.Invoke(connectionHistory, new object[] { 2 });
                    bool actionsRemovedFromOverview = !overview.Controls.Cast<Control>().Any(delegate(Control c) { return c is FlowLayoutPanel && c.Name == "OverviewActions"; }) && !aiStatus.Parent.Equals(overview);
                    dashboardRedesign = networkActionsPlaced && historyInNetwork && historyReturnsToNetwork && actionsRemovedFromOverview && preferencesPlaced && languagePlacedInAppSettings && systemHasSidebarTab && fourAcross && metricTextFits && internetMetricIsConcise && headerHiddenOnNetwork && overviewHeaderRestored && settingsVisible && systemAccessible;
                    dashboardRedesignDetails = "networkTools=" + networkActionsPlaced + ", historyInNetwork=" + historyInNetwork + ", historyReturns=" + historyReturnsToNetwork + ", overviewActionsRemoved=" + actionsRemovedFromOverview + ", preferences=" + preferencesPlaced + ", languageInAppSettings=" + languagePlacedInAppSettings + ", systemTab=" + systemHasSidebarTab + ", cards=" + fourAcross + ", metricTextFits=" + metricTextFits + ", conciseInternet=" + internetMetricIsConcise + ", networkPage=" + headerHiddenOnNetwork + ", settings=" + settingsVisible + ", system=" + systemAccessible;
                }
            }
            catch (Exception ex) { dashboardRedesignDetails = ex.GetType().Name + ": " + ex.Message; }
            results.Add((dashboardRedesign ? "PASS" : "FAIL") + " | module placement and metric card content | " + (dashboardRedesign ? "Network tools and System have their own tabs; Settings reflows at compact and wide widths; metric labels fit and Internet summary is concise" : dashboardRedesignDetails));

            bool chartRenders = false;
            try
            {
                using (LatencyChartPanel chart = new LatencyChartPanel())
                using (Bitmap bitmap = new Bitmap(500, 150))
                {
                    chart.Size = new Size(500, 150);
                    chart.SetSamples(new Sample[]
                    {
                        new Sample { GatewayLatencyMs = 4, InternetLatencyMs = 24 },
                        new Sample { GatewayLatencyMs = 8, InternetLatencyMs = 51 }
                    });
                    chart.DrawToBitmap(bitmap, new Rectangle(0, 0, 500, 150));
                    chartRenders = true;
                }
            }
            catch { chartRenders = false; }
            results.Add((chartRenders ? "PASS" : "FAIL") + " | latency chart rendering | " + (chartRenders ? "draws gateway and Internet samples" : "chart rendering failed"));
            string text = String.Join(Environment.NewLine, results.ToArray());
            if (!String.IsNullOrWhiteSpace(outputPath))
                File.WriteAllText(outputPath, text, new UTF8Encoding(true));
            else
                Console.WriteLine(text);

            return results.Any(delegate(string line) { return line.StartsWith("FAIL", StringComparison.Ordinal); }) ? 1 : 0;
        }

        private static void Test(List<string> results, string name, IList<Sample> samples, string expectedText)
        {
            string report = DiagnosticEngine.Analyze(samples);
            bool passed = report.IndexOf(expectedText, StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((passed ? "PASS" : "FAIL") + " | " + name + " | " + (passed ? "expected finding present" : "expected finding missing"));
        }

        private static void TestOidc(List<string> results)
        {
            string jwt, jwks;
            CreateTestJwt(out jwt, out jwks, "test-client", "test-nonce", DateTime.UtcNow.AddMinutes(5));
            bool valid = true;
            string validationError = "";
            try { OidcTokenValidator.Validate(jwt, jwks, "test-client", "test-nonce", DateTime.UtcNow); }
            catch (Exception exception) { valid = false; validationError = exception.Message; }
            results.Add((valid ? "PASS" : "FAIL") + " | OIDC token signature and claims | " + (valid ? "valid synthetic token accepted" : "valid token rejected: " + validationError));
            bool badNonceRejected = false;
            try { OidcTokenValidator.Validate(jwt, jwks, "test-client", "wrong-nonce", DateTime.UtcNow); }
            catch { badNonceRejected = true; }
            results.Add((badNonceRejected ? "PASS" : "FAIL") + " | OIDC nonce validation | " + (badNonceRejected ? "mismatched nonce rejected" : "mismatched nonce accepted"));
            bool badAudienceRejected = false;
            try { OidcTokenValidator.Validate(jwt, jwks, "other-client", "test-nonce", DateTime.UtcNow); }
            catch { badAudienceRejected = true; }
            results.Add((badAudienceRejected ? "PASS" : "FAIL") + " | OIDC audience validation | " + (badAudienceRejected ? "wrong audience rejected" : "wrong audience accepted"));
            string expired, expiredJwks;
            CreateTestJwt(out expired, out expiredJwks, "test-client", "test-nonce", DateTime.UtcNow.AddMinutes(-5));
            bool expiredRejected = false;
            try { OidcTokenValidator.Validate(expired, expiredJwks, "test-client", "test-nonce", DateTime.UtcNow); }
            catch { expiredRejected = true; }
            results.Add((expiredRejected ? "PASS" : "FAIL") + " | OIDC expiry validation | " + (expiredRejected ? "expired token rejected" : "expired token accepted"));
        }

        private static void CreateTestJwt(out string jwt, out string jwks, string audience, string nonce, DateTime expires)
        {
            using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider(2048))
            using (SHA256 sha = SHA256.Create())
            {
                RSAParameters key = rsa.ExportParameters(false);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                Dictionary<string, object> header = new Dictionary<string, object> { { "alg", "RS256" }, { "kid", "test-key" } };
                Dictionary<string, object> claims = new Dictionary<string, object>
                {
                    { "iss", "https://auth.openai.com" }, { "aud", audience },
                    { "exp", new DateTimeOffset(expires).ToUnixTimeSeconds() }, { "nonce", nonce }, { "sub", "synthetic-user" }
                };
                string first = Base64UrlTest(Encoding.UTF8.GetBytes(serializer.Serialize(header)));
                string second = Base64UrlTest(Encoding.UTF8.GetBytes(serializer.Serialize(claims)));
                string signed = first + "." + second;
                jwt = signed + "." + Base64UrlTest(rsa.SignData(Encoding.ASCII.GetBytes(signed), sha));
                Dictionary<string, object> jwk = new Dictionary<string, object>
                {
                    { "kid", "test-key" }, { "kty", "RSA" }, { "n", Base64UrlTest(key.Modulus) }, { "e", Base64UrlTest(key.Exponent) }
                };
                jwks = serializer.Serialize(new Dictionary<string, object> { { "keys", new object[] { jwk } } });
            }
        }

        private static string Base64UrlTest(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static IList<Sample> HealthyWindow()
        {
            List<Sample> samples = new List<Sample>();
            for (int i = 0; i < 6; i++)
            {
                Sample s = BaseSample();
                s.Timestamp = DateTimeOffset.Now.AddSeconds(-30 + i * 5);
                samples.Add(s);
            }
            return samples;
        }

        private static IList<Sample> WindowWith(Action<Sample> change)
        {
            List<Sample> samples = HealthyWindow().Cast<Sample>().ToList();
            foreach (Sample s in samples) change(s);
            return samples;
        }

        private static Sample BaseSample()
        {
            return new Sample
            {
                Timestamp = DateTimeOffset.Now,
                WifiState = "Connected",
                ActiveInterfaceType = "Wi-Fi",
                WifiRelevant = true,
                WifiSignalPercent = 75,
                GatewayPingStatus = "Success",
                GatewayLatencyMs = 2,
                GatewayLossPct = 0,
                InternetPingStatus = "Success",
                InternetLatencyMs = 20,
                InternetLossPct = 0,
                HttpsStatus = "NotNeeded",
                DnsStatus = "Success",
                DnsLatencyMs = 8,
                Connectivity = "OK",
                Events = ""
            };
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            WebView2EmbeddedRuntime.RegisterAssemblyResolver();
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            if (args.Length > 0 && String.Equals(args[0], "--apply-update", StringComparison.OrdinalIgnoreCase))
                return AutoUpdater.ApplyStagedUpdate(args);
            if (args.Length > 0 && String.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
            {
                string outputPath = args.Length > 1 ? args[1] : null;
                return SelfTests.Run(outputPath);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool createdNew;
            using (Mutex instance = new Mutex(true, @"Local\NetworkSystemMonitor.Main", out createdNew))
            {
                if (!createdNew) return 0;
                try
                {
                    Application.Run(new MainForm());
                    return 0;
                }
                catch (Exception ex)
                {
                    GlassMessageDialog.Show("Network & System Monitor could not start:\r\n\r\n" + ex, "Network & System Monitor - Startup error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                finally { instance.ReleaseMutex(); }
            }
        }
    }
}





