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
        private static void TestNetworkTelemetry(List<string> results)
        {
            TestNetworkCapture(results);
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
        }
    }
}
