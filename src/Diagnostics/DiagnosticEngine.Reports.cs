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
    internal static partial class DiagnosticEngine
    {
        private static readonly IDiagnosticEventContext EventContext = new WindowsDiagnosticEventContext();

        internal static string AssessLikelySegment(IList<Sample> samples, AppLanguage language)
        {
            return SegmentAssessment.AssessLikelySegment(samples, language);
        }

        public static string Analyze(IList<Sample> samples, AppLanguage language)
        {
            if (language == AppLanguage.Romanian) return Analyze(samples);
            if (samples == null || samples.Count == 0) return Localization.Get(language, "NoSamples");
            int wifiDrops = samples.Count(NetworkProbe.HasWifiIssue);
            int weakSignal = samples.Count(delegate(Sample s) { return SegmentAssessment.IsWifiRelevantSample(s) && s.WifiSignalPercent.HasValue && s.WifiSignalPercent.Value < 35; });
            int dnsFailures = samples.Count(delegate(Sample s) { return s.DnsStatus == "AllFailed" || s.DnsStatus == "Failed" || s.DnsStatus == "Timeout"; });
            int dnsDisagreements = samples.Count(delegate(Sample s) { return s.DnsSucceeded.HasValue && s.DnsAttempted.HasValue && s.DnsSucceeded.Value > 0 && s.DnsSucceeded.Value < s.DnsAttempted.Value; });
            int gatewayFailures = samples.Count(delegate(Sample s) { return s.GatewayPingStatus != "Success" && s.GatewayPingStatus != "Unavailable" && s.GatewayPingStatus != "NoGateway"; });
            int gatewayAttempts = samples.Count(delegate(Sample s) { return s.GatewayPingStatus != "Unavailable" && s.GatewayPingStatus != "NoGateway"; });
            int outages = samples.Count(delegate(Sample s) { return SegmentAssessment.ExternalSuccesses(s) == 0 && s.HttpsStatus == "AllFailed" && !s.CaptivePortalSuspected; });
            int portalSuspicions = samples.Count(delegate(Sample s) { return s.CaptivePortalSuspected; });
            int proxySamples = samples.Count(delegate(Sample s) { return s.HttpsUsedProxy; });
            int gatewaySpikes = samples.Count(delegate(Sample s) { return SegmentAssessment.HasEvent(s, "GatewayLatencySpike"); });
            int internetSpikes = samples.Count(delegate(Sample s) { return SegmentAssessment.HasEvent(s, "InternetLatencySpike"); });
            int httpsSuccess = samples.Sum(delegate(Sample s) { return s.HttpsSucceeded.HasValue ? s.HttpsSucceeded.Value : 0; });
            int httpsAttempts = samples.Sum(delegate(Sample s) { return s.HttpsAttempted.HasValue ? s.HttpsAttempted.Value : 0; });
            double? signal = DiagnosticStatistics.Average(samples.Where(delegate(Sample s) { return s.WifiSignalPercent.HasValue; }).Select(delegate(Sample s) { return (double)s.WifiSignalPercent.Value; }));
            double? gateway = DiagnosticStatistics.Average(samples.Where(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; }).Select(delegate(Sample s) { return s.GatewayLatencyMs.Value; }));
            double? internet = DiagnosticStatistics.Average(samples.Where(delegate(Sample s) { return s.InternetLatencyMs.HasValue; }).Select(delegate(Sample s) { return s.InternetLatencyMs.Value; }));
            double? download = DiagnosticStatistics.Average(samples.Where(delegate(Sample s) { return s.DownloadMbps.HasValue; }).Select(delegate(Sample s) { return s.DownloadMbps.Value; }));
            double? upload = DiagnosticStatistics.Average(samples.Where(delegate(Sample s) { return s.UploadMbps.HasValue; }).Select(delegate(Sample s) { return s.UploadMbps.Value; }));
            StringBuilder b = new StringBuilder();
            b.AppendLine("NETWORK SESSION DIAGNOSIS - measured locally; transparent rules");
            b.AppendLine("Likely affected segment: " + AssessLikelySegment(samples, AppLanguage.English));
            b.AppendLine(String.Format(CultureInfo.InvariantCulture, "Period: {0} to {1}", samples[0].Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz"), samples[samples.Count - 1].Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz")));
            b.AppendLine(String.Format(CultureInfo.InvariantCulture, "Samples: {0}; nominal interval: 5 seconds", samples.Count));
            b.AppendLine("Measured average sample gap: " + DiagnosticStatistics.Format(DiagnosticStatistics.AverageIntervalSeconds(samples), " seconds"));
            b.AppendLine(String.Format(CultureInfo.InvariantCulture, "Measured averages: active Wi-Fi signal {0}; gateway ICMP {1}; IPv4 ICMP {2}.", DiagnosticStatistics.Format(signal, "%"), DiagnosticStatistics.Format(gateway, " ms"), DiagnosticStatistics.Format(internet, " ms")));
            b.AppendLine(DiagnosticEvidence.FormatWifiTelemetry(samples, AppLanguage.English));
            b.AppendLine(DiagnosticEvidence.FormatWindowsEventSummary(EventContext, samples, AppLanguage.English));
            b.AppendLine("Active Windows route interface: " + DiagnosticStatistics.FormatInterfaceStats(samples, AppLanguage.English) + ". Tunnel identifies an OS tunnel-type interface; VPN products may also appear as another type. Interface indices are used only in memory.");
            b.AppendLine("Internet targets: " + DiagnosticStatistics.FormatInternetTargetStats(samples, AppLanguage.English) + ". These independent public IP probes are logged by service name; target IPs are not stored.");
            b.AppendLine("Passive traffic on the active gateway interface: average download " + DiagnosticStatistics.Format(download, " Mbps") + "; upload " + DiagnosticStatistics.Format(upload, " Mbps") + ". This is current device traffic, not the connection's maximum speed.");
            b.AppendLine("Successful ICMP latency statistics: gateway " + DiagnosticStatistics.FormatLatencyStatistics(samples.Select(delegate(Sample s) { return s.GatewayLatencyMs; }), AppLanguage.English) + "; IPv4 " + DiagnosticStatistics.FormatLatencyStatistics(samples.Select(delegate(Sample s) { return s.InternetLatencyMs; }), AppLanguage.English) + "; IPv6 " + DiagnosticStatistics.FormatLatencyStatistics(samples.Select(delegate(Sample s) { return s.Ipv6LatencyMs; }), AppLanguage.English) + ". Jitter is mean absolute change between consecutive successful samples.");
            b.AppendLine(DiagnosticEvidence.FormatLoadComparison(samples, AppLanguage.English));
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
            int icmpOnly = samples.Count(delegate(Sample s) { return SegmentAssessment.ExternalSuccesses(s) == 0 && s.HttpsStatus == "Success"; });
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
            b.AppendLine("HTTPS by endpoint: " + DiagnosticStatistics.FormatEndpointStats(samples, true, AppLanguage.English));
            b.AppendLine("DNS by domain: " + DiagnosticStatistics.FormatEndpointStats(samples, false, AppLanguage.English));
            b.AppendLine("Limits: ICMP may be filtered; Windows may not expose Wi-Fi signal; a firewall or proxy may block multiple endpoints. The evidence narrows the likely area but cannot by itself prove hardware failure or ISP responsibility.");
            return b.ToString();
        }

        public static string Analyze(IList<Sample> samples)
        {
            if (samples == null || samples.Count == 0)
                return "Nu exista masuratori suficiente pentru diagnostic.";

            List<string> findings = new List<string>();
            int wifiDrops = samples.Count(NetworkProbe.HasWifiIssue);
            int weakSignal = samples.Count(delegate(Sample s) { return SegmentAssessment.IsWifiRelevantSample(s) && s.WifiSignalPercent.HasValue && s.WifiSignalPercent.Value < 35; });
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
                return SegmentAssessment.ExternalSuccesses(s) == 0 && s.HttpsStatus == "AllFailed" && !s.CaptivePortalSuspected;
            });
            int portalSuspicions = samples.Count(delegate(Sample s) { return s.CaptivePortalSuspected; });
            int proxySamples = samples.Count(delegate(Sample s) { return s.HttpsUsedProxy; });
            int httpsOnly = samples.Count(delegate(Sample s)
            {
                return SegmentAssessment.ExternalSuccesses(s) == 0 && s.HttpsStatus == "Success";
            });
            int gatewaySpikes = samples.Count(delegate(Sample s) { return SegmentAssessment.HasEvent(s, "GatewayLatencySpike"); });
            int internetSpikes = samples.Count(delegate(Sample s) { return SegmentAssessment.HasEvent(s, "InternetLatencySpike"); });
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

            double? averageSignal = DiagnosticStatistics.Average(samples.Where(delegate(Sample s) { return s.WifiSignalPercent.HasValue; })
                .Select(delegate(Sample s) { return (double)s.WifiSignalPercent.Value; }));
            double? averageGateway = DiagnosticStatistics.Average(samples.Where(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; })
                .Select(delegate(Sample s) { return s.GatewayLatencyMs.Value; }));
            double? averageInternet = DiagnosticStatistics.Average(samples.Where(delegate(Sample s) { return s.InternetLatencyMs.HasValue; })
                .Select(delegate(Sample s) { return s.InternetLatencyMs.Value; }));
            double? averageDownload = DiagnosticStatistics.Average(samples.Where(delegate(Sample s) { return s.DownloadMbps.HasValue; })
                .Select(delegate(Sample s) { return s.DownloadMbps.Value; }));
            double? averageUpload = DiagnosticStatistics.Average(samples.Where(delegate(Sample s) { return s.UploadMbps.HasValue; })
                .Select(delegate(Sample s) { return s.UploadMbps.Value; }));

            StringBuilder report = new StringBuilder();
            report.AppendLine("DIAGNOSTIC LOCAL - bazat pe reguli transparente; sumarul poate primi explicatie AI separat");
            report.AppendLine("Segment probabil afectat: " + AssessLikelySegment(samples, AppLanguage.Romanian));
            report.AppendLine(String.Format(CultureInfo.InvariantCulture, "Interval: {0} - {1}",
                samples[0].Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture),
                samples[samples.Count - 1].Timestamp.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture)));
            report.AppendLine(String.Format(CultureInfo.InvariantCulture, "Esantioane: {0}; frecventa nominala: 5 secunde", samples.Count));
            report.AppendLine("Interval mediu masurat intre esantioane: " + DiagnosticStatistics.FormatLocalized(DiagnosticStatistics.AverageIntervalSeconds(samples), " secunde", AppLanguage.Romanian));
            report.AppendLine("Medii observate: semnal Wi-Fi {0}; router {1}; Internet {2}.".Replace("{0}", DiagnosticStatistics.FormatLocalized(averageSignal, "%", AppLanguage.Romanian)).Replace("{1}", DiagnosticStatistics.FormatLocalized(averageGateway, " ms", AppLanguage.Romanian)).Replace("{2}", DiagnosticStatistics.FormatLocalized(averageInternet, " ms", AppLanguage.Romanian)));
            report.AppendLine(DiagnosticEvidence.FormatWifiTelemetry(samples, AppLanguage.Romanian));
            report.AppendLine(DiagnosticEvidence.FormatWindowsEventSummary(EventContext, samples, AppLanguage.Romanian));
            report.AppendLine("Interfata Windows folosita pentru ruta: " + DiagnosticStatistics.FormatInterfaceStats(samples, AppLanguage.Romanian) + ". Indexul interfetei este folosit doar temporar.");
            report.AppendLine("Tinte IP independente: " + DiagnosticStatistics.FormatInternetTargetStats(samples, AppLanguage.Romanian) + ". Adresele IP ale tintelor nu sunt scrise in jurnal.");
            report.AppendLine("Trafic pasiv pe interfata activa: descarcare medie " + DiagnosticStatistics.FormatLocalized(averageDownload, " Mbps", AppLanguage.Romanian) + "; incarcare " + DiagnosticStatistics.FormatLocalized(averageUpload, " Mbps", AppLanguage.Romanian) + ". Este traficul curent al calculatorului, nu viteza maxima a abonamentului.");
            report.AppendLine("Statistici latență ICMP cu răspuns: router " + DiagnosticStatistics.FormatLatencyStatistics(samples.Select(delegate(Sample s) { return s.GatewayLatencyMs; }), AppLanguage.Romanian) + "; Internet " + DiagnosticStatistics.FormatLatencyStatistics(samples.Select(delegate(Sample s) { return s.InternetLatencyMs; }), AppLanguage.Romanian) + ". Variația este media variațiilor absolute între măsurătorile consecutive reușite.");
            report.AppendLine(DiagnosticEvidence.FormatLoadComparison(samples, AppLanguage.Romanian));
            report.AppendLine();
            report.AppendLine("CONSTATARE SI INTERPRETARE");
            for (int i = 0; i < findings.Count; i++)
                report.AppendLine("- " + findings[i]);
            report.AppendLine();
            report.AppendLine(String.Format(CultureInfo.InvariantCulture, "Verificari HTTPS independente: {0}/{1} reusite. Destinatii: Microsoft, Google si Cloudflare; acestea se testeaza cand raspund mai putin de doua tinte IP.", httpsSuccesses, httpsAttempts));
            report.AppendLine("Rezultate HTTPS pe destinație: " + DiagnosticStatistics.FormatEndpointStats(samples, true, AppLanguage.Romanian));
            report.AppendLine("Rezultate DNS pe domeniu: " + DiagnosticStatistics.FormatEndpointStats(samples, false, AppLanguage.Romanian));
            report.AppendLine("Limite: ping-ul poate fi filtrat; semnalul poate lipsi daca Windows nu-l expune; firewall-urile/proxy-urile pot bloca mai multe endpointuri. Comparatia reduce ambiguitatea, dar nu dovedeste singura defecte hardware sau vina furnizorului.");
            return report.ToString();
        }
    }
}
