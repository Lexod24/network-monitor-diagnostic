using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed partial class SystemHealthPage
    {
        private void RefreshHardware()
        {
            if (IsDisposed || Interlocked.Exchange(ref refreshInProgress, 1) != 0) return;
            AppLanguage requestedLanguage = language;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    double? cpu = ReadCpuUsage(), gpu = ReadGpuUsage();
                    List<HardwareAlert> diskAlerts = new List<HardwareAlert>();
                    List<DriveMetric> drives = BuildDriveSummary(requestedLanguage, diskAlerts);
                    string config = BuildConfiguration(requestedLanguage);
                    if (IsDisposed || !IsHandleCreated)
                    {
                        Interlocked.Exchange(ref refreshInProgress, 0);
                        return;
                    }
                    bool posted = false;
                    try
                    {
                        BeginInvoke(new MethodInvoker(delegate
                        {
                            try
                            {
                                if (IsDisposed) return;
                                currentCpuUsage = cpu;
                                currentGpuUsage = gpu;
                                latestDrives = drives;
                                latestConfiguration = config;
                                latestHardwareError = null;
                                latestHardwareUpdate = DateTime.Now;
                                hasHardwareSnapshot = true;
                                UpdateNotificationTooltip(cpu, gpu);
                                Action<double?, double?> usageUpdated = UsageUpdated;
                                if (usageUpdated != null) usageUpdated(cpu, gpu);
                                foreach (HardwareAlert alert in diskAlerts) CheckAlert(alert.Key, alert.Severity, alert.Message);
                                if (Visible) RenderLatestHardware();
                                else hardwareUiNeedsRefresh = true;
                            }
                            finally { Interlocked.Exchange(ref refreshInProgress, 0); }
                        }));
                        posted = true;
                    }
                    catch (InvalidOperationException) { }
                    finally
                    {
                        if (!posted) Interlocked.Exchange(ref refreshInProgress, 0);
                    }
                }
                catch (Exception ex)
                {
                    bool posted = false;
                    try
                    {
                        if (!IsDisposed && IsHandleCreated)
                        {
                            BeginInvoke(new MethodInvoker(delegate
                            {
                                try
                                {
                                    latestHardwareError = ex.Message;
                                    hardwareUiNeedsRefresh = true;
                                    if (Visible) RenderLatestHardware();
                                }
                                finally { Interlocked.Exchange(ref refreshInProgress, 0); }
                            }));
                            posted = true;
                        }
                    }
                    catch (InvalidOperationException) { }
                    finally
                    {
                        if (!posted) Interlocked.Exchange(ref refreshInProgress, 0);
                    }
                }
            });
        }

        private void RenderLatestHardware()
        {
            if (IsDisposed || !Visible) { hardwareUiNeedsRefresh = true; return; }
            if (latestHardwareError != null)
            {
                statusValue.Text = Localization.Pair(language, "Some hardware readings failed: ", "Citirea unor date hardware a eșuat: ") + latestHardwareError;
                hardwareUiNeedsRefresh = false;
                return;
            }
            if (!hasHardwareSnapshot) return;

            cpuValue.Text = FormatPercent(currentCpuUsage);
            gpuValue.Text = FormatPercent(currentGpuUsage);
            cpuUsageBar.SetValue(currentCpuUsage);
            gpuUsageBar.SetValue(currentGpuUsage);
            int previousDriveCount = diskValue.DriveCount;
            diskValue.SetDrives(latestDrives, language);
            configValue.SetConfiguration(latestConfiguration, language);
            if (previousDriveCount != diskValue.DriveCount) ArrangeLayout();
            int availableConfigWidth = Math.Max(320, ClientSize.Width - 48 - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0) - 24);
            configurationHeight = configValue.PreferredHeight(availableConfigWidth) + 24;
            if (previousDriveCount != diskValue.DriveCount || configurationHeight != configSurface.Height) ArrangeLayout();
            statusValue.Text = Localization.Pair(language, "Automatically updated ", "Actualizat automat ") + latestHardwareUpdate.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
            hardwareUiNeedsRefresh = false;
        }

        private void UpdateNotificationTooltip(double? cpu, double? gpu)
        {
            if (notifications == null) return;
            int? ram = memoryPage.CurrentUsagePercent;
            string text = "CPU " + FormatPercent(cpu) + " · GPU " + FormatPercent(gpu) + " · RAM " + (ram.HasValue ? ram.Value.ToString(CultureInfo.CurrentCulture) + "%" : "—");
            try { notifications.Text = text.Length > 63 ? text.Substring(0, 63) : text; }
            catch { }
        }
    }
}
