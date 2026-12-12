using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web;
using System.Web.Script.Serialization;

namespace NetworkMonitorApp
{
    internal static partial class ChatGptPlanClient
    {
        public static string Explain(IList<Sample> samples, AppLanguage language)
        {
            ChatGptCredentials credentials = GetFreshCredentials();
            if (credentials == null) throw new InvalidOperationException("Connect with ChatGPT to enable AI explanations.");
            string summary = BuildAggregatedSummary(samples, language);
            string model = GetFirstAvailableModel(credentials.AccessToken);
            Dictionary<string, object> developerMessage = new Dictionary<string, object>();
            developerMessage["role"] = "developer";
            developerMessage["content"] = language == AppLanguage.Romanian
                ? "Interpreteaza numai sumarul agregat de masuratori furnizat. Nu inventa valori, teste sau cauze. Lipsa unui raspuns ICMP nu dovedeste pierderea traficului; un singur endpoint esuat nu dovedeste o cadere generala. Distingi IPv4 de IPv6, probele partiale, portalul/proxy-ul suspectat si faptele de ipoteze. Explica incertitudinea, indica probele si propune cel mult trei pasi practici. Nu afirma defectiunea ISP-ului sau hardware-ului fara dovezi. Raspunde clar pentru un utilizator fara experienta tehnica."
                : "Interpret only the aggregated measurements provided. Do not invent values, tests, or causes. An ICMP non-response does not prove packet loss; one failed endpoint does not prove a general outage. Distinguish IPv4 from IPv6, partial probe results, suspected portal/proxy behavior, and measured facts from hypotheses. Explain uncertainty, identify supporting evidence, and give up to three practical next steps. Do not claim an ISP or hardware fault without evidence. Answer clearly for a non-technical user.";
            Dictionary<string, object> userMessage = new Dictionary<string, object>();
            userMessage["role"] = "user";
            userMessage["content"] = summary;
            Dictionary<string, object> requestBody = CreateResponsesPayload(model, developerMessage, userMessage);
            return PostResponses(credentials.AccessToken, requestBody);
        }

        internal static Dictionary<string, object> CreateResponsesPayload(string model, Dictionary<string, object> developerMessage, Dictionary<string, object> userMessage)
        {
            Dictionary<string, object> requestBody = new Dictionary<string, object>();
            requestBody["model"] = model;
            requestBody["input"] = new object[] { developerMessage, userMessage };
            requestBody["store"] = false;
            requestBody["stream"] = true;
            return requestBody;
        }

