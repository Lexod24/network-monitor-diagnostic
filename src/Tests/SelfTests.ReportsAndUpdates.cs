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
    internal static partial class SelfTests
    {
        private static void TestReportsAndUpdates(List<string> results)
        {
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
            List<object[]> englishGridRows = SampleDisplayFormatter.FormatSampleGridRows(new List<Sample> { localizedRowSample }, AppLanguage.English);
            List<object[]> romanianGridRows = SampleDisplayFormatter.FormatSampleGridRows(new List<Sample> { localizedRowSample }, AppLanguage.Romanian);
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
        }
    }
}
