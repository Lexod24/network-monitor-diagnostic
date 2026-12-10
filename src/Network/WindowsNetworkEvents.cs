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
}
