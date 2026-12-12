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
    }
}
