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
    internal sealed partial class MainForm : Form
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
            language = ApplicationPreferences.LoadPreferredLanguage();
            GlassMessageDialog.SetLanguage(language);
            ApplicationPreferences.EnsureDefaultStartupSetting();
            connectionAlertsEnabled = ApplicationPreferences.IsConnectionAlertsEnabled();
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

        private void SafeBeginInvoke(MethodInvoker action)
        {
            try
            {
                if (!IsDisposed && IsHandleCreated) BeginInvoke(action);
            }
            catch { }
        }
    }
}
