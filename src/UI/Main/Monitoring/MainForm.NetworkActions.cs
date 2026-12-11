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
    }
}
