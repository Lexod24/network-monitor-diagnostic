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
                statusLabel.Text = SampleDisplayFormatter.ConnectivityLabel(sample.Connectivity, language);
                overviewSummary.Text = SampleDisplayFormatter.NextStepSummary(sample, language);
                grid.Rows.Insert(0, SampleDisplayFormatter.FormatSampleGridRow(sample, language));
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
    }
}
