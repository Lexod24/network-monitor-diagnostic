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
    internal sealed partial class MainForm
    {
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

        private void OnGameBoosterSessionChanged(bool active)
        {
            memoryPage.GameSessionActive = active;
            systemPage.GameBoosterActive = active;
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
    }
}
