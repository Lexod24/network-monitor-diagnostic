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
        private readonly Label cpuValue, gpuValue, cpuTempValue, gpuTempValue, configValue, diskValue, statusValue;
        private readonly Label titleLabel, subtitleLabel, diskHeading, configHeading;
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

        internal SystemHealthPage()
        {
            Dock = DockStyle.Fill; AutoScroll = true; BackColor = LiquidGlassTheme.Window;
            titleLabel = new Label { Location = new Point(24, 20), Size = new Size(600, 34), Font = new Font("Segoe UI Semibold", 20F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, Text = "System health" };
            subtitleLabel = new Label { Location = new Point(26, 58), Size = new Size(900, 30), Font = new Font("Segoe UI", 9F), ForeColor = LiquidGlassTheme.MutedText, Text = "Hardware telemetry and proactive alerts" };
            Controls.Add(titleLabel); Controls.Add(subtitleLabel);

            cpuValue = MakeCard("CPU usage");
            gpuValue = MakeCard("GPU usage");
            cpuTempValue = MakeCard("CPU temperature");
            gpuTempValue = MakeCard("GPU temperature");
            diskHeading = MakeHeading("Storage");
            diskValue = MakeSurface(out diskSurface);
            configHeading = MakeHeading("Computer configuration");
            configValue = MakeSurface(out configSurface);
            statusValue = new Label { ForeColor = LiquidGlassTheme.MutedText, Font = new Font("Segoe UI", 8.5F), AutoEllipsis = true };
            sensorHelperButton = new GlassButton { Size = new Size(294, 34), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), Cursor = Cursors.Hand };
            sensorHelperButton.Click += StartSensorHelper;
            Controls.Add(sensorHelperButton);
            Controls.Add(diskHeading); Controls.Add(configHeading); Controls.Add(statusValue);
            Controls.Add(diskSurface); Controls.Add(configSurface);
            AutoScrollMinSize = new Size(0, 890);

            Icon icon = null;
            try { icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            notifications = new NotifyIcon { Icon = icon ?? SystemIcons.Application, Visible = true, Text = "Network & System Monitor" };
            refreshTimer = new System.Windows.Forms.Timer { Interval = 5000 };
            refreshTimer.Tick += delegate { RefreshHardware(); };
            ClientSizeChanged += delegate { ArrangeLayout(); };
            Disposed += delegate { refreshTimer.Stop(); refreshTimer.Dispose(); notifications.Visible = false; notifications.Dispose(); if (icon != null) icon.Dispose(); sensorHelper.Dispose(); };
            RefreshLanguage();
            ArrangeLayout();
            RefreshHardware();
            refreshTimer.Start();
        }

        internal AppLanguage Language { get { return language; } set { language = value; RefreshLanguage(); RefreshHardware(); } }

        private Label MakeCard(string caption)
        {
            SoftSurfacePanel card = new SoftSurfacePanel { CornerRadius = 16, BorderColor = LiquidGlassTheme.Stroke, Padding = new Padding(16) };
            Label name = new Label { Text = caption, Location = new Point(16, 14), Size = new Size(280, 24), ForeColor = LiquidGlassTheme.MutedText, Font = new Font("Segoe UI", 8.5F), AutoEllipsis = true };
            Label value = new Label { Text = "—", Location = new Point(16, 50), Size = new Size(280, 54), ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 20F, FontStyle.Bold), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
            card.Controls.Add(name); card.Controls.Add(value); Controls.Add(card);
            metricCards.Add(card);
            return value;
        }

        private Label MakeHeading(string text)
        {
            Label label = new Label { Size = new Size(500, 26), Text = text, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold) };
            return label;
        }

        private Label MakeSurface(out Control surfaceControl)
        {
            SoftSurfacePanel surface = new SoftSurfacePanel { CornerRadius = 16, BorderColor = LiquidGlassTheme.Stroke, Padding = new Padding(16) };
            Label label = new Label { Dock = DockStyle.Fill, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI", 9F), AutoEllipsis = false };
            surface.Controls.Add(label); surfaceControl = surface; return label;
        }

        private void ArrangeLayout()
        {
            int width = Math.Max(360, ClientSize.Width - 48 - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));
            int cardWidth = Math.Max(150, (width - 12) / 2);
            sensorHelperButton.Location = new Point(24, 84);
            int[] ys = new int[] { 132, 132, 264, 264 };
            for (int i = 0; i < metricCards.Count; i++)
            {
                metricCards[i].Location = new Point(24 + (i % 2) * (cardWidth + 12), ys[i]);
                metricCards[i].Size = new Size(cardWidth, 116);
                foreach (Control child in metricCards[i].Controls) child.Width = Math.Max(100, cardWidth - 32);
            }
            diskHeading.Location = new Point(24, 404);
            diskSurface.Location = new Point(24, 438); diskSurface.Size = new Size(width, 156);
            configHeading.Location = new Point(24, 620);
            configSurface.Location = new Point(24, 654); configSurface.Size = new Size(width, 176);
            statusValue.Location = new Point(26, 842); statusValue.Size = new Size(width - 4, 42);
        }

        private void RefreshLanguage()
        {
            bool ro = language == AppLanguage.Romanian;
            titleLabel.Text = ro ? "Sănătatea sistemului" : "System health";
            subtitleLabel.Text = ro ? "Telemetrie hardware și alerte proactive" : "Hardware telemetry and proactive alerts";
            SetCardCaption(cpuValue, ro ? "Utilizare procesor" : "CPU usage");
            SetCardCaption(gpuValue, ro ? "Utilizare placă video" : "GPU usage");
            SetCardCaption(cpuTempValue, ro ? "Temperatură procesor" : "CPU temperature");
            SetCardCaption(gpuTempValue, ro ? "Temperatură placă video" : "GPU temperature");
            diskHeading.Text = ro ? "Stocare" : "Storage";
            configHeading.Text = ro ? "Configurația calculatorului" : "Computer configuration";
            sensorHelperButton.Text = ro ? (sensorHelper.IsConnected ? "Helper senzori activ" : "Activează senzorii temperaturii · Admin") : (sensorHelper.IsConnected ? "Temperature sensor helper active" : "Enable temperature sensors · Admin");
            sensorHelperButton.Enabled = !sensorHelper.IsConnected;
        }

        private static void SetCardCaption(Label value, string text)
        {
            if (value.Parent != null && value.Parent.Controls.Count > 0) value.Parent.Controls[0].Text = text;
        }

        private void StartSensorHelper(object sender, EventArgs e)
        {
            sensorHelperButton.Enabled = false;
            statusValue.Text = language == AppLanguage.Romanian
                ? "Solicit aprobarea UAC pentru citirea senzorilor hardware..."
                : "Requesting UAC approval to read hardware sensors...";
            try
            {
                sensorHelper.Start();
                RefreshLanguage();
                statusValue.Text = language == AppLanguage.Romanian
                    ? "Helperul Admin rulează numai cât timp aplicația este deschisă."
                    : "The Admin helper runs only while this app is open.";
                RefreshHardware();
            }
            catch (Win32Exception ex)
            {
                sensorHelper.Dispose();
                sensorHelperButton.Enabled = true;
                statusValue.Text = ex.NativeErrorCode == 1223
                    ? (language == AppLanguage.Romanian ? "Solicitarea UAC a fost anulată; temperaturile pot rămâne indisponibile." : "UAC was cancelled; temperature readings may remain unavailable.")
                    : (language == AppLanguage.Romanian ? "Helperul Admin nu a pornit: " : "The Admin helper did not start: ") + ex.Message;
            }
            catch (Exception ex)
            {
                sensorHelper.Dispose();
                sensorHelperButton.Enabled = true;
                statusValue.Text = (language == AppLanguage.Romanian ? "Helperul Admin nu a putut porni: " : "The Admin helper could not start: ") + ex.Message;
            }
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
                    string drives = BuildDriveSummary(requestedLanguage, diskAlerts);
                    string config = BuildConfiguration(requestedLanguage);
                    if (!IsDisposed && IsHandleCreated) BeginInvoke(new MethodInvoker(delegate
                    {
                        cpuValue.Text = FormatPercent(cpu); gpuValue.Text = FormatPercent(gpu);
                        cpuTempValue.Text = FormatTemperature(cpuTemp); gpuTempValue.Text = FormatTemperature(gpuTemp);
                        diskValue.Text = drives; configValue.Text = config;
                        string sensorNote = temperatures.Status == "denied"
                            ? (language == AppLanguage.Romanian ? "Windows a refuzat accesul la senzorii de temperatură." : "Windows denied access to temperature sensors.")
                            : temperatures.Status == "missing"
                                ? (language == AppLanguage.Romanian ? "Firmware-ul nu expune senzori CPU/GPU identificabili." : "Firmware does not expose identifiable CPU/GPU temperature sensors.")
                                : (language == AppLanguage.Romanian ? "Temperaturile provin din senzorii expuși de firmware; valorile lipsă nu sunt estimate." : "Temperatures come from firmware-exposed sensors; missing readings are never estimated.");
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

        // Windows does not provide a universal CPU/GPU temperature API. Only sensor
        // providers that explicitly publish named CPU/GPU sensor values can populate these.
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

        private string BuildDriveSummary(AppLanguage currentLanguage, List<HardwareAlert> alerts)
        {
            List<string> lines = new List<string>();
            foreach (DriveInfo drive in DriveInfo.GetDrives().Where(delegate(DriveInfo d) { return d.IsReady && d.DriveType == DriveType.Fixed; }).OrderBy(delegate(DriveInfo d) { return d.Name; }))
            {
                long total = drive.TotalSize, free = drive.AvailableFreeSpace;
                double percent = total > 0 ? (100.0 * free / total) : 0;
                bool system = String.Equals(Path.GetPathRoot(Environment.SystemDirectory), drive.Name, StringComparison.OrdinalIgnoreCase);
                string capacity = currentLanguage == AppLanguage.Romanian
                    ? FormatBytes(free) + " liberi din " + FormatBytes(total)
                    : FormatBytes(free) + " free of " + FormatBytes(total);
                lines.Add(String.Format(CultureInfo.CurrentCulture, "{0}  {1}  ({2:0.#}%) {3}", drive.Name.TrimEnd('\\'), capacity, percent, system ? (currentLanguage == AppLanguage.Romanian ? "· discul Windows" : "· Windows drive") : String.Empty));
                int severity = HardwareAlertPolicy.DiskSeverity(free, total, system);
                alerts.Add(new HardwareAlert { Key = "disk:" + drive.Name, Severity = severity, Message = (currentLanguage == AppLanguage.Romanian ? "Spațiu redus pe " : "Low disk space on ") + drive.Name + ": " + FormatBytes(free) + (currentLanguage == AppLanguage.Romanian ? " liberi" : " free") });
            }
            return lines.Count == 0 ? (currentLanguage == AppLanguage.Romanian ? "Nu au fost găsite volume fixe disponibile." : "No fixed volumes are available.") : String.Join(Environment.NewLine, lines.ToArray());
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

        private sealed class HardwareAlert { internal string Key; internal int Severity; internal string Message; }
        private sealed class TemperatureSnapshot { internal double? Cpu; internal double? Gpu; internal string Status; }
    }
}
