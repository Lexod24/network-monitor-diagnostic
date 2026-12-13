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
            if (!monitoring) return;
            Sample captured = session.Capture();
            if (captured != null && monitoring)
                SafeBeginInvoke(delegate { AddSampleToUi(captured); });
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
                List<Sample> chartSamples = session.Chart();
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
