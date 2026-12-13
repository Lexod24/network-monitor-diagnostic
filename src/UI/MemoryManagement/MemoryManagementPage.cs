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
    internal sealed partial class MemoryManagementPage : LiquidBackdropPanel
    {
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
        private MemorySnapshot latestSnapshot;
        private bool optimizing;
        private bool gameSessionActive;
        internal bool GameSessionActive {
            get { return gameSessionActive; }
            set { gameSessionActive = value; if (value) stateLabel.Text = language == AppLanguage.Romanian ? "Optimizarea automată RAM este suspendată cât timp rulează jocul." : "Automatic RAM optimization is paused while the game is running."; else UpdateStatusText(); }
        }
        private bool closingApplication;
        private bool networkAlertsEnabled;

        private readonly IMemoryProcesses processes;
        private readonly IMemoryEnvironment environment;
        private readonly IWorkingSetAccess access;
        private readonly MemorySchedule schedule;
        private readonly MemoryApplications applications;

        internal MemoryManagementPage() : this(new WindowsMemory(), new WindowsMemoryProcesses(), new MemoryHelper()) { }

        private MemoryManagementPage(WindowsMemory windows, IMemoryProcesses processes, IMemoryHelper helper)
            : this(windows, windows, processes, helper) { }

        internal MemoryManagementPage(IMemoryEnvironment environment, IWorkingSetAccess access,
            IMemoryProcesses processes, IMemoryHelper helper)
        {
            this.processes = processes;
            this.environment = environment;
            this.access = access;
            adminHelper = helper;
            schedule = new MemorySchedule(environment);
            applications = new MemoryApplications(processes);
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
            thresholdInput.ValueChanged += delegate { schedule.ResetThreshold(); UpdateStatusText(); };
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
                        if (schedule.RefreshDue) RefreshProcessList();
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

        private readonly CheckBox workingSetsCheckbox;
        private readonly Label thresholdCaption;
        private readonly Label cooldownCaption;
        private readonly Label areasHeading;
        private readonly Label autoHeading;
        private readonly Label processHeading;
        private readonly Label adminAreaHeading;
        private readonly Label workingSetsHelp;
        private readonly GlassButton adminHelperButton;
        private readonly IMemoryHelper adminHelper;
    }
}
