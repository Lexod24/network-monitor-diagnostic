using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal static class HardwareAlertPolicy
    {
        internal static int TemperatureSeverity(double? celsius, double warning, double critical)
        {
            if (!celsius.HasValue || Double.IsNaN(celsius.Value) || Double.IsInfinity(celsius.Value) || celsius.Value < -20 || celsius.Value > 150) return 0;
            return celsius.Value >= critical ? 2 : celsius.Value >= warning ? 1 : 0;
        }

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

    internal sealed class SystemHealthPage : Panel
    {
        private readonly Label cpuValue, gpuValue, cpuTempValue, gpuTempValue, configValue, statusValue;
        private readonly Label titleLabel, subtitleLabel, diskHeading, configHeading, cpuHeading, gpuHeading, cpuTempCaption, gpuTempCaption;
        private readonly HardwareUsageBar cpuUsageBar, gpuUsageBar;
        private readonly DriveOverviewPanel diskValue;
        private readonly GlassButton sensorHelperButton;
        private readonly MemoryAdminHelperClient sensorHelper = new MemoryAdminHelperClient();
        private readonly List<Control> metricCards = new List<Control>();
        private readonly Control diskSurface, configSurface;
        private readonly NotifyIcon notifications;
        private readonly System.Windows.Forms.Timer refreshTimer;
        private readonly Dictionary<string, int> alertLevels = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, DateTime> alertTimes = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
        private AppLanguage language = AppLanguage.English;
        private int refreshInProgress;
        private bool sensorStartAttempted;
        private bool sensorStartFailed;

        internal SystemHealthPage()
        {
            Dock = DockStyle.Fill; AutoScroll = true; BackColor = Color.FromArgb(12, 15, 18);
            titleLabel = new Label { Location = new Point(24, 20), Size = new Size(600, 34), Font = new Font("Segoe UI Semibold", 20F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, Text = "System health" };
            subtitleLabel = new Label { Location = new Point(26, 58), Size = new Size(900, 30), Font = new Font("Segoe UI", 9F), ForeColor = LiquidGlassTheme.MutedText, Text = "Hardware telemetry and proactive alerts" };
            Controls.Add(titleLabel); Controls.Add(subtitleLabel);

            metricCards.Add(MakeCard("PROCESSOR", Color.FromArgb(103, 226, 199), out cpuHeading, out cpuValue, out cpuTempCaption, out cpuTempValue, out cpuUsageBar));
            metricCards.Add(MakeCard("GRAPHICS", Color.FromArgb(131, 190, 245), out gpuHeading, out gpuValue, out gpuTempCaption, out gpuTempValue, out gpuUsageBar));
            diskHeading = MakeHeading("Storage");
            diskValue = MakeDriveSurface(out diskSurface);
            configHeading = MakeHeading("Computer configuration");
            configValue = MakeSurface(out configSurface);
            statusValue = new Label { ForeColor = Color.FromArgb(158, 171, 170), Font = new Font("Segoe UI", 8.5F), AutoEllipsis = true };
            sensorHelperButton = new GlassButton { Size = new Size(150, 30), BackColor = Color.FromArgb(30, 38, 40), ForeColor = Color.FromArgb(228, 237, 233), Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), Cursor = Cursors.Hand, Visible = false };
            sensorHelperButton.Click += StartSensorHelper;
            Controls.Add(sensorHelperButton);
            Controls.Add(diskHeading); Controls.Add(configHeading); Controls.Add(statusValue);
            Controls.Add(diskSurface); Controls.Add(configSurface);
            AutoScrollMinSize = new Size(0, 760);

            Icon icon = null;
            try { icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            notifications = new NotifyIcon { Icon = icon ?? SystemIcons.Application, Visible = true, Text = "Network & System Monitor" };
            refreshTimer = new System.Windows.Forms.Timer { Interval = 5000 };
            refreshTimer.Tick += delegate { RefreshHardware(); };
            ClientSizeChanged += delegate { ArrangeLayout(); };
            VisibleChanged += delegate
            {
                if (Visible && !sensorStartAttempted && !IsDisposed)
                    BeginInvoke(new MethodInvoker(delegate { if (Visible && !sensorStartAttempted && !IsDisposed) StartSensorHelper(null, EventArgs.Empty); }));
            };
            Disposed += delegate { refreshTimer.Stop(); refreshTimer.Dispose(); notifications.Visible = false; notifications.Dispose(); if (icon != null) icon.Dispose(); sensorHelper.Dispose(); };
            RefreshLanguage();
            ArrangeLayout();
            RefreshHardware();
            refreshTimer.Start();
        }

        internal AppLanguage Language { get { return language; } set { language = value; RefreshLanguage(); RefreshHardware(); } }

        private Control MakeCard(string caption, Color accent, out Label heading, out Label usage, out Label temperatureCaption, out Label temperature, out HardwareUsageBar usageBar)
        {
            SoftSurfacePanel card = new SoftSurfacePanel { CornerRadius = 17, BorderColor = Color.FromArgb(61, 72, 75), FillTopColor = Color.FromArgb(255, 31, 39, 42), FillBottomColor = Color.FromArgb(255, 21, 27, 30), HighlightColor = Color.FromArgb(70, accent.R, accent.G, accent.B), Padding = new Padding(16) };
            heading = new Label { Text = caption, Location = new Point(18, 12), Size = new Size(280, 19), ForeColor = Color.FromArgb(167, 180, 177), Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), AutoEllipsis = true };
            usage = new Label { Text = "—", Location = new Point(18, 34), Size = new Size(190, 49), ForeColor = Color.FromArgb(242, 246, 244), Font = new Font("Segoe UI Semibold", 25F, FontStyle.Bold), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
            temperatureCaption = new Label { Text = "TEMPERATURE", Location = new Point(18, 86), Size = new Size(110, 18), ForeColor = Color.FromArgb(153, 165, 165), Font = new Font("Segoe UI", 8F), AutoEllipsis = true };
            temperature = new Label { Text = "—", Location = new Point(128, 83), Size = new Size(200, 22), ForeColor = accent, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), AutoEllipsis = true };
            usageBar = new HardwareUsageBar(accent) { Location = new Point(18, 113), Size = new Size(300, 9), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
            card.Controls.Add(heading); card.Controls.Add(usage); card.Controls.Add(temperatureCaption); card.Controls.Add(temperature); card.Controls.Add(usageBar); Controls.Add(card);
            return card;
        }

        private Label MakeHeading(string text)
        {
            Label label = new Label { Size = new Size(500, 26), Text = text, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold) };
            return label;
        }

        private Label MakeSurface(out Control surfaceControl)
        {
            SoftSurfacePanel surface = new SoftSurfacePanel { CornerRadius = 16, BorderColor = Color.FromArgb(61, 72, 75), FillTopColor = Color.FromArgb(255, 27, 34, 37), FillBottomColor = Color.FromArgb(255, 19, 24, 27), HighlightColor = Color.FromArgb(45, 193, 221, 208), Padding = new Padding(16) };
            Label label = new Label { Dock = DockStyle.Fill, ForeColor = Color.FromArgb(215, 224, 222), Font = new Font("Segoe UI", 9F), AutoEllipsis = false };
            surface.Controls.Add(label); surfaceControl = surface; return label;
        }

        private DriveOverviewPanel MakeDriveSurface(out Control surfaceControl)
        {
            SoftSurfacePanel surface = new SoftSurfacePanel { CornerRadius = 16, BorderColor = Color.FromArgb(61, 72, 75), FillTopColor = Color.FromArgb(255, 27, 34, 37), FillBottomColor = Color.FromArgb(255, 19, 24, 27), HighlightColor = Color.FromArgb(45, 193, 221, 208), Padding = new Padding(10) };
            DriveOverviewPanel panel = new DriveOverviewPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            surface.Controls.Add(panel); surfaceControl = surface; return panel;
        }

        private void ArrangeLayout()
        {
            int width = Math.Max(360, ClientSize.Width - 48 - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));
            int cardWidth = Math.Max(150, (width - 12) / 2);
            bool stacked = width < 620;
            const int cardHeight = 138;
            const int cardsY = 91;
            for (int i = 0; i < metricCards.Count; i++)
            {
                int row = stacked ? i : 0;
                int column = stacked ? 0 : i;
                metricCards[i].Location = new Point(24 + column * (cardWidth + 12), cardsY + row * (cardHeight + 12));
                metricCards[i].Size = new Size(stacked ? width : cardWidth, cardHeight);
                foreach (Control child in metricCards[i].Controls)
                {
                    child.Width = Math.Max(100, metricCards[i].ClientSize.Width - 36);
                    if (child is HardwareUsageBar) child.Location = new Point(18, cardHeight - 23);
                }
            }
            sensorHelperButton.Location = new Point(Math.Max(24, ClientSize.Width - sensorHelperButton.Width - 28), 49);
            int storageY = cardsY + (stacked ? 2 * cardHeight + 12 : cardHeight) + 22;
            diskHeading.Location = new Point(24, storageY);
            diskSurface.Location = new Point(24, storageY + 31);
            int driveCount = Math.Max(1, diskValue.DriveCount);
            int driveHeight = Math.Min(190, Math.Max(88, 23 + driveCount * 52));
            diskSurface.Size = new Size(width, driveHeight);
            int configY = storageY + 31 + driveHeight + 18;
            configHeading.Location = new Point(24, configY);
            configSurface.Location = new Point(24, configY + 31); configSurface.Size = new Size(width, 138);
            statusValue.Location = new Point(26, configY + 178); statusValue.Size = new Size(width - 4, 35);
            AutoScrollMinSize = new Size(0, configY + 218);
        }

        private void RefreshLanguage()
        {
            bool ro = language == AppLanguage.Romanian;
            titleLabel.Text = ro ? "Sănătatea sistemului" : "System health";
            subtitleLabel.Text = ro ? "Utilizare, temperaturi și spațiu de stocare, actualizate automat" : "Usage, temperatures and storage, refreshed automatically";
            cpuHeading.Text = ro ? "PROCESOR" : "PROCESSOR";
            gpuHeading.Text = ro ? "GRAFICĂ" : "GRAPHICS";
            cpuTempCaption.Text = ro ? "TEMPERATURĂ CPU" : "CPU TEMPERATURE";
            gpuTempCaption.Text = ro ? "TEMPERATURĂ GPU" : "GPU TEMPERATURE";
            diskHeading.Text = ro ? "Stocare" : "Storage";
            configHeading.Text = ro ? "Configurația calculatorului" : "Computer configuration";
            sensorHelperButton.Text = ro ? "Reîncearcă senzorii" : "Retry sensor access";
            sensorHelperButton.Enabled = !sensorHelper.IsConnected;
            sensorHelperButton.Visible = sensorStartFailed && !sensorHelper.IsConnected;
            diskValue.Language = language;
        }

        private void StartSensorHelper(object sender, EventArgs e)
        {
            if (sensorHelper.IsConnected) return;
            sensorStartAttempted = true;
            sensorStartFailed = false;
            sensorHelperButton.Visible = false;
            sensorHelperButton.Enabled = false;
            statusValue.Text = language == AppLanguage.Romanian
                ? "Conectez automat senzorii hardware. Windows poate cere confirmarea UAC..."
                : "Connecting to hardware sensors automatically. Windows may request UAC approval...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                Exception failure = null;
                try { sensorHelper.Start(); }
                catch (Exception ex) { failure = ex; sensorHelper.Dispose(); }
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke(new MethodInvoker(delegate
                {
                    if (failure != null)
                    {
                        sensorHelperButton.Enabled = true;
                        sensorStartFailed = true;
                        sensorHelperButton.Visible = true;
                        Win32Exception win32 = failure as Win32Exception;
                        statusValue.Text = win32 != null && win32.NativeErrorCode == 1223
                            ? (language == AppLanguage.Romanian ? "Confirmarea UAC a fost anulată. Apasă «Reîncearcă senzorii» pentru conectare." : "UAC was cancelled. Select “Retry sensor access” to reconnect.")
                            : (language == AppLanguage.Romanian ? "Citirea senzorilor nu a pornit: " : "Sensor access did not start: ") + failure.Message;
                        return;
                    }
                    RefreshLanguage();
                    statusValue.Text = language == AppLanguage.Romanian
                        ? "Senzorii se actualizează automat la fiecare 5 secunde cât timp aplicația este deschisă."
                        : "Sensors refresh automatically every 5 seconds while this app is open.";
                    RefreshHardware();
                }));
            });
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
                    TemperatureSnapshot temperatures = ReadTemperatures();
                    double? cpuTemp = temperatures.Cpu, gpuTemp = temperatures.Gpu;
                    List<HardwareAlert> diskAlerts = new List<HardwareAlert>();
                    List<DriveMetric> drives = BuildDriveSummary(requestedLanguage, diskAlerts);
                    string config = BuildConfiguration(requestedLanguage);
                    if (!IsDisposed && IsHandleCreated) BeginInvoke(new MethodInvoker(delegate
                    {
                        cpuValue.Text = FormatPercent(cpu); gpuValue.Text = FormatPercent(gpu);
                        cpuUsageBar.SetValue(cpu);
                        gpuUsageBar.SetValue(gpu);
                        cpuTempValue.Text = FormatTemperature(cpuTemp); gpuTempValue.Text = FormatTemperature(gpuTemp);
                        int previousDriveCount = diskValue.DriveCount;
                        diskValue.SetDrives(drives, language);
                        configValue.Text = config;
                        if (previousDriveCount != diskValue.DriveCount) ArrangeLayout();
                        string sensorNote = temperatures.Cpu.HasValue || temperatures.Gpu.HasValue
                            ? (language == AppLanguage.Romanian ? "Temperaturile se citesc automat prin senzorii hardware." : "Temperatures are read automatically from hardware sensors.")
                            : (language == AppLanguage.Romanian ? "Senzorii hardware nu au returnat încă temperaturi." : "Hardware sensors have not returned temperatures yet.");
                        if (!sensorStartAttempted) sensorNote = language == AppLanguage.Romanian ? "Senzorii se conectează automat la deschiderea acestei pagini." : "Sensors connect automatically when this page opens.";
                        else if (sensorStartFailed) sensorNote = language == AppLanguage.Romanian ? "Citirea automată nu a pornit; verifică mesajul UAC sau reîncearcă." : "Automatic sensor access did not start; check the UAC prompt or retry.";
                        statusValue.Text = (language == AppLanguage.Romanian ? "Actualizat " : "Updated ") + DateTime.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture) + " · " + sensorNote;
                        CheckTemperatureAlert("CPU", cpuTemp, 90, 100);
                        CheckTemperatureAlert("GPU", gpuTemp, 85, 95);
                        foreach (HardwareAlert alert in diskAlerts) CheckAlert(alert.Key, alert.Severity, alert.Message);
                        Interlocked.Exchange(ref refreshInProgress, 0);
                    }));
                    else Interlocked.Exchange(ref refreshInProgress, 0);
                }
                catch (Exception ex)
                {
                    if (!IsDisposed && IsHandleCreated) BeginInvoke(new MethodInvoker(delegate
                    {
                        statusValue.Text = (language == AppLanguage.Romanian ? "Citirea unor date hardware a eșuat: " : "Some hardware readings failed: ") + ex.Message;
                        Interlocked.Exchange(ref refreshInProgress, 0);
                    }));
                    else Interlocked.Exchange(ref refreshInProgress, 0);
                }
            });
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
                double total = 0; bool found = false;
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine"))
                    foreach (ManagementObject item in searcher.Get()) { total += Convert.ToDouble(item["UtilizationPercentage"], CultureInfo.InvariantCulture); found = true; }
                return found ? (double?)Math.Min(100.0, total) : null;
            }
            catch { return null; }
        }

        // The elevated helper reads chip and graphics sensors through LibreHardwareMonitor.
        private TemperatureSnapshot ReadTemperatures()
        {
            TemperatureSnapshot result = new TemperatureSnapshot();
            if (sensorHelper.IsConnected)
            {
                try
                {
                    HardwareTemperatureResult elevated = sensorHelper.ReadTemperatures();
                    result.Cpu = elevated == null ? null : elevated.CpuCelsius;
                    result.Gpu = elevated == null ? null : elevated.GpuCelsius;
                    result.Status = result.Cpu.HasValue || result.Gpu.HasValue ? "available" : "missing";
                    return result;
                }
                catch { result.Status = "missing"; return result; }
            }
            bool recognized = false;
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("root\\wmi", "SELECT CurrentTemperature, InstanceName FROM MSAcpi_ThermalZoneTemperature"))
                    foreach (ManagementObject item in searcher.Get())
                    {
                        string name = Convert.ToString(item["InstanceName"], CultureInfo.InvariantCulture) ?? String.Empty;
                        string component = name.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) >= 0 ? "CPU" : name.IndexOf("GPU", StringComparison.OrdinalIgnoreCase) >= 0 ? "GPU" : null;
                        if (component == null) continue;
                        double kelvinTenths = Convert.ToDouble(item["CurrentTemperature"], CultureInfo.InvariantCulture);
                        double celsius = (kelvinTenths / 10.0) - 273.15;
                        if (celsius < -20 || celsius > 150) continue;
                        recognized = true;
                        if (component == "CPU" && !result.Cpu.HasValue) result.Cpu = celsius;
                        if (component == "GPU" && !result.Gpu.HasValue) result.Gpu = celsius;
                    }
            }
            catch (Exception ex)
            {
                result.Status = ex.Message.IndexOf("denied", StringComparison.OrdinalIgnoreCase) >= 0 || ex.Message.IndexOf("refuzat", StringComparison.OrdinalIgnoreCase) >= 0 ? "denied" : "missing";
                return result;
            }
            result.Status = recognized ? "available" : "missing";
            return result;
        }

        private List<DriveMetric> BuildDriveSummary(AppLanguage currentLanguage, List<HardwareAlert> alerts)
        {
            List<DriveMetric> drives = new List<DriveMetric>();
            foreach (DriveInfo drive in DriveInfo.GetDrives().Where(delegate(DriveInfo d) { return d.IsReady && d.DriveType == DriveType.Fixed; }).OrderBy(delegate(DriveInfo d) { return d.Name; }))
            {
                long total = drive.TotalSize, free = drive.AvailableFreeSpace;
                bool system = String.Equals(Path.GetPathRoot(Environment.SystemDirectory), drive.Name, StringComparison.OrdinalIgnoreCase);
                int severity = HardwareAlertPolicy.DiskSeverity(free, total, system);
                alerts.Add(new HardwareAlert { Key = "disk:" + drive.Name, Severity = severity, Message = (currentLanguage == AppLanguage.Romanian ? "Spațiu redus pe " : "Low disk space on ") + drive.Name + ": " + FormatBytes(free) + (currentLanguage == AppLanguage.Romanian ? " liberi" : " free") });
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
            ramText = Int64.TryParse(memory, NumberStyles.Integer, CultureInfo.InvariantCulture, out ram) ? FormatBytes(ram) : (currentLanguage == AppLanguage.Romanian ? "indisponibilă" : "unavailable");
            return (currentLanguage == AppLanguage.Romanian ? "Procesor: " : "Processor: ") + EmptyFallback(cpu) + Environment.NewLine +
                (currentLanguage == AppLanguage.Romanian ? "Placă video: " : "Graphics: ") + EmptyFallback(gpu) + Environment.NewLine +
                (currentLanguage == AppLanguage.Romanian ? "Memorie RAM instalată: " : "Installed RAM: ") + ramText + Environment.NewLine +
                (currentLanguage == AppLanguage.Romanian ? "Sistem: " : "Operating system: ") + EmptyFallback(os) + Environment.NewLine +
                (currentLanguage == AppLanguage.Romanian ? "Placă de bază: " : "Baseboard: ") + EmptyFallback(board.Trim());
        }

        private static string FirstValue(string query, string property)
        {
            try { using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query)) foreach (ManagementObject item in searcher.Get()) return Convert.ToString(item[property], CultureInfo.InvariantCulture); }
            catch { }
            return null;
        }

        private void CheckTemperatureAlert(string component, double? value, double warning, double critical)
        {
            int severity = HardwareAlertPolicy.TemperatureSeverity(value, warning, critical);
            string message = severity == 2 ? component + (language == AppLanguage.Romanian ? " a depășit temperatura critică: " : " reached a critical temperature: ") + FormatTemperature(value)
                : component + (language == AppLanguage.Romanian ? " are temperatură ridicată: " : " temperature is high: ") + FormatTemperature(value);
            CheckAlert("temp:" + component, severity, message);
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
        private string FormatTemperature(double? value) { return value.HasValue ? value.Value.ToString("0.0", CultureInfo.CurrentCulture) + " °C" : (language == AppLanguage.Romanian ? "Indisponibilă" : "Unavailable"); }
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
                using (SolidBrush background = new SolidBrush(Color.FromArgb(255, 40, 48, 50)))
                    e.Graphics.FillPath(background, RoundedRectangle(track, track.Height / 2));
                if (value.HasValue && value.Value > 0)
                {
                    Rectangle fill = new Rectangle(0, 1, Math.Max(track.Height, (int)Math.Round(track.Width * value.Value / 100.0)), track.Height);
                    using (SolidBrush glow = new SolidBrush(Color.FromArgb(35, accent.R, accent.G, accent.B)))
                    using (SolidBrush brush = new SolidBrush(accent))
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
                bool ro = language == AppLanguage.Romanian;
                if (drives.Count == 0)
                {
                    TextRenderer.DrawText(e.Graphics, ro ? "Nu au fost găsite volume fixe disponibile." : "No fixed drives are available.", Font, ClientRectangle, Color.FromArgb(168, 180, 178), TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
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
                            using (SolidBrush fill = new SolidBrush(Color.FromArgb(255, 35, 54, 51)))
                            using (Pen edge = new Pen(Color.FromArgb(255, 79, 128, 113)))
                            using (System.Drawing.Drawing2D.GraphicsPath path = RoundedRectangle(badge, 7))
                            {
                                e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(edge, path);
                            }
                            TextRenderer.DrawText(e.Graphics, ro ? "WINDOWS" : "SYSTEM", badgeFont, badge, Color.FromArgb(173, 235, 213), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
                        }
                        double freePercent = drive.TotalBytes > 0 ? 100.0 * drive.FreeBytes / drive.TotalBytes : 0;
                        string detail = ro
                            ? FormatBytes(drive.FreeBytes) + " liberi din " + FormatBytes(drive.TotalBytes) + " · " + freePercent.ToString("0.#", CultureInfo.CurrentCulture) + "% liber"
                            : FormatBytes(drive.FreeBytes) + " free of " + FormatBytes(drive.TotalBytes) + " · " + freePercent.ToString("0.#", CultureInfo.CurrentCulture) + "% free";
                        TextRenderer.DrawText(e.Graphics, detail, detailFont, new Rectangle(142, top, Math.Max(80, ClientSize.Width - 155), 19), Color.FromArgb(184, 197, 194), TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                        Rectangle track = new Rectangle(8, top + 27, Math.Max(20, ClientSize.Width - 16), 9);
                        Color color = drive.Severity == 2 ? Color.FromArgb(255, 243, 119, 130) : drive.Severity == 1 ? Color.FromArgb(255, 245, 188, 104) : Color.FromArgb(255, 103, 226, 199);
                        using (SolidBrush back = new SolidBrush(Color.FromArgb(255, 42, 50, 52)))
                        using (System.Drawing.Drawing2D.GraphicsPath path = RoundedRectangle(track, 5)) e.Graphics.FillPath(back, path);
                        double used = drive.TotalBytes <= 0 ? 0 : 1.0 - Math.Max(0, Math.Min(1, (double)drive.FreeBytes / drive.TotalBytes));
                        if (used > 0)
                        {
                            Rectangle fill = new Rectangle(track.Left, track.Top, Math.Max(5, (int)Math.Round(track.Width * used)), track.Height);
                            using (SolidBrush brush = new SolidBrush(color))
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
        private sealed class TemperatureSnapshot { internal double? Cpu; internal double? Gpu; internal string Status; }
    }
}