        internal static string BuildAggregatedSummary(IList<Sample> samples, AppLanguage language)
        {
            if (samples == null || samples.Count == 0) return language == AppLanguage.Romanian ? "Nu sunt probe." : "No samples.";
            int wifiDrops = samples.Count(NetworkProbe.HasWifiIssue);
            int weakSignal = samples.Count(delegate(Sample s) { return (s.WifiRelevant || String.Equals(s.ActiveInterfaceType, "Wi-Fi", StringComparison.OrdinalIgnoreCase)) &&
                s.WifiSignalPercent.HasValue && s.WifiSignalPercent.Value < 35; });
            int gatewayFailed = samples.Count(delegate(Sample s) { return s.GatewayPingStatus != "Success" && s.GatewayPingStatus != "Unavailable" && s.GatewayPingStatus != "NoGateway"; });
            int internetFailed = samples.Count(delegate(Sample s)
            {
                int successes = NetworkProbe.CountExternalSuccesses(s);
                return successes == 0;
            });
            int allExternalFailed = samples.Count(delegate(Sample s)
            {
                int successes = NetworkProbe.CountExternalSuccesses(s);
                return successes == 0 && s.HttpsStatus == "AllFailed" && !s.CaptivePortalSuspected;
            });
            int internetTargetSuccesses = samples.Sum(delegate(Sample s) { return NetworkProbe.CountExternalSuccesses(s); });
            int internetTargetAttempts = samples.Sum(delegate(Sample s)
            {
                int v4 = s.InternetTargetResults == null ? (s.InternetPingStatus == "Unavailable" || s.InternetPingStatus == "NotChecked" ? 0 : 1) :
                    s.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; });
                int v6 = s.Ipv6TargetResults == null ? 0 : s.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; });
                return v4 + v6;
            });
            int ipv6Successes = samples.Sum(delegate(Sample s) { return s.Ipv6TargetResults == null ? 0 : s.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; }); });
            int ipv6Attempts = samples.Sum(delegate(Sample s) { return s.Ipv6TargetResults == null ? 0 : s.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; }); });
            int proxyChecks = samples.Count(delegate(Sample s) { return s.HttpsUsedProxy; });
            int portalSuspicions = samples.Count(delegate(Sample s) { return s.CaptivePortalSuspected; });
            int httpsOk = samples.Sum(delegate(Sample s) { return s.HttpsSucceeded.HasValue ? s.HttpsSucceeded.Value : 0; });
            int httpsTotal = samples.Sum(delegate(Sample s) { return s.HttpsAttempted.HasValue ? s.HttpsAttempted.Value : 0; });
            int dnsOk = samples.Sum(delegate(Sample s) { return s.DnsSucceeded.HasValue ? s.DnsSucceeded.Value : 0; });
            int dnsTotal = samples.Sum(delegate(Sample s) { return s.DnsAttempted.HasValue ? s.DnsAttempted.Value : 0; });
            double? signal = Average(samples.Where(delegate(Sample s) { return s.WifiSignalPercent.HasValue; }).Select(delegate(Sample s) { return (double)s.WifiSignalPercent.Value; }));
            double? gateway = Average(samples.Where(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; }).Select(delegate(Sample s) { return s.GatewayLatencyMs.Value; }));
            double? internet = Average(samples.Where(delegate(Sample s) { return s.InternetLatencyMs.HasValue; }).Select(delegate(Sample s) { return s.InternetLatencyMs.Value; }));
            double? download = Average(samples.Where(delegate(Sample s) { return s.DownloadMbps.HasValue; }).Select(delegate(Sample s) { return s.DownloadMbps.Value; }));
            double? upload = Average(samples.Where(delegate(Sample s) { return s.UploadMbps.HasValue; }).Select(delegate(Sample s) { return s.UploadMbps.Value; }));
            Sample latestWifi = samples.LastOrDefault(delegate(Sample s) { return s.WifiChannel.HasValue || !String.IsNullOrEmpty(s.WifiRadioType) || s.WifiReceiveRateMbps.HasValue || s.WifiTransmitRateMbps.HasValue; });
            Dictionary<string, int> windowsEventCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            string[] safeEventTypes = new string[] { "WifiAccessPointChanged", "WindowsWifiConnected", "WindowsWifiDisconnected", "WindowsWifiConnectFailed", "WindowsDnsTimeout", "WindowsDhcpIssue", "WindowsInterfaceDisconnected", "WindowsInterfaceConnected" };
            foreach (Sample sample in samples)
            foreach (string entry in (sample.Events ?? "").Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                int separator = entry.LastIndexOf(':');
                string name = separator > 0 ? entry.Substring(0, separator) : entry;
                int count = 1;
                if (separator > 0) Int32.TryParse(entry.Substring(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out count);
                if (!safeEventTypes.Contains(name) || count < 1 || count > 4096) continue;
                if (!windowsEventCounts.ContainsKey(name)) windowsEventCounts[name] = 0;
                windowsEventCounts[name] += count;
            }
            double durationMinutes = samples.Count < 2 ? 0 : (samples[samples.Count - 1].Timestamp - samples[0].Timestamp).TotalMinutes;
            StringBuilder b = new StringBuilder();
            b.AppendLine("samples=" + samples.Count.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("duration_minutes=" + durationMinutes.ToString("0.0", CultureInfo.InvariantCulture));
            b.AppendLine("wifi_disconnect_samples=" + wifiDrops.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("weak_wifi_signal_samples_below_35_percent=" + weakSignal.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("wifi_signal_average_percent=" + FormatAggregate(signal));
            b.AppendLine("wifi_channel=" + (latestWifi != null && latestWifi.WifiChannel.HasValue ? latestWifi.WifiChannel.Value.ToString(CultureInfo.InvariantCulture) : "not available"));
            b.AppendLine("wifi_band=" + (latestWifi != null && !String.IsNullOrEmpty(latestWifi.WifiBand) ? latestWifi.WifiBand : "not available"));
            b.AppendLine("wifi_radio_type=" + (latestWifi != null && !String.IsNullOrEmpty(latestWifi.WifiRadioType) ? latestWifi.WifiRadioType : "not available"));
            b.AppendLine("wifi_receive_transmit_link_rate_mbps=" + (latestWifi == null ? "not available" : FormatAggregate(latestWifi.WifiReceiveRateMbps) + "/" + FormatAggregate(latestWifi.WifiTransmitRateMbps)));
            b.AppendLine("wifi_access_point_changes=" + (windowsEventCounts.ContainsKey("WifiAccessPointChanged") ? windowsEventCounts["WifiAccessPointChanged"] : 0).ToString(CultureInfo.InvariantCulture));
            b.AppendLine("windows_network_event_categories=" + (windowsEventCounts.Count == 0 ? "none observed" : String.Join(";", windowsEventCounts.OrderBy(delegate(KeyValuePair<string, int> item) { return item.Key; }).Select(delegate(KeyValuePair<string, int> item) { return item.Key + ":" + item.Value.ToString(CultureInfo.InvariantCulture); }).ToArray())));
            b.AppendLine("gateway_icmp_no_reply_samples=" + gatewayFailed.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("gateway_icmp_average_latency_ms=" + FormatAggregate(gateway));
            b.AppendLine("samples_with_no_ipv4_or_ipv6_target_reply=" + internetFailed.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("samples_where_all_external_probes_failed=" + allExternalFailed.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("independent_ipv4_ipv6_icmp_target_responses=" + internetTargetSuccesses.ToString(CultureInfo.InvariantCulture) + "/" + internetTargetAttempts.ToString(CultureInfo.InvariantCulture) + " (Cloudflare, Google, Quad9; IPv4 and IPv6; no IPs included)");
            b.AppendLine("ipv6_icmp_target_responses=" + ipv6Successes.ToString(CultureInfo.InvariantCulture) + "/" + ipv6Attempts.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("active_route_interface_types=" + String.Join(";", samples.Where(delegate(Sample s) { return !String.IsNullOrEmpty(s.ActiveInterfaceType); }).GroupBy(delegate(Sample s) { return s.ActiveInterfaceType; }).Select(delegate(IGrouping<string, Sample> group) { return group.Key + ":" + group.Count().ToString(CultureInfo.InvariantCulture); }).ToArray()));
            b.AppendLine("https_successful_endpoint_checks=" + httpsOk.ToString(CultureInfo.InvariantCulture) + "/" + httpsTotal.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("https_checks_via_windows_proxy_samples=" + proxyChecks.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("captive_portal_or_https_interception_suspected_samples=" + portalSuspicions.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("dns_successful_name_lookups=" + dnsOk.ToString(CultureInfo.InvariantCulture) + "/" + dnsTotal.ToString(CultureInfo.InvariantCulture));
            b.AppendLine("internet_icmp_average_latency_ms=" + FormatAggregate(internet));
            b.AppendLine("active_interface_average_download_mbps=" + FormatAggregate(download));
            b.AppendLine("active_interface_average_upload_mbps=" + FormatAggregate(upload));
            AppendLatencyStatistics(b, "gateway", samples.Select(delegate(Sample s) { return s.GatewayLatencyMs; }));
            AppendLatencyStatistics(b, "internet", samples.Select(delegate(Sample s) { return s.InternetLatencyMs; }));
            AppendLatencyStatistics(b, "internet_ipv6", samples.Select(delegate(Sample s) { return s.Ipv6LatencyMs; }));
            b.AppendLine(language == AppLanguage.Romanian
                ? "Lipsa raspunsului ICMP nu dovedeste pierdere de trafic; IPv4 si IPv6 au rute separate. DNS foloseste resolverul Windows. HTTPS poate trece prin proxy-ul Windows; portalul/interceptarea sunt doar suspectii. Comparatia de trafic este observata, nu controlata. Sumarul poate include canalul, banda, tipul radio, rate link agregate si numarul pe categorii de evenimente Windows; exclude SSID, BSSID, adrese IP, continutul mesajelor Windows, hosturi personalizate, timestampuri exacte si CSV."
                : "ICMP non-response does not prove traffic loss; IPv4 and IPv6 can use different routes. DNS uses the Windows resolver. HTTPS may use the Windows proxy; portal/interception detection is only a suspicion. Traffic comparison is observational, not controlled. This summary may include Wi-Fi channel, band, radio type, aggregate link rates, and counts by Windows event category; it excludes SSID, BSSID, IP addresses, Windows event message text, custom hosts, exact timestamps, and raw CSV content.");
            return b.ToString();
        }

        private static void AppendLatencyStatistics(StringBuilder summary, string prefix, IEnumerable<double?> values)
        {
            LatencyStatistics stats = LatencyStatistics.Calculate(values);
            summary.AppendLine(prefix + "_icmp_successful_samples=" + stats.Count.ToString(CultureInfo.InvariantCulture));
            summary.AppendLine(prefix + "_icmp_min_median_p95_max_ms=" + FormatAggregate(stats.Minimum) + "/" + FormatAggregate(stats.Median) + "/" + FormatAggregate(stats.P95) + "/" + FormatAggregate(stats.Maximum));
            summary.AppendLine(prefix + "_icmp_mean_jitter_ms=" + FormatAggregate(stats.Jitter));
        }

        private static double? Average(IEnumerable<double> values)
        {
            List<double> list = values.ToList();
            return list.Count == 0 ? (double?)null : list.Average();
        }

        private static string FormatAggregate(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "not available";
        }
    }
}
