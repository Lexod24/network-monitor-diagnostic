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
}
