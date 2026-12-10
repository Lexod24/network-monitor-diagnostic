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
    internal sealed class MainForm : Form
    {
        private const int MaximumRetainedSessionSamples = 24 * 60 * 60 / 5;
        private const int SessionSamplePruneBatch = 256;
        private readonly GlassButton startStopButton;
        private readonly GlassButton openLogsButton;
        private readonly GlassButton connectionHistoryButton;
        private readonly GlassButton copyReportButton;
        private readonly GlassButton routeTraceButton;
        private readonly GlassButton loadLatencyButton;
        private readonly GlassButton aiButton;
        private readonly GlassButton disconnectAiButton;
        private readonly GlassButton aiSettingsButton;
        private readonly GlassButton appSettingsButton;
        private readonly Label statusLabel;
        private readonly Label wifiLabel;
        private readonly Label signalLabel;
        private readonly Label gatewayLabel;
        private readonly Label internetLabel;
        private readonly Label internetDetailTitle;
        private readonly Label internetDetailLabel;
        private readonly Label dnsLabel;
        private readonly Label downloadLabel;
        private readonly Label uploadLabel;
        private readonly DataGridView grid;
        private readonly LatencyChartPanel latencyChart;
        private readonly ConnectionRoutePanel routePanel;
        private readonly TextBox diagnosisBox;
        private readonly GlassComboBox languageSelector;
        private readonly Label headingLabel;
        private readonly Label headerSubtitle;
        private readonly Label heroEyebrow;
        private readonly Label metricHeading;
        private readonly Label metricNote;
        private readonly Label activityTitle;
        private readonly Label footerLabel;
        private readonly UpdateProgressStrip updateProgress;
        private readonly Label aiStatusLabel;
        private readonly SoftSurfacePanel diagnosisGroup;
        private readonly Label diagnosisHeading;
        private readonly GlassButton diagnosisCloseButton;
        private readonly SoftSurfacePanel aiExplanationGroup;
        private readonly Label aiExplanationHeading;
        private readonly TextBox aiExplanationBox;
        private readonly GlassButton aiExplanationCloseButton;
        private readonly Label overviewSummary;
        private readonly Label viewTitle;
        private readonly Label sidebarBrandTitle;
        private readonly GlassButton monitorViewButton;
        private readonly GlassButton reportViewButton;
        private readonly GlassButton speedTestViewButton;
        private readonly GlassButton systemViewButton;
        private readonly GlassButton memoryViewButton;
        private readonly GlassButton cleanupViewButton;
        private readonly GlassButton gameBoosterViewButton;
        private readonly Panel monitorPage;
        private readonly AutoScrollWheelFilter scrollWheelFilter;
        private readonly ResponsiveFontScaleController responsiveFontScaler;
        private readonly Panel reportPage;
        private readonly SpeedTestPage speedTestPage;
        private readonly SystemHealthPage systemPage;
        private readonly MemoryManagementPage memoryPage;
        private readonly TemporaryCleanupPage cleanupPage;
        private readonly GameBoosterPage gameBoosterPage;
        private readonly ConnectionHistoryPage connectionHistoryPage;
        private readonly Panel viewHost;
        private readonly Panel overviewHeader;
        private Control activeWorkspacePage;
        private readonly Panel monitorStack;
        private readonly Panel settingsPage;
        private readonly GlassButton settingsViewButton;
        private readonly Label settingsHeading;
        private readonly Label settingsSubtitle;
        private readonly Label settingsActionsTitle;
        private readonly Label overviewMonitoringText;
        private readonly Panel overviewMonitoringPill;
        private readonly StatusDotControl overviewMonitoringDot;
        private readonly ConnectionStatusGlow connectionGlow;
        private readonly TableLayoutPanel metricsLayout;
        private readonly Label wifiTitle;
        private readonly Label signalTitle;
        private readonly Label gatewayTitle;
        private readonly Label internetTitle;
        private readonly Label dnsTitle;
        private readonly Label downloadTitle;
        private readonly Label uploadTitle;
        private readonly Label reportIntro;
        private readonly Label reportEyebrow;
        private AppLanguage language = AppLanguage.English;
        private bool deferLanguageChange;
        private bool connectionAlertsEnabled = true;
        private readonly ConnectionAlertTracker connectionAlertTracker = new ConnectionAlertTracker();
        private readonly object samplesGate = new object();
        private readonly List<Sample> samples = new List<Sample>();
        private bool sessionSamplesTruncated;
        private DateTimeOffset? lastMonitorSampleRendered;
        private System.Threading.Timer timer;
        private int sampling;
        private long lastStartStopActionTicks;
        private volatile bool monitoring;
        private bool exitCleanupInProgress;
        private bool exitCleanupCompleted;
        private bool awaitingInitialSample;
        private DateTimeOffset nextDnsCheck;
        private bool updateCheckStarted;
        private bool updateInstallStarted;
        private UpdateProgressStage updateProgressStage;
        private Version updateProgressVersion;
        private System.Windows.Forms.Timer updateCheckTimer;
        private UpdateManifest pendingUpdate;
        private Version lastPromptedUpdateVersion;
        private Version lastMonitoringNoticeVersion;
        private bool reportPreparing;
        private bool reportReady;
        private bool aiSignInInProgress;
        private bool aiDisconnectInProgress;
        private bool aiAnalysisInProgress;
        private bool routeTraceInProgress;
        private bool loadLatencyInProgress;
        private DateTime lastOpenLogsLaunchUtc = DateTime.MinValue;
        private readonly List<LoadLatencySessionMarker> loadLatencyMarkers = new List<LoadLatencySessionMarker>();
        private string reportAiExplanation;
        private string reportAiProvider;
        private string reportAiFailureDetails;
        private bool reportAiDismissed;
        private bool reportAiAttempted;
        private bool reportAiFailed;
        private AppLanguage reportAiLanguage = AppLanguage.English;

        public MainForm(bool enableGameBoosterMonitoring = true)
        {
            language = LoadPreferredLanguage();
            GlassMessageDialog.SetLanguage(language);
            EnsureDefaultStartupSetting();
            connectionAlertsEnabled = IsConnectionAlertsEnabled();
            try { this.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { }
            Text = Localization.Get(language, "AppTitle") + " · v" + AppVersion.Current;
            StartPosition = FormStartPosition.CenterScreen;
            Rectangle workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
            MinimumSize = new Size(Math.Min(980, Math.Max(640, workArea.Width - 40)), Math.Min(700, Math.Max(540, workArea.Height - 40)));
            ClientSize = new Size(Math.Min(1480, Math.Max(MinimumSize.Width, workArea.Width - 40)), Math.Min(940, Math.Max(MinimumSize.Height, workArea.Height - 40)));
            Font = new Font("Segoe UI", 9F);
            BackColor = LiquidGlassTheme.Window;

            TableLayoutPanel appShell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty, Padding = Padding.Empty };
            appShell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 18F));
            appShell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 82F));
            appShell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            Controls.Add(appShell);
            Panel navigation = new Panel { Name = "AppNavigationSidebar", Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            appShell.Controls.Add(navigation, 0, 0);
            TableLayoutPanel navigationLayout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty, Padding = Padding.Empty };
            navigationLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            navigationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 168F));
            navigationLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            navigationLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));
            navigation.Controls.Add(navigationLayout);
            Panel navigationHeader = new Panel { Name = "AppNavigationHeader", Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            Panel navigationMenu = new Panel { Name = "AppNavigationMenu", Dock = DockStyle.Fill, AutoScroll = true, AutoScrollMargin = new Size(0, 8), BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            Panel navigationFooter = new Panel { Name = "AppNavigationFooter", Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            navigationLayout.Controls.Add(navigationHeader, 0, 0);
            navigationLayout.Controls.Add(navigationMenu, 0, 1);
            navigationLayout.Controls.Add(navigationFooter, 0, 2);
            Panel workspace = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.Window };
            appShell.Controls.Add(workspace, 1, 0);

            PictureBox brandLogo = new PictureBox { Name = "AppBrandLogo", Location = new Point(0, 10), Size = new Size(84, 84), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent, Image = LoadEmbeddedBrandLogo() };
            navigationHeader.Controls.Add(brandLogo);
            sidebarBrandTitle = new Label { Name = "AppBrandTitle", Text = "Network & System\nMonitor", Location = new Point(12, 96), Size = new Size(Math.Max(120, navigationHeader.ClientSize.Width - 24), 42), Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter, ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
            navigationHeader.Controls.Add(sidebarBrandTitle);
            Panel brandRule = new Panel { Name = "AppSidebarDivider", Location = new Point(20, 151), Size = new Size(Math.Max(120, navigationHeader.ClientSize.Width - 40), 1), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = LiquidGlassTheme.Stroke };
            navigationHeader.Controls.Add(brandRule);
            Label versionLabel = new Label { Name = "AppVersion", Text = "v" + AppVersion.Current, AutoSize = true, Location = new Point(28, 27), ForeColor = LiquidGlassTheme.MutedText, Font = new Font("Segoe UI", 9F) };
            navigationFooter.Controls.Add(versionLabel);
            SidebarWaveControl sidebarWave = new SidebarWaveControl { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised };
            navigationFooter.Controls.Add(sidebarWave);
            sidebarWave.SendToBack();
            versionLabel.BringToFront();

            overviewHeader = new LiquidBackdropPanel { Name = "OverviewHeader", Dock = DockStyle.Top, Height = 132, BackColor = LiquidGlassTheme.WindowRaised, Padding = new Padding(28, 12, 24, 0) };
            workspace.Controls.Add(overviewHeader);

            headingLabel = new Label { Text = Localization.Get(language, "Heading"), Font = new Font("Segoe UI Semibold", 25F, FontStyle.Bold), AutoSize = true, Location = new Point(30, 21), ForeColor = LiquidGlassTheme.Text };
            overviewHeader.Controls.Add(headingLabel);
            headerSubtitle = new Label { Text = Localization.Get(language, "HeaderSubtitle"), Font = new Font("Segoe UI", 11F), AutoSize = true, Location = new Point(32, 63), ForeColor = LiquidGlassTheme.SecondaryText };
            overviewHeader.Controls.Add(headerSubtitle);

            languageSelector = new GlassComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Size = new Size(180, 32) };
            PopulateLanguageOptions(languageSelector, language);
            languageSelector.SelectedIndex = (int)language;
            languageSelector.SelectedIndexChanged += LanguageChanged;

            overviewMonitoringPill = new Panel { Size = new Size(174, 42), Anchor = AnchorStyles.Top | AnchorStyles.Right, Location = new Point(0, 76), BackColor = Color.Transparent };
            overviewHeader.Controls.Add(overviewMonitoringPill);
            overviewMonitoringDot = new StatusDotControl { Location = new Point(18, 15), Size = new Size(14, 14), Color = LiquidGlassTheme.SecondaryText };
            overviewMonitoringPill.Controls.Add(overviewMonitoringDot);
            overviewMonitoringText = new Label { Location = new Point(42, 6), Size = new Size(122, 30), Font = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Good, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, BackColor = Color.Transparent };
            overviewMonitoringPill.Controls.Add(overviewMonitoringText);
            overviewMonitoringPill.Paint += delegate(object sender, PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                Rectangle r = new Rectangle(1, 1, overviewMonitoringPill.Width - 3, overviewMonitoringPill.Height - 3);
                Color statusColor = monitoring ? LiquidGlassTheme.Good : Color.FromArgb(120, 139, 158);
                using (GraphicsPath path = BuildRoundedPath(r, 18))
                using (SolidBrush fill = new SolidBrush(Color.FromArgb(30, statusColor)))
                using (Pen edge = new Pen(Color.FromArgb(135, statusColor))) { e.Graphics.FillPath(fill, path); e.Graphics.DrawPath(edge, path); }
            };
            overviewHeader.Resize += delegate { overviewMonitoringPill.Location = new Point(Math.Max(20, overviewHeader.ClientSize.Width - overviewMonitoringPill.Width - 30), 76); };
            overviewMonitoringPill.Location = new Point(Math.Max(20, overviewHeader.ClientSize.Width - overviewMonitoringPill.Width - 30), 76);

            routeTraceButton = CreateToolbarButton(Localization.Get(language, "RouteTraceButton"), 132);
            routeTraceButton.Click += RouteTraceClicked;
            loadLatencyButton = CreateToolbarButton(Localization.Get(language, "LoadButton"), 156);
            loadLatencyButton.Click += LoadLatencyClicked;
            openLogsButton = CreateToolbarButton(Localization.Get(language, "OpenLogs"), 118);
            openLogsButton.Click += OpenLogsClicked;
            connectionHistoryButton = CreateToolbarButton(Localization.Get(language, "HistoryOpen"), 124);
            connectionHistoryButton.Click += delegate { ShowConnectionHistoryView(); };
            copyReportButton = CreateToolbarButton(Localization.Get(language, "CopyReport"), 132);
            copyReportButton.Click += CopyReportClicked;
            aiSettingsButton = CreateToolbarButton(Localization.Get(language, "AISettings"), 170);
            aiSettingsButton.Click += AiSettingsClicked;
            appSettingsButton = CreateToolbarButton(language == AppLanguage.Romanian ? "Setări aplicație" : "App settings", 170);
            appSettingsButton.Click += AppSettingsClicked;
            aiButton = CreateToolbarButton(Localization.Get(language, "ContinueChatGPT"), 184);
            aiButton.Click += AiButtonClicked;
            disconnectAiButton = CreateToolbarButton(Localization.Get(language, "DisconnectChatGPT"), 142);
            disconnectAiButton.Click += DisconnectAiClicked;
            aiStatusLabel = new Label { AutoSize = false, Size = new Size(240, 30), TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI", 8.5F), ForeColor = Color.FromArgb(111, 118, 128), Margin = new Padding(6, 4, 0, 0), AutoEllipsis = true };

            viewTitle = new Label { Text = Localization.Pair(language, "WORKSPACE", "PAGINI"), AutoSize = true, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), ForeColor = LiquidGlassTheme.MutedText, Location = new Point(22, 12) };
            navigationMenu.Controls.Add(viewTitle);
            monitorViewButton = CreateNavigationButton("⌂   " + Localization.Get(language, "MonitorOverview"));
            monitorViewButton.Location = new Point(12, 40);
            monitorViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            monitorViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            monitorViewButton.Click += delegate { ShowMonitorView(); };
            navigationMenu.Controls.Add(monitorViewButton);
            reportViewButton = CreateNavigationButton("◎   " + Localization.Get(language, "NetworkTab"));
            reportViewButton.Location = new Point(12, 101);
            reportViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            reportViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            reportViewButton.Click += delegate { ShowReportView(); };
            navigationMenu.Controls.Add(reportViewButton);
            speedTestViewButton = CreateNavigationButton("∿   " + Localization.Get(language, "LatencyTab"));
            speedTestViewButton.Location = new Point(12, 162);
            speedTestViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            speedTestViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            speedTestViewButton.Click += delegate { ShowSpeedTestView(); };
            navigationMenu.Controls.Add(speedTestViewButton);
            systemViewButton = CreateNavigationButton("▣   " + Localization.Get(language, "SystemTab"));
            systemViewButton.Location = new Point(12, 223);
            systemViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            systemViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            systemViewButton.Click += delegate { ShowSystemView(); };
            navigationMenu.Controls.Add(systemViewButton);
            memoryViewButton = CreateNavigationButton("▦   " + Localization.Get(language, "MemoryTab"));
            memoryViewButton.Location = new Point(12, 284);
            memoryViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            memoryViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            memoryViewButton.Click += delegate { ShowMemoryView(); };
            navigationMenu.Controls.Add(memoryViewButton);
            cleanupViewButton = CreateNavigationButton("♲   " + Localization.Get(language, "CleanupTab"));
            cleanupViewButton.Location = new Point(12, 345);
            cleanupViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            cleanupViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            cleanupViewButton.Click += delegate { ShowCleanupView(); };
            navigationMenu.Controls.Add(cleanupViewButton);
            gameBoosterViewButton = CreateNavigationButton("🎮   " + Localization.Get(language, "GameBoosterTab"));
            gameBoosterViewButton.Location = new Point(12, 406);
            gameBoosterViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            gameBoosterViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            gameBoosterViewButton.Click += delegate { ShowGameBoosterView(); };
            navigationMenu.Controls.Add(gameBoosterViewButton);
            settingsViewButton = CreateNavigationButton("⚙   " + Localization.Get(language, "SettingsTab"));
            settingsViewButton.Location = new Point(12, 467);
            settingsViewButton.Size = new Size(Math.Max(130, navigationMenu.ClientSize.Width - 24), 54);
            settingsViewButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            settingsViewButton.Click += delegate { ShowSettingsView(); };
            navigationMenu.Controls.Add(settingsViewButton);
            navigation.Resize += delegate
            {
                brandLogo.Width = 84;
                brandLogo.Height = 84;
                brandLogo.Left = (navigationHeader.ClientSize.Width - brandLogo.Width) / 2;
                sidebarBrandTitle.Width = Math.Max(120, navigationHeader.ClientSize.Width - 24);
                sidebarBrandTitle.Left = (navigationHeader.ClientSize.Width - sidebarBrandTitle.Width) / 2;
                brandRule.Width = Math.Max(120, navigationHeader.ClientSize.Width - 40);
                foreach (GlassButton button in new[] { monitorViewButton, reportViewButton, speedTestViewButton, systemViewButton, memoryViewButton, cleanupViewButton, gameBoosterViewButton, settingsViewButton }) button.Width = Math.Max(130, navigationMenu.ClientSize.Width - 24);
            };
            brandLogo.Width = 84;
            brandLogo.Height = 84;
            brandLogo.Left = (navigationHeader.ClientSize.Width - brandLogo.Width) / 2;
            sidebarBrandTitle.Width = Math.Max(120, navigationHeader.ClientSize.Width - 24);
            sidebarBrandTitle.Left = (navigationHeader.ClientSize.Width - sidebarBrandTitle.Width) / 2;

            footerLabel = new Label { Text = Localization.Get(language, "Footer") + " · v" + AppVersion.Current, Dock = DockStyle.Bottom, Height = 28, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(26, 0, 0, 0), ForeColor = LiquidGlassTheme.MutedText, BackColor = LiquidGlassTheme.WindowRaised, Font = new Font("Segoe UI", 8F) };
            workspace.Controls.Add(footerLabel);
            updateProgress = new UpdateProgressStrip();
            workspace.Controls.Add(updateProgress);

            viewHost = new BufferedWorkspacePanel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.Window };
            workspace.Controls.Add(viewHost);
            viewHost.BringToFront();

            monitorPage = new LiquidBackdropPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = LiquidGlassTheme.Window };
            scrollWheelFilter = new AutoScrollWheelFilter();
            Application.AddMessageFilter(scrollWheelFilter);
            updateCheckTimer = new System.Windows.Forms.Timer { Interval = 30 * 60 * 1000 };
            updateCheckTimer.Tick += delegate { CheckForUpdatesOnStartup(); };
            reportPage = new LiquidBackdropPanel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = LiquidGlassTheme.Window, Visible = false };
            speedTestPage = new SpeedTestPage() { Visible = false };
            memoryPage = new MemoryManagementPage() { Visible = false };
            memoryPage.SetNetworkAlertsEnabled(connectionAlertsEnabled);
            systemPage = new SystemHealthPage(memoryPage.NotificationIcon, memoryPage) { Visible = false };
            memoryPage.NotificationIcon.DoubleClick += delegate { systemPage.ShowPerformanceWidget(); };
            cleanupPage = new TemporaryCleanupPage() { Visible = false };
            systemPage.CleanupBusy = delegate { return cleanupPage.IsBusy; };
            systemPage.DiskCleaned += delegate(CleanupCategory category, ReviewedCleanupResult result) { cleanupPage.ApplyCleanupResult(new[] { category }, result); };
            gameBoosterPage = new GameBoosterPage(enableGameBoosterMonitoring) { Visible = false };
            systemPage.UsageUpdated += delegate(double? cpu, double? gpu) { gameBoosterPage.ObserveHardware(cpu, gpu, memoryPage.CurrentUsagePercent); };
            gameBoosterPage.GameSessionChanged += OnGameBoosterSessionChanged;
            OnGameBoosterSessionChanged(gameBoosterPage.Active);
            connectionHistoryPage = new ConnectionHistoryPage(delegate { ShowReportView(); }, language) { Visible = false };
            settingsPage = new LiquidBackdropPanel { Name = "SettingsPage", Dock = DockStyle.Fill, AutoScroll = true, BackColor = LiquidGlassTheme.Window, Visible = false };
            viewHost.Controls.Add(monitorPage);
            viewHost.Controls.Add(reportPage);
            viewHost.Controls.Add(speedTestPage);
            viewHost.Controls.Add(systemPage);
            viewHost.Controls.Add(memoryPage);
            viewHost.Controls.Add(cleanupPage);
            viewHost.Controls.Add(gameBoosterPage);
            viewHost.Controls.Add(connectionHistoryPage);
            viewHost.Controls.Add(settingsPage);

            settingsHeading = new Label { Text = Localization.Get(language, "SettingsHeading"), AutoSize = true, Font = new Font("Segoe UI Semibold", 25F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, Location = new Point(28, 24) };
            settingsSubtitle = new Label { Text = Localization.Get(language, "SettingsSubtitle"), AutoSize = true, Font = new Font("Segoe UI", 11F), ForeColor = LiquidGlassTheme.SecondaryText, Location = new Point(30, 67) };
            settingsPage.Controls.Add(settingsHeading);
            settingsPage.Controls.Add(settingsSubtitle);
            SoftSurfacePanel settingsSurface = new SoftSurfacePanel { Name = "SettingsPreferences", Location = new Point(22, 118), Size = new Size(800, 210), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 22, Padding = new Padding(18) };
            settingsPage.Controls.Add(settingsSurface);
            settingsActionsTitle = new Label { Text = Localization.Get(language, "SettingsActionsTitle"), AutoSize = true, Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, Location = new Point(20, 17) };
            settingsSurface.Controls.Add(settingsActionsTitle);
            SoftSurfacePanel aiSettingsCard = new SoftSurfacePanel { Name = "AISettingsCard", Location = new Point(18, 56), Size = new Size(360, 112), CornerRadius = 18, BackColor = LiquidGlassTheme.GlassInset };
            SoftSurfacePanel appSettingsCard = new SoftSurfacePanel { Name = "AppSettingsCard", Location = new Point(396, 56), Size = new Size(360, 112), CornerRadius = 18, BackColor = LiquidGlassTheme.GlassInset };
            settingsSurface.Controls.Add(aiSettingsCard);
            settingsSurface.Controls.Add(appSettingsCard);
            aiSettingsCard.Controls.Add(aiSettingsButton);
            appSettingsCard.Controls.Add(appSettingsButton);
            aiSettingsButton.Size = new Size(320, 48);
            aiSettingsButton.Location = new Point(20, 32);
            aiSettingsButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            appSettingsButton.Size = new Size(320, 48);
            appSettingsButton.Location = new Point(20, 32);
            appSettingsButton.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            settingsSurface.Resize += delegate
            {
                bool compact = settingsSurface.ClientSize.Width < 680;
                settingsSurface.Height = compact ? 290 : 210;
                if (compact)
                {
                    int cardWidth = Math.Max(280, settingsSurface.ClientSize.Width - 36);
                    aiSettingsCard.Location = new Point(18, 54);
                    aiSettingsCard.Size = new Size(cardWidth, 96);
                    appSettingsCard.Location = new Point(18, 160);
                    appSettingsCard.Size = new Size(cardWidth, 96);
                    aiSettingsButton.Location = new Point(16, 24);
                    aiSettingsButton.Size = new Size(cardWidth - 32, 48);
                    appSettingsButton.Location = new Point(16, 24);
                    appSettingsButton.Size = new Size(cardWidth - 32, 48);
                }
                else
                {
                    int gap = 18;
                    int cardWidth = Math.Max(220, (settingsSurface.ClientSize.Width - 36 - gap) / 2);
                    aiSettingsCard.Location = new Point(18, 56);
                    aiSettingsCard.Size = new Size(cardWidth, 112);
                    appSettingsCard.Location = new Point(18 + cardWidth + gap, 56);
                    appSettingsCard.Size = new Size(cardWidth, 112);
                    aiSettingsButton.Location = new Point(16, 32);
                    aiSettingsButton.Size = new Size(cardWidth - 32, 48);
                    appSettingsButton.Location = new Point(16, 32);
                    appSettingsButton.Size = new Size(cardWidth - 32, 48);
                }
            };
            settingsPage.Resize += delegate
            {
                int surfaceWidth = Math.Max(360, settingsPage.ClientSize.Width - 44);
                settingsSurface.Size = new Size(surfaceWidth, surfaceWidth < 680 ? 290 : 210);
                settingsHeading.MaximumSize = new Size(Math.Max(240, surfaceWidth), 0);
                settingsSubtitle.MaximumSize = new Size(Math.Max(240, surfaceWidth), 0);
            };

            monitorStack = new Panel { Location = new Point(24, 18), Height = 950, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.Transparent };
            monitorPage.Controls.Add(monitorStack);
            monitorPage.Resize += delegate { monitorStack.Width = Math.Max(500, monitorPage.ClientSize.Width - 48 - (monitorPage.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0)); };
            monitorStack.Width = ClientSize.Width - 60;

            SoftSurfacePanel hero = new SoftSurfacePanel { Location = new Point(0, 0), Size = new Size(monitorStack.Width, 138), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(24), FillTopColor = Color.FromArgb(255, 24, 39, 62), FillBottomColor = Color.FromArgb(255, 9, 15, 26), HighlightColor = Color.FromArgb(62, 132, 190, 255) };
            monitorStack.Controls.Add(hero);
            connectionGlow = new ConnectionStatusGlow { Location = new Point(27, 16), Size = new Size(106, 106) };
            hero.Controls.Add(connectionGlow);
            Panel heroDivider = new Panel { Location = new Point(158, 28), Size = new Size(1, 82), BackColor = Color.FromArgb(75, 201, 211, 221) };
            hero.Controls.Add(heroDivider);
            heroEyebrow = new Label { Text = Localization.Get(language, "ConnectionStatus"), AutoSize = true, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), ForeColor = Color.FromArgb(170, 179, 190, 202), Location = new Point(186, 20), Visible = false };
            hero.Controls.Add(heroEyebrow);
            statusLabel = new Label { Text = Localization.Get(language, "Stopped"), AutoSize = true, Font = new Font("Segoe UI Semibold", 23F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, Location = new Point(186, 34), AutoEllipsis = true };
            hero.Controls.Add(statusLabel);
            overviewSummary = new Label { Text = Localization.Get(language, "InitialMonitoringSummary"), Location = new Point(188, 78), Size = new Size(680, 34), Font = new Font("Segoe UI", 10F), ForeColor = LiquidGlassTheme.SecondaryText, AutoEllipsis = true };
            hero.Controls.Add(overviewSummary);
            startStopButton = CreatePrimaryButton(Localization.Get(language, "Start"), 192, 48);
            startStopButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            startStopButton.Click += StartStopClicked;
            hero.Controls.Add(startStopButton);
            hero.Resize += delegate { startStopButton.Location = new Point(Math.Max(24, hero.ClientSize.Width - startStopButton.Width - 26), 45); overviewSummary.Width = Math.Max(240, hero.ClientSize.Width - startStopButton.Width - 250); statusLabel.MaximumSize = new Size(Math.Max(260, hero.ClientSize.Width - startStopButton.Width - 250), 42); };
            startStopButton.Location = new Point(Math.Max(24, hero.ClientSize.Width - startStopButton.Width - 26), 45);

            SoftSurfacePanel metricSurface = new SoftSurfacePanel { Location = new Point(0, 154), Size = new Size(monitorStack.Width, 160), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(12) };
            monitorStack.Controls.Add(metricSurface);
            metricHeading = new Label { Text = Localization.Get(language, "MetricHeading"), AutoSize = true, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), ForeColor = Color.FromArgb(170, 179, 190, 202), Location = new Point(18, 12), Visible = false };
            metricSurface.Controls.Add(metricHeading);
            metricsLayout = new TableLayoutPanel { Location = new Point(8, 8), Size = new Size(metricSurface.Width - 16, 110), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, ColumnCount = 4, RowCount = 1, BackColor = Color.Transparent, Padding = new Padding(0) };
            for (int i = 0; i < 4; i++) metricsLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
            metricsLayout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            metricSurface.Controls.Add(metricsLayout);
            metricSurface.Resize += delegate { metricsLayout.Width = Math.Max(400, metricSurface.ClientSize.Width - 16); metricsLayout.Height = Math.Max(100, metricSurface.ClientSize.Height - 42); metricNote.Width = metricSurface.ClientSize.Width - 32; };
            gatewayTitle = AddDashboardMetric(metricsLayout, 0, Localization.Get(language, "MetricGateway"), out gatewayLabel);
            internetTitle = AddDashboardMetric(metricsLayout, 1, "Internet", out internetLabel, Localization.Get(language, "MetricLatency"), out internetDetailLabel, out internetDetailTitle);
            dnsTitle = AddDashboardMetric(metricsLayout, 2, "DNS", out dnsLabel, "Wi-Fi · " + Localization.Get(language, "MetricSignal"), out wifiLabel, out signalTitle);
            downloadTitle = AddDashboardMetric(metricsLayout, 3, Localization.Get(language, "MetricDownload"), out downloadLabel, Localization.Get(language, "MetricUpload"), out uploadLabel, out uploadTitle);
            wifiTitle = null;
            signalLabel = wifiLabel;
            metricNote = new Label { Text = Localization.Get(language, "MetricProbeNote"), Location = new Point(20, 126), Size = new Size(metricSurface.ClientSize.Width - 40, 20), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, TextAlign = ContentAlignment.MiddleLeft, ForeColor = LiquidGlassTheme.MutedText, Font = new Font("Segoe UI", 8F), AutoEllipsis = true };
            metricSurface.Controls.Add(metricNote);

            SoftSurfacePanel routeSurface = new SoftSurfacePanel { Location = new Point(0, 326), Size = new Size(monitorStack.Width, 112), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(12, 8, 12, 8), CornerRadius = 22, FillTopColor = Color.FromArgb(255, 19, 32, 51), FillBottomColor = Color.FromArgb(255, 8, 14, 25), BorderColor = Color.FromArgb(105, 103, 140, 191), HighlightColor = Color.FromArgb(45, LiquidGlassTheme.Sapphire.R, LiquidGlassTheme.Sapphire.G, LiquidGlassTheme.Sapphire.B) };
            monitorStack.Controls.Add(routeSurface);
            routePanel = new ConnectionRoutePanel { Dock = DockStyle.Fill };
            routeSurface.Controls.Add(routePanel);

            SoftSurfacePanel chartSurface = new SoftSurfacePanel { Location = new Point(0, 450), Size = new Size(monitorStack.Width, 248), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(12), CornerRadius = 22, FillTopColor = Color.FromArgb(255, 18, 30, 48), FillBottomColor = Color.FromArgb(255, 7, 12, 22), BorderColor = Color.FromArgb(110, 102, 137, 185), HighlightColor = Color.FromArgb(42, LiquidGlassTheme.Sapphire.R, LiquidGlassTheme.Sapphire.G, LiquidGlassTheme.Sapphire.B) };
            monitorStack.Controls.Add(chartSurface);
            latencyChart = new LatencyChartPanel { Location = new Point(10, 10), Size = new Size(chartSurface.Width - 20, 220), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Language = language, BackColor = LiquidGlassTheme.WindowRaised };
            chartSurface.Controls.Add(latencyChart);
            chartSurface.Resize += delegate { latencyChart.Width = Math.Max(300, chartSurface.ClientSize.Width - 20); latencyChart.Height = Math.Max(160, chartSurface.ClientSize.Height - 20); };

            SoftSurfacePanel activitySurface = new SoftSurfacePanel { Location = new Point(0, 710), Size = new Size(monitorStack.Width, 224), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(16), CornerRadius = 22, FillTopColor = Color.FromArgb(255, 20, 32, 51), FillBottomColor = Color.FromArgb(255, 8, 14, 25), BorderColor = Color.FromArgb(105, 105, 139, 184), HighlightColor = Color.FromArgb(38, LiquidGlassTheme.Good.R, LiquidGlassTheme.Good.G, LiquidGlassTheme.Good.B) };
            monitorStack.Controls.Add(activitySurface);
            activityTitle = new Label { Text = Localization.Get(language, "ActivityTitle"), AutoSize = true, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), ForeColor = Color.FromArgb(104, 112, 124), Location = new Point(18, 12) };
            activitySurface.Controls.Add(activityTitle);
            grid = new DataGridView { Location = new Point(12, 36), Size = new Size(activitySurface.Width - 24, 190), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = LiquidGlassTheme.WindowRaised, BorderStyle = BorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, GridColor = Color.FromArgb(48, 62, 82), EnableHeadersVisualStyles = false };
                grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(29, 33, 39);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = LiquidGlassTheme.MutedText;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold);
                grid.DefaultCellStyle.BackColor = Color.FromArgb(17, 20, 24);
            grid.DefaultCellStyle.ForeColor = LiquidGlassTheme.Text;
                grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(42, 51, 62);
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            grid.RowTemplate.Height = 29;
            grid.Columns.Add("time", Localization.Get(language, "Time"));
            grid.Columns.Add("wifi", "Wi-Fi");
            grid.Columns.Add("signal", Localization.Get(language, "GridSignal"));
            grid.Columns.Add("gateway", Localization.Get(language, "GridGateway"));
            grid.Columns.Add("internet", "Internet");
            grid.Columns.Add("targets", Localization.Get(language, "GridTargets"));
            grid.Columns.Add("dns", Localization.Get(language, "GridDNS"));
            grid.Columns.Add("state", Localization.Get(language, "State"));
            grid.Columns.Add("events", Localization.Get(language, "Events"));
            grid.Columns[0].FillWeight = 65;
            grid.Columns[1].FillWeight = 70;
            grid.Columns[2].FillWeight = 55;
            grid.Columns[3].FillWeight = 72;
            grid.Columns[4].FillWeight = 100;
            grid.Columns[5].FillWeight = 100;
            grid.Columns[6].FillWeight = 62;
            grid.Columns[7].FillWeight = 62;
            grid.Columns[8].FillWeight = 130;
            activitySurface.Controls.Add(grid);
            activitySurface.Resize += delegate { grid.Width = Math.Max(400, activitySurface.ClientSize.Width - 24); grid.Height = Math.Max(100, activitySurface.ClientSize.Height - 48); };

            reportEyebrow = new Label { Text = Localization.Get(language, "NetworkTab").ToUpperInvariant(), AutoSize = true, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold), ForeColor = Color.FromArgb(150, 177, 200, 228), Location = new Point(28, 24) };
            reportPage.Controls.Add(reportEyebrow);
            reportIntro = new Label { Text = Localization.Get(language, "NetworkViewTitle"), AutoSize = true, Font = new Font("Segoe UI Semibold", 21F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, Location = new Point(28, 45) };
            reportPage.Controls.Add(reportIntro);
            FlowLayoutPanel networkActions = new FlowLayoutPanel { Name = "NetworkTools", Location = new Point(24, 88), Size = new Size(Math.Max(420, reportPage.ClientSize.Width - 48), 112), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, WrapContents = true, FlowDirection = FlowDirection.LeftToRight, BackColor = Color.Transparent, Padding = Padding.Empty };
            networkActions.Controls.Add(routeTraceButton);
            networkActions.Controls.Add(loadLatencyButton);
            networkActions.Controls.Add(openLogsButton);
            networkActions.Controls.Add(connectionHistoryButton);
            networkActions.Controls.Add(copyReportButton);
            networkActions.Controls.Add(aiButton);
            networkActions.Controls.Add(disconnectAiButton);
            networkActions.Controls.Add(aiStatusLabel);
            reportPage.Controls.Add(networkActions);
            diagnosisGroup = new SoftSurfacePanel { Name = "LocalDiagnosis", Location = new Point(24, 214), Size = new Size(reportPage.ClientSize.Width - 48, 260), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(20), HighlightColor = Color.FromArgb(42, LiquidGlassTheme.Good.R, LiquidGlassTheme.Good.G, LiquidGlassTheme.Good.B) };
            reportPage.Controls.Add(diagnosisGroup);
            diagnosisHeading = new Label { Text = language == AppLanguage.Romanian ? "DOVEZI ȘI PAȘI URMĂTORI" : "EVIDENCE & NEXT STEPS", Location = new Point(24, 20), Size = new Size(diagnosisGroup.ClientSize.Width - 132, 22), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), ForeColor = Color.FromArgb(94, 103, 116), AutoEllipsis = true };
            diagnosisGroup.Controls.Add(diagnosisHeading);
            diagnosisCloseButton = new GlassButton { Text = Localization.Get(language, "Close"), Size = new Size(72, 30), Location = new Point(diagnosisGroup.ClientSize.Width - 82, 12), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 8.5F), Cursor = Cursors.Hand };
            diagnosisCloseButton.Click += delegate { diagnosisGroup.Visible = false; };
            diagnosisGroup.Controls.Add(diagnosisCloseButton);
            diagnosisBox = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Location = new Point(22, 52), Size = new Size(diagnosisGroup.ClientSize.Width - 44, diagnosisGroup.ClientSize.Height - 74), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 9.5F), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText, Text = Localization.Get(language, "InitialDiagnosis") + Environment.NewLine + Environment.NewLine + Localization.Get(language, "AIDataNotice") };
            diagnosisGroup.Controls.Add(diagnosisBox);
            aiExplanationGroup = new SoftSurfacePanel { Name = "AIExplanation", Location = new Point(24, diagnosisGroup.Bottom + 18), Size = new Size(reportPage.ClientSize.Width - 48, 330), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(20), Visible = false, HighlightColor = Color.FromArgb(42, LiquidGlassTheme.ChartViolet.R, LiquidGlassTheme.ChartViolet.G, LiquidGlassTheme.ChartViolet.B) };
            reportPage.Controls.Add(aiExplanationGroup);
            aiExplanationHeading = new Label { Location = new Point(24, 18), Size = new Size(aiExplanationGroup.ClientSize.Width - 104, 24), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, AutoEllipsis = true };
            aiExplanationGroup.Controls.Add(aiExplanationHeading);
            aiExplanationCloseButton = new GlassButton { Text = Localization.Get(language, "Close"), Size = new Size(72, 30), Location = new Point(aiExplanationGroup.ClientSize.Width - 82, 12), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 8.5F), Cursor = Cursors.Hand };
            aiExplanationCloseButton.Click += delegate { reportAiDismissed = true; UpdateAiExplanationPanel(); };
            aiExplanationGroup.Controls.Add(aiExplanationCloseButton);
            aiExplanationBox = new TextBox { Multiline = true, ReadOnly = true, WordWrap = true, ScrollBars = ScrollBars.Vertical, Location = new Point(22, 52), Size = new Size(aiExplanationGroup.ClientSize.Width - 44, aiExplanationGroup.ClientSize.Height - 74), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, BorderStyle = BorderStyle.None, Font = new Font("Segoe UI", 10F), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText };
            aiExplanationGroup.Controls.Add(aiExplanationBox);
            reportPage.Resize += delegate
            {
                int pageWidth = Math.Max(340, reportPage.ClientSize.Width - 48);
                diagnosisGroup.Width = pageWidth;
                aiExplanationGroup.Width = pageWidth;
                aiExplanationGroup.Top = diagnosisGroup.Bottom + 18;
                diagnosisHeading.Width = Math.Max(160, diagnosisGroup.ClientSize.Width - 132);
            };

            footerLabel.Text = Localization.Get(language, "Footer") + " · v" + AppVersion.Current;
            aiStatusLabel.Text = Localization.Get(language, CurrentAiStatusKey());
            disconnectAiButton.Enabled = ChatGptPlanClient.IsConnected;
            ApplyLanguage();
            GlassMessageDialog.SetLanguage(language);
            LiquidGlassTheme.ApplyTree(this, startStopButton);
            GlassWindowEffects.Attach(this, false);
            Shown += delegate { GlassWindowEffects.ApplyDarkScrollbars(this); CheckForUpdatesOnStartup(); updateCheckTimer.Start(); systemPage.ShowPerformanceWidget(); };
            FormClosing += MainFormClosing;
            responsiveFontScaler = new ResponsiveFontScaleController(this);
            FormClosed += delegate { responsiveFontScaler.Dispose(); if (brandLogo.Image != null) brandLogo.Image.Dispose(); Application.RemoveMessageFilter(scrollWheelFilter); updateCheckTimer.Stop(); updateCheckTimer.Dispose(); };
            ShowMonitorView();
        }

        private void CheckForUpdatesOnStartup()
        {
            if (updateCheckStarted) return;
            updateCheckStarted = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateManifest update = null;
                try { update = AutoUpdater.CheckForUpdate(); }
                catch { }
                SafeBeginInvoke(delegate
                {
                    updateCheckStarted = false;
                    if (IsDisposed || update == null || updateInstallStarted) return;
                    pendingUpdate = update;
                    if (monitoring)
                    {
                        if (lastMonitoringNoticeVersion == null || lastMonitoringNoticeVersion != update.Version)
                        {
                            lastMonitoringNoticeVersion = update.Version;
                            GlassMessageDialog.Show(this, Localization.Get(language, "UpdateDuringMonitoring"), Localization.Get(language, "UpdateAvailableTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                        }
                        return;
                    }
                    OfferPendingUpdate();
                });
            });
        }

        private void OfferPendingUpdate()
        {
            if (monitoring || updateInstallStarted || pendingUpdate == null) return;
            UpdateManifest update = pendingUpdate;
            pendingUpdate = null;
            if (lastPromptedUpdateVersion != null && lastPromptedUpdateVersion == update.Version) return;
            lastPromptedUpdateVersion = update.Version;
            OfferUpdate(update);
        }

        private void OfferUpdate(UpdateManifest update)
        {
            if (IsDisposed || update == null) return;
            if (monitoring)
            {
                pendingUpdate = update;
                GlassMessageDialog.Show(this, Localization.Get(language, "UpdateDuringMonitoring"), Localization.Get(language, "UpdateAvailableTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var offer = new UpdateOfferForm(language, update.Version))
                if (offer.ShowDialog(this) != DialogResult.Yes) return;
            if (updateInstallStarted) return;
            updateInstallStarted = true;
            startStopButton.Enabled = loadLatencyButton.Enabled = false;
            updateProgressVersion = update.Version;
            SetUpdateProgress(UpdateProgressStage.Downloading);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string staged = AutoUpdater.DownloadAndExtract(update, stage => SafeBeginInvoke(delegate
                    {
                        if (!IsDisposed && updateInstallStarted && updateProgressStage == UpdateProgressStage.Downloading)
                            SetUpdateProgress(stage);
                    }));
                    SafeBeginInvoke(delegate
                    {
                        if (IsDisposed) return;
                        try
                        {
                            AutoUpdater.StartApplyAndExit(staged, Process.GetCurrentProcess().Id, Application.ExecutablePath);
                            SetUpdateProgress(UpdateProgressStage.Restarting);
                            Close();
                        }
                        catch (Exception ex)
                        {
                            ShowUpdateFailure(update, ex);
                        }
                    });
                }
                catch (Exception ex)
                {
                    SafeBeginInvoke(delegate
                    {
                        if (IsDisposed) return;
                        ShowUpdateFailure(update, ex);
                    });
                }
            });
        }

        private void SetUpdateProgress(UpdateProgressStage stage)
        {
            updateProgressStage = stage;
            updateProgress.Render(language, updateProgressStage, updateProgressVersion);
        }

        private void ShowUpdateFailure(UpdateManifest update, Exception error)
        {
            updateInstallStarted = false;
            pendingUpdate = update;
            lastPromptedUpdateVersion = null;
            SetUpdateProgress(UpdateProgressStage.Hidden);
            startStopButton.Enabled = !awaitingInitialSample && !reportPreparing;
            loadLatencyButton.Enabled = !loadLatencyInProgress && !reportPreparing;
            GlassMessageDialog.Show(this, Localization.Format(language, "UpdateFailed", error.Message),
                Localization.Get(language, "UpdateFailureTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void LanguageChanged(object sender, EventArgs e)
        {
            if (deferLanguageChange) return;
            language = LanguageFromIndex(languageSelector.SelectedIndex);
            GlassMessageDialog.SetLanguage(language);
            ApplyLanguage();
        }

        private static AppLanguage LanguageFromIndex(int index)
        {
            AppLanguage[] languages = new[] { AppLanguage.English, AppLanguage.Romanian, AppLanguage.French, AppLanguage.Spanish, AppLanguage.Italian, AppLanguage.German, AppLanguage.Portuguese };
            return index >= 0 && index < languages.Length ? languages[index] : AppLanguage.English;
        }

        private static void PopulateLanguageOptions(GlassComboBox selector, AppLanguage displayLanguage)
        {
            selector.Items.Clear();
            selector.Items.Add(Localization.Get(displayLanguage, "English"));
            selector.Items.Add(Localization.Get(displayLanguage, "Romanian"));
            selector.Items.Add(Localization.Get(displayLanguage, "French"));
            selector.Items.Add(Localization.Get(displayLanguage, "Spanish"));
            selector.Items.Add(Localization.Get(displayLanguage, "Italian"));
            selector.Items.Add(Localization.Get(displayLanguage, "German"));
            selector.Items.Add(Localization.Get(displayLanguage, "Portuguese"));
        }

        private void RefreshLanguageSelector()
        {
            bool wasDeferred = deferLanguageChange;
            deferLanguageChange = true;
            try
            {
                PopulateLanguageOptions(languageSelector, language);
                languageSelector.SelectedIndex = (int)language;
            }
            finally { deferLanguageChange = wasDeferred; }
        }

        private void ApplyLanguage()
        {
            List<Sample> copy;
            lock (samplesGate) copy = new List<Sample>(samples);
            Sample latest = copy.Count == 0 ? null : copy[copy.Count - 1];

            Text = Localization.Get(language, "AppTitle") + " · v" + AppVersion.Current;
            headingLabel.Text = Localization.Get(language, "Heading");
            routePanel.SetSample(latest, language);
            headerSubtitle.Text = Localization.Get(language, "HeaderSubtitle");
            startStopButton.Text = Localization.Get(language, monitoring ? (awaitingInitialSample ? "StartingMonitoring" : "Stop") : (copy.Count > 0 ? "Restart" : "Start"));
            startStopButton.Enabled = !awaitingInitialSample && !updateInstallStarted && !reportPreparing;
            startStopButton.BackColor = monitoring && !awaitingInitialSample ? LiquidGlassTheme.Danger : LiquidGlassTheme.Sapphire;
            startStopButton.ForeColor = Color.FromArgb(9, 15, 24);
            openLogsButton.Text = Localization.Get(language, "OpenLogs");
            connectionHistoryButton.Text = Localization.Get(language, "HistoryOpen");
            copyReportButton.Text = Localization.Get(language, "CopyReport");
            routeTraceButton.Text = Localization.Get(language, "RouteTraceButton");
            loadLatencyButton.Text = Localization.Get(language, "LoadButton");
            loadLatencyButton.Enabled = !loadLatencyInProgress && !reportPreparing && !updateInstallStarted;
            aiButton.Text = Localization.Get(language, "ContinueChatGPT");
            aiSettingsButton.Text = Localization.Get(language, "AISettings");
            appSettingsButton.Text = Localization.Pair(language, "App settings", "Setări aplicație");
            disconnectAiButton.Text = Localization.Get(language, "DisconnectChatGPT");
            aiStatusLabel.Text = Localization.Get(language, aiSignInInProgress ? "AISigningIn" : aiDisconnectInProgress ? "AIDisconnecting" : aiAnalysisInProgress ? "AIAnalyzingStatus" : CurrentAiStatusKey());
            aiButton.Enabled = !aiSignInInProgress && !aiDisconnectInProgress;
            disconnectAiButton.Enabled = ChatGptPlanClient.IsConnected && !aiSignInInProgress && !aiDisconnectInProgress;
            updateProgress.Render(language, updateProgressStage, updateProgressVersion);
            if (routeTraceInProgress) statusLabel.Text = Localization.Get(language, "RouteTraceRunning");
            else if (reportPreparing) statusLabel.Text = Localization.Get(language, "Stopping");
            else if (reportReady) statusLabel.Text = Localization.Get(language, "SessionAnalyzed");
            else if (monitoring && latest != null) statusLabel.Text = ConnectivityLabel(latest.Connectivity, language);
            else statusLabel.Text = Localization.Get(language, monitoring ? "Running" : "Stopped");
            statusLabel.ForeColor = monitoring ? LiquidGlassTheme.Good : (reportReady ? LiquidGlassTheme.Sapphire : LiquidGlassTheme.Text);
            connectionGlow.Connected = monitoring && latest != null && (latest.Connectivity == "Connected" || latest.Connectivity == "Degraded");
            UpdateOverviewMonitoringPill();
            heroEyebrow.Text = Localization.Get(language, "ConnectionStatus");
            metricHeading.Text = Localization.Get(language, "MetricHeading");
            metricNote.Text = Localization.Get(language, "MetricProbeNote");
            activityTitle.Text = Localization.Get(language, "ActivityTitle");
            SetMetricTitle(wifiTitle, language == AppLanguage.Romanian ? "Wi-Fi" : "Wi-Fi");
            SetMetricTitle(signalTitle, Localization.Get(language, "MetricSignal"));
            SetMetricTitle(gatewayTitle, Localization.Get(language, "MetricGateway"));
            SetMetricTitle(internetTitle, language == AppLanguage.Romanian ? "Internet" : "Internet");
            SetMetricTitle(internetDetailTitle, Localization.Get(language, "MetricLatency"));
            SetMetricTitle(dnsTitle, language == AppLanguage.Romanian ? "DNS" : "DNS");
            SetMetricTitle(downloadTitle, Localization.Get(language, "MetricDownload"));
            SetMetricTitle(uploadTitle, Localization.Get(language, "MetricUpload"));
            viewTitle.Text = Localization.Pair(language, "WORKSPACE", "PAGINI");
            sidebarBrandTitle.Text = "Network & System\nMonitor";
            monitorViewButton.Text = "⌂   " + Localization.Get(language, "MonitorOverview");
            reportViewButton.Text = "◎   " + Localization.Get(language, "NetworkTab");
            speedTestViewButton.Text = "∿   " + Localization.Get(language, "LatencyTab");
            systemViewButton.Text = "▣   " + Localization.Get(language, "SystemTab");
            memoryViewButton.Text = Localization.Get(language, "MemoryTab");
            cleanupViewButton.Text = Localization.Get(language, "CleanupTab");
            settingsViewButton.Text = "⚙   " + Localization.Get(language, "SettingsTab");
            gameBoosterViewButton.Text = "🎮   " + Localization.Get(language, "GameBoosterTab");
            gameBoosterPage.Localize(language);
            settingsHeading.Text = Localization.Get(language, "SettingsHeading");
            settingsSubtitle.Text = Localization.Get(language, "SettingsSubtitle");
            settingsActionsTitle.Text = Localization.Get(language, "SettingsActionsTitle");
            RefreshLanguageSelector();
            memoryPage.Language = language;
            cleanupPage.Language = language;
            connectionHistoryPage.Language = language;
            reportEyebrow.Text = Localization.Get(language, "NetworkTab").ToUpperInvariant();
            reportIntro.Text = Localization.Get(language, "NetworkViewTitle");
            overviewSummary.Text = reportPreparing
                ? Localization.Get(language, "ReportPreparing")
                : reportReady
                    ? Localization.Format(language, "SessionReportReadySummary", copy.Count)
                    : monitoring && latest != null
                        ? NextStepSummary(latest, language)
                        : monitoring
                            ? Localization.Get(language, "MonitoringSummary")
                            : copy.Count > 0
                                ? Localization.Get(language, "SessionStoppedSummary")
                                : Localization.Get(language, "InitialMonitoringSummary");
            diagnosisHeading.Text = Localization.Pair(language, "EVIDENCE & NEXT STEPS", "DOVEZI ȘI PAȘI URMĂTORI");
            diagnosisCloseButton.Text = Localization.Get(language, "Close");
            footerLabel.Text = Localization.Get(language, "Footer") + " · v" + AppVersion.Current;
            latencyChart.Language = language;
            speedTestPage.Language = language;
            systemPage.Language = language;
            grid.Columns[0].HeaderText = Localization.Get(language, "Time");
            grid.Columns[1].HeaderText = Localization.Get(language, "GridWiFi");
            grid.Columns[2].HeaderText = Localization.Get(language, "GridSignal");
            grid.Columns[3].HeaderText = Localization.Get(language, "GridGateway");
            grid.Columns[4].HeaderText = Localization.Get(language, "GridInternet");
            grid.Columns[5].HeaderText = Localization.Get(language, "GridTargets");
            grid.Columns[6].HeaderText = Localization.Get(language, "GridDNS");
            grid.Columns[7].HeaderText = Localization.Get(language, "State");
            grid.Columns[8].HeaderText = Localization.Get(language, "Events");
            RebuildSampleGrid(copy);
            if (samples.Count == 0)
            {
                ResetMetrics();
                diagnosisBox.Text = Localization.Get(language, "InitialDiagnosis") + Environment.NewLine + Environment.NewLine + Localization.Get(language, "AIDataNotice");
            }
            else
            {
                UpdateMetricValues(copy[copy.Count - 1]);
                if (reportPreparing) diagnosisBox.Text = Localization.Get(language, "ReportPreparing");
                else if (reportReady) diagnosisBox.Text = BuildLocalizedLocalReport(copy);
                else if (!monitoring) diagnosisBox.Text = DiagnosticEngine.Analyze(copy, language) + Environment.NewLine + Environment.NewLine +
                    Localization.Get(language, "AIDataNotice");
            }
            aiExplanationCloseButton.Text = Localization.Get(language, "Close");
            UpdateAiExplanationPanel();
            Invalidate(true);
            if (IsHandleCreated) Update();
        }

        private void RebuildSampleGrid(IList<Sample> values)
        {
            if (grid == null) return;
            grid.SuspendLayout();
            try
            {
                grid.Rows.Clear();
                foreach (object[] row in FormatSampleGridRows(values, language))
                {
                    int rowIndex = grid.Rows.Add(row);
                    DataGridViewRow added = grid.Rows[rowIndex];
                    foreach (DataGridViewCell cell in added.Cells)
                        if (cell.Value != null) cell.ToolTipText = Convert.ToString(cell.Value, CultureInfo.CurrentCulture);
                }
            }
            finally { grid.ResumeLayout(); }
        }

        internal static List<object[]> FormatSampleGridRows(IList<Sample> values, AppLanguage language)
        {
            List<object[]> rows = new List<object[]>();
            if (values == null) return rows;
            int first = Math.Max(0, values.Count - 1000);
            for (int i = values.Count - 1; i >= first; i--) rows.Add(FormatSampleGridRow(values[i], language));
            return rows;
        }

        internal static object[] FormatSampleGridRow(Sample sample, AppLanguage language)
        {
            string gateway = FormatProbe(sample.GatewayLatencyMs, sample.GatewayPingStatus, language);
            string internet = FormatInternetProbe(sample, language);
            string signal = sample.WifiSignalPercent.HasValue
                ? sample.WifiSignalPercent.Value.ToString(CultureInfo.InvariantCulture) + "%"
                : Localization.Get(language, "NoValue");
            string noReply = Localization.Get(language, "IcmpNoReply");
            string[] events = (sample.Events ?? String.Empty).Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(delegate(string code) { return Localization.Event(language, code); }).ToArray();
            return new object[]
            {
                sample.Timestamp.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                Localization.Status(language, sample.WifiState),
                signal,
                gateway + " / " + noReply + Format(sample.GatewayLossPct) + "%",
                internet + " / IPv4 " + noReply + Format(sample.InternetLossPct) + "%",
                NetworkProbe.FormatInternetTargets(sample.InternetTargetResults, sample.Ipv6TargetResults, language),
                Localization.Status(language, sample.DnsStatus),
                Localization.Status(language, sample.Connectivity),
                String.Join("; ", events)
            };
        }

        private string BuildLocalizedReport(IList<Sample> values)
        {
            string report = BuildLocalizedLocalReport(values);
            if (reportAiAttempted)
            {
                if (reportAiFailed)
                    report += Environment.NewLine + Localization.Get(language, "AIFailedPrefix") +
                        (String.IsNullOrWhiteSpace(reportAiFailureDetails) ? String.Empty : Environment.NewLine + reportAiFailureDetails);
                else if (!String.IsNullOrWhiteSpace(reportAiExplanation))
                {
                    report += Environment.NewLine + Localization.Get(language, "AIExplanationHeader") + " (" + reportAiProvider + ")";
                    if (reportAiLanguage != language)
                        report += " " + Localization.Format(language, "AIExplanationLanguageNote", Localization.Get(reportAiLanguage, reportAiLanguage == AppLanguage.Romanian ? "Romanian" : "English"));
                    report += Environment.NewLine + reportAiExplanation;
                }
            }
            else report += Environment.NewLine + Localization.Get(language, "AIDataNotice");
            return report;
        }

        private string BuildLocalizedLocalReport(IList<Sample> values)
        {
            string report = DiagnosticEngine.Analyze(values, language);
            List<LoadLatencySessionMarker> markers;
            bool truncated;
            lock (samplesGate)
            {
                markers = new List<LoadLatencySessionMarker>(loadLatencyMarkers);
                truncated = sessionSamplesTruncated;
            }
            if (truncated)
                report += Environment.NewLine + Environment.NewLine + Localization.Pair(language,
                    "Only about the most recent 24 hours are included in this report; the complete CSV log remains available.",
                    "Raportul include doar ultimele 24 de ore; jurnalul CSV complet rămâne disponibil.");
            string loadTimeline = LoadLatencyTestPolicy.FormatTimeline(markers, language);
            if (!String.IsNullOrEmpty(loadTimeline)) report += Environment.NewLine + Environment.NewLine + loadTimeline;
            return report;
        }

        private void UpdateAiExplanationPanel()
        {
            bool visible = reportAiAttempted && !reportAiDismissed && reportReady;
            aiExplanationGroup.Visible = visible;
            if (!visible) return;
            aiExplanationCloseButton.Text = Localization.Get(language, "Close");
            aiExplanationHeading.Text = Localization.Get(language, "AIExplanationHeader") +
                (String.IsNullOrWhiteSpace(reportAiProvider) ? String.Empty : " · " + reportAiProvider);
            if (aiAnalysisInProgress)
                aiExplanationBox.Text = Localization.Get(language, "AIAnalyzingStatus");
            else if (reportAiFailed)
                aiExplanationBox.Text = Localization.Get(language, "AIFailedPrefix") +
                    (String.IsNullOrWhiteSpace(reportAiFailureDetails) ? String.Empty : Environment.NewLine + reportAiFailureDetails);
            else
            {
                string text = reportAiExplanation ?? String.Empty;
                if (!String.IsNullOrWhiteSpace(text) && reportAiLanguage != language)
                    text += Environment.NewLine + Environment.NewLine + Localization.Format(language, "AIExplanationLanguageNote", Localization.Get(reportAiLanguage, reportAiLanguage == AppLanguage.Romanian ? "Romanian" : "English"));
                aiExplanationBox.Text = text;
            }
        }

        private static GlassButton CreateToolbarButton(string text, int width)
        {
            return new GlassButton { Text = text, Size = new Size(width, 34), Margin = new Padding(0, 0, 8, 0), BackColor = LiquidGlassTheme.GlassInset, ForeColor = Color.FromArgb(255, 244, 246, 250), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), Cursor = Cursors.Hand };
        }

        internal static Image LoadEmbeddedBrandLogo()
        {
            using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("NetworkMonitorApp.BrandLogo.png"))
            {
                if (stream == null) throw new InvalidOperationException("The embedded application brand image is missing.");
                using (Image source = Image.FromStream(stream)) return new Bitmap(source);
            }
        }

        private static GlassButton CreatePrimaryButton(string text, int width, int height)
        {
            return new GlassButton { Text = text, Size = new Size(width, height), BackColor = LiquidGlassTheme.Sapphire, ForeColor = Color.FromArgb(9, 15, 24), Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold), Cursor = Cursors.Hand };
        }

        private static GlassButton CreateNavigationButton(string text)
        {
            return new GlassButton { Text = text, Size = new Size(102, 34), CornerRadius = 14, TextLeftAligned = true, BackColor = LiquidGlassTheme.NavigationInactive, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI", 10F), Cursor = Cursors.Hand };
        }

        private static Label AddDashboardMetric(TableLayoutPanel layout, int column, string title, out Label value)
        {
            Label unusedTitle;
            Label unusedValue;
            return AddDashboardMetric(layout, column, title, out value, null, out unusedValue, out unusedTitle);
        }

        private static Label AddDashboardMetric(TableLayoutPanel layout, int column, string title, out Label value, string secondaryTitle, out Label secondaryValue, out Label secondaryCaption)
        {
            Color[] accents = { LiquidGlassTheme.Good, LiquidGlassTheme.Sapphire, LiquidGlassTheme.ChartViolet, Color.FromArgb(117, 204, 255) };
            SoftSurfacePanel card = new SoftSurfacePanel { Dock = DockStyle.Fill, Margin = new Padding(6), CornerRadius = 20, Padding = new Padding(12, 8, 10, 7), FillTopColor = Color.FromArgb(255, 25, 39, 62), FillBottomColor = Color.FromArgb(255, 9, 15, 27), BorderColor = Color.FromArgb(125, 111, 143, 191), HighlightColor = Color.FromArgb(58, accents[column % accents.Length].R, accents[column % accents.Length].G, accents[column % accents.Length].B) };
            DashboardGlyph icon = new DashboardGlyph(column, accents[column % accents.Length]) { Location = new Point(12, 34), Size = new Size(40, 40) };
            card.Controls.Add(icon);
            Label caption = new Label { Text = title, Location = new Point(60, 12), Size = new Size(240, 17), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), ForeColor = LiquidGlassTheme.SecondaryText, AutoEllipsis = true };
            value = new Label { Text = "—", Location = new Point(60, 28), Size = new Size(240, 30), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 20F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, AutoEllipsis = true };
            card.Controls.Add(caption);
            card.Controls.Add(value);
            secondaryCaption = null;
            secondaryValue = null;
            if (!String.IsNullOrWhiteSpace(secondaryTitle))
            {
                secondaryCaption = new Label { Text = secondaryTitle, Location = new Point(60, 67), Size = new Size(240, 13), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 7.8F), ForeColor = LiquidGlassTheme.MutedText, AutoEllipsis = true };
                secondaryValue = new Label { Text = "—", Location = new Point(60, 78), Size = new Size(240, 16), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = LiquidGlassTheme.SecondaryText, AutoEllipsis = true };
                card.Controls.Add(secondaryCaption);
                card.Controls.Add(secondaryValue);
            }
            layout.Controls.Add(card, column, 0);
            Label primaryValue = value;
            Label subCaption = secondaryCaption;
            Label subValue = secondaryValue;
            card.Resize += delegate { int textWidth = Math.Max(42, card.ClientSize.Width - 78); caption.Width = textWidth; primaryValue.Width = textWidth; if (subCaption != null) { subCaption.Width = textWidth; subValue.Width = textWidth; } };
            return caption;
        }

        private static GraphicsPath BuildRoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static Label AddMetricCell(TableLayoutPanel layout, int column, int row, string title, out Label value)
        {
            SoftSurfacePanel card = new SoftSurfacePanel { Dock = DockStyle.Fill, Margin = new Padding(5), CornerRadius = 16, BorderColor = LiquidGlassTheme.Stroke, Padding = new Padding(11, 5, 8, 4) };
            Label caption = new Label { Text = title, Dock = DockStyle.Top, Height = 20, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.MutedText, AutoEllipsis = true };
            value = new Label { Text = "—", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, AutoEllipsis = true };
            card.Controls.Add(value);
            card.Controls.Add(caption);
            layout.Controls.Add(card, column, row);
            return caption;
        }

        private static void SetMetricTitle(Label label, string text)
        {
            if (label != null) label.Text = text;
        }

        private void ResetMetrics()
        {
            string noValue = Localization.Get(language, "NoValue");
            wifiLabel.Text = noValue;
            gatewayLabel.Text = noValue;
            internetLabel.Text = noValue;
            internetDetailLabel.Text = noValue;
            dnsLabel.Text = noValue;
            downloadLabel.Text = noValue;
            uploadLabel.Text = noValue;
            routePanel.SetSample(null, language);
        }

        private void UpdateMetricValues(Sample sample)
        {
            wifiLabel.Text = Localization.Status(language, sample.WifiState) + " · " + (sample.WifiSignalPercent.HasValue ? sample.WifiSignalPercent.Value.ToString(CultureInfo.InvariantCulture) + "%" : Localization.Get(language, "NoValue"));
            gatewayLabel.Text = FormatProbe(sample.GatewayLatencyMs, sample.GatewayPingStatus, language);
            internetLabel.Text = FormatInternetCardValue(sample, language);
            internetDetailLabel.Text = FormatInternetCardDetail(sample, language);
            Sample dnsSample = sample;
            if (sample.DnsStatus == "NotChecked")
            {
                lock (samplesGate)
                    dnsSample = samples.LastOrDefault(delegate(Sample item) { return item.DnsStatus != "NotChecked" && item.DnsStatus != "Unavailable"; }) ?? sample;
            }
            dnsLabel.Text = Localization.Status(language, dnsSample.DnsStatus);
            downloadLabel.Text = sample.DownloadMbps.HasValue ? Format(sample.DownloadMbps) + " Mbps" : Localization.Get(language, "NoValue");
            uploadLabel.Text = sample.UploadMbps.HasValue ? Format(sample.UploadMbps) + " Mbps" : Localization.Get(language, "NoValue");
            routePanel.SetSample(sample, language, dnsSample);
            gatewayLabel.ForeColor = sample.GatewayLatencyMs.HasValue ? LiquidGlassTheme.Text : LiquidGlassTheme.MutedText;
            internetLabel.ForeColor = NetworkProbe.CountExternalSuccesses(sample) > 0 || sample.HttpsStatus == "Success" ? LiquidGlassTheme.Good : LiquidGlassTheme.Danger;
            dnsLabel.ForeColor = dnsSample.DnsStatus == "AllFailed" ? LiquidGlassTheme.Danger : LiquidGlassTheme.Text;
        }

        private void ShowMonitorView()
        {
            ActivateWorkspacePage(monitorPage, true);
            SynchronizeMonitorView();
            StyleNavigationButton(monitorViewButton, true);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void SynchronizeMonitorView()
        {
            if (!monitorPage.Visible) return;
            List<Sample> snapshot;
            lock (samplesGate) snapshot = new List<Sample>(samples);
            if (snapshot.Count == 0) return;

            Sample latest = snapshot[snapshot.Count - 1];
            if (lastMonitorSampleRendered.HasValue && lastMonitorSampleRendered.Value == latest.Timestamp) return;

            UpdateMetricValues(latest);
            statusLabel.Text = ConnectivityLabel(latest.Connectivity, language);
            overviewSummary.Text = NextStepSummary(latest, language);
            RebuildSampleGrid(snapshot);
            latencyChart.SetSamples(snapshot);
            lastMonitorSampleRendered = latest.Timestamp;
        }

        private void ShowReportView()
        {
            ActivateWorkspacePage(reportPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, true);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowSpeedTestView()
        {
            ActivateWorkspacePage(speedTestPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, true);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowMemoryView()
        {
            ActivateWorkspacePage(memoryPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, true);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowCleanupView()
        {
            ActivateWorkspacePage(cleanupPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, true);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowSystemView()
        {
            ActivateWorkspacePage(systemPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
            StyleNavigationButton(systemViewButton, true);
        }

        private void ShowGameBoosterView()
        {
            ActivateWorkspacePage(gameBoosterPage, false);
            foreach (GlassButton button in new[] { monitorViewButton, reportViewButton, speedTestViewButton, systemViewButton, memoryViewButton, cleanupViewButton, settingsViewButton }) StyleNavigationButton(button, false);
            StyleNavigationButton(gameBoosterViewButton, true);
        }

        private void OnGameBoosterSessionChanged(bool active)
        {
            memoryPage.GameSessionActive = active;
            systemPage.GameBoosterActive = active;
        }

        private void ShowSettingsView()
        {
            ActivateWorkspacePage(settingsPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, true);
            StyleNavigationButton(systemViewButton, false);
        }

        private void ShowConnectionHistoryView()
        {
            ActivateWorkspacePage(connectionHistoryPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, true);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
            connectionHistoryPage.Reload();
        }

        private void ActivateWorkspacePage(Control page, bool showOverviewHeader)
        {
            activeWorkspacePage = WorkspacePageTransition.Activate(activeWorkspacePage, page, viewHost, overviewHeader, showOverviewHeader);
        }

        private static void StyleNavigationButton(GlassButton button, bool active)
        {
            button.BackColor = active ? LiquidGlassTheme.NavigationActive : LiquidGlassTheme.NavigationInactive;
            button.ForeColor = active ? Color.White : LiquidGlassTheme.SecondaryText;
        }

        private void UpdateOverviewMonitoringPill()
        {
            string key = monitoring ? (awaitingInitialSample ? "StartingMonitoring" : "Monitoring") : "StoppedShort";
            Color color = monitoring ? (awaitingInitialSample ? LiquidGlassTheme.Sapphire : LiquidGlassTheme.Good) : LiquidGlassTheme.SecondaryText;
            overviewMonitoringText.Text = Localization.Get(language, key);
            overviewMonitoringText.ForeColor = color;
            overviewMonitoringDot.Color = color;
            overviewMonitoringDot.Invalidate();
            overviewMonitoringPill.Invalidate();
        }

        private void StartStopClicked(object sender, EventArgs e)
        {
            if (loadLatencyInProgress) return;
            long now = Stopwatch.GetTimestamp();
            if (!MonitoringSessionPolicy.ShouldAcceptToggle(lastStartStopActionTicks, now, Stopwatch.Frequency, SystemInformation.DoubleClickTime)) return;
            lastStartStopActionTicks = now;
            if (!monitoring)
                StartMonitoring();
            else if (MonitoringSessionPolicy.CanStop(monitoring, !awaitingInitialSample))
                StopMonitoring();
        }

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

        private void AiButtonClicked(object sender, EventArgs e)
        {
            DialogResult consent = GlassMessageDialog.Show(this, Localization.Get(language, "AIConsentPrompt"),
                Localization.Get(language, "AIConsentTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (consent != DialogResult.Yes) return;
            aiSignInInProgress = true;
            aiButton.Enabled = false;
            disconnectAiButton.Enabled = false;
            aiStatusLabel.Text = Localization.Get(language, "AISigningIn");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string message = null;
                bool success = false;
                try { message = ChatGptPlanClient.Connect(); success = true; }
                catch (Exception exception) { message = exception.Message; }
                SafeBeginInvoke(delegate
                {
                    aiSignInInProgress = false;
                    aiButton.Enabled = true;
                    disconnectAiButton.Enabled = ChatGptPlanClient.IsConnected;
                    aiStatusLabel.Text = Localization.Get(language, CurrentAiStatusKey());
                    if (success) GlassMessageDialog.Show(this, Localization.Get(language, "AIConnectSuccess"), Localization.Get(language, "AIConnectedStatus"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else GlassMessageDialog.Show(this, Localization.Get(language, "AIConnectFailure"), Localization.Get(language, "AIUnavailable"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
            });
        }

        private void AiSettingsClicked(object sender, EventArgs e)
        {
            using (AiProviderSettingsForm dialog = new AiProviderSettingsForm(language))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    aiStatusLabel.Text = Localization.Get(language, CurrentAiStatusKey());
                }
            }
        }

        private string CurrentAiStatusKey()
        {
            if (AiProviderClient.IsConfigured) return "AIProviderReady";
            return ChatGptPlanClient.IsConnected ? "AIConnectedStatus" : "AINotConnectedStatus";
        }

        private void DisconnectAiClicked(object sender, EventArgs e)
        {
            aiDisconnectInProgress = true;
            aiButton.Enabled = false;
            disconnectAiButton.Enabled = false;
            aiStatusLabel.Text = Localization.Get(language, "AIDisconnecting");
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool disconnected = true;
                try { ChatGptPlanClient.Disconnect(); }
                catch { disconnected = false; }
                SafeBeginInvoke(delegate
                {
                    aiDisconnectInProgress = false;
                    aiButton.Enabled = true;
                    aiStatusLabel.Text = Localization.Get(language, CurrentAiStatusKey());
                    GlassMessageDialog.Show(this, Localization.Get(language, disconnected ? "AIDisconnectSuccess" : "AIRevocationNote"), Localization.Get(language, "DisconnectChatGPT"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            });
        }

        private void StartMonitoring()
        {
            DialogResult eventConsent = GlassMessageDialog.Show(this, Localization.Get(language, "CollectWindowsEventsPrompt"),
                Localization.Get(language, "AppTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            bool collectWindowsEvents = eventConsent == DialogResult.Yes;
            lock (samplesGate) { samples.Clear(); loadLatencyMarkers.Clear(); sessionSamplesTruncated = false; }
            lastMonitorSampleRendered = null;
            reportPreparing = false;
            reportReady = false;
            reportAiAttempted = false;
            reportAiFailed = false;
            reportAiExplanation = null;
            reportAiProvider = null;
            reportAiFailureDetails = null;
            reportAiDismissed = false;
            diagnosisGroup.Visible = true;
            grid.Rows.Clear();
            latencyChart.SetSamples(new List<Sample>());
            diagnosisBox.Clear();
            ResetMetrics();
            connectionAlertTracker.ResetEpisode();
            nextDnsCheck = DateTimeOffset.MinValue;
            monitoring = true;
            awaitingInitialSample = true;
            startStopButton.Enabled = false;
            startStopButton.Text = Localization.Get(language, "StartingMonitoring");
            startStopButton.BackColor = LiquidGlassTheme.Sapphire;
            statusLabel.ForeColor = LiquidGlassTheme.Good;
            statusLabel.Text = Localization.Get(language, "Running");
            overviewSummary.Text = Localization.Get(language, "ActiveMonitoringSummary");
            UpdateOverviewMonitoringPill();
            ShowMonitorView();
            WindowsNetworkEvents.BeginSession(DateTimeOffset.Now, collectWindowsEvents);
            WifiTelemetryReader.BeginSession();
            timer = new System.Threading.Timer(SampleTick, null, 0, 5000);
        }

        private void StopMonitoring()
        {
            monitoring = false;
            awaitingInitialSample = false;
            UpdateOverviewMonitoringPill();
            reportPreparing = true;
            reportReady = false;
            reportAiAttempted = false;
            reportAiFailed = false;
            reportAiExplanation = null;
            reportAiProvider = null;
            reportAiFailureDetails = null;
            reportAiDismissed = false;
            if (timer != null)
            {
                timer.Dispose();
                timer = null;
            }
            startStopButton.Enabled = false;
            statusLabel.Text = Localization.Get(language, "Stopping");
            statusLabel.ForeColor = LiquidGlassTheme.MutedText;
            overviewSummary.Text = Localization.Get(language, "ReportPreparing");

            // Show a local report from the samples already collected immediately. The current
            // network probe may still be finishing; its final sample is merged below.
            List<Sample> initialCopy;
            lock (samplesGate) initialCopy = new List<Sample>(samples);
            AppLanguage reportLanguage = language;
            DiagnosticEngine.Analyze(initialCopy, reportLanguage);
            reportPreparing = false;
            reportReady = true;
            reportAiAttempted = false;
            reportAiFailed = false;
            reportAiExplanation = null;
            reportAiProvider = null;
            aiAnalysisInProgress = false;
            ApplyLanguage();
            ShowReportView();
            startStopButton.Enabled = false;
            loadLatencyButton.Enabled = false;

            ThreadPool.QueueUserWorkItem(delegate
            {
                int wait = 0;
                while (Interlocked.CompareExchange(ref sampling, 0, 0) != 0 && wait < 12000)
                {
                    Thread.Sleep(100);
                    wait += 100;
                }

                List<Sample> copy;
                lock (samplesGate) copy = new List<Sample>(samples);
                string report = DiagnosticEngine.Analyze(copy, reportLanguage);
                AiProviderSettings alternativeProvider = AiProviderClient.Load();
                bool explainWithAlternative = alternativeProvider.Provider != AiProvider.None;
                bool explainWithChatGpt = !explainWithAlternative && ChatGptPlanClient.IsConnected;
                SafeBeginInvoke(delegate
                {
                    reportPreparing = false;
                    reportReady = true;
                    reportAiAttempted = explainWithAlternative || explainWithChatGpt;
                    reportAiFailed = false;
                    reportAiExplanation = null;
                    reportAiFailureDetails = null;
                    reportAiProvider = null;
                    aiAnalysisInProgress = explainWithAlternative || explainWithChatGpt;
                    if (copy.Count > 0) UpdateMetricValues(copy[copy.Count - 1]);
                    diagnosisBox.Text = BuildLocalizedLocalReport(copy);
                    ApplyLanguage();
                    ShowReportView();
                    startStopButton.Enabled = true;
                    loadLatencyButton.Enabled = true;
                });
                string explanation = null;
                string providerName = null;
                string failureDetails = null;
                bool explanationFailed = false;
                if (explainWithChatGpt || explainWithAlternative)
                {
                    SafeBeginInvoke(delegate { aiStatusLabel.Text = Localization.Get(language, "AIAnalyzingStatus"); });
                    try
                    {
                        explanation = explainWithChatGpt ? ChatGptPlanClient.Explain(copy, reportLanguage) : AiProviderClient.Explain(copy, reportLanguage);
                        providerName = explainWithChatGpt ? "ChatGPT" : alternativeProvider.Provider.ToString();
                        report += Environment.NewLine + Localization.Format(reportLanguage, "AIExplanationHeader") + " (" + providerName + ")" + Environment.NewLine + explanation;
                    }
                    catch (Exception error)
                    {
                        explanationFailed = true;
                        failureDetails = error.Message;
                        report += Environment.NewLine + Localization.Get(reportLanguage, "AIFailedPrefix") + Environment.NewLine + failureDetails;
                    }
                }
                else
                    report += Environment.NewLine + Localization.Get(reportLanguage, "AIDataNotice");
                SafeBeginInvoke(delegate
                {
                    reportPreparing = false;
                    reportReady = true;
                    reportAiAttempted = explainWithAlternative || explainWithChatGpt;
                    reportAiFailed = explanationFailed;
                    reportAiExplanation = explanation;
                    reportAiProvider = providerName;
                    reportAiFailureDetails = failureDetails;
                    reportAiLanguage = reportLanguage;
                    aiAnalysisInProgress = false;
                    startStopButton.Enabled = true;
                    copyReportButton.Enabled = true;
                    ShowReportView();
                    ApplyLanguage();
                    OfferPendingUpdate();
                });
            });
        }

        private void SampleTick(object state)
        {
            if (!monitoring || Interlocked.Exchange(ref sampling, 1) != 0) return;
            Sample sample = null;
            try
            {
                DateTimeOffset now = DateTimeOffset.Now;
                bool checkDns = now >= nextDnsCheck;
                if (checkDns) nextDnsCheck = now.AddSeconds(60);

                List<Sample> previous;
                lock (samplesGate)
                    previous = samples.Skip(Math.Max(0, samples.Count - NetworkProbe.LatencySpikeHistorySamples)).ToList();
                sample = NetworkProbe.Capture(previous, now, checkDns);
                AppendSessionSample(sample);
                CsvLogger.Write(sample);
            }
            catch
            {
                sample = new Sample();
                sample.Timestamp = DateTimeOffset.Now;
                sample.WifiState = "Unavailable";
                sample.GatewayPingStatus = "Unavailable";
                sample.InternetPingStatus = "Unavailable";
                sample.HttpsStatus = "Unavailable";
                sample.DnsStatus = "Unavailable";
                sample.Connectivity = "Degraded";
                sample.Events = "ProbeError";
                AppendSessionSample(sample);
                try { CsvLogger.Write(sample); } catch { }
            }
            finally
            {
                Interlocked.Exchange(ref sampling, 0);
            }

            if (sample != null && monitoring)
            {
                Sample captured = sample;
                SafeBeginInvoke(delegate { AddSampleToUi(captured); });
            }
        }

        private void AppendSessionSample(Sample sample)
        {
            lock (samplesGate)
            {
                samples.Add(sample);
                if (samples.Count > MaximumRetainedSessionSamples)
                {
                    int remove = Math.Min(SessionSamplePruneBatch, samples.Count);
                    samples.RemoveRange(0, remove);
                    sessionSamplesTruncated = true;
                }
            }
        }

        private void AddSampleToUi(Sample sample)
        {
            gameBoosterPage.ObserveNetwork(sample);
            if (awaitingInitialSample && monitoring)
            {
                awaitingInitialSample = false;
                startStopButton.Text = Localization.Get(language, "Stop");
                startStopButton.BackColor = LiquidGlassTheme.Danger;
                startStopButton.Enabled = true;
                UpdateOverviewMonitoringPill();
            }
            if (monitorPage.Visible)
            {
                UpdateMetricValues(sample);
                statusLabel.Text = ConnectivityLabel(sample.Connectivity, language);
                overviewSummary.Text = NextStepSummary(sample, language);
                grid.Rows.Insert(0, FormatSampleGridRow(sample, language));
                if (grid.Rows.Count > 1000) grid.Rows.RemoveAt(grid.Rows.Count - 1);
                List<Sample> chartSamples;
                lock (samplesGate) chartSamples = samples.Skip(Math.Max(0, samples.Count - 60)).ToList();
                latencyChart.SetSamples(chartSamples);
                lastMonitorSampleRendered = sample.Timestamp;
            }
            ConnectionAlertKind alert = connectionAlertTracker.Observe(sample.Connectivity, sample.Timestamp, connectionAlertsEnabled);
            if (alert == ConnectionAlertKind.OutageStarted)
                memoryPage.ShowConnectionAlert(Localization.Get(language, "ConnectionAlertOutageTitle"), Localization.Get(language, "ConnectionAlertOutageBody"));
            else if (alert == ConnectionAlertKind.Recovered)
                memoryPage.ShowConnectionAlert(Localization.Get(language, "ConnectionAlertRecoveredTitle"), Localization.Get(language, "ConnectionAlertRecoveredBody"));
        }

        private static string ConnectivityLabel(string connectivity, AppLanguage language)
        {
            bool ro = language == AppLanguage.Romanian;
            if (connectivity == "OutageSuspected") return ro ? "Conexiune întreruptă — verifică traseul" : "Connection interruption suspected";
            if (connectivity == "Degraded") return ro ? "Conexiune cu probleme" : "Connection needs attention";
            if (connectivity == "Partial") return ro ? "Răspuns parțial — verificările diferă" : "Partial reachability — checks disagree";
            return ro ? "Conexiune disponibilă" : "Connection available";
        }

        private static string NextStepSummary(Sample sample, AppLanguage language)
        {
            bool ro = language == AppLanguage.Romanian;
            string events = sample.Events ?? "";
            if (sample.Connectivity == "OutageSuspected")
                return ro ? "Nu au răspuns probele externe și HTTPS. Verifică dacă dispozitivele conectate la aceeași rețea au aceeași problemă." : "External targets and HTTPS did not respond. Check whether other devices on this network have the same issue.";
            if (sample.CaptivePortalSuspected)
                return ro ? "Răspunsurile HTTPS sugerează o redirecționare sau interceptare. Verifică autentificarea în rețea; indiciul nu confirmă un portal captiv." : "HTTPS responses suggest redirection or interception. Check network sign-in; this clue does not confirm a captive portal.";
            if (events.IndexOf("DNSFailure", StringComparison.Ordinal) >= 0)
                return ro ? "DNS nu a rezolvat toate numele de test. Dacă probele către IP răspund, verifică DNS-ul sau VPN-ul." : "DNS did not resolve every test name. If IP probes respond, check DNS or VPN settings.";
            if (sample.Connectivity == "Partial")
                return ro ? "Unele verificări răspund, altele nu. Lasă monitorul pornit pentru a vedea dacă diferența se repetă." : "Some checks respond and others do not. Keep monitoring to see whether the difference repeats.";
            if (sample.Connectivity == "Degraded")
                return ro ? "A apărut un indiciu de degradare. Păstrează monitorizarea până când problema se reproduce sau trece." : "A degradation clue was observed. Keep monitoring until the issue repeats or passes.";
            return ro ? "Probe independente către Internet au răspuns. Continuă monitorizarea dacă problema apare intermitent." : "Independent Internet checks responded. Keep monitoring if the issue is intermittent.";
        }

        private static string FormatProbe(double? latency, string status, AppLanguage language)
        {
            return latency.HasValue ? latency.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : Localization.Status(language, status);
        }

        internal static string FormatInternetCardValue(Sample sample, AppLanguage language)
        {
            if (sample.InternetTargetSucceeded.HasValue && sample.InternetTargetAttempted.HasValue)
                return sample.InternetTargetSucceeded.Value.ToString(CultureInfo.InvariantCulture) + "/" + sample.InternetTargetAttempted.Value.ToString(CultureInfo.InvariantCulture) + " " + Localization.Get(language, "MetricTargetsShort");
            if (sample.HttpsStatus == "Success") return Localization.Get(language, "Connected");
            return FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
        }

        internal static string FormatInternetCardDetail(Sample sample, AppLanguage language)
        {
            string median = FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
            int attempted = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status != "Unavailable"; });
            int succeeded = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; });
            string ipv6 = attempted == 0 ? "IPv6 " + Localization.Get(language, "NoValue") : "IPv6 " + succeeded.ToString(CultureInfo.InvariantCulture) + "/" + attempted.ToString(CultureInfo.InvariantCulture);
            return median + " · " + ipv6;
        }

        private static string FormatInternetProbe(Sample sample, AppLanguage language)
        {
            if (sample.InternetTargetSucceeded.HasValue && sample.InternetTargetAttempted.HasValue)
            {
                int ipv6Attempted = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status != "Unavailable"; });
                int ipv6Succeeded = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; });
                string median = Localization.Get(language, "Median");
                string noValue = Localization.Get(language, "NoValue");
                string v4 = sample.InternetTargetSucceeded.Value.ToString(CultureInfo.InvariantCulture) + "/" + sample.InternetTargetAttempted.Value.ToString(CultureInfo.InvariantCulture) +
                    " IPv4; " + median + " " + FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
                string v6 = ipv6Attempted == 0 ? "IPv6 " + noValue : "IPv6 " + ipv6Succeeded.ToString(CultureInfo.InvariantCulture) + "/" + ipv6Attempted.ToString(CultureInfo.InvariantCulture) +
                    "; " + median + " " + FormatProbe(sample.Ipv6LatencyMs, sample.Ipv6LatencyMs.HasValue ? "Success" : "Unavailable", language);
                return v4 + "; " + v6;
            }
            return FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
        }

        private static string Format(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "n/a";
        }

        private void OpenLogsClicked(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            if (!ShouldLaunchLogs(now, ref lastOpenLogsLaunchUtc)) return;
            try
            {
                Directory.CreateDirectory(CsvLogger.LogDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + CsvLogger.LogDirectory + "\"") { UseShellExecute = true });
            }
                    catch (Exception)
            {
                        GlassMessageDialog.Show(Localization.Get(language, "OpenLogsError"), Localization.Get(language, "AppTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        internal static bool ShouldLaunchLogs(DateTime nowUtc, ref DateTime lastLaunchUtc)
        {
            if ((nowUtc - lastLaunchUtc).TotalMilliseconds < 1200) return false;
            lastLaunchUtc = nowUtc;
            return true;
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

        private void ShowRouteTraceResult(string result)
        {
            List<RouteTraceHop> hops = RouteTrace.ParseHops(result);
            string target = RouteTrace.SelectedTarget;
            string summary = RouteTrace.Summarize(hops, target, language);
            bool reachedTarget = hops.Count > 0 && hops[hops.Count - 1].Responded &&
                !String.IsNullOrWhiteSpace(hops[hops.Count - 1].Address) &&
                hops[hops.Count - 1].Address.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0;
            bool anyResponse = hops.Any(delegate(RouteTraceHop hop) { return hop.Responded; });
            using (Form dialog = new Form())
            {
                dialog.Text = Localization.Get(language, "RouteTraceDialogTitle") + " - " + target;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.None;
                dialog.Size = new Size(930, 660);
                dialog.MinimumSize = new Size(740, 520);
                dialog.BackColor = LiquidGlassTheme.Window;
                dialog.Font = new Font("Segoe UI", 9F);

                TableLayoutPanel layout = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    BackColor = LiquidGlassTheme.Window,
                    Padding = new Padding(12),
                    ColumnCount = 1,
                    RowCount = 5
                };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
                dialog.Controls.Add(layout);

                Panel titleBar = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Padding = new Padding(18, 8, 10, 4) };
                Label title = new Label
                {
                    Text = Localization.Get(language, "RouteTraceDialogTitle"),
                    Location = new Point(16, 6),
                    Size = new Size(610, 27),
                    Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold),
                    ForeColor = LiquidGlassTheme.Text,
                    AutoEllipsis = true
                };
                Label subtitle = new Label
                {
                    Text = Localization.Format(language, "RouteTraceSubtitle", target),
                    Location = new Point(18, 34),
                    Size = new Size(610, 19),
                    Font = new Font("Segoe UI", 8.5F),
                    ForeColor = LiquidGlassTheme.MutedText,
                    AutoEllipsis = true
                };
                GlassButton titleClose = new GlassButton
                {
                    Text = "×",
                    Size = new Size(38, 38),
                    Anchor = AnchorStyles.Top | AnchorStyles.Right,
                    BackColor = LiquidGlassTheme.GlassInset,
                    ForeColor = LiquidGlassTheme.Text,
                    Font = new Font("Segoe UI", 16F),
                    Cursor = Cursors.Hand
                };
                titleClose.Location = new Point(Math.Max(18, titleBar.ClientSize.Width - 52), 9);
                titleBar.Resize += delegate { titleClose.Location = new Point(Math.Max(18, titleBar.ClientSize.Width - 52), 9); };
                titleClose.Click += delegate { dialog.Close(); };
                titleBar.Controls.Add(title);
                titleBar.Controls.Add(subtitle);
                titleBar.Controls.Add(titleClose);
                titleBar.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                title.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                subtitle.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                layout.Controls.Add(titleBar, 0, 0);

                SoftSurfacePanel privacy = new SoftSurfacePanel
                {
                    Dock = DockStyle.Fill,
                    CornerRadius = 15,
                    BorderColor = LiquidGlassTheme.Stroke,
                    Padding = new Padding(16, 8, 16, 8),
                    Margin = new Padding(0, 5, 0, 4)
                };
                Label privacyText = new Label
                {
                    Dock = DockStyle.Fill,
                    Text = Localization.Get(language, "RouteTracePrivacyNote"),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    Font = new Font("Segoe UI", 9F),
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true
                };
                privacy.Controls.Add(privacyText);
                layout.Controls.Add(privacy, 0, 1);

                SoftSurfacePanel summaryCard = new SoftSurfacePanel
                {
                    Dock = DockStyle.Fill,
                    CornerRadius = 16,
                    BorderColor = LiquidGlassTheme.Stroke,
                    Padding = new Padding(15, 8, 15, 7),
                    Margin = new Padding(0, 3, 0, 4)
                };
                Label stateDot = new Label
                {
                    Text = "●",
                    Location = new Point(15, 20),
                    Size = new Size(20, 22),
                    Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                    ForeColor = reachedTarget ? LiquidGlassTheme.Good : (anyResponse ? LiquidGlassTheme.Warning : LiquidGlassTheme.MutedText),
                    TextAlign = ContentAlignment.MiddleCenter
                };
                Label summaryLabel = new Label
                {
                    Text = summary,
                    Location = new Point(42, 11),
                    Size = new Size(650, 27),
                    Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold),
                    ForeColor = LiquidGlassTheme.Text,
                    AutoEllipsis = true
                };
                Label hopCount = new Label
                {
                    Text = Localization.Get(language, "RouteTraceHopCount") + "  ·  " + hops.Count.ToString(CultureInfo.InvariantCulture),
                    Location = new Point(43, 38),
                    Size = new Size(420, 17),
                    Font = new Font("Segoe UI", 8F),
                    ForeColor = LiquidGlassTheme.MutedText,
                    AutoEllipsis = true
                };
                summaryCard.Controls.Add(stateDot);
                summaryCard.Controls.Add(summaryLabel);
                summaryCard.Controls.Add(hopCount);
                layout.Controls.Add(summaryCard, 0, 2);

                SoftSurfacePanel resultsCard = new SoftSurfacePanel
                {
                    Dock = DockStyle.Fill,
                    CornerRadius = 18,
                    BorderColor = LiquidGlassTheme.Stroke,
                    Padding = new Padding(10),
                    Margin = new Padding(0, 3, 0, 4)
                };
                DataGridView grid = new DataGridView
                {
                    Dock = DockStyle.Fill,
                    BorderStyle = BorderStyle.None,
                    BackgroundColor = LiquidGlassTheme.WindowRaised,
                    GridColor = Color.FromArgb(55, 74, 103),
                    RowHeadersVisible = false,
                    ColumnHeadersVisible = true,
                    EnableHeadersVisualStyles = false,
                    ColumnHeadersHeight = 38,
                    ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                    RowTemplate = { Height = 36 },
                    AllowUserToAddRows = false,
                    AllowUserToDeleteRows = false,
                    AllowUserToResizeRows = false,
                    AllowUserToResizeColumns = false,
                    ReadOnly = true,
                    MultiSelect = false,
                    SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                    AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
                    ScrollBars = ScrollBars.Vertical,
                    Font = new Font("Segoe UI", 9F),
                    CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                    ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                    DefaultCellStyle = new DataGridViewCellStyle
                    {
                        BackColor = LiquidGlassTheme.WindowRaised,
                        ForeColor = LiquidGlassTheme.Text,
                        SelectionBackColor = Color.FromArgb(255, 43, 51, 60),
                        SelectionForeColor = LiquidGlassTheme.Text,
                        Padding = new Padding(8, 2, 8, 2)
                    },
                    AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(255, 15, 22, 35), ForeColor = LiquidGlassTheme.Text, SelectionBackColor = Color.FromArgb(255, 43, 51, 60), SelectionForeColor = LiquidGlassTheme.Text }
                };
                grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(255, 17, 26, 42);
                grid.ColumnHeadersDefaultCellStyle.ForeColor = LiquidGlassTheme.SecondaryText;
                grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold);
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "hop", HeaderText = Localization.Get(language, "RouteTraceColumnHop"), Width = 62, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "probe1", HeaderText = Localization.Get(language, "RouteTraceColumnProbe1"), Width = 92, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "probe2", HeaderText = Localization.Get(language, "RouteTraceColumnProbe2"), Width = 92, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "probe3", HeaderText = Localization.Get(language, "RouteTraceColumnProbe3"), Width = 92, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "address", HeaderText = Localization.Get(language, "RouteTraceColumnAddress"), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 120, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "response", HeaderText = Localization.Get(language, "RouteTraceColumnResponse"), Width = 112, SortMode = DataGridViewColumnSortMode.NotSortable });
                foreach (RouteTraceHop hop in hops)
                {
                    int row = grid.Rows.Add(hop.Number.ToString(CultureInfo.InvariantCulture), hop.Probe1, hop.Probe2, hop.Probe3,
                        String.IsNullOrWhiteSpace(hop.Address) ? "—" : hop.Address,
                        Localization.Get(language, hop.Responded ? "RouteTraceResponded" : "RouteTraceNoReply"));
                    grid.Rows[row].Cells[5].Style.ForeColor = hop.Responded ? LiquidGlassTheme.Good : LiquidGlassTheme.Warning;
                    if (!hop.Responded) grid.Rows[row].DefaultCellStyle.ForeColor = LiquidGlassTheme.MutedText;
                }
                grid.ClearSelection();
                Label emptyState = new Label
                {
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = LiquidGlassTheme.WindowRaised,
                    Font = new Font("Segoe UI", 9.5F),
                    Padding = new Padding(24),
                    AutoEllipsis = true,
                    Text = Localization.Get(language, "RouteTraceSummaryUnavailable")
                };
                grid.Visible = hops.Count > 0;
                emptyState.Visible = hops.Count == 0;
                resultsCard.Controls.Add(grid);
                resultsCard.Controls.Add(emptyState);
                layout.Controls.Add(resultsCard, 0, 3);

                Panel footer = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
                Label localLabel = new Label
                {
                    Text = Localization.Get(language, "RouteTraceLocalFooter"),
                    Location = new Point(8, 18),
                    Size = new Size(590, 24),
                    ForeColor = LiquidGlassTheme.MutedText,
                    Font = new Font("Segoe UI", 8F),
                    AutoEllipsis = true
                };
                GlassButton close = new GlassButton
                {
                    Text = Localization.Get(language, "RouteTraceClose"),
                    Size = new Size(112, 38),
                    Anchor = AnchorStyles.Top | AnchorStyles.Right,
                    BackColor = LiquidGlassTheme.Sapphire,
                    ForeColor = Color.FromArgb(9, 15, 24),
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    DialogResult = DialogResult.OK
                };
                close.Location = new Point(Math.Max(8, footer.ClientSize.Width - close.Width - 6), 5);
                footer.Resize += delegate
                {
                    close.Location = new Point(Math.Max(8, footer.ClientSize.Width - close.Width - 6), 5);
                    localLabel.Width = Math.Max(80, close.Left - localLabel.Left - 14);
                };
                footer.Controls.Add(localLabel);
                footer.Controls.Add(close);
                layout.Controls.Add(footer, 0, 4);

                dialog.AcceptButton = close;
                dialog.CancelButton = close;
                GlassWindowEffects.Attach(dialog, true);
                dialog.ShowDialog(this);
            }
        }

        private void CopyReportClicked(object sender, EventArgs e)
        {
            if (String.IsNullOrWhiteSpace(diagnosisBox.Text)) return;
            bool ro = language == AppLanguage.Romanian;
            using (Form dialog = new Form())
            {
                dialog.Text = ro ? "Previzualizare raport" : "Report preview";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.Size = new Size(840, 660);
                dialog.MinimumSize = new Size(640, 480);
                dialog.BackColor = LiquidGlassTheme.Window;
                dialog.ForeColor = LiquidGlassTheme.Text;
                dialog.Font = new Font("Segoe UI", 9F);

                Label privacy = new Label
                {
                    Text = ro ? "Raportul rămâne pe acest PC până alegi Copiază sau Exportă. Identificatorii sunt ascunși implicit." : "The report stays on this PC until you choose Copy or Export. Identifiers are hidden by default.",
                    Dock = DockStyle.Top, Height = 42, Padding = new Padding(14, 12, 14, 4), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = LiquidGlassTheme.Window
                };
                CheckBox disclose = new CheckBox
                {
                    Text = ro ? "Include SSID și BSSID în raport" : "Include Wi-Fi SSID and BSSID in the report",
                    Dock = DockStyle.Top, Height = 34, Padding = new Padding(14, 3, 4, 3), ForeColor = LiquidGlassTheme.Text, BackColor = LiquidGlassTheme.Window
                };
                TextBox preview = new TextBox
                {
                    Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
                    WordWrap = false, BackColor = LiquidGlassTheme.Opaque(LiquidGlassTheme.GlassInset), ForeColor = LiquidGlassTheme.Text,
                    Font = new Font("Consolas", 9F), BorderStyle = BorderStyle.FixedSingle
                };
                Panel actions = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(12), BackColor = LiquidGlassTheme.Window };
                GlassButton cancel = CreateNavigationButton(ro ? "Închide" : "Close");
                GlassButton export = CreateNavigationButton(ro ? "Exportă…" : "Export…");
                GlassButton copy = CreatePrimaryButton(ro ? "Copiază" : "Copy", 112, 34);
                Label copyStatus = new Label { Location = new Point(12, 17), Size = new Size(240, 22), ForeColor = LiquidGlassTheme.MutedText, BackColor = LiquidGlassTheme.Window, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
                cancel.DialogResult = DialogResult.Cancel;
                cancel.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                export.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                copy.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                actions.Controls.Add(cancel); actions.Controls.Add(export); actions.Controls.Add(copy);
                Action refreshPreview = delegate
                {
                    List<Sample> session;
                    lock (samplesGate) session = new List<Sample>(samples);
                    preview.Text = ReportExportFormatter.BuildPreview(reportReady ? BuildLocalizedReport(session) : diagnosisBox.Text, session, disclose.Checked, language);
                };
                disclose.CheckedChanged += delegate { refreshPreview(); };
                refreshPreview();
                actions.Resize += delegate
                {
                    cancel.Location = new Point(actions.ClientSize.Width - cancel.Width, 8);
                    export.Location = new Point(cancel.Left - export.Width - 8, 8);
                    copy.Location = new Point(export.Left - copy.Width - 8, 8);
                    copyStatus.Width = Math.Max(0, copy.Left - copyStatus.Left - 12);
                };
                copy.Click += delegate
                {
                    try
                    {
                        Clipboard.SetText(preview.Text);
                        copyStatus.Text = ro ? "Raportul a fost copiat." : "Report copied.";
                        copyStatus.ForeColor = LiquidGlassTheme.Good;
                    }
                    catch (Exception ex)
                    {
                        copyStatus.Text = ex.Message;
                        copyStatus.ForeColor = LiquidGlassTheme.Danger;
                    }
                };
                export.Click += delegate
                {
                    using (SaveFileDialog save = new SaveFileDialog { Filter = "Text report (*.txt)|*.txt", DefaultExt = "txt", AddExtension = true, FileName = "network-diagnostic-report.txt", Title = ro ? "Exportă raportul" : "Export report" })
                    {
                        if (save.ShowDialog(dialog) != DialogResult.OK) return;
                        try { File.WriteAllText(save.FileName, preview.Text, new UTF8Encoding(true)); }
                        catch (Exception ex) { copyStatus.Text = ex.Message; copyStatus.ForeColor = LiquidGlassTheme.Danger; }
                    }
                };
                actions.Controls.Add(copyStatus);
                dialog.Controls.Add(preview); dialog.Controls.Add(actions); dialog.Controls.Add(disclose); dialog.Controls.Add(privacy);
                dialog.CancelButton = cancel;
                GlassWindowEffects.Attach(dialog, true);
                dialog.ShowDialog(this);
            }
        }

        private void MainFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!exitCleanupCompleted && IsAutomaticCleanupOnExitEnabled())
            {
                e.Cancel = true;
                if (exitCleanupInProgress) return;
                exitCleanupInProgress = true;
                monitoring = false;
                if (updateCheckTimer != null) updateCheckTimer.Stop();
                if (timer != null) { timer.Dispose(); timer = null; }
                ShowAutomaticCleanupBeforeExit();
                return;
            }
            monitoring = false;
            if (updateCheckTimer != null) updateCheckTimer.Stop();
            if (timer != null)
            {
                timer.Dispose();
                timer = null;
            }
        }

        private void ShowAutomaticCleanupBeforeExit()
        {
            Form progress = new Form
            {
                Text = Localization.Get(language, "AppTitle"), FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(520, 250),
                MinimizeBox = false, MaximizeBox = false, ControlBox = false, ShowIcon = false, ShowInTaskbar = false,
                BackColor = LiquidGlassTheme.Window, ForeColor = LiquidGlassTheme.Text,
                Font = new Font("Segoe UI", 9F), Padding = new Padding(0)
            };
            TableLayoutPanel shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty, Padding = Padding.Empty };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));

            Panel titleBar = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Padding = new Padding(18, 0, 8, 0), Margin = Padding.Empty };
            Label caption = new Label { Text = Localization.Get(language, "AppTitle"), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = LiquidGlassTheme.SecondaryText, BackColor = LiquidGlassTheme.WindowRaised, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), AutoEllipsis = true };
            GlassButton close = new GlassButton { Text = "×", Size = new Size(34, 30), Dock = DockStyle.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI", 15F), Cursor = Cursors.Hand, AccessibleName = Localization.Get(language, "Close") };
            titleBar.Controls.Add(caption);
            titleBar.Controls.Add(close);
            titleBar.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(progress); };
            caption.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(progress); };

            Panel body = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty };
            Panel accent = new Panel { BackColor = LiquidGlassTheme.Good, Location = new Point(0, 0), Size = new Size(3, 150), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left };
            Label eyebrow = new Label { Text = Localization.Pair(language, "SYSTEM TASK", "SARCINĂ DE SISTEM"), Location = new Point(24, 12), Size = new Size(450, 16), ForeColor = LiquidGlassTheme.Good, BackColor = LiquidGlassTheme.Window, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold) };
            Label heading = new Label { Text = GetExitCleanupText("title"), Location = new Point(24, 31), Size = new Size(460, 28), ForeColor = LiquidGlassTheme.Text, BackColor = LiquidGlassTheme.Window, Font = new Font("Segoe UI Semibold", 14F, FontStyle.Bold), AutoEllipsis = true };
            Label message = new Label { Text = GetExitCleanupText("working"), Location = new Point(25, 68), Size = new Size(470, 32), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = LiquidGlassTheme.Window, AutoEllipsis = true };
            PearlProgressTrack bar = new PearlProgressTrack { Location = new Point(25, 106), Size = new Size(470, 16), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            Label privacy = new Label { Text = GetExitCleanupText("privacy"), Location = new Point(25, 128), Size = new Size(470, 16), ForeColor = LiquidGlassTheme.MutedText, BackColor = LiquidGlassTheme.Window, Font = new Font("Segoe UI", 8F), AutoEllipsis = true };
            body.Controls.Add(accent);
            body.Controls.Add(eyebrow);
            body.Controls.Add(heading);
            body.Controls.Add(message);
            body.Controls.Add(bar);
            body.Controls.Add(privacy);

            Panel footer = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 9, 16, 9), BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            GlassButton cancel = new GlassButton { Text = GetExitCleanupText("cancel"), Size = new Size(112, 38), CornerRadius = 14, BackColor = LiquidGlassTheme.GlassInset, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            footer.Controls.Add(cancel);
            footer.Resize += delegate { cancel.Location = new Point(Math.Max(0, footer.ClientSize.Width - footer.Padding.Right - cancel.Width), (footer.ClientSize.Height - cancel.Height) / 2); };

            shell.Controls.Add(titleBar, 0, 0);
            shell.Controls.Add(body, 0, 1);
            shell.Controls.Add(footer, 0, 2);
            progress.Controls.Add(shell);
            accent.BringToFront();
            CancellationTokenSource cancellation = new CancellationTokenSource();
            bool workerFinished = false;
            cancel.AccessibleName = GetExitCleanupText("cancel");
            MethodInvoker requestCancellation = delegate
            {
                if (workerFinished || cancellation.IsCancellationRequested) return;
                cancel.Enabled = false;
                close.Enabled = false;
                message.Text = GetExitCleanupText("cancelling");
                cancellation.Cancel();
            };
            cancel.Click += delegate { requestCancellation(); };
            close.Click += delegate { requestCancellation(); };
            progress.FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (workerFinished) return;
                args.Cancel = true;
                requestCancellation();
            };
            progress.CancelButton = cancel;
            GlassWindowEffects.Attach(progress, true);

            Task.Run(delegate
            {
                try
                {
                    cleanupPage.CleanAutomaticOnExit(cancellation.Token, delegate(string phase)
                    {
                        if (progress.IsDisposed || !progress.IsHandleCreated) return;
                        string text = GetExitCleanupText(phase);
                        try { progress.BeginInvoke((MethodInvoker)delegate { if (!progress.IsDisposed) message.Text = text; }); }
                        catch (InvalidOperationException) { }
                    });
                }
                catch (OperationCanceledException) { }
                catch { }
            }).ContinueWith(delegate
            {
                if (IsDisposed || !IsHandleCreated) { cancellation.Dispose(); return; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        workerFinished = true;
                        exitCleanupCompleted = true;
                        cancellation.Dispose();
                        progress.Close();
                        BeginInvoke((MethodInvoker)Close);
                    });
                }
                catch { cancellation.Dispose(); }
            });
            progress.ShowDialog(this);
            progress.Dispose();
        }

        private string GetExitCleanupText(string key)
        {
            int index = key == "title" ? 0 : key == "working" ? 1 : key == "cancelling" ? 2 : key == "cancel" ? 3 : key == "user-temp" ? 4 : key == "browser-cache" ? 5 : key == "complete" ? 6 : key == "privacy" ? 7 : 3;
            string english = new[] { "Automatic cleanup on exit", "Cleaning eligible temporary files…", "Stopping safely…", "Cancel", "Cleaning user temporary files…", "Checking browser temporary cache…", "Cleanup finished.", "Only eligible temporary files are removed." }[index];
            string[] romanian = { "Curățare automată la închidere", "Se curăță fișierele temporare eligibile…", "Se oprește în siguranță…", "Anulează", "Se curăță fișierele temporare ale utilizatorului…", "Se verifică memoria cache temporară a browserului…", "Curățarea s-a încheiat.", "Sunt eliminate doar fișierele temporare eligibile." };
            string[] french = { "Nettoyage automatique à la fermeture", "Nettoyage des fichiers temporaires concernés…", "Arrêt en toute sécurité…", "Annuler", "Nettoyage des fichiers temporaires utilisateur…", "Vérification du cache temporaire du navigateur…", "Nettoyage terminé.", "Seuls les fichiers temporaires éligibles sont supprimés." };
            string[] spanish = { "Limpieza automática al cerrar", "Limpiando archivos temporales aplicables…", "Deteniendo de forma segura…", "Cancelar", "Limpiando archivos temporales del usuario…", "Comprobando la caché temporal del navegador…", "Limpieza completada.", "Solo se eliminan archivos temporales aptos." };
            string[] italian = { "Pulizia automatica alla chiusura", "Pulizia dei file temporanei idonei…", "Arresto sicuro in corso…", "Annulla", "Pulizia dei file temporanei utente…", "Verifica della cache temporanea del browser…", "Pulizia completata.", "Vengono rimossi solo i file temporanei idonei." };
            string[] german = { "Automatische Bereinigung beim Beenden", "Zulässige temporäre Dateien werden bereinigt…", "Sicheres Beenden…", "Abbrechen", "Benutzer-Temporärdateien werden bereinigt…", "Browser-Cache wird überprüft…", "Bereinigung abgeschlossen.", "Es werden nur geeignete temporäre Dateien entfernt." };
            string[] portuguese = { "Limpeza automática ao fechar", "Limpando ficheiros temporários elegíveis…", "A parar em segurança…", "Cancelar", "Limpando ficheiros temporários do utilizador…", "A verificar a cache temporária do navegador…", "Limpeza concluída.", "Só são removidos ficheiros temporários elegíveis." };
            if (language == AppLanguage.Romanian) return romanian[index];
            if (language == AppLanguage.French) return french[index];
            if (language == AppLanguage.Spanish) return spanish[index];
            if (language == AppLanguage.Italian) return italian[index];
            if (language == AppLanguage.German) return german[index];
            if (language == AppLanguage.Portuguese) return portuguese[index];
            return english;
        }

        private static void EnsureDefaultStartupSetting()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\NetworkSystemMonitor"))
                {
                    if (settings == null || Convert.ToInt32(settings.GetValue("StartupConfigured", 0), CultureInfo.InvariantCulture) != 0) return;
                    SetRunAtWindowsStartup(true);
                    settings.SetValue("StartupConfigured", 1, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        private static AppLanguage LoadPreferredLanguage()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor", false))
                {
                    string saved = settings == null ? null : settings.GetValue("Language") as string;
                    AppLanguage parsed;
                    if (Enum.TryParse<AppLanguage>(saved, true, out parsed) && Enum.IsDefined(typeof(AppLanguage), parsed)) return parsed;
                }
            }
            catch { }
            return AppLanguage.English;
        }

        private static void SavePreferredLanguage(AppLanguage selectedLanguage)
        {
            using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\NetworkSystemMonitor"))
            {
                if (settings == null) throw new InvalidOperationException("Could not open the current user's application settings.");
                settings.SetValue("Language", selectedLanguage.ToString(), RegistryValueKind.String);
            }
        }

        private static bool IsRunAtWindowsStartupEnabled()
        {
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    string command = run == null ? null : run.GetValue("NetworkSystemMonitor") as string;
                    return !String.IsNullOrWhiteSpace(command) && command.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        private static void SetRunAtWindowsStartup(bool enabled)
        {
            using (RegistryKey run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            {
                if (run == null) throw new InvalidOperationException("Could not open the current user's startup settings.");
                if (enabled) run.SetValue("NetworkSystemMonitor", "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
                else run.DeleteValue("NetworkSystemMonitor", false);
            }
        }

        private static bool IsAutomaticCleanupOnExitEnabled()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor", false))
                {
                    int value = settings == null ? 1 : Convert.ToInt32(settings.GetValue("AutoCleanupOnExit", 1), CultureInfo.InvariantCulture);
                    return AutomaticCleanupPolicy.ShouldRunOnExit(value);
                }
            }
            catch { return true; }
        }

        private static bool IsConnectionAlertsEnabled()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor", false))
                {
                    int value = settings == null ? 1 : Convert.ToInt32(settings.GetValue("ConnectionAlertsEnabled", 1), CultureInfo.InvariantCulture);
                    return value != 0;
                }
            }
            catch { return true; }
        }

        private void AppSettingsClicked(object sender, EventArgs e)
        {
            bool ro = language == AppLanguage.Romanian;
            using (Form dialog = new Form())
            {
                dialog.Name = "ApplicationSettingsDialog";
                dialog.Text = Localization.Get(language, "ApplicationSettings");
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.None;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.ClientSize = new Size(620, 535);
                dialog.Font = new Font("Segoe UI", 9F);
                dialog.BackColor = LiquidGlassTheme.Window;
                Panel titleBar = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = LiquidGlassTheme.WindowRaised };
                Panel accent = new Panel { Dock = DockStyle.Top, Height = 2, BackColor = LiquidGlassTheme.Good };
                Label title = new Label { Text = dialog.Text, Location = new Point(22, 1), Size = new Size(520, 50), ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 13F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
                title.MouseDown += delegate(object titleSender, MouseEventArgs dragEvent) { if (dragEvent.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                GlassButton close = new GlassButton { Text = "×", Size = new Size(36, 34), Location = new Point(570, 9), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 14F), DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Top | AnchorStyles.Right };
                titleBar.Controls.Add(title); titleBar.Controls.Add(close); dialog.Controls.Add(titleBar); dialog.Controls.Add(accent);

                SoftSurfacePanel preferences = new SoftSurfacePanel
                {
                    Name = "AppSettingsSurface",
                    Location = new Point(18, 68),
                    Size = new Size(584, 390),
                    CornerRadius = 22,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    Padding = new Padding(18)
                };
                dialog.Controls.Add(preferences);
                Label languageLabel = new Label
                {
                    Text = Localization.Get(language, "Language"),
                    Location = new Point(22, 15),
                    Size = new Size(520, 22),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(languageLabel);

                bool previousDeferred = deferLanguageChange;
                int previousLanguageIndex = languageSelector.SelectedIndex;
                deferLanguageChange = true;
                PopulateLanguageOptions(languageSelector, language);
                languageSelector.SelectedIndex = (int)language;
                languageSelector.Location = new Point(22, 42);
                languageSelector.Size = new Size(260, 36);
                languageSelector.BackColor = LiquidGlassTheme.Opaque(LiquidGlassTheme.GlassInset);
                languageSelector.ForeColor = LiquidGlassTheme.Text;
                languageSelector.Name = "ApplicationLanguageSelector";
                languageSelector.AccessibleName = Localization.Get(language, "Language");
                preferences.Controls.Add(languageSelector);

                Panel divider = new Panel { Location = new Point(22, 91), Size = new Size(540, 1), BackColor = LiquidGlassTheme.Stroke, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
                preferences.Controls.Add(divider);
                CheckBox startup = new CheckBox
                {
                    Text = Localization.Get(language, "StartWithWindows"),
                    Checked = IsRunAtWindowsStartupEnabled(),
                    AutoSize = false,
                    Location = new Point(22, 108),
                    Size = new Size(540, 30),
                    ForeColor = LiquidGlassTheme.Text,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(startup);
                CheckBox cleanupOnExit = new CheckBox
                {
                    Text = Localization.Get(language, "CleanTemporaryFilesOnExit"),
                    Checked = IsAutomaticCleanupOnExitEnabled(),
                    AutoSize = false,
                    Location = new Point(22, 150),
                    Size = new Size(540, 34),
                    ForeColor = LiquidGlassTheme.Text,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(cleanupOnExit);
                Label cleanupInfo = new Label
                {
                    Text = Localization.Get(language, "CleanTemporaryFilesOnExitDetails"),
                    Location = new Point(48, 184),
                    Size = new Size(506, 54),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = Color.Transparent,
                    AutoEllipsis = true
                };
                preferences.Controls.Add(cleanupInfo);
                CheckBox connectionAlerts = new CheckBox
                {
                    Text = Localization.Get(language, "ConnectionAlertsEnabled"),
                    Checked = IsConnectionAlertsEnabled(),
                    AutoSize = false,
                    Location = new Point(22, 245),
                    Size = new Size(540, 40),
                    ForeColor = LiquidGlassTheme.Text,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(connectionAlerts);
                Label connectionAlertsInfo = new Label
                {
                    Text = Localization.Get(language, "ConnectionAlertsDetails"),
                    Location = new Point(48, 287),
                    Size = new Size(506, 70),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = Color.Transparent,
                    AutoEllipsis = true
                };
                preferences.Controls.Add(connectionAlertsInfo);
                GlassButton save = new GlassButton { Text = Localization.Get(language, "Save"), Size = new Size(112, 38), Location = new Point(356, 477), BackColor = LiquidGlassTheme.Sapphire, ForeColor = Color.FromArgb(9, 15, 24), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), DialogResult = DialogResult.OK, Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
                GlassButton cancel = new GlassButton { Text = Localization.Get(language, "Cancel"), Size = new Size(112, 38), Location = new Point(480, 477), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 9F), DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
                dialog.Controls.Add(save);
                dialog.Controls.Add(cancel);
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;
                GlassWindowEffects.Attach(dialog, true);
                DialogResult result = DialogResult.Cancel;
                try { result = dialog.ShowDialog(this); }
                finally
                {
                    if (result != DialogResult.OK) languageSelector.SelectedIndex = previousLanguageIndex;
                    if (languageSelector.Parent == preferences) preferences.Controls.Remove(languageSelector);
                    deferLanguageChange = previousDeferred;
                }
                if (result == DialogResult.OK)
                {
                    try
                    {
                        SetRunAtWindowsStartup(startup.Checked);
                        using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\NetworkSystemMonitor"))
                        {
                            if (settings != null)
                            {
                                settings.SetValue("StartupConfigured", 1, RegistryValueKind.DWord);
                                settings.SetValue("AutoCleanupOnExit", cleanupOnExit.Checked ? 1 : 0, RegistryValueKind.DWord);
                                settings.SetValue("ConnectionAlertsEnabled", connectionAlerts.Checked ? 1 : 0, RegistryValueKind.DWord);
                            }
                        }
                        SavePreferredLanguage(LanguageFromIndex(languageSelector.SelectedIndex));
                        connectionAlertsEnabled = connectionAlerts.Checked;
                        connectionAlertTracker.ResetEpisode();
                        memoryPage.SetNetworkAlertsEnabled(connectionAlertsEnabled);
                        language = LanguageFromIndex(languageSelector.SelectedIndex);
                        GlassMessageDialog.SetLanguage(language);
                        ApplyLanguage();
                    }
                    catch (Exception ex)
                    {
                        GlassMessageDialog.Show(this, (ro ? "Nu am putut salva setările aplicației: " : "Could not save application settings: ") + ex.Message,
                            ro ? "Setări aplicație" : "Application settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }

        private void SafeBeginInvoke(MethodInvoker action)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(action);
            }
            catch { }
        }
    }

    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            WebView2EmbeddedRuntime.RegisterAssemblyResolver();
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            if (args.Length > 0 && String.Equals(args[0], "--apply-update", StringComparison.OrdinalIgnoreCase))
                return AutoUpdater.ApplyStagedUpdate(args);
            if (args.Length > 0 && String.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
            {
                string outputPath = args.Length > 1 ? args[1] : null;
                return SelfTests.Run(outputPath);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool createdNew;
            using (Mutex instance = new Mutex(true, @"Local\NetworkSystemMonitor.Main", out createdNew))
            {
                if (!createdNew) return 0;
                try
                {
                    Application.Run(new MainForm());
                    return 0;
                }
                catch (Exception ex)
                {
                    GlassMessageDialog.Show("Network & System Monitor could not start:\r\n\r\n" + ex, "Network & System Monitor - Startup error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                finally { instance.ReleaseMutex(); }
            }
        }
    }
}
