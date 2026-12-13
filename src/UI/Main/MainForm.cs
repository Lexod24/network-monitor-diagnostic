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
        private readonly SamplingWait samplingWait = new SamplingWait(new SystemSamplingDelay());
        private readonly IRouteProbe routeProbe;
        private readonly IAnalysisClient ai;
        private readonly IMonitorPreferences preferences;
        private readonly ReportFiles reportFiles;
        private readonly SessionReportText reportText;
        private readonly MonitoringSession session;
        private DateTimeOffset? lastMonitorSampleRendered;
        private System.Threading.Timer timer;
        private long lastStartStopActionTicks;
        private volatile bool monitoring;
        private bool exitCleanupInProgress;
        private bool exitCleanupCompleted;
        private bool awaitingInitialSample;
        private bool updateCheckStarted;
        private bool updateInstallStarted;
        private UpdateProgressStage updateProgressStage;
        private Version updateProgressVersion;
        private System.Windows.Forms.Timer updateCheckTimer;
        private readonly UpdateOffers offers = new UpdateOffers();
        private readonly IMonitorUpdates updates;
        private bool reportPreparing;
        private bool reportReady;
        private bool aiSignInInProgress;
        private bool aiDisconnectInProgress;
        private bool aiAnalysisInProgress;
        private bool routeTraceInProgress;
        private bool loadLatencyInProgress;
        private bool reportAiDismissed;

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
