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
        private void OnGameBoosterSessionChanged(bool active)
        {
            memoryPage.GameSessionActive = active;
            systemPage.GameBoosterActive = active;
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
    }
}
