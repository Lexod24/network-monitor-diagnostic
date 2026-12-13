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
            session.Clear();
            lastMonitorSampleRendered = null;
            reportPreparing = false;
            reportReady = false;
            reportText.Attempted = false;
            reportText.Failed = false;
            reportText.Explanation = null;
            reportText.Provider = null;
            reportText.FailureDetails = null;
            reportAiDismissed = false;
            diagnosisGroup.Visible = true;
            grid.Rows.Clear();
            latencyChart.SetSamples(new List<Sample>());
            diagnosisBox.Clear();
            ResetMetrics();
            connectionAlertTracker.ResetEpisode();
            session.ResetDns();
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
            session.Begin(collectWindowsEvents);
            timer = new System.Threading.Timer(SampleTick, null, 0, 5000);
        }

        private void StopMonitoring()
        {
            monitoring = false;
            awaitingInitialSample = false;
            UpdateOverviewMonitoringPill();
            reportPreparing = true;
            reportReady = false;
            reportText.Attempted = false;
            reportText.Failed = false;
            reportText.Explanation = null;
            reportText.Provider = null;
            reportText.FailureDetails = null;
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
            List<Sample> initialCopy = this.session.Snapshot();
            AppLanguage reportLanguage = language;
            DiagnosticEngine.Analyze(initialCopy, reportLanguage);
            reportPreparing = false;
            reportReady = true;
            reportText.Attempted = false;
            reportText.Failed = false;
            reportText.Explanation = null;
            reportText.Provider = null;
            aiAnalysisInProgress = false;
            ApplyLanguage();
            ShowReportView();
            startStopButton.Enabled = false;
            loadLatencyButton.Enabled = false;

            ThreadPool.QueueUserWorkItem(delegate
            {
                samplingWait.BeforeReport(delegate { return session.Busy; });

                List<Sample> copy = this.session.Snapshot();
                string report = DiagnosticEngine.Analyze(copy, reportLanguage);
                SessionAnalysis analysis = new SessionAnalysis(ai);
                SafeBeginInvoke(delegate
                {
                    reportPreparing = false;
                    reportReady = true;
                    reportText.Attempted = analysis.Attempted;
                    reportText.Failed = false;
                    reportText.Explanation = null;
                    reportText.FailureDetails = null;
                    reportText.Provider = null;
                    aiAnalysisInProgress = analysis.Attempted;
                    if (copy.Count > 0) UpdateMetricValues(copy[copy.Count - 1]);
                    diagnosisBox.Text = reportText.BuildLocalizedLocalReport(copy, language);
                    ApplyLanguage();
                    ShowReportView();
                    startStopButton.Enabled = true;
                    loadLatencyButton.Enabled = true;
                });
                if (analysis.Attempted)
                    SafeBeginInvoke(delegate { aiStatusLabel.Text = Localization.Get(language, "AIAnalyzingStatus"); });
                analysis.Run(copy, reportLanguage, report);
                SafeBeginInvoke(delegate
                {
                    reportPreparing = false;
                    reportReady = true;
                    reportText.Attempted = analysis.Attempted;
                    reportText.Failed = analysis.Failed;
                    reportText.Explanation = analysis.Explanation;
                    reportText.Provider = analysis.ProviderName;
                    reportText.FailureDetails = analysis.FailureDetails;
                    reportText.Language = reportLanguage;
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
