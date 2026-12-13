using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed partial class SystemHealthPage
    {
        private void RefreshHardware()
        {
            if (IsDisposed) return;
            AppLanguage requestedLanguage = language;
            refreshGate.TryQueue(ThreadPool.QueueUserWorkItem, delegate
            {
                try
                {
                    double? cpu = usage.ReadCpuUsage(), gpu = usage.ReadGpuUsage();
                    List<HardwareAlert> diskAlerts = new List<HardwareAlert>();
                    List<DriveMetric> drives = driveReader.BuildDriveSummary(requestedLanguage, diskAlerts);
                    string config = configuration.BuildConfiguration(requestedLanguage);
                    if (IsDisposed || !IsHandleCreated)
                    {
                        refreshGate.Complete();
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
                                latestHardwareUpdate = clock.Now;
                                hasHardwareSnapshot = true;
                                UpdateNotificationTooltip(cpu, gpu);
                                Action<double?, double?> usageUpdated = UsageUpdated;
                                if (usageUpdated != null) usageUpdated(cpu, gpu);
                                foreach (HardwareAlert alert in diskAlerts) CheckAlert(alert.Key, alert.Severity, alert.Message);
                                if (Visible) RenderLatestHardware();
                                else hardwareUiNeedsRefresh = true;
                            }
                            finally { refreshGate.Complete(); }
                        }));
                        posted = true;
                    }
                    catch (InvalidOperationException) { }
                    finally
                    {
                        if (!posted) refreshGate.Complete();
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
                                finally { refreshGate.Complete(); }
                            }));
                            posted = true;
                        }
                    }
                    catch (InvalidOperationException) { }
                    finally
                    {
                        if (!posted) refreshGate.Complete();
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

            cpuValue.Text = HardwareText.FormatPercent(currentCpuUsage);
            gpuValue.Text = HardwareText.FormatPercent(currentGpuUsage);
            cpuUsageBar.SetValue(currentCpuUsage);
            gpuUsageBar.SetValue(currentGpuUsage);
            int previousDriveCount = diskValue.DriveCount;
            diskValue.SetDrives(latestDrives, language);
            configValue.SetConfiguration(latestConfiguration, language);
            if (previousDriveCount != diskValue.DriveCount) ArrangeLayout();
            int availableConfigWidth = Math.Max(320, ClientSize.Width - 48 - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0) - 24);
            configurationHeight = configValue.PreferredHeight(availableConfigWidth) + 24;
            if (previousDriveCount != diskValue.DriveCount || configurationHeight != configSurface.Height) ArrangeLayout();
            statusValue.Text = HardwareText.Updated(language, latestHardwareUpdate);
            hardwareUiNeedsRefresh = false;
        }

        private void UpdateNotificationTooltip(double? cpu, double? gpu)
        {
            if (notifications == null) return;
            int? ram = memoryPage.CurrentUsagePercent;
            string text = HardwareText.Tooltip(cpu, gpu, ram);
            try { notifications.Text = text; }
            catch { }
        }
    }
}
