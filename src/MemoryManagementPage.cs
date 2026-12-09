using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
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
        internal bool HasUserWindow;
        internal bool CanClose;
    }

    internal static class MemoryOptimizerPolicy
    {
        internal const int DefaultThresholdPercent = 10;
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
            return !IsProtectedProcessName(processName);
        }

        internal static bool CanCloseApplication(int processId, int currentProcessId, string processName, bool hasUserWindow)
        {
            if (!hasUserWindow || processId <= 4 || processId == currentProcessId || IsProtectedProcessName(processName)) return false;
            string name = (processName ?? String.Empty).Trim();
            string[] protectedShellNames = new string[]
            {
                "explorer", "sihost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost",
                "SearchApp", "RuntimeBroker", "ApplicationFrameHost", "TextInputHost", "ctfmon"
            };
            return !protectedShellNames.Any(delegate(string protectedName) { return String.Equals(name, protectedName, StringComparison.OrdinalIgnoreCase); });
        }

        private static bool IsProtectedProcessName(string processName)
        {
            string name = (processName ?? String.Empty).Trim();
            if (String.IsNullOrWhiteSpace(name)) return true;
            string[] protectedNames = new string[]
            {
                "System", "Idle", "Registry", "Memory Compression", "Secure System", "smss", "csrss",
                "wininit", "winlogon", "services", "lsass", "svchost", "dwm", "fontdrvhost", "audiodg"
            };
            return protectedNames.Any(delegate(string protectedName) { return String.Equals(name, protectedName, StringComparison.OrdinalIgnoreCase); });
        }

        internal static string FormatBytes(double value, AppLanguage language)
        {
            if (Double.IsNaN(value) || Double.IsInfinity(value) || value < 0) return "—";
            string[] units = new string[] { "B", "KB", "MB", "GB", "TB" };
            int unit = 0;
            while (value >= 1024.0 && unit < units.Length - 1) { value /= 1024.0; unit++; }
            return value.ToString(unit == 0 ? "0" : "0.0", Localization.CultureFor(language)) + " " + units[unit];
        }
    }

    internal sealed class MemoryManagementPage : LiquidBackdropPanel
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
        private readonly GlassButton closeApplicationButton;
        private readonly ToolTip closeApplicationTip;
        private readonly System.Windows.Forms.Timer refreshTimer;
        private readonly List<double> history = new List<double>();
        private readonly List<MemoryProcessSnapshot> processSnapshots = new List<MemoryProcessSnapshot>();
        private readonly NotifyIcon notificationIcon;
        private readonly Icon notificationApplicationIcon;
        private AppLanguage language = AppLanguage.English;
        private int processRefreshInProgress;
        private bool processGridNeedsRefresh = true;

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            LiquidBackdropPainter.Paint(e.Graphics, ClientRectangle);
        }
        private DateTime? lowMemorySince;
        private DateTime? lastOptimization;
        private DateTime lastProcessRefresh = DateTime.MinValue;
        private MemorySnapshot latestSnapshot;
        private bool optimizing;
        private bool gameSessionActive;
        internal bool GameSessionActive {
            get { return gameSessionActive; }
            set { gameSessionActive = value; if (value) stateLabel.Text = language == AppLanguage.Romanian ? "Optimizarea automată RAM este suspendată cât timp rulează jocul." : "Automatic RAM optimization is paused while the game is running."; else UpdateStatusText(); }
        }
        private bool closingApplication;
        private bool networkAlertsEnabled;

        internal NotifyIcon NotificationIcon { get { return notificationIcon; } }
        internal int? CurrentUsagePercent { get { return latestSnapshot == null ? (int?)null : (int?)latestSnapshot.LoadPercent; } }
        internal string OptimizeFromWidget()
        {
            OptimizeWorkingSets(false);
            return stateLabel == null ? String.Empty : stateLabel.Text;
        }

        internal void SetNetworkAlertsEnabled(bool enabled)
        {
            networkAlertsEnabled = enabled;
            UpdateNotificationIconVisibility();
        }

        internal void ShowConnectionAlert(string title, string message)
        {
            if (!networkAlertsEnabled || notificationIcon == null) return;
            notificationIcon.BalloonTipTitle = title ?? String.Empty;
            string text = message ?? String.Empty;
            notificationIcon.BalloonTipText = text.Length > 240 ? text.Substring(0, 237) + "..." : text;
            notificationIcon.ShowBalloonTip(5000);
        }

        private void UpdateNotificationIconVisibility()
        {
            if (notificationIcon != null) notificationIcon.Visible = showNotifications.Checked || networkAlertsEnabled;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "K32EmptyWorkingSet")]
        private static extern bool EmptyWorkingSet(IntPtr process);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);

        internal static bool MatchesCreationTime(IntPtr process, long expectedUtcTicks)
        {
            long creation, exit, kernel, user;
            return GetProcessTimes(process, out creation, out exit, out kernel, out user) &&
                DateTime.FromFileTimeUtc(creation).Ticks == expectedUtcTicks;
        }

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

            summaryCard = new SoftSurfacePanel { Location = new Point(0, 88), Size = new Size(content.Width, 180), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 22, Padding = new Padding(20), BorderColor = Color.FromArgb(112, 121, 151, 188), FillTopColor = Color.FromArgb(255, 27, 40, 60), FillBottomColor = Color.FromArgb(255, 9, 13, 22), HighlightColor = Color.FromArgb(54, 152, 187, 255) };
            content.Controls.Add(summaryCard);
            availableValue = new Label { Location = new Point(22, 15), Size = new Size(570, 48), Font = new Font("Segoe UI Semibold", 29F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
            summaryCard.Controls.Add(availableValue);
            totalValue = new Label { Location = new Point(24, 67), Size = new Size(350, 24), Font = new Font("Segoe UI", 9F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent };
            summaryCard.Controls.Add(totalValue);
            usageValue = new Label { Location = new Point(24, 94), Size = new Size(350, 22), Font = new Font("Segoe UI", 9F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent };
            summaryCard.Controls.Add(usageValue);
            usageBar = new MemoryUsageBar { Location = new Point(22, 122), Size = new Size(summaryCard.ClientSize.Width - 44, 12), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, BackColor = Color.Transparent };
            summaryCard.Controls.Add(usageBar);
            detailsLabel = new Label { Location = new Point(24, 145), Size = new Size(summaryCard.ClientSize.Width - 48, 20), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.MutedText, BackColor = Color.Transparent, AutoEllipsis = true };
            summaryCard.Controls.Add(detailsLabel);
            summaryCard.Resize += delegate { usageBar.Width = Math.Max(160, summaryCard.ClientSize.Width - 44); detailsLabel.Width = Math.Max(160, summaryCard.ClientSize.Width - 48); };

            TableLayoutPanel lower = new TableLayoutPanel { Location = new Point(0, 286), Size = new Size(content.Width, 232), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Margin = Padding.Empty };
            lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            lower.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            lower.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            content.Controls.Add(lower);

            SoftSurfacePanel areasCard = new SoftSurfacePanel { Dock = DockStyle.Fill, CornerRadius = 20, Padding = new Padding(17), Margin = new Padding(0, 0, 8, 0), BorderColor = Color.FromArgb(100, 117, 146, 184), FillTopColor = Color.FromArgb(255, 25, 38, 57), FillBottomColor = Color.FromArgb(255, 9, 15, 26), HighlightColor = Color.FromArgb(32, 157, 189, 255) };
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

            SoftSurfacePanel autoCard = new SoftSurfacePanel { Dock = DockStyle.Fill, CornerRadius = 20, Padding = new Padding(17), Margin = new Padding(8, 0, 0, 0), BorderColor = Color.FromArgb(100, 117, 146, 184), FillTopColor = Color.FromArgb(255, 25, 38, 57), FillBottomColor = Color.FromArgb(255, 9, 15, 26), HighlightColor = Color.FromArgb(32, 157, 189, 255) };
            lower.Controls.Add(autoCard, 1, 0);
            Label autoHeading = new Label { Dock = DockStyle.Top, Height = 28, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            autoCard.Controls.Add(autoHeading);
            autoOptimize = new CheckBox { Location = new Point(16, 43), Size = new Size(autoCard.ClientSize.Width - 30, 24), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Checked = true, Font = new Font("Segoe UI", 9F), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            autoOptimize.CheckedChanged += delegate { UpdateStatusText(); };
            autoCard.Controls.Add(autoOptimize);
            Label thresholdCaption = new Label { Location = new Point(16, 76), Size = new Size(autoCard.ClientSize.Width - 32, 20), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent };
            autoCard.Controls.Add(thresholdCaption);
            thresholdInput = new NumericUpDown { Location = new Point(16, 98), Size = new Size(autoCard.ClientSize.Width - 32, 30), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Minimum = 10, Maximum = 40, Increment = 5, Value = MemoryOptimizerPolicy.DefaultThresholdPercent, BackColor = Color.FromArgb(255, 12, 18, 29), ForeColor = LiquidGlassTheme.Text, BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Left, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold) };
            thresholdInput.ValueChanged += delegate { lowMemorySince = null; UpdateStatusText(); };
            autoCard.Controls.Add(thresholdInput);
            Label cooldownCaption = new Label { Location = new Point(16, 136), Size = new Size(autoCard.ClientSize.Width - 32, 20), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent };
            autoCard.Controls.Add(cooldownCaption);
            cooldownInput = new NumericUpDown { Location = new Point(16, 158), Size = new Size(autoCard.ClientSize.Width - 32, 30), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Minimum = 2, Maximum = 30, Value = MemoryOptimizerPolicy.DefaultCooldownMinutes, BackColor = Color.FromArgb(255, 12, 18, 29), ForeColor = LiquidGlassTheme.Text, BorderStyle = BorderStyle.FixedSingle, TextAlign = HorizontalAlignment.Left, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold) };
            autoCard.Controls.Add(cooldownInput);
            showNotifications = new CheckBox { Location = new Point(16, 194), Size = new Size(autoCard.ClientSize.Width - 32, 24), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Checked = true, Font = new Font("Segoe UI", 8.5F), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            autoCard.Controls.Add(showNotifications);

            stateLabel = new Label { Location = new Point(4, 530), Size = new Size(content.Width - 8, 42), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8.5F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
            content.Controls.Add(stateLabel);

            historyChart = new MemoryHistoryChart { Location = new Point(0, 578), Size = new Size(content.Width, 152), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Language = language };
            content.Controls.Add(historyChart);

            SoftSurfacePanel processCard = new SoftSurfacePanel { Location = new Point(0, 744), Size = new Size(content.Width, 254), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 20, Padding = new Padding(14), BorderColor = Color.FromArgb(100, 117, 146, 184), FillTopColor = Color.FromArgb(255, 25, 38, 57), FillBottomColor = Color.FromArgb(255, 9, 15, 26), HighlightColor = Color.FromArgb(32, 157, 189, 255) };
            content.Controls.Add(processCard);
            processHeading = new Label { Location = new Point(16, 12), Size = new Size(processCard.ClientSize.Width - 220, 26), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            processCard.Controls.Add(processHeading);
            closeApplicationButton = new GlassButton { Location = new Point(processCard.ClientSize.Width - 184, 8), Size = new Size(172, 30), Anchor = AnchorStyles.Top | AnchorStyles.Right, Enabled = false, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), Cursor = Cursors.Hand };
            closeApplicationButton.Click += CloseSelectedApplication;
            processCard.Controls.Add(closeApplicationButton);
            closeApplicationTip = new ToolTip { ShowAlways = true };
            processGrid = new DataGridView
            {
                Location = new Point(12, 44), Size = new Size(processCard.ClientSize.Width - 24, processCard.ClientSize.Height - 58),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false,
                RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = LiquidGlassTheme.Window,
                BorderStyle = BorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None, ColumnHeadersHeight = 40,
                ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                RowTemplate = { Height = 38, Resizable = DataGridViewTriState.False },
                ScrollBars = ScrollBars.Vertical, GridColor = Color.FromArgb(55, 74, 103), EnableHeadersVisualStyles = false,
                AllowUserToOrderColumns = false
            };
            processGrid.ColumnHeadersDefaultCellStyle.BackColor = LiquidGlassTheme.WindowRaised;
            processGrid.ColumnHeadersDefaultCellStyle.ForeColor = LiquidGlassTheme.SecondaryText;
            processGrid.ColumnHeadersDefaultCellStyle.SelectionBackColor = LiquidGlassTheme.WindowRaised;
            processGrid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold);
            processGrid.ColumnHeadersDefaultCellStyle.Padding = new Padding(12, 0, 8, 0);
            processGrid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            processGrid.DefaultCellStyle.BackColor = LiquidGlassTheme.Window;
            processGrid.DefaultCellStyle.ForeColor = LiquidGlassTheme.Text;
            processGrid.DefaultCellStyle.SelectionBackColor = LiquidGlassTheme.GlassInset;
            processGrid.DefaultCellStyle.SelectionForeColor = LiquidGlassTheme.Text;
            processGrid.DefaultCellStyle.Font = new Font("Segoe UI", 9F);
            processGrid.DefaultCellStyle.Padding = new Padding(12, 0, 8, 0);
            processGrid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            processGrid.AlternatingRowsDefaultCellStyle.BackColor = LiquidGlassTheme.WindowRaised;
            processGrid.AlternatingRowsDefaultCellStyle.ForeColor = LiquidGlassTheme.Text;
            processGrid.AlternatingRowsDefaultCellStyle.SelectionBackColor = LiquidGlassTheme.GlassInset;
            processGrid.AlternatingRowsDefaultCellStyle.SelectionForeColor = LiquidGlassTheme.Text;
            processGrid.Columns.Add("process", "Process");
            processGrid.Columns.Add("memory", "Working set");
            processGrid.Columns.Add("private", "Private memory");
            processGrid.Columns.Add("pid", "PID");
            processGrid.Columns[0].FillWeight = 38F;
            processGrid.Columns[1].FillWeight = 24F;
            processGrid.Columns[2].FillWeight = 24F;
            processGrid.Columns[3].FillWeight = 14F;
            processGrid.Columns[3].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            processGrid.Columns[3].HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            processGrid.Columns[1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            processGrid.Columns[2].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            processCard.Controls.Add(processGrid);
            processGrid.SelectionChanged += delegate { UpdateCloseApplicationButton(); };
            processCard.Resize += delegate { processGrid.Width = Math.Max(220, processCard.ClientSize.Width - 24); processGrid.Height = Math.Max(100, processCard.ClientSize.Height - 58); processHeading.Width = Math.Max(180, processCard.ClientSize.Width - closeApplicationButton.Width - 40); closeApplicationButton.Left = Math.Max(12, processCard.ClientSize.Width - closeApplicationButton.Width - 12); };
            GlassWindowEffects.ApplyDarkScrollbars(processGrid);

            workingSetsCheckbox = workingSets;
            workingSetsCheckbox.CheckedChanged += delegate { UpdateStatusText(); };
            this.thresholdCaption = thresholdCaption;
            this.cooldownCaption = cooldownCaption;
            this.areasHeading = areasHeading;
            this.autoHeading = autoHeading;
            this.adminAreaHeading = adminAreaHeading;
            this.workingSetsHelp = workingSetsHelp;

            notificationApplicationIcon = CreateNotificationIcon();
            notificationIcon = new NotifyIcon { Icon = notificationApplicationIcon, Visible = showNotifications.Checked, Text = "Network & System Monitor" };
            showNotifications.CheckedChanged += delegate { UpdateNotificationIconVisibility(); };
            refreshTimer = new System.Windows.Forms.Timer { Interval = 2000 };
            refreshTimer.Tick += delegate { RefreshSnapshot(); };
            VisibleChanged += delegate
            {
                if (!Visible || IsDisposed || !IsHandleCreated) return;
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (IsDisposed || !Visible) return;
                        if (processGridNeedsRefresh) RenderProcessGrid(processSnapshots);
                        if ((DateTime.Now - lastProcessRefresh).TotalSeconds >= 5) RefreshProcessList();
                    }));
                }
                catch (InvalidOperationException) { }
            };
            SizeChanged += delegate
            {
                content.Width = Math.Max(600, ClientSize.Width - 48);
                optimizeButton.Location = new Point(Math.Max(0, content.ClientSize.Width - optimizeButton.Width - 4), 0);
            };
            optimizeButton.Location = new Point(Math.Max(0, content.ClientSize.Width - optimizeButton.Width - 4), 0);
            Disposed += delegate { refreshTimer.Stop(); refreshTimer.Dispose(); notificationIcon.Visible = false; notificationIcon.Dispose(); notificationApplicationIcon.Dispose(); closeApplicationTip.Dispose(); adminHelper.Dispose(); };
            RefreshLanguage();
            RefreshSnapshot();
            refreshTimer.Start();
        }

        private static Icon CreateNotificationIcon()
        {
            try
            {
                Icon applicationIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (applicationIcon != null) return applicationIcon;
            }
            catch { }
            return (Icon)SystemIcons.Application.Clone();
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
            heading.Text = Localization.Pair(language, "Memory", "Memoria RAM");
            subtitle.Text = Localization.Pair(language, "Monitor RAM and trim inactive apps only when memory pressure is sustained.", "Monitorizează RAM-ul și eliberează memoria aplicațiilor inactive numai când este nevoie.");
            optimizeButton.Text = Localization.Pair(language, "Optimize now", "Optimizează acum");
            totalValue.Text = Localization.Pair(language, "of total physical memory", "din memoria fizică totală");
            areasHeading.Text = Localization.Pair(language, "Areas", "Zone");
            workingSetsCheckbox.Text = Localization.Pair(language, "Working sets", "Seturi de lucru");
            workingSetsHelp.Text = Localization.Pair(language, "Trim resident pages from background apps. Apps stay open; some data may reload more slowly.", "Eliberează pagini rezidente din aplicațiile de fundal. Nu închide programe; unele date pot fi reîncărcate mai lent.");
            adminAreaHeading.Text = Localization.Pair(language, "The Admin helper can trim background apps denied to normal access. Windows manages its own caches; they are not forcibly purged.", "Helperul Admin poate optimiza aplicații de fundal la care accesul normal este refuzat. Cache-urile Windows sunt gestionate de sistem și nu sunt golite forțat.");
            adminHelperButton.Text = adminHelper.IsConnected ? Localization.Pair(language, "Admin helper active", "Helper Admin activ") : Localization.Pair(language, "Start Admin helper", "Pornește helperul Admin");
            adminHelperButton.Enabled = !adminHelper.IsConnected;
            closeApplicationButton.Text = Localization.Pair(language, "Close selected app", "Închide aplicația selectată");
            closeApplicationTip.SetToolTip(closeApplicationButton, Localization.Pair(language, "Only apps with a user window can be closed. A normal close is attempted first; force stop needs separate confirmation.", "Închide numai aplicațiile cu fereastră. Mai întâi încearcă salvarea normală; oprirea forțată cere o confirmare separată."));
            autoHeading.Text = Localization.Pair(language, "Auto optimize", "Optimizare automată");
            autoOptimize.Text = Localization.Pair(language, "When available RAM stays below threshold", "Când RAM-ul disponibil scade sub prag");
            thresholdCaption.Text = Localization.Pair(language, "Available RAM threshold (%)", "Prag RAM disponibil (%)");
            cooldownCaption.Text = Localization.Pair(language, "Minimum interval between optimizations (minutes)", "Interval minim între optimizări (minute)");
            showNotifications.Text = Localization.Pair(language, "Notify when memory is reclaimed", "Notifică atunci când se eliberează memorie");
            processHeading.Text = Localization.Pair(language, "Largest processes", "Procese cu cel mai mare consum RAM");
            processGrid.Columns[0].HeaderText = Localization.Pair(language, "Process", "Proces");
            processGrid.Columns[1].HeaderText = Localization.Pair(language, "Working set", "Memorie rezidentă");
            processGrid.Columns[2].HeaderText = Localization.Pair(language, "Private memory", "Memorie privată");
            processGrid.Columns[3].HeaderText = "PID";
            UpdateStatusText();
        }

        private void RefreshSnapshot()
        {
            MemorySnapshot snapshot = ReadMemorySnapshot();
            if (snapshot == null)
            {
                latestSnapshot = null;
                if (Visible)
                {
                    availableValue.Text = "—";
                    totalValue.Text = Localization.Pair(language, "Windows could not read memory status.", "Windows nu a putut citi starea memoriei.");
                }
                return;
            }
            latestSnapshot = snapshot;
            if (Visible && !adminHelper.IsConnected && !adminHelperButton.Enabled)
            {
                adminHelperButton.Enabled = true;
                adminHelperButton.Text = Localization.Pair(language, "Start Admin helper", "Pornește helperul Admin");
            }
            double availablePercent = snapshot.TotalBytes == 0 ? 0 : snapshot.AvailableBytes * 100.0 / snapshot.TotalBytes;
            if (Visible)
            {
                availableValue.Text = MemoryOptimizerPolicy.FormatBytes(snapshot.AvailableBytes, language) + " " + Localization.Pair(language, "available", "disponibili");
                totalValue.Text = MemoryOptimizerPolicy.FormatBytes(snapshot.TotalBytes, language) + " " + Localization.Pair(language, "total RAM", "memorie totală");
                usageValue.Text = Localization.Pair(language, "In use: ", "Utilizată: ") + MemoryOptimizerPolicy.FormatBytes((double)(snapshot.TotalBytes - Math.Min(snapshot.TotalBytes, snapshot.AvailableBytes)), language) + " · " + (100.0 - availablePercent).ToString("0", Localization.CultureFor(language)) + "%";
                detailsLabel.Text = Localization.Pair(language, "Available memory includes cached pages Windows can reuse without writing them to disk.", "Memoria disponibilă include pagini cache pe care Windows le poate reutiliza fără scriere pe disc.");
                usageBar.UsedPercent = Math.Max(0, Math.Min(100, 100 - availablePercent));
            }
            history.Add(100 - availablePercent);
            if (history.Count > 60) history.RemoveAt(0);
            if (Visible)
            {
                historyChart.Values = history.ToArray();
                UpdateStatusText();
            }

            if ((DateTime.Now - lastProcessRefresh).TotalSeconds >= 5)
            {
                RefreshProcessList();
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
            if (IsDisposed || Interlocked.Exchange(ref processRefreshInProgress, 1) != 0) return;
            lastProcessRefresh = DateTime.Now;
            try
            {
                int currentProcessId;
                using (Process currentProcess = Process.GetCurrentProcess()) currentProcessId = currentProcess.Id;
                bool queued = ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        List<MemoryProcessSnapshot> current = new List<MemoryProcessSnapshot>();
                        foreach (Process process in Process.GetProcesses())
                        {
                            try
                            {
                                bool hasUserWindow = false;
                                try { hasUserWindow = process.MainWindowHandle != IntPtr.Zero && !String.IsNullOrWhiteSpace(process.MainWindowTitle); } catch { }
                                string name = process.ProcessName;
                                int processId = process.Id;
                                current.Add(new MemoryProcessSnapshot
                                {
                                    ProcessId = processId,
                                    Name = name,
                                    WorkingSetBytes = process.WorkingSet64,
                                    PrivateBytes = process.PrivateMemorySize64,
                                    StartTimeUtcTicks = process.StartTime.ToUniversalTime().Ticks,
                                    HasUserWindow = hasUserWindow,
                                    CanClose = MemoryOptimizerPolicy.CanCloseApplication(processId, currentProcessId, name, hasUserWindow)
                                });
                            }
                            catch { }
                            finally { try { process.Dispose(); } catch { } }
                        }

                        List<MemoryProcessSnapshot> topProcesses = current
                            .OrderByDescending(delegate(MemoryProcessSnapshot item) { return item.WorkingSetBytes; })
                            .Take(10)
                            .ToList();
                        if (IsDisposed || !IsHandleCreated)
                        {
                            Interlocked.Exchange(ref processRefreshInProgress, 0);
                            return;
                        }

                        bool posted = false;
                        try
                        {
                            BeginInvoke(new MethodInvoker(delegate
                            {
                                try
                                {
                                    if (!IsDisposed && !processGrid.IsDisposed) ApplyProcessList(topProcesses);
                                }
                                finally { Interlocked.Exchange(ref processRefreshInProgress, 0); }
                            }));
                            posted = true;
                        }
                        catch (InvalidOperationException) { }
                        finally
                        {
                            if (!posted) Interlocked.Exchange(ref processRefreshInProgress, 0);
                        }
                    }
                    catch { Interlocked.Exchange(ref processRefreshInProgress, 0); }
                });
                if (!queued) Interlocked.Exchange(ref processRefreshInProgress, 0);
            }
            catch { Interlocked.Exchange(ref processRefreshInProgress, 0); }
        }

        private void ApplyProcessList(List<MemoryProcessSnapshot> snapshots)
        {
            processSnapshots.Clear();
            processSnapshots.AddRange(snapshots);
            if (!Visible)
            {
                processGridNeedsRefresh = true;
                return;
            }
            RenderProcessGrid(processSnapshots);
        }

        private void RenderProcessGrid(IList<MemoryProcessSnapshot> snapshots)
        {
            if (IsDisposed || processGrid.IsDisposed || !Visible)
            {
                processGridNeedsRefresh = true;
                return;
            }
            int selectedProcessId = GetSelectedProcessId();
            int firstVisibleRow = processGrid.Rows.Count == 0 ? 0 : Math.Max(0, processGrid.FirstDisplayedScrollingRowIndex);
            processGrid.SuspendLayout();
            try
            {
                processGrid.Rows.Clear();
                foreach (MemoryProcessSnapshot item in snapshots)
                {
                    int rowIndex = processGrid.Rows.Add(item.Name, MemoryOptimizerPolicy.FormatBytes(item.WorkingSetBytes, language), MemoryOptimizerPolicy.FormatBytes(item.PrivateBytes, language), item.ProcessId.ToString(CultureInfo.InvariantCulture));
                    processGrid.Rows[rowIndex].Tag = item;
                    if (!item.CanClose) processGrid.Rows[rowIndex].Cells[0].ToolTipText = Localization.Pair(language, "This process has no safely closable app window or is protected by Windows.", "Acest proces nu are o fereastră de aplicație închisă în siguranță sau este protejat de Windows.");
                }
                processGrid.ClearSelection();
                if (processGrid.Rows.Count > 0)
                {
                    processGrid.CurrentCell = null;
                    int lastFirstVisible = Math.Max(0, processGrid.Rows.Count - Math.Max(1, processGrid.DisplayedRowCount(false)));
                    int restoredRow = Math.Min(firstVisibleRow, lastFirstVisible);
                    try { processGrid.FirstDisplayedScrollingRowIndex = restoredRow; } catch (InvalidOperationException) { }
                    if (selectedProcessId > 0)
                    {
                        foreach (DataGridViewRow row in processGrid.Rows)
                        {
                            MemoryProcessSnapshot item = row.Tag as MemoryProcessSnapshot;
                            if (item != null && item.ProcessId == selectedProcessId)
                            {
                                row.Selected = true;
                                processGrid.CurrentCell = row.Cells[0];
                                break;
                            }
                        }
                    }
                }
            }
            finally { processGrid.ResumeLayout(false); }
            processGridNeedsRefresh = false;
            processGrid.Invalidate();
            UpdateCloseApplicationButton();
        }

        private int GetSelectedProcessId()
        {
            if (processGrid.SelectedRows.Count == 0) return 0;
            MemoryProcessSnapshot item = processGrid.SelectedRows[0].Tag as MemoryProcessSnapshot;
            return item == null ? 0 : item.ProcessId;
        }

        private void UpdateCloseApplicationButton()
        {
            if (closeApplicationButton == null || closeApplicationButton.IsDisposed) return;
            MemoryProcessSnapshot selected = processGrid.SelectedRows.Count == 0 ? null : processGrid.SelectedRows[0].Tag as MemoryProcessSnapshot;
            closeApplicationButton.Enabled = !closingApplication && selected != null && selected.CanClose;
            closeApplicationButton.ForeColor = closeApplicationButton.Enabled ? LiquidGlassTheme.Text : LiquidGlassTheme.MutedText;
        }

        private void CloseSelectedApplication(object sender, EventArgs e)
        {
            MemoryProcessSnapshot selected = processGrid.SelectedRows.Count == 0 ? null : processGrid.SelectedRows[0].Tag as MemoryProcessSnapshot;
            if (selected == null || !selected.CanClose || closingApplication) return;
            bool ro = language == AppLanguage.Romanian;
            string prompt = ro
                ? "Se va cere aplicației „" + selected.Name + "” să se închidă normal. Dacă are date nesalvate, poate afișa propria întrebare de salvare. Continui?"
                : "“" + selected.Name + "” will receive a normal close request. If it has unsaved work, it may show its own save prompt. Continue?";
            if (GlassMessageDialog.Show(this, prompt, ro ? "Închide aplicația" : "Close application", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            closingApplication = true;
            UpdateCloseApplicationButton();
            stateLabel.Text = ro ? "Se solicită închiderea normală a aplicației..." : "Requesting a normal application close...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool exited = false;
                bool askForce = false;
                string failure = null;
                try
                {
                    using (Process process = Process.GetProcessById(selected.ProcessId))
                    {
                        if (!MatchesSnapshot(process, selected)) failure = ro ? "Aplicația s-a închis deja sau procesul s-a schimbat." : "The app has already exited or the process changed.";
                        else if (!process.CloseMainWindow()) failure = ro ? "Windows nu a putut trimite cererea de închidere normală." : "Windows could not send the normal close request.";
                        else
                        {
                            exited = process.WaitForExit(5000);
                            if (!exited)
                            {
                                bool stillHasWindow = false;
                                try { stillHasWindow = process.MainWindowHandle != IntPtr.Zero && !String.IsNullOrWhiteSpace(process.MainWindowTitle); } catch { }
                                askForce = stillHasWindow;
                                if (!stillHasWindow) failure = ro
                                    ? "Fereastra s-a închis, dar aplicația a rămas în fundal; nu am oprit-o forțat."
                                    : "The window closed, but the app stayed in the background; it was not force-stopped.";
                            }
                        }
                    }
                }
                catch (Exception ex) { failure = ro ? "Închiderea normală a eșuat: " + ex.Message : "The normal close failed: " + ex.Message; }
                PostToUi(delegate
                {
                    if (askForce) ConfirmForceTermination(selected, ro);
                    else FinishApplicationClose(selected, exited, failure, ro);
                });
            });
        }

        private void ConfirmForceTermination(MemoryProcessSnapshot selected, bool ro)
        {
            string prompt = String.Format(Localization.CultureFor(language), Localization.Pair(language,
                "“{0}” is still running. Force stopping it may lose unsaved work. Do you want to force stop it?", "Aplicația „{0}” încă rulează. Oprirea forțată poate duce la pierderea datelor nesalvate. Vrei să forțezi oprirea?"), selected.Name);
            if (GlassMessageDialog.Show(this, prompt, Localization.Pair(language, "Confirm force stop", "Confirmă oprirea forțată"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                FinishApplicationClose(selected, false, ro ? "Aplicația a rămas deschisă la cererea ta." : "The app was left running as requested.", ro);
                return;
            }

            stateLabel.Text = ro ? "Se încearcă oprirea forțată..." : "Attempting force stop...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool exited = false;
                string failure = null;
                try
                {
                    using (Process process = Process.GetProcessById(selected.ProcessId))
                    {
                        if (!MatchesSnapshot(process, selected)) failure = ro ? "Aplicația s-a închis deja sau procesul s-a schimbat." : "The app has already exited or the process changed.";
                        else { process.Kill(); exited = process.WaitForExit(5000); }
                    }
                }
                catch (Exception ex) { failure = ro ? "Oprirea forțată a eșuat: " + ex.Message : "Force stop failed: " + ex.Message; }
                PostToUi(delegate { FinishApplicationClose(selected, exited, failure, ro); });
            });
        }

        private static bool MatchesSnapshot(Process process, MemoryProcessSnapshot snapshot)
        {
            try
            {
                return !process.HasExited && process.Id == snapshot.ProcessId &&
                    process.StartTime.ToUniversalTime().Ticks == snapshot.StartTimeUtcTicks &&
                    process.MainWindowHandle != IntPtr.Zero && !String.IsNullOrWhiteSpace(process.MainWindowTitle);
            }
            catch { return false; }
        }

        private void FinishApplicationClose(MemoryProcessSnapshot selected, bool exited, string failure, bool ro)
        {
            closingApplication = false;
            RefreshProcessList();
            stateLabel.Text = failure ?? (exited
                ? (ro ? "Aplicația „" + selected.Name + "” s-a închis." : "“" + selected.Name + "” closed.")
                : (ro ? "Procesul încă rulează; nu a fost oprit." : "The process is still running; it was not stopped."));
            UpdateCloseApplicationButton();
        }

        private void PostToUi(MethodInvoker callback)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(callback); }
            catch (InvalidOperationException) { }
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
            if (optimizing || gameSessionActive) return;
            if (!workingSetsCheckbox.Checked)
            {
                stateLabel.Text = language == AppLanguage.Romanian ? "Optimizarea seturilor de lucru este dezactivată." : "Working set optimization is disabled.";
                return;
            }
            int currentPid = Process.GetCurrentProcess().Id;
            int foregroundPid = GetForegroundProcessId();
            bool foregroundFullScreen = IsForegroundFullScreen();
            AppLanguage operationLanguage = language;
            bool notify = showNotifications.Checked;
            List<MemoryProcessSnapshot> candidates = processSnapshots
                .Where(delegate(MemoryProcessSnapshot item) { return MemoryOptimizerPolicy.CanTrimProcess(item.ProcessId, currentPid, foregroundPid, item.Name); })
                .OrderByDescending(delegate(MemoryProcessSnapshot item) { return item.WorkingSetBytes; })
                .Take(MemoryOptimizerPolicy.MaximumProcessesPerPass).ToList();
            optimizing = true;
            stateLabel.Text = operationLanguage == AppLanguage.Romanian ? "Se optimizează memoria în fundal…" : "Optimizing memory in the background…";
            bool queued = ThreadPool.QueueUserWorkItem(delegate
            {
                long estimatedBytes = 0;
                int measured = 0;
                int success = 0;
                Exception failure = null;
                try
                {
                    List<MemoryProcessSnapshot> elevatedCandidates = new List<MemoryProcessSnapshot>();
                    foreach (MemoryProcessSnapshot candidate in candidates)
                    {
                        IntPtr handle = OpenProcess(0x0100 | 0x1000, false, candidate.ProcessId);
                        if (handle == IntPtr.Zero) { elevatedCandidates.Add(candidate); continue; }
                        try
                        {
                            if (!MatchesCreationTime(handle, candidate.StartTimeUtcTicks) || candidate.ProcessId == GetForegroundProcessId()) continue;
                            using (Process process = Process.GetProcessById(candidate.ProcessId))
                            {
                                long before = process.WorkingSet64;
                                if (!EmptyWorkingSet(handle)) { elevatedCandidates.Add(candidate); continue; }
                                success++;
                                process.Refresh();
                                estimatedBytes += Math.Max(0, before - process.WorkingSet64);
                                measured++;
                            }
                        }
                        catch (InvalidOperationException) { }
                        catch (ArgumentException) { }
                        catch (System.ComponentModel.Win32Exception) { }
                        finally { CloseHandle(handle); }
                    }
                    if (adminHelper.IsConnected && elevatedCandidates.Count > 0)
                    {
                        MemoryAdminTrimResult elevated = adminHelper.Trim(currentPid, foregroundPid, foregroundFullScreen, elevatedCandidates.ToArray());
                        success += elevated.ProcessCount;
                        measured += elevated.MeasuredCount;
                        estimatedBytes += elevated.EstimatedBytes;
                    }
                }
                catch (Exception ex) { failure = ex; }

                long resultBytes = estimatedBytes;
                int resultCount = success;
                Exception resultFailure = failure;
                PostToUi(delegate
                {
                    optimizing = false;
                    if (IsDisposed) return;
                    if (resultFailure != null)
                    {
                        stateLabel.Text = (operationLanguage == AppLanguage.Romanian ? "Optimizarea a eșuat: " : "Optimization failed: ") + resultFailure.Message;
                        return;
                    }
                    lastOptimization = DateTime.Now;
                    lowMemorySince = null;
                    string amount = MemoryOptimizerPolicy.FormatBytes(resultBytes, operationLanguage);
                    string message = resultCount == 0
                        ? (operationLanguage == AppLanguage.Romanian ? "Nu am putut elibera seturi de lucru: procesele eligibile sunt protejate sau nu permit accesul." : "No working sets were trimmed: eligible processes were protected or denied access.")
                        : (operationLanguage == AppLanguage.Romanian ? "RAM rezident eliberat estimativ: " : "Estimated resident RAM reclaimed: ") + amount + " · " + resultCount + (operationLanguage == AppLanguage.Romanian ? " procese de fundal" : " background processes");
                    if (measured < resultCount) message += " · " + Localization.Pair(operationLanguage, "Partial measurement", "Măsurare parțială");
                    stateLabel.Text = (automatic ? (operationLanguage == AppLanguage.Romanian ? "Optimizare automată · " : "Automatic optimization · ") : String.Empty) + message;
                    if (notify && resultCount > 0 && resultBytes >= 64L * 1024L * 1024L)
                    {
                        notificationIcon.BalloonTipTitle = operationLanguage == AppLanguage.Romanian ? "Network & System Monitor · Memorie" : "Network & System Monitor · Memory";
                        notificationIcon.BalloonTipText = message.Length > 240 ? message.Substring(0, 237) + "..." : message;
                        notificationIcon.ShowBalloonTip(4000);
                    }
                    RefreshProcessList();
                    lastProcessRefresh = DateTime.Now;
                });
            });
            if (!queued)
            {
                optimizing = false;
                stateLabel.Text = operationLanguage == AppLanguage.Romanian ? "Optimizarea nu a putut porni în fundal." : "Memory optimization could not start in the background.";
            }
        }

        private void StartAdminHelper(object sender, EventArgs e)
        {
            adminHelperButton.Enabled = false;
            stateLabel.Text = language == AppLanguage.Romanian ? "Solicit aprobarea UAC pentru helperul de memorie..." : "Requesting UAC approval for the memory helper...";
            AppLanguage operationLanguage = language;
            bool queued = ThreadPool.QueueUserWorkItem(delegate
            {
                Exception failure = null;
                try
                {
                    if (IsDisposed) return;
                    adminHelper.Start();
                    if (IsDisposed) { adminHelper.Dispose(); return; }
                }
                catch (Exception ex) { failure = ex; try { adminHelper.Dispose(); } catch { } }
                Exception startFailure = failure;
                PostToUi(delegate
                {
                    if (IsDisposed) return;
                    if (startFailure == null)
                    {
                        adminHelperButton.Text = operationLanguage == AppLanguage.Romanian ? "Helper Admin activ" : "Admin helper active";
                        stateLabel.Text = operationLanguage == AppLanguage.Romanian
                            ? "Helperul rulează cu drepturi Administrator pentru această sesiune. Îl poți opri închizând aplicația."
                            : "The helper is elevated for this app session. Close the app to stop it.";
                        return;
                    }
                    adminHelperButton.Enabled = true;
                    System.ComponentModel.Win32Exception win32 = startFailure as System.ComponentModel.Win32Exception;
                    stateLabel.Text = win32 != null && win32.NativeErrorCode == 1223
                        ? (operationLanguage == AppLanguage.Romanian ? "Solicitarea UAC a fost anulată; optimizarea normală rămâne disponibilă." : "UAC was cancelled; standard optimization remains available.")
                        : (operationLanguage == AppLanguage.Romanian ? "Helperul Admin nu a putut porni: " : "The Admin helper could not start: ") + startFailure.Message;
                });
            });
            if (!queued)
            {
                adminHelperButton.Enabled = true;
                stateLabel.Text = operationLanguage == AppLanguage.Romanian ? "Helperul Admin nu a putut porni în fundal." : "The Admin helper could not start in the background.";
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
            if (gameSessionActive)
            {
                stateLabel.Text = ro ? "Optimizarea RAM este suspendată cât timp rulează jocul." : "RAM optimization is paused while the game is running.";
                return;
            }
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
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = LiquidGlassTheme.Window;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 1, Math.Max(0, ClientSize.Width - 1), Math.Max(1, ClientSize.Height - 2));
            if (bounds.Width < 2) return;
            int radius = Math.Max(2, bounds.Height / 2);
            using (System.Drawing.Drawing2D.GraphicsPath trackPath = RoundedTrack(bounds, radius))
            using (SolidBrush track = new SolidBrush(Color.FromArgb(150, 6, 10, 15))) e.Graphics.FillPath(track, trackPath);
            int width = (int)Math.Round(bounds.Width * usedPercent / 100.0);
            if (width > 0)
            {
                Rectangle fillBounds = new Rectangle(bounds.Left, bounds.Top, Math.Min(bounds.Width, Math.Max(bounds.Height, width)), bounds.Height);
                using (System.Drawing.Drawing2D.GraphicsPath fillPath = RoundedTrack(fillBounds, radius))
                using (System.Drawing.Drawing2D.LinearGradientBrush fill = new System.Drawing.Drawing2D.LinearGradientBrush(fillBounds, usedPercent >= 90 ? LiquidGlassTheme.Danger : LiquidGlassTheme.SapphireHover, usedPercent >= 90 ? LiquidGlassTheme.Danger : LiquidGlassTheme.Sapphire, 0F))
                    e.Graphics.FillPath(fill, fillPath);
            }
            base.OnPaint(e);
        }

        private static System.Drawing.Drawing2D.GraphicsPath RoundedTrack(Rectangle bounds, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 90, 180);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 180);
            path.CloseFigure();
            return path;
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
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            graphics.Clear(LiquidGlassTheme.Window);
            if (ClientSize.Width < 80 || ClientSize.Height < 70) return;
            Rectangle bounds = new Rectangle(2, 2, ClientSize.Width - 5, ClientSize.Height - 5);
            using (System.Drawing.Drawing2D.GraphicsPath card = RoundedChartPath(bounds, 16))
            using (System.Drawing.Drawing2D.LinearGradientBrush background = new System.Drawing.Drawing2D.LinearGradientBrush(bounds, Color.FromArgb(255, 25, 37, 55), Color.FromArgb(255, 9, 13, 22), 90F))
            using (Pen outline = new Pen(Color.FromArgb(115, 139, 149, 161)))
            {
                graphics.FillPath(background, card);
                graphics.DrawPath(outline, card);
            }
            string title = language == AppLanguage.Romanian ? "Memorie RAM utilizată · ultimele 2 minute" : "Memory in use · last 2 minutes";
            using (SolidBrush titleBrush = new SolidBrush(LiquidGlassTheme.SecondaryText))
            using (Font titleFont = new Font("Segoe UI Semibold", 8F, FontStyle.Bold))
            using (SolidBrush accent = new SolidBrush(LiquidGlassTheme.Sapphire))
            {
                graphics.FillEllipse(accent, 15, 15, 6, 6);
                graphics.DrawString(title, titleFont, titleBrush, 28, 10);
            }
            Rectangle plot = new Rectangle(54, 35, Math.Max(1, ClientSize.Width - 72), Math.Max(1, ClientSize.Height - 52));
            int[] levels = new[] { 100, 67, 33, 0 };
            using (Pen grid = new Pen(Color.FromArgb(52, 200, 210, 221)))
            using (SolidBrush axis = new SolidBrush(LiquidGlassTheme.MutedText))
            using (Font axisFont = new Font("Segoe UI", 7F))
                for (int i = 0; i < levels.Length; i++)
                {
                    int y = plot.Top + i * plot.Height / (levels.Length - 1);
                    graphics.DrawLine(grid, plot.Left, y, plot.Right, y);
                    graphics.DrawString(levels[i].ToString(CultureInfo.InvariantCulture) + "%", axisFont, axis, 13, y - 7);
                }
            if (values.Length > 1)
            {
                PointF[] points = new PointF[values.Length];
                for (int i = 0; i < values.Length; i++)
                {
                    float x = plot.Left + (float)i * plot.Width / (values.Length - 1);
                    float y = plot.Bottom - (float)Math.Max(0, Math.Min(100, values[i])) * plot.Height / 100F;
                    points[i] = new PointF(x, y);
                }
                using (System.Drawing.Drawing2D.GraphicsPath area = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    area.AddLines(points);
                    area.AddLine(points[points.Length - 1], new PointF(points[points.Length - 1].X, plot.Bottom));
                    area.AddLine(new PointF(points[0].X, plot.Bottom), points[0]);
                    area.CloseFigure();
                    using (System.Drawing.Drawing2D.LinearGradientBrush fill = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(plot.Left, plot.Top, plot.Width, plot.Height), Color.FromArgb(48, LiquidGlassTheme.Sapphire), Color.FromArgb(0, LiquidGlassTheme.Sapphire), 90F))
                        graphics.FillPath(fill, area);
                }
                using (Pen glow = new Pen(Color.FromArgb(45, LiquidGlassTheme.Sapphire), 6F))
                using (Pen line = new Pen(LiquidGlassTheme.Sapphire, 2F))
                {
                    glow.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                    line.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                    graphics.DrawLines(glow, points);
                    graphics.DrawLines(line, points);
                }
            }
            base.OnPaint(e);
        }

        private static System.Drawing.Drawing2D.GraphicsPath RoundedChartPath(Rectangle bounds, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
