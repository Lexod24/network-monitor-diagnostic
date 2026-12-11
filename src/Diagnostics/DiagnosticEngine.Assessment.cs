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
    }
}
