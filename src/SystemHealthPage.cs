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
    internal static class HardwareAlertPolicy
    {
        internal static int DiskSeverity(long? freeBytes, long totalBytes, bool systemDrive)
        {
            if (!freeBytes.HasValue || totalBytes <= 0 || freeBytes.Value < 0) return 0;
            double freePercent = 100.0 * freeBytes.Value / totalBytes;
            long warningBytes = systemDrive ? 15L : 5L;
            long criticalBytes = systemDrive ? 5L : 1L;
            int warningPercent = systemDrive ? 15 : 10;
            int criticalPercent = systemDrive ? 5 : 2;
            if (freeBytes.Value <= criticalBytes * 1024L * 1024L * 1024L || freePercent <= criticalPercent) return 2;
            if (freeBytes.Value <= warningBytes * 1024L * 1024L * 1024L || freePercent <= warningPercent) return 1;
            return 0;
        }

        internal static bool ShouldNotify(int previousSeverity, int currentSeverity, DateTime lastNotificationUtc, DateTime nowUtc, TimeSpan cooldown)
        {
            if (currentSeverity <= 0 || currentSeverity < previousSeverity) return false;
            return previousSeverity == 0 || currentSeverity > previousSeverity || nowUtc - lastNotificationUtc >= cooldown;
        }
    }

    internal static class HardwareUsagePolicy
    {
        internal const string GpuEngineQuery = "SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine";

        internal static double? AggregateGpuEngineUsage(IEnumerable<KeyValuePair<string, double>> engines)
        {
            if (engines == null) return null;
            Dictionary<string, double> totals = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, double> engine in engines)
            {
                double value = engine.Value;
                if (Double.IsNaN(value) || Double.IsInfinity(value) || value < 0 || value > 100) continue;
                string name = engine.Key ?? String.Empty;
                int adapterStart = name.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
                string key = adapterStart >= 0 ? name.Substring(adapterStart) : name;
                double current;
                totals.TryGetValue(key, out current);
                totals[key] = Math.Min(100.0, current + value);
            }
            bool found = false;
            double maximum = 0;
            foreach (double value in totals.Values)
            {
                if (!found || value > maximum) maximum = value;
                found = true;
            }
            return found ? (double?)maximum : null;
        }
    }

    internal sealed class SystemHealthPage : LiquidBackdropPanel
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
        private readonly Dictionary<string, int> alertLevels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> alertTimes = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private AppLanguage language = AppLanguage.English;
        private int refreshInProgress;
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
        {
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

        private Control MakeCard(string caption, Color accent, out Label heading, out Label usage, out HardwareUsageBar usageBar)
        {
            SoftSurfacePanel card = new SoftSurfacePanel { CornerRadius = 24, BorderColor = Color.FromArgb(125, 112, 146, 198), FillTopColor = Color.FromArgb(255, 26, 42, 67), FillBottomColor = Color.FromArgb(255, 8, 14, 25), HighlightColor = Color.FromArgb(62, accent.R, accent.G, accent.B), Padding = new Padding(14) };
            DashboardGlyph symbol = new DashboardGlyph(String.Equals(caption, "PROCESSOR", StringComparison.OrdinalIgnoreCase) ? 4 : 5, accent) { Location = new Point(16, 40), Size = new Size(44, 44) };
            Label headingLabel = new Label { Text = caption, Location = new Point(72, 12), Size = new Size(280, 19), ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), AutoEllipsis = true, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            Label usageLabel = new Label { Text = "—", Location = new Point(72, 32), Size = new Size(190, 49), ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 27F, FontStyle.Bold), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            HardwareUsageBar bar = new HardwareUsageBar(accent) { Location = new Point(72, 85), Size = new Size(300, 9), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
            heading = headingLabel;
            usage = usageLabel;
            usageBar = bar;
            card.Controls.Add(symbol); card.Controls.Add(headingLabel); card.Controls.Add(usageLabel); card.Controls.Add(bar); Controls.Add(card);
            card.Resize += delegate { int textWidth = Math.Max(84, card.ClientSize.Width - 100); headingLabel.Width = textWidth; usageLabel.Width = textWidth; bar.Width = Math.Max(96, card.ClientSize.Width - 92); };
            return card;
        }

        private Label MakeHeading(string text)
        {
            Label label = new Label { Size = new Size(500, 26), Text = text, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold) };
            return label;
        }

        private SystemConfigurationPanel MakeConfigurationSurface(out Control surfaceControl)
        {
            SoftSurfacePanel surface = new SoftSurfacePanel { CornerRadius = 22, BorderColor = Color.FromArgb(102, 117, 146, 184), FillTopColor = Color.FromArgb(255, 23, 35, 54), FillBottomColor = Color.FromArgb(255, 8, 14, 24), HighlightColor = Color.FromArgb(42, 147, 187, 255), Padding = new Padding(12) };
            SystemConfigurationPanel panel = new SystemConfigurationPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            surface.Controls.Add(panel); surfaceControl = surface; return panel;
        }

        private DriveOverviewPanel MakeDriveSurface(out Control surfaceControl)
        {
            SoftSurfacePanel surface = new SoftSurfacePanel { CornerRadius = 22, BorderColor = Color.FromArgb(102, 117, 146, 184), FillTopColor = Color.FromArgb(255, 23, 35, 54), FillBottomColor = Color.FromArgb(255, 8, 14, 24), HighlightColor = Color.FromArgb(36, 147, 187, 255), Padding = new Padding(10) };
            DriveOverviewPanel panel = new DriveOverviewPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            surface.Controls.Add(panel); surfaceControl = surface; return panel;
        }

        private void ArrangeLayout()
        {
            int width = Math.Max(360, ClientSize.Width - 48 - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));
            configurationHeight = configValue.PreferredHeight(Math.Max(280, width - 24)) + 24;
            performanceWidgetButton.Text = Localization.Get(language, "PerformanceWidgetOpen");
            performanceWidgetButton.Location = new Point(Math.Max(24, ClientSize.Width - performanceWidgetButton.Width - 28), 20);
            titleLabel.Width = Math.Max(240, ClientSize.Width - performanceWidgetButton.Width - 80);
            subtitleLabel.Width = Math.Max(240, ClientSize.Width - 52);
            int cardWidth = Math.Max(150, (width - 12) / 2);
            bool stacked = width < 620;
            const int cardHeight = 110;
            const int cardsY = 91;
            for (int i = 0; i < metricCards.Count; i++)
            {
                int row = stacked ? i : 0;
                int column = stacked ? 0 : i;
                Control card = metricCards[i];
                card.Location = new Point(24 + column * (cardWidth + 12), cardsY + row * (cardHeight + 12));
                card.Size = new Size(stacked ? width : cardWidth, cardHeight);
                Label heading = i == 0 ? cpuHeading : gpuHeading;
                HardwareUsageBar usageBar = i == 0 ? cpuUsageBar : gpuUsageBar;
                heading.Width = Math.Max(100, card.ClientSize.Width - 36);
                usageBar.Width = Math.Max(80, card.ClientSize.Width - usageBar.Left - 18);
                usageBar.Location = new Point(18, cardHeight - 23);
            }
            int storageY = cardsY + (stacked ? 2 * cardHeight + 12 : cardHeight) + 22;
            diskHeading.Location = new Point(24, storageY);
            analyzeDisk.SetBounds(24 + width - 146, storageY - 5, 146, 30);
            analyzeDisk.BringToFront();
            diskSurface.Location = new Point(24, storageY + 31);
            int driveCount = Math.Max(1, diskValue.DriveCount);
            int driveHeight = Math.Min(190, Math.Max(88, 23 + driveCount * 52));
            diskSurface.Size = new Size(width, driveHeight);
            int configY = storageY + 31 + driveHeight + 18;
            configHeading.Location = new Point(24, configY);
            configSurface.Location = new Point(24, configY + 31); configSurface.Size = new Size(width, configurationHeight);
            statusValue.Location = new Point(26, configY + 41 + configurationHeight); statusValue.Size = new Size(width - 4, 35);
            AutoScrollMinSize = new Size(0, configY + 81 + configurationHeight);
        }

        private void RefreshLanguage()
        {
            titleLabel.Text = Localization.Get(language, "SystemHealthTitle");
            subtitleLabel.Text = Localization.Get(language, "SystemHealthSubtitle");
            cpuHeading.Text = Localization.Get(language, "SystemProcessor");
            gpuHeading.Text = Localization.Get(language, "SystemGraphics");
            diskHeading.Text = Localization.Get(language, "SystemStorage");
            analyzeDisk.Text = new[] { "Analyze disk", "Analizează discul", "Analyser le disque", "Analizar disco", "Analizza disco", "Speicher analysieren", "Analisar disco" }[(int)language];
            configHeading.Text = Localization.Get(language, "SystemConfiguration");
            diskValue.Language = language;
        }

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

        private static double? ReadCpuUsage()
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT PercentProcessorTime FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'"))
                    foreach (ManagementObject item in searcher.Get()) return Convert.ToDouble(item["PercentProcessorTime"], CultureInfo.InvariantCulture);
            }
            catch { }
            return null;
        }

        private static double? ReadGpuUsage()
        {
            try
            {
                List<KeyValuePair<string, double>> engines = new List<KeyValuePair<string, double>>();
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(HardwareUsagePolicy.GpuEngineQuery))
                    foreach (ManagementObject item in searcher.Get())
                        engines.Add(new KeyValuePair<string, double>(Convert.ToString(item["Name"], CultureInfo.InvariantCulture), Convert.ToDouble(item["UtilizationPercentage"], CultureInfo.InvariantCulture)));
                return HardwareUsagePolicy.AggregateGpuEngineUsage(engines);
            }
            catch { return null; }
        }

        private List<DriveMetric> BuildDriveSummary(AppLanguage currentLanguage, List<HardwareAlert> alerts)
        {
            List<DriveMetric> drives = new List<DriveMetric>();
            foreach (DriveInfo drive in DriveInfo.GetDrives().Where(delegate(DriveInfo d) { return d.IsReady && d.DriveType == DriveType.Fixed; }).OrderBy(delegate(DriveInfo d) { return d.Name; }))
            {
                long total = drive.TotalSize, free = drive.AvailableFreeSpace;
                bool system = String.Equals(Path.GetPathRoot(Environment.SystemDirectory), drive.Name, StringComparison.OrdinalIgnoreCase);
                int severity = HardwareAlertPolicy.DiskSeverity(free, total, system);
                alerts.Add(new HardwareAlert { Key = "disk:" + drive.Name, Severity = severity, Message = Localization.Pair(currentLanguage, "Low disk space on ", "Spațiu redus pe ") + drive.Name + ": " + FormatBytes(free) + Localization.Pair(currentLanguage, " free", " liberi") });
                drives.Add(new DriveMetric { Name = drive.Name.TrimEnd('\\'), TotalBytes = total, FreeBytes = free, IsSystem = system, Severity = severity });
            }
            return drives;
        }

        private string BuildConfiguration(AppLanguage currentLanguage)
        {
            string cpu = FirstValue("SELECT Name FROM Win32_Processor", "Name");
            string gpu = FirstValue("SELECT Name FROM Win32_VideoController", "Name");
            string memory = FirstValue("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem", "TotalPhysicalMemory");
            string os = FirstValue("SELECT Caption FROM Win32_OperatingSystem", "Caption");
            string board = FirstValue("SELECT Manufacturer, Product FROM Win32_BaseBoard", "Manufacturer") + " " + FirstValue("SELECT Product FROM Win32_BaseBoard", "Product");
            string ramText;
            long ram;
            ramText = Int64.TryParse(memory, NumberStyles.Integer, CultureInfo.InvariantCulture, out ram) ? FormatBytes(ram) : Localization.Pair(currentLanguage, "unavailable", "indisponibilă");
            List<string> lines = new List<string>();
            lines.Add(Localization.Pair(currentLanguage, "Processor: ", "Procesor: ") + EmptyFallback(cpu));
            lines.Add(Localization.Pair(currentLanguage, "Graphics: ", "Placă video: ") + EmptyFallback(gpu));
            lines.Add(Localization.Pair(currentLanguage, "Installed RAM: ", "Memorie RAM instalată: ") + ramText);
            lines.Add(Localization.Pair(currentLanguage, "Operating system: ", "Sistem: ") + EmptyFallback(os));
            lines.Add(Localization.Pair(currentLanguage, "Baseboard: ", "Placă de bază: ") + EmptyFallback(board.Trim()));
            AddPhysicalDiskLines(lines, currentLanguage);
            AddDeviceLines(lines, Localization.Pair(currentLanguage, "Audio devices", "Plăci de sunet"), "SELECT Name, Status FROM Win32_SoundDevice", "Name", 8);
            AddNetworkDeviceLines(lines, currentLanguage);
            int usbControllers = CountDevices("SELECT DeviceID FROM Win32_USBController");
            int usbDevices = CountDevices("SELECT DeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB%'");
            lines.Add(Localization.Pair(currentLanguage, "USB detected: ", "USB detectat: ") + usbControllers.ToString(CultureInfo.CurrentCulture) + Localization.Pair(currentLanguage, "controllers, ", "controlere, ") + usbDevices.ToString(CultureInfo.CurrentCulture) + Localization.Pair(currentLanguage, "devices (not a physical port count)", "dispozitive (nu reprezintă numărul mufelor fizice)"));
            lines.Add(Localization.Pair(currentLanguage, "Physical HDMI/USB-C port counts are not reliably exposed by Windows.", "Numărul mufelor HDMI/USB-C nu este expus fiabil de Windows."));
            return String.Join(Environment.NewLine, lines.ToArray());
        }

        private static void AddDeviceLines(List<string> lines, string heading, string query, string property, int maximum)
        {
            List<string> values = ReadValues(query, property, maximum);
            lines.Add(heading + ": " + (values.Count == 0 ? "—" : String.Join("; ", values.ToArray())));
        }

        private static void AddPhysicalDiskLines(List<string> lines, AppLanguage language)
        {
            List<string> disks = new List<string>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT Model, InterfaceType, Size FROM Win32_DiskDrive"))
                    foreach (ManagementObject item in searcher.Get())
                    {
                        string model = Convert.ToString(item["Model"], CultureInfo.InvariantCulture);
                        if (String.IsNullOrWhiteSpace(model)) continue;
                        string detail = model.Trim();
                        long size;
                        string rawSize = Convert.ToString(item["Size"], CultureInfo.InvariantCulture);
                        if (Int64.TryParse(rawSize, NumberStyles.Integer, CultureInfo.InvariantCulture, out size) && size > 0) detail += " · " + FormatBytes(size);
                        string interfaceType = Convert.ToString(item["InterfaceType"], CultureInfo.InvariantCulture);
                        if (!String.IsNullOrWhiteSpace(interfaceType)) detail += " · " + interfaceType.Trim();
                        disks.Add(detail);
                        if (disks.Count >= 8) break;
                    }
            }
            catch { }
            lines.Add(Localization.Pair(language, "Physical drives: ", "Discuri fizice: ") + (disks.Count == 0 ? "—" : String.Join("; ", disks.ToArray())));
        }

        private static void AddNetworkDeviceLines(List<string> lines, AppLanguage language)
        {
            List<string> wired = new List<string>(), wireless = new List<string>(), other = new List<string>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT Name, PhysicalAdapter, AdapterType FROM Win32_NetworkAdapter WHERE PhysicalAdapter=True"))
                    foreach (ManagementObject item in searcher.Get())
                    {
                        string name = Convert.ToString(item["Name"], CultureInfo.InvariantCulture);
                        if (String.IsNullOrWhiteSpace(name)) continue;
                        string adapterType = Convert.ToString(item["AdapterType"], CultureInfo.InvariantCulture);
                        string lowerType = (adapterType ?? String.Empty).ToLowerInvariant();
                        string lowerName = name.ToLowerInvariant();
                        bool wifi = lowerType.Contains("wireless") || lowerType.Contains("802.11") || lowerName.Contains("wi-fi") || lowerName.Contains("wifi") || lowerName.Contains("wireless") || lowerName.Contains("802.11") || lowerName.Contains("wlan");
                        bool ethernet = lowerType.Contains("ethernet") || lowerType.Contains("802.3");
                        List<string> target = wifi ? wireless : ethernet ? wired : other;
                        if (!target.Contains(name)) target.Add(name);
                    }
            }
            catch { }
            lines.Add(Localization.Pair(language, "Wired network: ", "Rețea cablată: ") + (wired.Count == 0 ? "—" : String.Join("; ", wired.Take(8).ToArray())));
            lines.Add(Localization.Pair(language, "Wireless: ", "Wi-Fi: ") + (wireless.Count == 0 ? "—" : String.Join("; ", wireless.Take(8).ToArray())));
            lines.Add(Localization.Pair(language, "Other network adapters: ", "Alte adaptoare de rețea: ") + (other.Count == 0 ? "—" : String.Join("; ", other.Take(8).ToArray())));
        }

        private static List<string> ReadValues(string query, string property, int maximum)
        {
            List<string> values = new List<string>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query))
                    foreach (ManagementObject item in searcher.Get())
                    {
                        string value = Convert.ToString(item[property], CultureInfo.InvariantCulture);
                        if (!String.IsNullOrWhiteSpace(value) && !values.Contains(value.Trim())) values.Add(value.Trim());
                        if (values.Count >= maximum) break;
                    }
            }
            catch { }
            return values;
        }

        private static int CountDevices(string query)
        {
            try { using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query)) return searcher.Get().Count; }
            catch { return 0; }
        }

        private static string FirstValue(string query, string property)
        {
            try { using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query)) foreach (ManagementObject item in searcher.Get()) return Convert.ToString(item[property], CultureInfo.InvariantCulture); }
            catch { }
            return null;
        }

        private void CheckAlert(string key, int severity, string message)
        {
            int previous; alertLevels.TryGetValue(key, out previous);
            DateTime last; alertTimes.TryGetValue(key, out last);
            DateTime now = DateTime.UtcNow;
            if (HardwareAlertPolicy.ShouldNotify(previous, severity, last, now, TimeSpan.FromMinutes(30)))
            {
                notifications.BalloonTipTitle = language == AppLanguage.Romanian ? "Network & System Monitor · Alertă" : "Network & System Monitor · Alert";
                notifications.BalloonTipText = message.Length > 240 ? message.Substring(0, 237) + "..." : message;
                notifications.ShowBalloonTip(5000);
                alertTimes[key] = now;
            }
            alertLevels[key] = severity;
        }

        private static string FormatPercent(double? value) { return value.HasValue && !Double.IsNaN(value.Value) ? value.Value.ToString("0", CultureInfo.CurrentCulture) + "%" : "—"; }
        private static string EmptyFallback(string value) { return String.IsNullOrWhiteSpace(value) ? "—" : value.Trim(); }
        private static string FormatBytes(long bytes)
        {
            string[] units = new string[] { "B", "KB", "MB", "GB", "TB" }; double size = Math.Max(0, bytes); int unit = 0;
            while (size >= 1024 && unit < units.Length - 1) { size /= 1024; unit++; }
            return size.ToString(unit == 0 ? "0" : "0.0", CultureInfo.CurrentCulture) + " " + units[unit];
        }

        private sealed class DriveMetric
        {
            internal string Name;
            internal long TotalBytes;
            internal long FreeBytes;
            internal bool IsSystem;
            internal int Severity;
        }

        private sealed class HardwareUsageBar : Control
        {
            private readonly Color accent;
            private double? value;

            internal HardwareUsageBar(Color color)
            {
                accent = color;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
                BackColor = Color.Transparent;
            }

            internal void SetValue(double? next)
            {
                value = next.HasValue && !Double.IsNaN(next.Value) && !Double.IsInfinity(next.Value) ? Math.Max(0, Math.Min(100, next.Value)) : (double?)null;
                Invalidate();
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                SoftSurfacePanel parent = Parent as SoftSurfacePanel;
                if (parent != null) parent.PaintBackgroundForChild(e.Graphics, this); else base.OnPaintBackground(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                Rectangle track = new Rectangle(0, 1, ClientSize.Width, Math.Max(4, ClientSize.Height - 3));
                using (SolidBrush background = new SolidBrush(Color.FromArgb(255, 20, 29, 44)))
                    e.Graphics.FillPath(background, RoundedRectangle(track, track.Height / 2));
                if (value.HasValue && value.Value > 0)
                {
                    Rectangle fill = new Rectangle(0, 1, Math.Max(track.Height, (int)Math.Round(track.Width * value.Value / 100.0)), track.Height);
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(52, accent.R, accent.G, accent.B)))
                    using (System.Drawing.Drawing2D.LinearGradientBrush brush = new System.Drawing.Drawing2D.LinearGradientBrush(fill, Color.FromArgb(255, Math.Min(255, accent.R + 28), Math.Min(255, accent.G + 28), Math.Min(255, accent.B + 28)), accent, 90F))
                    {
                        Rectangle halo = new Rectangle(fill.Left, fill.Top - 1, fill.Width, fill.Height + 2);
                        e.Graphics.FillPath(glow, RoundedRectangle(halo, halo.Height / 2));
                        e.Graphics.FillPath(brush, RoundedRectangle(fill, fill.Height / 2));
                    }
                }
            }
        }

        private sealed class DriveOverviewPanel : Control
        {
            private List<DriveMetric> drives = new List<DriveMetric>();
            private AppLanguage language = AppLanguage.English;
            internal int DriveCount { get { return drives.Count; } }
            internal AppLanguage Language { get { return language; } set { language = value; Invalidate(); } }

            internal DriveOverviewPanel()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            }

            internal void SetDrives(IList<DriveMetric> values, AppLanguage selectedLanguage)
            {
                drives = values == null ? new List<DriveMetric>() : values.ToList();
                language = selectedLanguage;
                Invalidate();
            }

            protected override void OnPaintBackground(PaintEventArgs e)
            {
                SoftSurfacePanel parent = Parent as SoftSurfacePanel;
                if (parent != null) parent.PaintBackgroundForChild(e.Graphics, this); else base.OnPaintBackground(e);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                if (drives.Count == 0)
                {
                    TextRenderer.DrawText(e.Graphics, Localization.Pair(language, "No fixed drives are available.", "Nu au fost găsite volume fixe disponibile."), Font, ClientRectangle, Color.FromArgb(168, 180, 178), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                    return;
                }
                using (Font driveFont = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold))
                using (Font detailFont = new Font("Segoe UI", 8.5F))
                using (Font badgeFont = new Font("Segoe UI Semibold", 7F, FontStyle.Bold))
                {
                    for (int i = 0; i < drives.Count; i++)
                    {
                        DriveMetric drive = drives[i];
                        int top = 5 + i * 52;
                        TextRenderer.DrawText(e.Graphics, drive.Name, driveFont, new Rectangle(8, top, 70, 19), Color.FromArgb(239, 244, 241), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                        if (drive.IsSystem)
                        {
                            Rectangle badge = new Rectangle(78, top + 2, 55, 15);
                            using (SolidBrush fill = new SolidBrush(Color.FromArgb(255, 24, 39, 36)))
                            using (Pen edge = new Pen(Color.FromArgb(170, 95, 173, 151)))
                            using (System.Drawing.Drawing2D.GraphicsPath path = RoundedRectangle(badge, 7))
                            {
                                e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(edge, path);
                            }
                            TextRenderer.DrawText(e.Graphics, Localization.Pair(language, "SYSTEM", "WINDOWS"), badgeFont, badge, Color.FromArgb(173, 235, 213), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                        }
                        double freePercent = drive.TotalBytes > 0 ? 100.0 * drive.FreeBytes / drive.TotalBytes : 0;
                        string detail = FormatBytes(drive.FreeBytes) + Localization.Pair(language, " free of ", " liberi din ") + FormatBytes(drive.TotalBytes) + " · " + freePercent.ToString("0.#", CultureInfo.CurrentCulture) + Localization.Pair(language, "% free", "% liber");
                        TextRenderer.DrawText(e.Graphics, detail, detailFont, new Rectangle(142, top, Math.Max(80, ClientSize.Width - 155), 19), Color.FromArgb(184, 197, 194), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                        Rectangle track = new Rectangle(8, top + 27, Math.Max(20, ClientSize.Width - 16), 9);
                        Color color = drive.Severity == 2 ? LiquidGlassTheme.Danger : drive.Severity == 1 ? LiquidGlassTheme.Warning : Color.FromArgb(255, 107, 197, 255);
                        using (SolidBrush back = new SolidBrush(Color.FromArgb(255, 20, 29, 44)))
                        using (System.Drawing.Drawing2D.GraphicsPath path = RoundedRectangle(track, 5)) e.Graphics.FillPath(back, path);
                        double used = drive.TotalBytes <= 0 ? 0 : 1.0 - Math.Max(0, Math.Min(1, (double)drive.FreeBytes / drive.TotalBytes));
                        if (used > 0)
                        {
                            Rectangle fill = new Rectangle(track.Left, track.Top, Math.Max(5, (int)Math.Round(track.Width * used)), track.Height);
                            using (System.Drawing.Drawing2D.LinearGradientBrush brush = new System.Drawing.Drawing2D.LinearGradientBrush(fill, Color.FromArgb(255, Math.Min(255, color.R + 23), Math.Min(255, color.G + 23), Math.Min(255, color.B + 23)), color, 90F))
                            using (System.Drawing.Drawing2D.GraphicsPath path = RoundedRectangle(fill, 5)) e.Graphics.FillPath(brush, path);
                        }
                    }
                }
            }
        }

        private static System.Drawing.Drawing2D.GraphicsPath RoundedRectangle(Rectangle rectangle, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int diameter = Math.Max(1, Math.Min(radius * 2, Math.Min(rectangle.Width, rectangle.Height)));
            path.AddArc(rectangle.Left, rectangle.Top, diameter, diameter, 180, 90);
            path.AddArc(rectangle.Right - diameter, rectangle.Top, diameter, diameter, 270, 90);
            path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rectangle.Left, rectangle.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        private sealed class HardwareAlert { internal string Key; internal int Severity; internal string Message; }
    }

    internal sealed class SystemConfigurationPanel : Control
    {
        private sealed class Entry
        {
            internal string Name;
            internal string Value;
        }

        private sealed class Group
        {
            internal string Title;
            internal readonly List<Entry> Entries = new List<Entry>();
        }

        private readonly List<Group> groups = new List<Group>();
        private AppLanguage language = AppLanguage.English;

        internal SystemConfigurationPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        }

        internal void SetConfiguration(string configuration, AppLanguage currentLanguage)
        {
            language = currentLanguage;
            groups.Clear();
            for (int i = 0; i < 4; i++) groups.Add(new Group());
            groups[0].Title = Localization.Pair(language, "Core components", "Componente principale");
            groups[1].Title = Localization.Pair(language, "Storage", "Stocare");
            groups[2].Title = Localization.Pair(language, "Connectivity", "Conectivitate");
            groups[3].Title = Localization.Pair(language, "Ports & peripherals", "Porturi și periferice");

            string[] lines = (configuration ?? String.Empty).Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                int separator = line.IndexOf(':');
                string name = separator >= 0 ? line.Substring(0, separator).Trim() : Localization.Pair(language, "Ports", "Porturi");
                string value = separator >= 0 ? line.Substring(separator + 1).Trim() : line.Trim();
                string key = name.ToLowerInvariant();
                int groupIndex = key.Contains("drive") || key.Contains("disc") ? 1 :
                    key.Contains("audio") || key.Contains("wired") || key.Contains("wireless") || key.Contains("network") || key.Contains("rețea") || key.Contains("wi-fi") || key.Contains("adapto") ? 2 :
                    key.Contains("usb") || key.Contains("hdmi") || key.Contains("port") ? 3 : 0;
                groups[groupIndex].Entries.Add(new Entry { Name = name, Value = String.IsNullOrWhiteSpace(value) ? "—" : value });
            }
            Invalidate();
        }

        internal int PreferredHeight(int width)
        {
            if (groups.Count < 4) return 170;
            width = Math.Max(280, width);
            int columns = width < 650 ? 1 : 2;
            int columnWidth = columns == 1 ? width : (width - 12) / 2;
            int left = GroupHeight(groups[0], columnWidth) + 10 + GroupHeight(groups[1], columnWidth);
            int right = GroupHeight(groups[2], columnWidth) + 10 + GroupHeight(groups[3], columnWidth);
            if (columns == 1)
                return Math.Max(170, GroupHeight(groups[0], width) + 10 + GroupHeight(groups[1], width) + 10 + GroupHeight(groups[2], width) + 10 + GroupHeight(groups[3], width));
            return Math.Max(170, Math.Max(left, right));
        }

        private static int GroupHeight(Group group, int width)
        {
            int height = 37;
            using (Font keyFont = new Font("Segoe UI Semibold", 8F, FontStyle.Bold))
            using (Font valueFont = new Font("Segoe UI", 9F))
            {
                foreach (Entry entry in group.Entries)
                {
                    Size measured = TextRenderer.MeasureText(entry.Value, valueFont, new Size(Math.Max(100, width - 28), 1000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
                    height += 13 + Math.Max(18, measured.Height) + 9;
                }
            }
            return Math.Max(54, height + 10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (groups.Count < 4) return;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int columns = ClientSize.Width < 650 ? 1 : 2;
            int gap = 12;
            int columnWidth = columns == 1 ? ClientSize.Width - 2 : (ClientSize.Width - gap - 2) / 2;
            if (columnWidth < 80) return;
            if (columns == 1)
            {
                int y = 1;
                for (int i = 0; i < groups.Count; i++)
                {
                    int height = GroupHeight(groups[i], columnWidth);
                    DrawGroup(e.Graphics, groups[i], new Rectangle(1, y, columnWidth, height));
                    y += height + 10;
                }
                return;
            }

            int leftY = 1, rightY = 1;
            int firstHeight = GroupHeight(groups[0], columnWidth);
            DrawGroup(e.Graphics, groups[0], new Rectangle(1, leftY, columnWidth, firstHeight));
            leftY += firstHeight + 10;
            int secondHeight = GroupHeight(groups[1], columnWidth);
            DrawGroup(e.Graphics, groups[1], new Rectangle(1, leftY, columnWidth, secondHeight));
            DrawGroup(e.Graphics, groups[2], new Rectangle(columnWidth + gap + 1, rightY, columnWidth, GroupHeight(groups[2], columnWidth)));
            rightY += GroupHeight(groups[2], columnWidth) + 10;
            DrawGroup(e.Graphics, groups[3], new Rectangle(columnWidth + gap + 1, rightY, columnWidth, GroupHeight(groups[3], columnWidth)));
        }

        private static void DrawGroup(Graphics graphics, Group group, Rectangle bounds)
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (System.Drawing.Drawing2D.GraphicsPath path = RoundedPanelPath(bounds, 12))
            using (System.Drawing.Drawing2D.LinearGradientBrush fill = new System.Drawing.Drawing2D.LinearGradientBrush(bounds, Color.FromArgb(255, 22, 33, 50), Color.FromArgb(255, 10, 16, 27), 90F))
            using (Pen border = new Pen(Color.FromArgb(92, 139, 149, 160)))
            {
                graphics.FillPath(fill, path);
                graphics.DrawPath(border, path);
                using (SolidBrush accent = new SolidBrush(LiquidGlassTheme.Sapphire)) graphics.FillEllipse(accent, bounds.Left + 13, bounds.Top + 14, 6, 6);
                using (SolidBrush title = new SolidBrush(LiquidGlassTheme.SecondaryText))
                using (Font titleFont = new Font("Segoe UI Semibold", 8F, FontStyle.Bold))
                    graphics.DrawString(group.Title.ToUpperInvariant(), titleFont, title, bounds.Left + 26, bounds.Top + 10);
            }

            int y = bounds.Top + 34;
            using (Font keyFont = new Font("Segoe UI Semibold", 8F, FontStyle.Bold))
            using (Font valueFont = new Font("Segoe UI", 9F))
            using (SolidBrush keyBrush = new SolidBrush(Color.FromArgb(255, 165, 177, 191)))
            using (SolidBrush valueBrush = new SolidBrush(LiquidGlassTheme.Text))
            using (Pen separator = new Pen(Color.FromArgb(38, 210, 218, 227)))
            {
                foreach (Entry entry in group.Entries)
                {
                    Rectangle nameRect = new Rectangle(bounds.Left + 13, y, bounds.Width - 26, 13);
                    TextRenderer.DrawText(graphics, entry.Name.ToUpperInvariant(), keyFont, nameRect, keyBrush.Color, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
                    y += 14;
                    Rectangle valueRect = new Rectangle(bounds.Left + 13, y, bounds.Width - 26, Math.Max(18, TextRenderer.MeasureText(entry.Value, valueFont, new Size(Math.Max(100, bounds.Width - 28), 1000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding).Height));
                    TextRenderer.DrawText(graphics, entry.Value, valueFont, valueRect, valueBrush.Color, TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
                    y = valueRect.Bottom + 8;
                    if (entry != group.Entries[group.Entries.Count - 1]) graphics.DrawLine(separator, bounds.Left + 13, y - 3, bounds.Right - 13, y - 3);
                }
            }
        }

        private static System.Drawing.Drawing2D.GraphicsPath RoundedPanelPath(Rectangle bounds, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
            path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    internal static class PerformanceWidgetFormatting
    {
        internal static string FormatPercent(double? value)
        {
            if (!value.HasValue || Double.IsNaN(value.Value) || Double.IsInfinity(value.Value)) return "—";
            return Math.Max(0, Math.Min(100, value.Value)).ToString("0", CultureInfo.CurrentCulture) + "%";
        }

        internal static string FormatRate(double bytesPerSecond)
        {
            if (Double.IsNaN(bytesPerSecond) || Double.IsInfinity(bytesPerSecond) || bytesPerSecond < 0) return "—";
            double bitsPerSecond = bytesPerSecond * 8.0;
            if (bitsPerSecond >= 1000000.0) return (bitsPerSecond / 1000000.0).ToString("0.#", CultureInfo.CurrentCulture) + "Mbps";
            if (bitsPerSecond >= 1000.0) return (bitsPerSecond / 1000.0).ToString("0", CultureInfo.CurrentCulture) + "Kbps";
            return bitsPerSecond.ToString("0", CultureInfo.CurrentCulture) + "bps";
        }
    }

    internal sealed class PearlWidgetMenuColorTable : ProfessionalColorTable
    {
        private static readonly Color Surface = Color.FromArgb(255, 13, 18, 27);
        private static readonly Color SurfaceRaised = Color.FromArgb(255, 21, 30, 43);
        private static readonly Color Accent = Color.FromArgb(255, 105, 235, 198);

        public override Color ToolStripDropDownBackground { get { return Surface; } }
        public override Color ImageMarginGradientBegin { get { return Surface; } }
        public override Color ImageMarginGradientMiddle { get { return Surface; } }
        public override Color ImageMarginGradientEnd { get { return Surface; } }
        public override Color MenuItemSelected { get { return SurfaceRaised; } }
        public override Color MenuItemSelectedGradientBegin { get { return SurfaceRaised; } }
        public override Color MenuItemSelectedGradientEnd { get { return SurfaceRaised; } }
        public override Color MenuItemBorder { get { return Color.FromArgb(100, Accent); } }
        public override Color MenuItemPressedGradientBegin { get { return Color.FromArgb(255, 25, 43, 52); } }
        public override Color MenuItemPressedGradientEnd { get { return Color.FromArgb(255, 16, 29, 38); } }
        public override Color CheckBackground { get { return Color.FromArgb(255, 18, 37, 42); } }
        public override Color CheckSelectedBackground { get { return Color.FromArgb(255, 26, 56, 59); } }
        public override Color CheckPressedBackground { get { return Color.FromArgb(255, 24, 50, 54); } }
        public override Color SeparatorDark { get { return Color.FromArgb(90, 133, 154, 177); } }
        public override Color SeparatorLight { get { return Surface; } }
    }

    internal sealed class PearlWidgetMenuRenderer : ToolStripProfessionalRenderer
    {
        internal PearlWidgetMenuRenderer() : base(new PearlWidgetMenuColorTable()) { RoundedEdges = true; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            Rectangle bounds = e.AffectedBounds;
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds,
                Color.FromArgb(255, 22, 30, 43), Color.FromArgb(255, 10, 14, 22), 90F))
                e.Graphics.FillRectangle(fill, bounds);
            using (Pen border = new Pen(Color.FromArgb(135, 105, 128, 158), 1F))
                e.Graphics.DrawRectangle(border, 0, 0, Math.Max(0, e.ToolStrip.Width - 1), Math.Max(0, e.ToolStrip.Height - 1));
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected && !e.Item.Pressed) return;
            Rectangle bounds = new Rectangle(3, 1, Math.Max(0, e.Item.Bounds.Width - 7), Math.Max(0, e.Item.Bounds.Height - 2));
            if (bounds.Width < 2 || bounds.Height < 2) return;
            using (GraphicsPath path = RoundedPath(bounds, 7))
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds,
                Color.FromArgb(210, 26, 51, 57), Color.FromArgb(230, 18, 35, 44), 90F))
            using (Pen border = new Pen(Color.FromArgb(125, 105, 235, 198), 1F))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.ContentRectangle.Top + e.Item.ContentRectangle.Height / 2;
            using (Pen line = new Pen(Color.FromArgb(80, 137, 157, 181), 1F))
                e.Graphics.DrawLine(line, 12, y, e.ToolStrip.Width - 12, y);
        }

        private static GraphicsPath RoundedPath(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180F, 90F);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270F, 90F);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0F, 90F);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90F, 90F);
            path.CloseFigure();
            return path;
        }
    }

    internal sealed class PerformanceWidgetForm : Form
    {
        internal const int CompactWidth = 422 + CompactPerformanceWidgetSurface.GameBoosterIndicatorWidth;
        internal const int CompactWidthWithoutBattery = 381 + CompactPerformanceWidgetSurface.GameBoosterIndicatorWidth;
        private readonly SystemHealthPage systemPage;
        private readonly MemoryManagementPage memoryPage;
        private readonly CompactPerformanceWidgetSurface surface;
        private readonly System.Windows.Forms.Timer refreshTimer;
        private readonly ContextMenuStrip contextMenu;
        private readonly ToolStripMenuItem pinItem;
        private readonly ToolTip optimizationTip;
        private string currentTooltip = String.Empty;
        private AppLanguage language;
        private long previousReceived;
        private long previousSent;
        private string previousInterface;
        private DateTime previousTrafficTime;
        private bool hasTrafficBaseline;
        private bool batteryAvailable;
        private int trafficSampleInProgress;

        [StructLayout(LayoutKind.Sequential)]
        private struct SystemPowerStatus
        {
            internal byte AcLineStatus;
            internal byte BatteryFlag;
            internal byte BatteryLifePercent;
            internal byte Reserved;
            internal uint BatteryLifeTime;
            internal uint BatteryFullLifeTime;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

        internal PerformanceWidgetForm(SystemHealthPage systemPage, MemoryManagementPage memoryPage, AppLanguage language)
        {
            this.systemPage = systemPage;
            this.memoryPage = memoryPage;
            this.language = language;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(CompactWidth, 58);
            MinimumSize = new Size(CompactWidthWithoutBattery, 58);
            MaximumSize = new Size(CompactWidth, 58);
            BackColor = Color.FromArgb(14, 15, 17);
            TopMost = true;

            surface = new CompactPerformanceWidgetSurface { Dock = DockStyle.Fill };
            Controls.Add(surface);
            contextMenu = new ContextMenuStrip
            {
                Renderer = new PearlWidgetMenuRenderer(),
                BackColor = Color.FromArgb(255, 13, 18, 27),
                ForeColor = Color.FromArgb(248, 249, 250),
                Font = new Font("Segoe UI", 9F),
                Padding = new Padding(4),
                ShowImageMargin = false,
                ShowCheckMargin = true,
                AutoClose = true
            };
            pinItem = new ToolStripMenuItem();
            pinItem.Padding = new Padding(8, 6, 12, 6);
            pinItem.ForeColor = Color.FromArgb(248, 249, 250);
            optimizationTip = new ToolTip { ShowAlways = true, InitialDelay = 350, ReshowDelay = 100, AutoPopDelay = 7000 };
            pinItem.Click += delegate { TopMost = !TopMost; UpdatePinItem(); };
            ToolStripMenuItem closeItem = new ToolStripMenuItem(Localization.Get(language, "Close"));
            closeItem.Padding = new Padding(8, 6, 12, 6);
            closeItem.ForeColor = Color.FromArgb(248, 249, 250);
            closeItem.Click += delegate { Close(); };
            contextMenu.Items.Add(pinItem);
            contextMenu.Items.Add(new ToolStripSeparator());
            contextMenu.Items.Add(closeItem);
            contextMenu.Opening += delegate { UpdatePinItem(); closeItem.Text = Localization.Get(this.language, "Close"); };
            surface.ContextMenuStrip = contextMenu;
            surface.MouseDown += WidgetMouseDown;
            surface.MouseMove += delegate(object sender, MouseEventArgs e)
            {
                surface.SetCloseHover(surface.IsCloseButton(e.Location));
                surface.SetOptimizeHover(surface.IsOptimizeButton(e.Location));
                UpdateHoverTooltip(e.Location);
            };
            surface.MouseLeave += delegate
            {
                surface.SetCloseHover(false);
                surface.SetOptimizeHover(false);
                UpdateHoverTooltip(new Point(-1, -1));
            };
            MouseDown += WidgetMouseDown;
            SizeChanged += delegate { UpdatePillRegion(); };

            systemPage.UsageUpdated += SystemUsageUpdated;
            refreshTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            refreshTimer.Tick += delegate { RefreshValues(); };
            FormClosed += delegate
            {
                refreshTimer.Stop();
                refreshTimer.Dispose();
                contextMenu.Dispose();
                optimizationTip.Dispose();
                systemPage.UsageUpdated -= SystemUsageUpdated;
            };
            RefreshValues();
            SetGameBoosterActive(systemPage.GameBoosterActive);
            UpdatePinItem();
            UpdatePillRegion();
            refreshTimer.Start();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        internal AppLanguage Language
        {
            get { return language; }
            set
            {
                language = value;
                UpdatePinItem();
                SetGameBoosterActive(surface.GameBoosterActive);
            }
        }

        internal void SetGameBoosterActive(bool active)
        {
            surface.SetGameBoosterActive(active);
            surface.AccessibleName = Localization.Get(language, "PerformanceWidgetTitle");
            surface.AccessibleDescription = GameBoosterStatusText();
            if (surface.IsHandleCreated)
                UpdateHoverTooltip(surface.PointToClient(Cursor.Position));
        }

        private string GameBoosterStatusText()
        {
            return Localization.Get(language, surface.GameBoosterActive ? "WidgetGameBoosterActive" : "WidgetGameBoosterInactive");
        }

        private void UpdateHoverTooltip(Point location)
        {
            string text = String.Empty;
            if (surface.GameBoosterIndicatorBounds().Contains(location))
                text = GameBoosterStatusText();
            else if (surface.IsOptimizeButton(location))
                text = Localization.Pair(language, "Optimize now", "Optimizează acum");
            if (String.Equals(currentTooltip, text, StringComparison.Ordinal)) return;
            currentTooltip = text;
            optimizationTip.SetToolTip(surface, text);
        }

        private void WidgetMouseDown(object sender, MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            Point location = sender == surface ? e.Location : surface.PointToClient(Cursor.Position);
            if (surface.IsCloseButton(location))
            {
                Close();
                return;
            }
            if (surface.IsOptimizeButton(location))
            {
                string result = memoryPage == null ? Localization.Pair(language, "Optimize now", "Optimizează acum") : memoryPage.OptimizeFromWidget();
                optimizationTip.Show(result, surface, location.X, Math.Max(0, location.Y - 34), 6000);
                return;
            }
            GlassWindowEffects.BeginWindowDrag(this);
        }

        private void UpdatePinItem()
        {
            pinItem.Text = Localization.Get(language, TopMost ? "PerformanceWidgetPinned" : "PerformanceWidgetPin");
            pinItem.Checked = TopMost;
        }

        private void SystemUsageUpdated(double? cpu, double? gpu)
        {
            if (IsDisposed || surface.IsDisposed) return;
            surface.SetUsage(cpu, gpu);
        }

        private void RefreshValues()
        {
            if (IsDisposed || surface.IsDisposed) return;
            surface.SetUsage(systemPage.CurrentCpuUsage, systemPage.CurrentGpuUsage);
            surface.SetMemory(memoryPage == null ? null : memoryPage.CurrentUsagePercent);
            RefreshTraffic();
            RefreshBattery();
        }

        private void RefreshTraffic()
        {
            if (System.Threading.Interlocked.Exchange(ref trafficSampleInProgress, 1) != 0) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                long received, sent;
                string interfaceId;
                bool available = NetworkProbe.TryGetPrimaryTrafficCounters(out received, out sent, out interfaceId);
                DateTime now = DateTime.UtcNow;
                try
                {
                    if (IsDisposed || !IsHandleCreated) return;
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (IsDisposed || surface.IsDisposed) return;
                        UpdateTrafficValues(available, received, sent, interfaceId, now);
                    });
                }
                catch { }
                finally { System.Threading.Interlocked.Exchange(ref trafficSampleInProgress, 0); }
            });
        }

        private void UpdateTrafficValues(bool available, long received, long sent, string interfaceId, DateTime now)
        {
            if (!available)
            {
                hasTrafficBaseline = false;
                surface.SetRates("—", "—");
                return;
            }
            if (hasTrafficBaseline && String.Equals(interfaceId, previousInterface, StringComparison.Ordinal) && received >= previousReceived && sent >= previousSent)
            {
                double seconds = Math.Max(0.1, (now - previousTrafficTime).TotalSeconds);
                surface.SetRates(PerformanceWidgetFormatting.FormatRate((received - previousReceived) / seconds), PerformanceWidgetFormatting.FormatRate((sent - previousSent) / seconds));
            }
            else surface.SetRates("—", "—");
            previousReceived = received;
            previousSent = sent;
            previousInterface = interfaceId;
            previousTrafficTime = now;
            hasTrafficBaseline = true;
        }

        private void RefreshBattery()
        {
            SystemPowerStatus status;
            int? percent = null;
            bool available = false;
            try
            {
                if (GetSystemPowerStatus(out status) && status.BatteryFlag != 128 && status.BatteryLifePercent != 255 && status.BatteryLifePercent <= 100)
                {
                    available = true;
                    percent = status.BatteryLifePercent;
                }
            }
            catch { }
            if (available != batteryAvailable || Width != (available ? CompactWidth : CompactWidthWithoutBattery))
            {
                batteryAvailable = available;
                Width = batteryAvailable ? CompactWidth : CompactWidthWithoutBattery;
                Rectangle work = Screen.FromControl(this).WorkingArea;
                Left = Math.Max(work.Left + 8, Math.Min(Left, work.Right - Width - 8));
            }
            surface.SetBattery(percent);
        }

        private void UpdatePillRegion()
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            try
            {
                int diameter = ClientSize.Height;
                using (System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    path.AddArc(0, 0, diameter, diameter, 90, 180);
                    path.AddArc(ClientSize.Width - diameter, 0, diameter, diameter, 270, 180);
                    path.CloseFigure();
                    Region old = Region;
                    Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch { }
        }
    }

    internal sealed class CompactPerformanceWidgetSurface : Control
    {
        internal const int CloseButtonWidth = 24;
        internal const int OptimizeButtonWidth = 78;
        internal const int GameBoosterIndicatorWidth = 34;
        private double? cpu, gpu;
        private int? ram, battery;
        private string download = "—", upload = "—";
        private bool closeHover;
        private bool optimizeHover;
        internal bool GameBoosterActive { get; private set; }

        internal CompactPerformanceWidgetSurface()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(14, 15, 17);
        }

        internal void SetUsage(double? cpuUsage, double? gpuUsage) { cpu = cpuUsage; gpu = gpuUsage; Invalidate(); }
        internal void SetMemory(int? percent) { ram = percent; Invalidate(); }
        internal void SetRates(string down, string up) { download = down ?? "—"; upload = up ?? "—"; Invalidate(); }
        internal void SetBattery(int? percent) { battery = percent; Invalidate(); }
        internal void SetGameBoosterActive(bool active)
        {
            if (GameBoosterActive == active) return;
            GameBoosterActive = active;
            Invalidate(GameBoosterIndicatorBounds());
        }
        internal bool IsCloseButton(Point point) { return new Rectangle(Math.Max(0, Width - CloseButtonWidth), 0, Math.Min(CloseButtonWidth, Width), Height).Contains(point); }
        internal bool IsOptimizeButton(Point point) { return OptimizeButtonBounds().Contains(point); }
        internal void SetCloseHover(bool value) { if (closeHover != value) { closeHover = value; Invalidate(); Cursor = value ? Cursors.Hand : Cursors.Default; } }
        internal void SetOptimizeHover(bool value) { if (optimizeHover != value) { optimizeHover = value; Invalidate(); if (value) Cursor = Cursors.Hand; else if (!closeHover) Cursor = Cursors.Default; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Rectangle bounds = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            using (System.Drawing.Drawing2D.GraphicsPath pill = Rounded(bounds, bounds.Height / 2))
            using (System.Drawing.Drawing2D.LinearGradientBrush fill = new System.Drawing.Drawing2D.LinearGradientBrush(bounds, Color.FromArgb(245, 24, 26, 29), Color.FromArgb(252, 5, 6, 8), 90F))
            using (Pen edge = new Pen(Color.FromArgb(180, 86, 91, 98)))
            using (Pen shine = new Pen(Color.FromArgb(42, 255, 255, 255)))
            {
                g.FillPath(fill, pill);
                g.DrawPath(edge, pill);
                g.DrawLine(shine, bounds.Left + bounds.Height / 2, bounds.Top + 1, bounds.Right - bounds.Height / 2, bounds.Top + 1);
            }

            using (Font heading = new Font("Segoe UI", 7.1F, FontStyle.Regular))
            using (Font valueFont = new Font("Segoe UI Semibold", 8.2F, FontStyle.Bold))
            using (Font arrowFont = new Font("Segoe UI Semibold", 10F, FontStyle.Bold))
            using (SolidBrush headingBrush = new SolidBrush(Color.FromArgb(201, 211, 219)))
            using (SolidBrush valueBrush = new SolidBrush(Color.FromArgb(247, 248, 250)))
            using (SolidBrush downBrush = new SolidBrush(Color.FromArgb(126, 181, 255)))
            using (SolidBrush upBrush = new SolidBrush(Color.FromArgb(109, 224, 194)))
            using (Pen divider = new Pen(Color.FromArgb(65, 165, 174, 184)))
            {
                int x = 7;
                DrawMetric(g, ref x, 40, "CPU", PerformanceWidgetFormatting.FormatPercent(cpu), heading, valueFont, headingBrush, valueBrush, divider);
                DrawMetric(g, ref x, 40, "GPU", PerformanceWidgetFormatting.FormatPercent(gpu), heading, valueFont, headingBrush, valueBrush, divider);
                DrawMetric(g, ref x, 40, "RAM", ram.HasValue ? PerformanceWidgetFormatting.FormatPercent(ram.Value) : "—", heading, valueFont, headingBrush, valueBrush, divider);
                DrawRate(g, ref x, 55, "↓", download, arrowFont, valueFont, downBrush, divider);
                DrawRate(g, ref x, 55, "↑", upload, arrowFont, valueFont, upBrush, divider);
                if (battery.HasValue) DrawBattery(g, x, battery.Value, heading, valueFont, headingBrush, valueBrush);
            }
            DrawGameBoosterIndicator(g);
            DrawOptimizeButton(g);
            DrawCloseButton(g);
        }

        private Rectangle OptimizeButtonBounds()
        {
            return new Rectangle(Math.Max(0, Width - CloseButtonWidth - OptimizeButtonWidth - 8), 14, OptimizeButtonWidth, Math.Max(24, Height - 28));
        }

        internal Rectangle GameBoosterIndicatorBounds()
        {
            return new Rectangle(Math.Max(0, OptimizeButtonBounds().Left - GameBoosterIndicatorWidth), 0,
                GameBoosterIndicatorWidth, Height);
        }

        private void DrawGameBoosterIndicator(Graphics g)
        {
            Rectangle slot = GameBoosterIndicatorBounds();
            int x = slot.Left + slot.Width / 2;
            int y = slot.Top + slot.Height / 2;
            Color accent = GameBoosterActive ? Color.FromArgb(106, 239, 157) : Color.FromArgb(151, 168, 189);
            var badge = new Rectangle(x - 12, y - 12, 24, 24);
            using (var fill = new SolidBrush(Color.FromArgb(GameBoosterActive ? 37 : 19, accent)))
            using (var border = new Pen(Color.FromArgb(GameBoosterActive ? 150 : 78, accent)))
            using (var ink = new Pen(accent, 1.4F) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var dots = new SolidBrush(accent))
            using (var controller = new GraphicsPath())
            {
                g.FillEllipse(fill, badge);
                g.DrawEllipse(border, badge);
                controller.StartFigure();
                controller.AddBezier(x - 4, y - 5, x - 7, y - 5, x - 7, y - 2, x - 8, y + 2);
                controller.AddBezier(x - 8, y + 2, x - 9, y + 6, x - 6, y + 6, x - 3, y + 3);
                controller.AddLine(x - 3, y + 3, x + 3, y + 3);
                controller.AddBezier(x + 3, y + 3, x + 6, y + 6, x + 9, y + 6, x + 8, y + 2);
                controller.AddBezier(x + 8, y + 2, x + 7, y - 2, x + 7, y - 5, x + 4, y - 5);
                controller.CloseFigure();
                g.DrawPath(ink, controller);
                g.DrawLine(ink, x - 6, y - 1, x - 2, y - 1);
                g.DrawLine(ink, x - 4, y - 3, x - 4, y + 1);
                g.FillEllipse(dots, x + 2, y - 2, 2, 2);
                g.FillEllipse(dots, x + 5, y - 0.5F, 2, 2);
            }
        }


        private void DrawOptimizeButton(Graphics g)
        {
            Rectangle bounds = OptimizeButtonBounds();
            using (System.Drawing.Drawing2D.GraphicsPath path = Rounded(bounds, Math.Max(8, bounds.Height / 2)))
            using (System.Drawing.Drawing2D.LinearGradientBrush fill = new System.Drawing.Drawing2D.LinearGradientBrush(bounds,
                optimizeHover ? Color.FromArgb(230, 92, 207, 204) : Color.FromArgb(226, 43, 151, 155),
                optimizeHover ? Color.FromArgb(245, 37, 145, 149) : Color.FromArgb(242, 25, 82, 93), 90F))
            using (Pen edge = new Pen(optimizeHover ? Color.FromArgb(230, 127, 245, 220) : Color.FromArgb(170, 105, 220, 207), 1F))
            using (SolidBrush label = new SolidBrush(Color.FromArgb(255, 239, 251, 249)))
            using (Pen bolt = new Pen(Color.FromArgb(255, 225, 255, 247), 1.6F))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
                float x = bounds.Left + 10, y = bounds.Top + 7;
                PointF[] points = new[] { new PointF(x + 5, y), new PointF(x + 1, y + 7), new PointF(x + 5, y + 7), new PointF(x + 3, y + 14), new PointF(x + 10, y + 5), new PointF(x + 6, y + 5) };
                g.DrawLines(bolt, points);
                TextRenderer.DrawText(g, "RAM+", SystemFonts.MessageBoxFont, new Rectangle(bounds.Left + 22, bounds.Top + 2, bounds.Width - 26, bounds.Height - 4), label.Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }

        private void DrawCloseButton(Graphics g)
        {
            int centerX = Width - (CloseButtonWidth / 2) - 1;
            int centerY = Height / 2;
            Rectangle bounds = new Rectangle(centerX - 7, centerY - 7, 14, 14);
            using (SolidBrush fill = new SolidBrush(closeHover ? Color.FromArgb(110, 255, 104, 120) : Color.FromArgb(24, 220, 226, 234)))
            using (Pen outline = new Pen(closeHover ? Color.FromArgb(210, 255, 129, 145) : Color.FromArgb(92, 207, 216, 226)))
            using (Pen cross = new Pen(closeHover ? Color.FromArgb(255, 255, 191, 197) : Color.FromArgb(205, 217, 224, 232), 1.4F))
            {
                g.FillEllipse(fill, bounds);
                g.DrawEllipse(outline, bounds);
                g.DrawLine(cross, centerX - 2, centerY - 2, centerX + 2, centerY + 2);
                g.DrawLine(cross, centerX + 2, centerY - 2, centerX - 2, centerY + 2);
            }
        }

        private void DrawMetric(Graphics g, ref int x, int width, string label, string value, Font heading, Font valueFont, Brush headingBrush, Brush valueBrush, Pen divider)
        {
            TextRenderer.DrawText(g, label, heading, new Rectangle(x + 2, 8, width - 4, 14), ((SolidBrush)headingBrush).Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, value, valueFont, new Rectangle(x + 2, 28, width - 4, 17), ((SolidBrush)valueBrush).Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            x += width + 3;
            g.DrawLine(divider, x - 2, 15, x - 2, Height - 15);
        }

        private void DrawRate(Graphics g, ref int x, int width, string arrow, string value, Font arrowFont, Font valueFont, Brush accent, Pen divider)
        {
            TextRenderer.DrawText(g, arrow, arrowFont, new Rectangle(x + 1, 6, width - 2, 18), ((SolidBrush)accent).Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, value, valueFont, new Rectangle(x + 1, 29, width - 2, 17), Color.FromArgb(247, 248, 250), TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            x += width + 3;
            g.DrawLine(divider, x - 2, 15, x - 2, Height - 15);
        }

        private void DrawBattery(Graphics g, int x, int percent, Font heading, Font valueFont, Brush headingBrush, Brush valueBrush)
        {
            int columnWidth = Math.Max(0, GameBoosterIndicatorBounds().Left - x - 4);
            int contentWidth = 41;
            int contentLeft = x + Math.Max(0, (columnWidth - contentWidth) / 2);
            TextRenderer.DrawText(g, "BAT", heading, new Rectangle(x, 8, columnWidth, 14), ((SolidBrush)headingBrush).Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            Rectangle body = new Rectangle(contentLeft, 31, 12, 9);
            using (Pen outline = new Pen(Color.FromArgb(210, 216, 222), 1F))
            using (SolidBrush fill = new SolidBrush(percent <= 15 ? Color.FromArgb(255, 111, 121) : Color.FromArgb(107, 218, 183)))
            using (SolidBrush terminal = new SolidBrush(Color.FromArgb(210, 216, 222)))
            {
                g.DrawRectangle(outline, body);
                g.FillRectangle(fill, body.X + 2, body.Y + 2, Math.Max(1, (body.Width - 4) * Math.Max(0, Math.Min(100, percent)) / 100), body.Height - 4);
                g.FillRectangle(terminal, body.Right + 1, body.Y + 2, 2, body.Height - 4);
            }
            TextRenderer.DrawText(g, percent.ToString(CultureInfo.CurrentCulture) + "%", valueFont, new Rectangle(contentLeft + 15, 29, 26, 17), ((SolidBrush)valueBrush).Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        private static System.Drawing.Drawing2D.GraphicsPath Rounded(Rectangle rectangle, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int diameter = Math.Max(1, Math.Min(radius * 2, Math.Min(rectangle.Width, rectangle.Height)));
            path.AddArc(rectangle.Left, rectangle.Top, diameter, diameter, 180, 90);
            path.AddArc(rectangle.Right - diameter, rectangle.Top, diameter, diameter, 270, 90);
            path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rectangle.Left, rectangle.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
