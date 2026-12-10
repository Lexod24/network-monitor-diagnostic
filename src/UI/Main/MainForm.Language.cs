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
        private void LanguageChanged(object sender, EventArgs e)
        {
            if (deferLanguageChange) return;
            language = LanguageFromIndex(languageSelector.SelectedIndex);
            GlassMessageDialog.SetLanguage(language);
            ApplyLanguage();
        }

        private static AppLanguage LanguageFromIndex(int index)
        {
            AppLanguage[] languages = new[] { AppLanguage.English, AppLanguage.Romanian, AppLanguage.French, AppLanguage.Spanish, AppLanguage.Italian, AppLanguage.German, AppLanguage.Portuguese };
            return index >= 0 && index < languages.Length ? languages[index] : AppLanguage.English;
        }

        private static void PopulateLanguageOptions(GlassComboBox selector, AppLanguage displayLanguage)
        {
            selector.Items.Clear();
            selector.Items.Add(Localization.Get(displayLanguage, "English"));
            selector.Items.Add(Localization.Get(displayLanguage, "Romanian"));
            selector.Items.Add(Localization.Get(displayLanguage, "French"));
            selector.Items.Add(Localization.Get(displayLanguage, "Spanish"));
            selector.Items.Add(Localization.Get(displayLanguage, "Italian"));
            selector.Items.Add(Localization.Get(displayLanguage, "German"));
            selector.Items.Add(Localization.Get(displayLanguage, "Portuguese"));
        }

        private void RefreshLanguageSelector()
        {
            bool wasDeferred = deferLanguageChange;
            deferLanguageChange = true;
            try
            {
                PopulateLanguageOptions(languageSelector, language);
                languageSelector.SelectedIndex = (int)language;
            }
            finally { deferLanguageChange = wasDeferred; }
        }

        private void ApplyLanguage()
        {
            List<Sample> copy;
            lock (samplesGate) copy = new List<Sample>(samples);
            Sample latest = copy.Count == 0 ? null : copy[copy.Count - 1];

            Text = Localization.Get(language, "AppTitle") + " · v" + AppVersion.Current;
            headingLabel.Text = Localization.Get(language, "Heading");
            routePanel.SetSample(latest, language);
            headerSubtitle.Text = Localization.Get(language, "HeaderSubtitle");
            startStopButton.Text = Localization.Get(language, monitoring ? (awaitingInitialSample ? "StartingMonitoring" : "Stop") : (copy.Count > 0 ? "Restart" : "Start"));
            startStopButton.Enabled = !awaitingInitialSample && !updateInstallStarted && !reportPreparing;
            startStopButton.BackColor = monitoring && !awaitingInitialSample ? LiquidGlassTheme.Danger : LiquidGlassTheme.Sapphire;
            startStopButton.ForeColor = Color.FromArgb(9, 15, 24);
            openLogsButton.Text = Localization.Get(language, "OpenLogs");
            connectionHistoryButton.Text = Localization.Get(language, "HistoryOpen");
            copyReportButton.Text = Localization.Get(language, "CopyReport");
            routeTraceButton.Text = Localization.Get(language, "RouteTraceButton");
            loadLatencyButton.Text = Localization.Get(language, "LoadButton");
            loadLatencyButton.Enabled = !loadLatencyInProgress && !reportPreparing && !updateInstallStarted;
            aiButton.Text = Localization.Get(language, "ContinueChatGPT");
            aiSettingsButton.Text = Localization.Get(language, "AISettings");
            appSettingsButton.Text = Localization.Pair(language, "App settings", "Setări aplicație");
            disconnectAiButton.Text = Localization.Get(language, "DisconnectChatGPT");
            aiStatusLabel.Text = Localization.Get(language, aiSignInInProgress ? "AISigningIn" : aiDisconnectInProgress ? "AIDisconnecting" : aiAnalysisInProgress ? "AIAnalyzingStatus" : CurrentAiStatusKey());
            aiButton.Enabled = !aiSignInInProgress && !aiDisconnectInProgress;
            disconnectAiButton.Enabled = ChatGptPlanClient.IsConnected && !aiSignInInProgress && !aiDisconnectInProgress;
            updateProgress.Render(language, updateProgressStage, updateProgressVersion);
            if (routeTraceInProgress) statusLabel.Text = Localization.Get(language, "RouteTraceRunning");
            else if (reportPreparing) statusLabel.Text = Localization.Get(language, "Stopping");
            else if (reportReady) statusLabel.Text = Localization.Get(language, "SessionAnalyzed");
            else if (monitoring && latest != null) statusLabel.Text = SampleDisplayFormatter.ConnectivityLabel(latest.Connectivity, language);
            else statusLabel.Text = Localization.Get(language, monitoring ? "Running" : "Stopped");
            statusLabel.ForeColor = monitoring ? LiquidGlassTheme.Good : (reportReady ? LiquidGlassTheme.Sapphire : LiquidGlassTheme.Text);
            connectionGlow.Connected = monitoring && latest != null && (latest.Connectivity == "Connected" || latest.Connectivity == "Degraded");
            UpdateOverviewMonitoringPill();
            heroEyebrow.Text = Localization.Get(language, "ConnectionStatus");
            metricHeading.Text = Localization.Get(language, "MetricHeading");
            metricNote.Text = Localization.Get(language, "MetricProbeNote");
            activityTitle.Text = Localization.Get(language, "ActivityTitle");
            SetMetricTitle(wifiTitle, language == AppLanguage.Romanian ? "Wi-Fi" : "Wi-Fi");
            SetMetricTitle(signalTitle, Localization.Get(language, "MetricSignal"));
            SetMetricTitle(gatewayTitle, Localization.Get(language, "MetricGateway"));
            SetMetricTitle(internetTitle, language == AppLanguage.Romanian ? "Internet" : "Internet");
            SetMetricTitle(internetDetailTitle, Localization.Get(language, "MetricLatency"));
            SetMetricTitle(dnsTitle, language == AppLanguage.Romanian ? "DNS" : "DNS");
            SetMetricTitle(downloadTitle, Localization.Get(language, "MetricDownload"));
            SetMetricTitle(uploadTitle, Localization.Get(language, "MetricUpload"));
            viewTitle.Text = Localization.Pair(language, "WORKSPACE", "PAGINI");
            sidebarBrandTitle.Text = "Network & System\nMonitor";
            monitorViewButton.Text = "⌂   " + Localization.Get(language, "MonitorOverview");
            reportViewButton.Text = "◎   " + Localization.Get(language, "NetworkTab");
            speedTestViewButton.Text = "∿   " + Localization.Get(language, "LatencyTab");
            systemViewButton.Text = "▣   " + Localization.Get(language, "SystemTab");
            memoryViewButton.Text = Localization.Get(language, "MemoryTab");
            cleanupViewButton.Text = Localization.Get(language, "CleanupTab");
            settingsViewButton.Text = "⚙   " + Localization.Get(language, "SettingsTab");
            gameBoosterViewButton.Text = "🎮   " + Localization.Get(language, "GameBoosterTab");
            gameBoosterPage.Localize(language);
            settingsHeading.Text = Localization.Get(language, "SettingsHeading");
            settingsSubtitle.Text = Localization.Get(language, "SettingsSubtitle");
            settingsActionsTitle.Text = Localization.Get(language, "SettingsActionsTitle");
            RefreshLanguageSelector();
            memoryPage.Language = language;
            cleanupPage.Language = language;
            connectionHistoryPage.Language = language;
            reportEyebrow.Text = Localization.Get(language, "NetworkTab").ToUpperInvariant();
            reportIntro.Text = Localization.Get(language, "NetworkViewTitle");
            overviewSummary.Text = reportPreparing
                ? Localization.Get(language, "ReportPreparing")
                : reportReady
                    ? Localization.Format(language, "SessionReportReadySummary", copy.Count)
                    : monitoring && latest != null
                        ? SampleDisplayFormatter.NextStepSummary(latest, language)
                        : monitoring
                            ? Localization.Get(language, "MonitoringSummary")
                            : copy.Count > 0
                                ? Localization.Get(language, "SessionStoppedSummary")
                                : Localization.Get(language, "InitialMonitoringSummary");
            diagnosisHeading.Text = Localization.Pair(language, "EVIDENCE & NEXT STEPS", "DOVEZI ȘI PAȘI URMĂTORI");
            diagnosisCloseButton.Text = Localization.Get(language, "Close");
            footerLabel.Text = Localization.Get(language, "Footer") + " · v" + AppVersion.Current;
            latencyChart.Language = language;
            speedTestPage.Language = language;
            systemPage.Language = language;
            grid.Columns[0].HeaderText = Localization.Get(language, "Time");
            grid.Columns[1].HeaderText = Localization.Get(language, "GridWiFi");
            grid.Columns[2].HeaderText = Localization.Get(language, "GridSignal");
            grid.Columns[3].HeaderText = Localization.Get(language, "GridGateway");
            grid.Columns[4].HeaderText = Localization.Get(language, "GridInternet");
            grid.Columns[5].HeaderText = Localization.Get(language, "GridTargets");
            grid.Columns[6].HeaderText = Localization.Get(language, "GridDNS");
            grid.Columns[7].HeaderText = Localization.Get(language, "State");
            grid.Columns[8].HeaderText = Localization.Get(language, "Events");
            RebuildSampleGrid(copy);
            if (samples.Count == 0)
            {
                ResetMetrics();
                diagnosisBox.Text = Localization.Get(language, "InitialDiagnosis") + Environment.NewLine + Environment.NewLine + Localization.Get(language, "AIDataNotice");
            }
            else
            {
                UpdateMetricValues(copy[copy.Count - 1]);
                if (reportPreparing) diagnosisBox.Text = Localization.Get(language, "ReportPreparing");
                else if (reportReady) diagnosisBox.Text = BuildLocalizedLocalReport(copy);
                else if (!monitoring) diagnosisBox.Text = DiagnosticEngine.Analyze(copy, language) + Environment.NewLine + Environment.NewLine +
                    Localization.Get(language, "AIDataNotice");
            }
            aiExplanationCloseButton.Text = Localization.Get(language, "Close");
            UpdateAiExplanationPanel();
            Invalidate(true);
            if (IsHandleCreated) Update();
        }
    }
}
