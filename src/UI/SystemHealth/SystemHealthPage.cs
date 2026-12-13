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
    internal sealed partial class SystemHealthPage : LiquidBackdropPanel
    {
        private readonly Label cpuValue, gpuValue, statusValue;
        private readonly SystemConfigurationPanel configValue;
        private readonly Label titleLabel, subtitleLabel, diskHeading, configHeading, cpuHeading, gpuHeading;
        private readonly HardwareUsageBar cpuUsageBar, gpuUsageBar;
        private readonly DriveOverviewPanel diskValue;
        private readonly List<Control> metricCards = new List<Control>();
        private readonly Control diskSurface, configSurface;
        private readonly NotifyIcon notifications;
        private readonly MemoryManagementPage memoryPage;
        private readonly GlassButton performanceWidgetButton;
        private readonly System.Windows.Forms.Timer refreshTimer;
        private readonly HardwareUsage usage;
        private readonly HardwareDrives driveReader;
        private readonly HardwareConfiguration configuration;
        private readonly HardwareAlerts alerts;
        private readonly IHardwareClock clock;
        private AppLanguage language = AppLanguage.English;
        private readonly HardwareRefreshGate refreshGate = new HardwareRefreshGate();
        private int configurationHeight = 138;
        private double? currentCpuUsage, currentGpuUsage;
        private List<DriveMetric> latestDrives = new List<DriveMetric>();
        private string latestConfiguration = String.Empty;
        private string latestHardwareError;
        private DateTime latestHardwareUpdate;
        private bool hasHardwareSnapshot;
        private bool hardwareUiNeedsRefresh = true;
        private PerformanceWidgetForm performanceWidget;
        private bool gameBoosterActive;

        internal event Action<double?, double?> UsageUpdated;
        internal event Action<CleanupCategory, ReviewedCleanupResult> DiskCleaned;
        internal Func<bool> CleanupBusy;
        private readonly GlassButton analyzeDisk = new GlassButton { BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text };

        private void OpenDiskAnalysis(string root)
        {
            using (var dialog = new DiskUsageForm(language, root))
            {
                dialog.CleanupBusy = CleanupBusy;
                dialog.Cleaned += delegate(CleanupCategory category, ReviewedCleanupResult result) { if (DiskCleaned != null) DiskCleaned(category, result); };
                dialog.ShowDialog(FindForm());
            }
        }

        internal SystemHealthPage(NotifyIcon sharedNotifications, MemoryManagementPage memoryPage)
            : this(sharedNotifications, memoryPage, new WindowsHardware()) { }

        private SystemHealthPage(NotifyIcon sharedNotifications, MemoryManagementPage memoryPage, WindowsHardware windows)
            : this(sharedNotifications, memoryPage, windows, windows, windows) { }

        internal SystemHealthPage(NotifyIcon sharedNotifications, MemoryManagementPage memoryPage,
            IHardwareQuery source, IHardwareVolumes volumes, IHardwareClock clock)
        {
            this.clock = clock;
            usage = new HardwareUsage(source);
            driveReader = new HardwareDrives(volumes);
            configuration = new HardwareConfiguration(source);
            alerts = new HardwareAlerts(clock);
            if (memoryPage == null) throw new ArgumentNullException("memoryPage");
            this.memoryPage = memoryPage;
            Dock = DockStyle.Fill; AutoScroll = true; BackColor = LiquidGlassTheme.Window;
            titleLabel = new Label { Location = new Point(24, 20), Size = new Size(600, 34), Font = new Font("Segoe UI Semibold", 20F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, Text = "System health" };
            subtitleLabel = new Label { Location = new Point(26, 58), Size = new Size(900, 30), Font = new Font("Segoe UI", 9F), ForeColor = LiquidGlassTheme.MutedText, Text = "Hardware telemetry and proactive alerts" };
            Controls.Add(titleLabel); Controls.Add(subtitleLabel);
            performanceWidgetButton = new GlassButton { Name = "OpenPerformanceWidget", Size = new Size(190, 36), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), Cursor = Cursors.Hand };
            performanceWidgetButton.Click += delegate { ShowPerformanceWidget(); };
            Controls.Add(performanceWidgetButton);

            metricCards.Add(MakeCard("PROCESSOR", Color.FromArgb(114, 204, 255), out cpuHeading, out cpuValue, out cpuUsageBar));
            metricCards.Add(MakeCard("GRAPHICS", Color.FromArgb(157, 177, 255), out gpuHeading, out gpuValue, out gpuUsageBar));
            diskHeading = MakeHeading("Storage");
            diskValue = MakeDriveSurface(out diskSurface);
            Controls.Add(analyzeDisk);
            analyzeDisk.Click += delegate { OpenDiskAnalysis(Path.GetPathRoot(Environment.SystemDirectory)); };
            diskValue.Cursor = Cursors.Hand;
            diskValue.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                int row = (e.Y - 5) / 52;
                if (e.Button == MouseButtons.Left && e.Y >= 5 && row < latestDrives.Count)
                    OpenDiskAnalysis(latestDrives[row].Name + Path.DirectorySeparatorChar);
            };
            configHeading = MakeHeading("Computer configuration");
            configValue = MakeConfigurationSurface(out configSurface);
            statusValue = new Label { ForeColor = Color.FromArgb(158, 171, 170), Font = new Font("Segoe UI", 8.5F), AutoEllipsis = true };
            Controls.Add(diskHeading); Controls.Add(configHeading); Controls.Add(statusValue);
            Controls.Add(diskSurface); Controls.Add(configSurface);
            AutoScrollMinSize = new Size(0, 760);

            if (sharedNotifications == null) throw new ArgumentNullException("sharedNotifications");
            notifications = sharedNotifications;
            refreshTimer = new System.Windows.Forms.Timer { Interval = 5000 };
            refreshTimer.Tick += delegate { RefreshHardware(); };
            VisibleChanged += delegate
            {
                if (!Visible || IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (!IsDisposed && Visible && hardwareUiNeedsRefresh && hasHardwareSnapshot)
                            RenderLatestHardware();
                    }));
                }
                catch (InvalidOperationException) { }
            };
            ClientSizeChanged += delegate { ArrangeLayout(); };
            Disposed += delegate { refreshTimer.Stop(); refreshTimer.Dispose(); if (performanceWidget != null && !performanceWidget.IsDisposed) performanceWidget.Close(); };
            RefreshLanguage();
            ArrangeLayout();
            RefreshHardware();
            refreshTimer.Start();
        }

        internal AppLanguage Language { get { return language; } set { language = value; RefreshLanguage(); if (performanceWidget != null) performanceWidget.Language = value; RefreshHardware(); } }

        internal double? CurrentCpuUsage { get { return currentCpuUsage; } }
        internal double? CurrentGpuUsage { get { return currentGpuUsage; } }

        internal bool GameBoosterActive
        {
            get { return gameBoosterActive; }
            set
            {
                if (gameBoosterActive == value) return;
                gameBoosterActive = value;
                if (performanceWidget != null && !performanceWidget.IsDisposed)
                    performanceWidget.SetGameBoosterActive(value);
            }
        }

        internal void ShowPerformanceWidget()
        {
            if (performanceWidget == null || performanceWidget.IsDisposed)
            {
                performanceWidget = new PerformanceWidgetForm(this, memoryPage, language);
                performanceWidget.FormClosed += delegate { performanceWidget = null; };
                Rectangle work = Screen.FromControl(this).WorkingArea;
                performanceWidget.Location = new Point(Math.Max(work.Left, work.Right - performanceWidget.Width - 24), Math.Max(work.Top, work.Bottom - performanceWidget.Height - 48));
                performanceWidget.Show();
                return;
            }
            if (!performanceWidget.Visible) performanceWidget.Show();
            performanceWidget.BringToFront();
        }
    }
}
