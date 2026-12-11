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
        private static void TestConnectionHistoryAndAlerts(List<string> results)
        {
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

        }
    }
}
