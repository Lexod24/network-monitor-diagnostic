using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed class MemorySnapshot
    {
        internal ulong TotalBytes;
        internal ulong AvailableBytes;
        internal uint LoadPercent;
        internal DateTime Timestamp;
    }

    internal sealed class MemoryProcessSnapshot
    {
        internal int ProcessId;
        internal string Name;
        internal long WorkingSetBytes;
        internal long PrivateBytes;
        internal long StartTimeUtcTicks;
    }

    internal static class MemoryOptimizerPolicy
    {
        internal const int DefaultThresholdPercent = 15;
        internal const int LowMemoryDurationSeconds = 30;
        internal const int DefaultCooldownMinutes = 5;
        internal const int MaximumProcessesPerPass = 6;

        internal static bool ShouldOptimize(bool enabled, double availablePercent, int thresholdPercent,
            DateTime? lowSince, DateTime now, DateTime? lastOptimization, int cooldownMinutes, bool foregroundIsFullScreen)
        {
            if (!enabled || foregroundIsFullScreen || availablePercent < 0 || availablePercent >= thresholdPercent) return false;
            if (!lowSince.HasValue || (now - lowSince.Value).TotalSeconds < LowMemoryDurationSeconds) return false;
            if (lastOptimization.HasValue && (now - lastOptimization.Value).TotalMinutes < Math.Max(1, cooldownMinutes)) return false;
            return true;
        }

        internal static bool CanTrimProcess(int processId, int currentProcessId, int foregroundProcessId, string processName)
        {
            if (processId <= 4 || processId == currentProcessId || processId == foregroundProcessId) return false;
            string name = (processName ?? String.Empty).Trim();
            if (String.IsNullOrWhiteSpace(name)) return false;
            string[] protectedNames = new string[]
            {
                "System", "Idle", "Registry", "Memory Compression", "Secure System", "smss", "csrss",
                "wininit", "winlogon", "services", "lsass", "svchost", "dwm", "fontdrvhost", "audiodg"
            };
            return !protectedNames.Any(delegate(string protectedName) { return String.Equals(name, protectedName, StringComparison.OrdinalIgnoreCase); });
        }

        internal static string FormatBytes(double value, AppLanguage language)
        {
            if (Double.IsNaN(value) || Double.IsInfinity(value) || value < 0) return "—";
            string[] units = new string[] { "B", "KB", "MB", "GB", "TB" };
            int unit = 0;
            while (value >= 1024.0 && unit < units.Length - 1) { value /= 1024.0; unit++; }
            return value.ToString(unit == 0 ? "0" : "0.0", language == AppLanguage.Romanian ? CultureInfo.CurrentCulture : CultureInfo.InvariantCulture) + " " + units[unit];
        }
    }

    internal sealed class MemoryManagementPage : Panel
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MemoryStatusEx
        {
            internal uint Length;
            internal uint MemoryLoad;
            internal ulong TotalPhys;
            internal ulong AvailPhys;
            internal ulong TotalPageFile;
            internal ulong AvailPageFile;
            internal ulong TotalVirtual;
            internal ulong AvailVirtual;
            internal ulong AvailExtendedVirtual;
        }

        private readonly Label heading;
        private readonly Label subtitle;
        private readonly Label availableValue;
        private readonly Label totalValue;
        private readonly Label usageValue;
        private readonly Label stateLabel;
        private readonly Label detailsLabel;
        private readonly CheckBox autoOptimize;
        private readonly CheckBox showNotifications;
        private readonly NumericUpDown thresholdInput;
        private readonly NumericUpDown cooldownInput;
        private readonly GlassButton optimizeButton;
        private readonly SoftSurfacePanel summaryCard;
        private readonly MemoryUsageBar usageBar;
        private readonly MemoryHistoryChart historyChart;
        private readonly DataGridView processGrid;
        private readonly System.Windows.Forms.Timer refreshTimer;
        private readonly List<double> history = new List<double>();
        private readonly List<MemoryProcessSnapshot> processSnapshots = new List<MemoryProcessSnapshot>();
        private readonly NotifyIcon notificationIcon;
        private AppLanguage language = AppLanguage.English;
        private DateTime? lowMemorySince;
        private DateTime? lastOptimization;
        private DateTime lastProcessRefresh = DateTime.MinValue;
        private MemorySnapshot latestSnapshot;
        private bool optimizing;

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "K32EmptyWorkingSet")]
        private static extern bool EmptyWorkingSet(IntPtr process);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        internal MemoryManagementPage()
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            BackColor = LiquidGlassTheme.Window;

            Panel content = new Panel { Location = new Point(24, 18), Size = new Size(1160, 1010), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.Transparent };
            Controls.Add(content);

            heading = new Label { Location = new Point(4, 0), Size = new Size(800, 38), Font = new Font("Segoe UI Semibold", 21F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            content.Controls.Add(heading);
            subtitle = new Label { Location = new Point(6, 39), Size = new Size(920, 32), Font = new Font("Segoe UI", 9.5F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
            content.Controls.Add(subtitle);
            optimizeButton = new GlassButton { Size = new Size(150, 42), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.Sapphire, ForeColor = Color.FromArgb(9, 15, 24), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), Cursor = Cursors.Hand };
            optimizeButton.Click += delegate { OptimizeWorkingSets(false); };
            content.Controls.Add(optimizeButton);

            summaryCard = new SoftSurfacePanel { Location = new Point(0, 88), Size = new Size(content.Width, 180), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 18, Padding = new Padding(20) };
            content.Controls.Add(summaryCard);
            availableValue = new Label { Location = new Point(22, 16), Size = new Size(470, 48), Font = new Font("Segoe UI Semibold", 27F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
            summaryCard.Controls.Add(availableValue);
            totalValue = new Label { Location = new Point(24, 67), Size = new Size(350, 24), Font = new Font("Segoe UI", 9F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent };
            summaryCard.Controls.Add(totalValue);
            usageValue = new Label { Location = new Point(24, 94), Size = new Size(350, 22), Font = new Font("Segoe UI", 9F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent };
            summaryCard.Controls.Add(usageValue);
            usageBar = new MemoryUsageBar { Location = new Point(22, 122), Size = new Size(summaryCard.ClientSize.Width - 44, 16), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, BackColor = LiquidGlassTheme.Window };
            summaryCard.Controls.Add(usageBar);
            detailsLabel = new Label { Location = new Point(24, 145), Size = new Size(summaryCard.ClientSize.Width - 48, 20), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.MutedText, BackColor = Color.Transparent, AutoEllipsis = true };
            summaryCard.Controls.Add(detailsLabel);
            summaryCard.Resize += delegate { usageBar.Width = Math.Max(160, summaryCard.ClientSize.Width - 44); detailsLabel.Width = Math.Max(160, summaryCard.ClientSize.Width - 48); };

            TableLayoutPanel lower = new TableLayoutPanel { Location = new Point(0, 286), Size = new Size(content.Width, 232), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Margin = Padding.Empty };
            lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            lower.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            content.Controls.Add(lower);

            SoftSurfacePanel areasCard = new SoftSurfacePanel { Dock = DockStyle.Fill, CornerRadius = 16, Padding = new Padding(16), Margin = new Padding(0, 0, 8, 0) };
            lower.Controls.Add(areasCard, 0, 0);
            Label areasHeading = new Label { Dock = DockStyle.Top, Height = 28, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            areasCard.Controls.Add(areasHeading);
            CheckBox workingSets = new CheckBox { Location = new Point(16, 48), Size = new Size(areasCard.ClientSize.Width - 30, 40), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, AutoSize = false, Checked = true, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            areasCard.Controls.Add(workingSets);
            Label workingSetsHelp = new Label { Location = new Point(38, 75), Size = new Size(areasCard.ClientSize.Width - 54, 42), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
            areasCard.Controls.Add(workingSetsHelp);
            Label adminAreaHeading = new Label { Location = new Point(16, 126), Size = new Size(areasCard.ClientSize.Width - 32, 54), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.MutedText, BackColor = Color.Transparent, AutoEllipsis = true };
            areasCard.Controls.Add(adminAreaHeading);
            adminHelperButton = new GlassButton { Location = new Point(16, 184), Size = new Size(190, 30), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), Cursor = Cursors.Hand };
            adminHelperButton.Click += StartAdminHelper;
            areasCard.Controls.Add(adminHelperButton);

            SoftSurfacePanel autoCard = new SoftSurfacePanel { Dock = DockStyle.Fill, CornerRadius = 16, Padding = new Padding(16), Margin = new Padding(8, 0, 0, 0) };
            lower.Controls.Add(autoCard, 1, 0);
            Label autoHeading = new Label { Dock = DockStyle.Top, Height = 28, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            autoCard.Controls.Add(autoHeading);
            autoOptimize = new CheckBox { Location = new Point(16, 43), Size = new Size(autoCard.ClientSize.Width - 30, 24), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Checked = true, Font = new Font("Segoe UI", 9F), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            autoOptimize.CheckedChanged += delegate { UpdateStatusText(); };
            autoCard.Controls.Add(autoOptimize);
            Label thresholdCaption = new Label { Location = new Point(16, 76), Size = new Size(autoCard.ClientSize.Width - 32, 20), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent };
            autoCard.Controls.Add(thresholdCaption);
            thresholdInput = new NumericUpDown { Location = new Point(16, 98), Size = new Size(autoCard.ClientSize.Width - 32, 30), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Minimum = 10, Maximum = 40, Increment = 5, Value = MemoryOptimizerPolicy.DefaultThresholdPercent, BackColor = LiquidGlassTheme.WindowRaised, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 9F) };
            thresholdInput.ValueChanged += delegate { lowMemorySince = null; UpdateStatusText(); };
            autoCard.Controls.Add(thresholdInput);
            Label cooldownCaption = new Label { Location = new Point(16, 136), Size = new Size(autoCard.ClientSize.Width - 32, 20), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent };
            autoCard.Controls.Add(cooldownCaption);
            cooldownInput = new NumericUpDown { Location = new Point(16, 158), Size = new Size(autoCard.ClientSize.Width - 32, 30), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Minimum = 2, Maximum = 30, Value = MemoryOptimizerPolicy.DefaultCooldownMinutes, BackColor = LiquidGlassTheme.WindowRaised, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 9F) };
            autoCard.Controls.Add(cooldownInput);
            showNotifications = new CheckBox { Location = new Point(16, 194), Size = new Size(autoCard.ClientSize.Width - 32, 24), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Checked = true, Font = new Font("Segoe UI", 8.5F), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            autoCard.Controls.Add(showNotifications);

            stateLabel = new Label { Location = new Point(4, 530), Size = new Size(content.Width - 8, 42), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8.5F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
            content.Controls.Add(stateLabel);

            historyChart = new MemoryHistoryChart { Location = new Point(0, 578), Size = new Size(content.Width, 152), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Language = language };
            content.Controls.Add(historyChart);

            Label processHeading = new Label { Location = new Point(4, 748), Size = new Size(content.Width - 8, 24), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            content.Controls.Add(processHeading);
            processGrid = new DataGridView { Location = new Point(0, 778), Size = new Size(content.Width, 210), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = LiquidGlassTheme.WindowRaised, BorderStyle = BorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, GridColor = Color.FromArgb(55, 64, 78), EnableHeadersVisualStyles = false };
            processGrid.ColumnHeadersDefaultCellStyle.BackColor = LiquidGlassTheme.WindowRaised;
            processGrid.ColumnHeadersDefaultCellStyle.ForeColor = LiquidGlassTheme.SecondaryText;
            processGrid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold);
            processGrid.DefaultCellStyle.BackColor = LiquidGlassTheme.Window;
            processGrid.DefaultCellStyle.ForeColor = LiquidGlassTheme.Text;
            processGrid.DefaultCellStyle.SelectionBackColor = LiquidGlassTheme.GlassInset;
            processGrid.DefaultCellStyle.SelectionForeColor = LiquidGlassTheme.Text;
            processGrid.Columns.Add("process", "Process");
            processGrid.Columns.Add("memory", "Working set");
            processGrid.Columns.Add("private", "Private memory");
            processGrid.Columns.Add("pid", "PID");
            content.Controls.Add(processGrid);

            workingSetsCheckbox = workingSets;
            workingSetsCheckbox.CheckedChanged += delegate { UpdateStatusText(); };
            this.thresholdCaption = thresholdCaption;
            this.cooldownCaption = cooldownCaption;
            this.areasHeading = areasHeading;
            this.autoHeading = autoHeading;
            this.processHeading = processHeading;
            this.adminAreaHeading = adminAreaHeading;
            this.workingSetsHelp = workingSetsHelp;

            notificationIcon = new NotifyIcon { Icon = SystemIcons.Information, Visible = showNotifications.Checked, Text = "Network Monitor" };
            showNotifications.CheckedChanged += delegate { notificationIcon.Visible = showNotifications.Checked; };
            refreshTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            refreshTimer.Tick += delegate { RefreshSnapshot(); };
            SizeChanged += delegate { content.Width = Math.Max(600, ClientSize.Width - 48); };
            Disposed += delegate { refreshTimer.Stop(); refreshTimer.Dispose(); notificationIcon.Visible = false; notificationIcon.Dispose(); adminHelper.Dispose(); };
            RefreshLanguage();
            RefreshSnapshot();
            refreshTimer.Start();
        }

        private readonly CheckBox workingSetsCheckbox;
        private readonly Label thresholdCaption;
        private readonly Label cooldownCaption;
        private readonly Label areasHeading;
        private readonly Label autoHeading;
        private readonly Label processHeading;
        private readonly Label adminAreaHeading;
        private readonly Label workingSetsHelp;
        private readonly GlassButton adminHelperButton;
        private readonly MemoryAdminHelperClient adminHelper = new MemoryAdminHelperClient();

        internal AppLanguage Language
        {
            get { return language; }
            set { language = value; historyChart.Language = value; RefreshLanguage(); }
        }

        private void RefreshLanguage()
        {
            bool ro = language == AppLanguage.Romanian;
            heading.Text = ro ? "Memoria RAM" : "Memory";
            subtitle.Text = ro ? "Monitorizează RAM-ul și eliberează memoria aplicațiilor inactive numai când este nevoie." : "Monitor RAM and trim inactive apps only when memory pressure is sustained.";
            optimizeButton.Text = ro ? "Optimizează acum" : "Optimize now";
            totalValue.Text = ro ? "din memoria fizică totală" : "of total physical memory";
            areasHeading.Text = ro ? "Zone" : "Areas";
            workingSetsCheckbox.Text = ro ? "Seturi de lucru" : "Working sets";
            workingSetsHelp.Text = ro ? "Eliberează pagini rezidente din aplicațiile de fundal. Nu închide programe; unele date pot fi reîncărcate mai lent." : "Trim resident pages from background apps. Apps stay open; some data may reload more slowly.";
            adminAreaHeading.Text = ro ? "Helperul Admin poate optimiza aplicații de fundal la care accesul normal este refuzat. Cache-urile Windows sunt gestionate de sistem și nu sunt golite forțat." : "The Admin helper can trim background apps denied to normal access. Windows manages its own caches; they are not forcibly purged.";
            adminHelperButton.Text = adminHelper.IsConnected ? (ro ? "Helper Admin activ" : "Admin helper active") : (ro ? "Pornește helperul Admin" : "Start Admin helper");
            adminHelperButton.Enabled = !adminHelper.IsConnected;
            autoHeading.Text = ro ? "Optimizare automată" : "Auto optimize";
            autoOptimize.Text = ro ? "Când RAM-ul disponibil scade sub prag" : "When available RAM stays below threshold";
            thresholdCaption.Text = ro ? "Prag RAM disponibil (%)" : "Available RAM threshold (%)";
            cooldownCaption.Text = ro ? "Interval minim între optimizări (minute)" : "Minimum interval between optimizations (minutes)";
            showNotifications.Text = ro ? "Notifică atunci când se eliberează memorie" : "Notify when memory is reclaimed";
            processHeading.Text = ro ? "Procese cu cel mai mare consum RAM" : "Largest processes";
            processGrid.Columns[0].HeaderText = ro ? "Proces" : "Process";
            processGrid.Columns[1].HeaderText = ro ? "Memorie rezidentă" : "Working set";
            processGrid.Columns[2].HeaderText = ro ? "Memorie privată" : "Private memory";
            processGrid.Columns[3].HeaderText = "PID";
            UpdateStatusText();
        }

        private void RefreshSnapshot()
        {
            MemorySnapshot snapshot = ReadMemorySnapshot();
            if (snapshot == null)
            {
                availableValue.Text = "—";
                totalValue.Text = language == AppLanguage.Romanian ? "Windows nu a putut citi starea memoriei." : "Windows could not read memory status.";
                return;
            }
            latestSnapshot = snapshot;
            if (!adminHelper.IsConnected && !adminHelperButton.Enabled)
            {
                adminHelperButton.Enabled = true;
                adminHelperButton.Text = language == AppLanguage.Romanian ? "Pornește helperul Admin" : "Start Admin helper";
            }
            double availablePercent = snapshot.TotalBytes == 0 ? 0 : snapshot.AvailableBytes * 100.0 / snapshot.TotalBytes;
            availableValue.Text = MemoryOptimizerPolicy.FormatBytes(snapshot.AvailableBytes, language) + (language == AppLanguage.Romanian ? " disponibili" : " available");
            totalValue.Text = MemoryOptimizerPolicy.FormatBytes(snapshot.TotalBytes, language) + " " + (language == AppLanguage.Romanian ? "memorie totală" : "total RAM");
            usageValue.Text = (language == AppLanguage.Romanian ? "Utilizată: " : "In use: ") + MemoryOptimizerPolicy.FormatBytes((double)(snapshot.TotalBytes - Math.Min(snapshot.TotalBytes, snapshot.AvailableBytes)), language) + " · " + (100.0 - availablePercent).ToString("0", CultureInfo.CurrentCulture) + "%";
            detailsLabel.Text = language == AppLanguage.Romanian
                ? "Memoria disponibilă include pagini cache pe care Windows le poate reutiliza fără scriere pe disc."
                : "Available memory includes cached pages Windows can reuse without writing them to disk.";
            usageBar.UsedPercent = Math.Max(0, Math.Min(100, 100 - availablePercent));
            history.Add(100 - availablePercent);
            if (history.Count > 60) history.RemoveAt(0);
            historyChart.Values = history.ToArray();
            UpdateStatusText();

            if ((DateTime.Now - lastProcessRefresh).TotalSeconds >= 5)
            {
                RefreshProcessList();
                lastProcessRefresh = DateTime.Now;
            }
            EvaluateAutomaticOptimization(snapshot, availablePercent);
        }

        private static MemorySnapshot ReadMemorySnapshot()
        {
            MemoryStatusEx status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx)) };
            if (!GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0) return null;
            return new MemorySnapshot { TotalBytes = status.TotalPhys, AvailableBytes = Math.Min(status.AvailPhys, status.TotalPhys), LoadPercent = status.MemoryLoad, Timestamp = DateTime.Now };
        }

        private void RefreshProcessList()
        {
            List<MemoryProcessSnapshot> current = new List<MemoryProcessSnapshot>();
            foreach (Process process in Process.GetProcesses())
            {
                try
                {
                    current.Add(new MemoryProcessSnapshot
                    {
                        ProcessId = process.Id,
                        Name = process.ProcessName,
                        WorkingSetBytes = process.WorkingSet64,
                        PrivateBytes = process.PrivateMemorySize64,
                        StartTimeUtcTicks = process.StartTime.ToUniversalTime().Ticks
                    });
                }
                catch { }
                finally { try { process.Dispose(); } catch { } }
            }
            processSnapshots.Clear();
            processSnapshots.AddRange(current.OrderByDescending(delegate(MemoryProcessSnapshot item) { return item.WorkingSetBytes; }).Take(10));
            processGrid.Rows.Clear();
            foreach (MemoryProcessSnapshot item in processSnapshots)
                processGrid.Rows.Add(item.Name, MemoryOptimizerPolicy.FormatBytes(item.WorkingSetBytes, language), MemoryOptimizerPolicy.FormatBytes(item.PrivateBytes, language), item.ProcessId.ToString(CultureInfo.InvariantCulture));
        }

        private void EvaluateAutomaticOptimization(MemorySnapshot snapshot, double availablePercent)
        {
            DateTime now = DateTime.Now;
            int threshold = Decimal.ToInt32(thresholdInput.Value);
            if (availablePercent < threshold)
            {
                if (!lowMemorySince.HasValue) lowMemorySince = now;
            }
            else lowMemorySince = null;

            bool fullScreen = IsForegroundFullScreen();
            if (!MemoryOptimizerPolicy.ShouldOptimize(autoOptimize.Checked, availablePercent, threshold, lowMemorySince,
                now, lastOptimization, Decimal.ToInt32(cooldownInput.Value), fullScreen)) return;
            OptimizeWorkingSets(true);
        }

        private void OptimizeWorkingSets(bool automatic)
        {
            if (optimizing) return;
            optimizing = true;
            try
            {
                if (!workingSetsCheckbox.Checked)
                {
                    stateLabel.Text = language == AppLanguage.Romanian ? "Optimizarea seturilor de lucru este dezactivată." : "Working set optimization is disabled.";
                    return;
                }
                int currentPid = Process.GetCurrentProcess().Id;
                int foregroundPid = GetForegroundProcessId();
                int ownerPid = currentPid;
                bool foregroundFullScreen = IsForegroundFullScreen();
                List<MemoryProcessSnapshot> candidates = processSnapshots
                    .Where(delegate(MemoryProcessSnapshot item) { return MemoryOptimizerPolicy.CanTrimProcess(item.ProcessId, currentPid, foregroundPid, item.Name); })
                    .OrderByDescending(delegate(MemoryProcessSnapshot item) { return item.WorkingSetBytes; })
                    .Take(MemoryOptimizerPolicy.MaximumProcessesPerPass).ToList();
                long estimatedBytes = 0;
                int success = 0;
                List<MemoryProcessSnapshot> elevatedCandidates = new List<MemoryProcessSnapshot>();
                foreach (MemoryProcessSnapshot candidate in candidates)
                {
                    IntPtr handle = OpenProcess(0x0100 | 0x1000, false, candidate.ProcessId);
                    if (handle == IntPtr.Zero) { elevatedCandidates.Add(candidate); continue; }
                    try
                    {
                        if (!EmptyWorkingSet(handle)) { elevatedCandidates.Add(candidate); continue; }
                        success++;
                        try
                        {
                            using (Process process = Process.GetProcessById(candidate.ProcessId))
                            {
                                process.Refresh();
                                estimatedBytes += Math.Max(0, candidate.WorkingSetBytes - process.WorkingSet64);
                            }
                        }
                        catch { estimatedBytes += Math.Max(0, candidate.WorkingSetBytes / 10); }
                    }
                    finally { CloseHandle(handle); }
                }
                if (adminHelper.IsConnected && elevatedCandidates.Count > 0)
                {
                    MemoryAdminTrimResult elevated = adminHelper.Trim(ownerPid, foregroundPid, foregroundFullScreen, elevatedCandidates.ToArray());
                    success += elevated.ProcessCount;
                    estimatedBytes += elevated.EstimatedBytes;
                }
                lastOptimization = DateTime.Now;
                lowMemorySince = null;
                string amount = MemoryOptimizerPolicy.FormatBytes(estimatedBytes, language);
                string message = success == 0
                    ? (language == AppLanguage.Romanian ? "Nu am putut elibera seturi de lucru: procesele eligibile sunt protejate sau nu permit accesul." : "No working sets were trimmed: eligible processes were protected or denied access.")
                    : (language == AppLanguage.Romanian ? "RAM rezident eliberat estimativ: " : "Estimated resident RAM reclaimed: ") + amount + " · " + success + (language == AppLanguage.Romanian ? " procese de fundal" : " background processes");
                stateLabel.Text = (automatic ? (language == AppLanguage.Romanian ? "Optimizare automată · " : "Automatic optimization · ") : String.Empty) + message;
                if (showNotifications.Checked && success > 0 && estimatedBytes >= 64L * 1024L * 1024L)
                {
                    notificationIcon.BalloonTipTitle = language == AppLanguage.Romanian ? "NetworkMonitor · Memorie" : "NetworkMonitor · Memory";
                    notificationIcon.BalloonTipText = message.Length > 240 ? message.Substring(0, 237) + "..." : message;
                    notificationIcon.ShowBalloonTip(4000);
                }
                RefreshProcessList();
                lastProcessRefresh = DateTime.Now;
            }
            catch (Exception ex)
            {
                stateLabel.Text = (language == AppLanguage.Romanian ? "Optimizarea a eșuat: " : "Optimization failed: ") + ex.Message;
            }
            finally { optimizing = false; }
        }

        private void StartAdminHelper(object sender, EventArgs e)
        {
            adminHelperButton.Enabled = false;
            stateLabel.Text = language == AppLanguage.Romanian ? "Solicit aprobarea UAC pentru helperul de memorie..." : "Requesting UAC approval for the memory helper...";
            try
            {
                adminHelper.Start();
                adminHelperButton.Text = language == AppLanguage.Romanian ? "Helper Admin activ" : "Admin helper active";
                stateLabel.Text = language == AppLanguage.Romanian
                    ? "Helperul rulează cu drepturi Administrator pentru această sesiune. Îl poți opri închizând aplicația."
                    : "The helper is elevated for this app session. Close the app to stop it.";
            }
            catch (System.ComponentModel.Win32Exception ex)
            {
                adminHelper.Dispose();
                adminHelperButton.Enabled = true;
                stateLabel.Text = ex.NativeErrorCode == 1223
                    ? (language == AppLanguage.Romanian ? "Solicitarea UAC a fost anulată; optimizarea normală rămâne disponibilă." : "UAC was cancelled; standard optimization remains available.")
                    : (language == AppLanguage.Romanian ? "Helperul Admin nu a pornit: " + ex.Message : "The Admin helper did not start: " + ex.Message);
            }
            catch (Exception ex)
            {
                adminHelper.Dispose();
                adminHelperButton.Enabled = true;
                stateLabel.Text = (language == AppLanguage.Romanian ? "Helperul Admin nu a putut porni: " : "The Admin helper could not start: ") + ex.Message;
            }
        }

        private static int GetForegroundProcessId()
        {
            uint processId = 0;
            IntPtr window = GetForegroundWindow();
            if (window != IntPtr.Zero) GetWindowThreadProcessId(window, out processId);
            return processId > Int32.MaxValue ? -1 : (int)processId;
        }

        private static bool IsForegroundFullScreen()
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return false;
            Rectangle bounds;
            if (!GetWindowRectangle(foreground, out bounds)) return false;
            Screen screen = Screen.FromRectangle(bounds);
            return screen != null && bounds.Width >= screen.Bounds.Width - 4 && bounds.Height >= screen.Bounds.Height - 4;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { internal int Left; internal int Top; internal int Right; internal int Bottom; }

        private static bool GetWindowRectangle(IntPtr window, out Rectangle rectangle)
        {
            NativeRect native;
            if (!GetWindowRect(window, out native)) { rectangle = Rectangle.Empty; return false; }
            rectangle = Rectangle.FromLTRB(native.Left, native.Top, native.Right, native.Bottom);
            return true;
        }

        private void UpdateStatusText()
        {
            if (optimizing) return;
            bool ro = language == AppLanguage.Romanian;
            if (!autoOptimize.Checked)
            {
                stateLabel.Text = ro ? "Optimizarea automată este oprită. Optimizează manual sau activeaz-o pentru curățare la prag." : "Automatic optimization is off. Optimize manually or enable it to trim at the threshold.";
                return;
            }
            if (!workingSetsCheckbox.Checked)
            {
                stateLabel.Text = ro ? "Seturile de lucru sunt dezactivate; nu se va elibera automat memoria aplicațiilor." : "Working sets are disabled; app memory will not be trimmed automatically.";
                return;
            }
            if (latestSnapshot == null) return;
            stateLabel.Text = String.Format(CultureInfo.CurrentCulture,
                ro ? "Activă: declanșează sub {0}% RAM disponibil timp de {1} secunde; interval minim {2} minute. Nu închide aplicații și ocolește fereastra din prim-plan." : "Armed: triggers below {0}% available RAM for {1} seconds; minimum interval {2} minutes. Apps stay open; the foreground window is skipped.",
                thresholdInput.Value, MemoryOptimizerPolicy.LowMemoryDurationSeconds, cooldownInput.Value);
        }
    }

    internal sealed class MemoryUsageBar : Control
    {
        private double usedPercent;
        internal double UsedPercent
        {
            get { return usedPercent; }
            set { usedPercent = Math.Max(0, Math.Min(100, value)); Invalidate(); }
        }

        internal MemoryUsageBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = LiquidGlassTheme.Window;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (SolidBrush track = new SolidBrush(LiquidGlassTheme.GlassInset)) e.Graphics.FillRectangle(track, ClientRectangle);
            int width = (int)Math.Round(ClientSize.Width * usedPercent / 100.0);
            if (width > 0) using (SolidBrush used = new SolidBrush(usedPercent >= 90 ? LiquidGlassTheme.Danger : LiquidGlassTheme.Sapphire)) e.Graphics.FillRectangle(used, new Rectangle(0, 0, width, ClientSize.Height));
            base.OnPaint(e);
        }
    }

    internal sealed class MemoryHistoryChart : Control
    {
        private double[] values = new double[0];
        private AppLanguage language;

        internal AppLanguage Language { get { return language; } set { language = value; Invalidate(); } }
        internal double[] Values { get { return values; } set { values = value ?? new double[0]; Invalidate(); } }

        internal MemoryHistoryChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            {
                e.Graphics.Clear(LiquidGlassTheme.Window);
                Rectangle plot = new Rectangle(12, 28, Math.Max(1, ClientSize.Width - 24), Math.Max(1, ClientSize.Height - 40));
                using (Pen grid = new Pen(LiquidGlassTheme.Stroke))
                    for (int i = 0; i < 4; i++)
                    {
                        int y = plot.Top + i * plot.Height / 3;
                        e.Graphics.DrawLine(grid, plot.Left, y, plot.Right, y);
                    }
                string title = language == AppLanguage.Romanian ? "RAM utilizată · ultimele 2 minute" : "RAM in use · last 2 minutes";
                using (SolidBrush brush = new SolidBrush(LiquidGlassTheme.SecondaryText)) using (Font font = new Font("Segoe UI", 8F)) e.Graphics.DrawString(title, font, brush, 4, 2);
                if (values.Length > 1)
                {
                    PointF[] points = new PointF[values.Length];
                    for (int i = 0; i < values.Length; i++)
                    {
                        float x = plot.Left + (float)i * plot.Width / (values.Length - 1);
                        float y = plot.Bottom - (float)Math.Max(0, Math.Min(100, values[i])) * plot.Height / 100F;
                        points[i] = new PointF(x, y);
                    }
                    using (Pen line = new Pen(LiquidGlassTheme.Sapphire, 2F)) e.Graphics.DrawLines(line, points);
                }
            }
            base.OnPaint(e);
        }
    }
}
