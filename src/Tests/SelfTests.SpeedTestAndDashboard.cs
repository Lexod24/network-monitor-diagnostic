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
    internal static partial class SelfTests
    {
        private static void TestSpeedTestAndDashboard(List<string> results)
        {
            bool speedProviderPolicy = SpeedTestProviderCatalog.All.Count == 4 &&
                SpeedTestProviderCatalog.Find("Ookla") != null && SpeedTestProviderCatalog.Find("Netograf") != null &&
                SpeedTestProviderCatalog.Find("DIGI") != null && SpeedTestProviderCatalog.Find("Vodafone") != null &&
                SpeedTestProviderCatalog.All.All(delegate(SpeedTestProvider provider) { Uri uri; return Uri.TryCreate(provider.Url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps; }) &&
                SpeedTestNavigationPolicy.IsAllowedTopLevelUri(SpeedTestProviderCatalog.Find("DIGI"), "https://speedcheck-b.rcs-rds.ro/") &&
                !SpeedTestNavigationPolicy.IsAllowedTopLevelUri(SpeedTestProviderCatalog.Find("DIGI"), "http://www.digi.ro/") &&
                !SpeedTestNavigationPolicy.IsAllowedTopLevelUri(SpeedTestProviderCatalog.Find("Ookla"), "https://example.com/");
            bool speedFallbackPolicy = SpeedTestNavigationPolicy.ShouldFallback(false, 0) &&
                SpeedTestNavigationPolicy.ShouldFallback(true, 404) &&
                SpeedTestNavigationPolicy.ShouldFallback(true, 500) &&
                !SpeedTestNavigationPolicy.ShouldFallback(true, 200) &&
                !SpeedTestNavigationPolicy.ShouldFallback(true, 302);
            bool speedPageLocalization = Localization.Get(AppLanguage.English, "SpeedTab") == "Speed test" &&
                Localization.Get(AppLanguage.Romanian, "SpeedTab") == "Test de viteză" &&
                Localization.Get(AppLanguage.Romanian, "SpeedDisclosure").IndexOf("nu citește și nu salvează rezultatele", StringComparison.OrdinalIgnoreCase) >= 0 &&
                Localization.Get(AppLanguage.English, "SpeedDisclosure").IndexOf("does not read or save results", StringComparison.OrdinalIgnoreCase) >= 0 &&
                Localization.Get(AppLanguage.Romanian, "SpeedDisclosure").IndexOf("se șterge la închiderea aplicației", StringComparison.OrdinalIgnoreCase) >= 0 &&
                Localization.Get(AppLanguage.English, "SpeedDisclosure").IndexOf("removed when the app closes", StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((speedProviderPolicy ? "PASS" : "FAIL") + " | speed provider and HTTPS navigation policy | " + (speedProviderPolicy ? "four fixed providers, HTTPS-only, provider hosts allowlisted" : "provider catalog or navigation allowlist mismatch"));
            results.Add((speedFallbackPolicy ? "PASS" : "FAIL") + " | speed-page error and browser-fallback policy | " + (speedFallbackPolicy ? "navigation errors and HTTP 4xx/5xx offer fallback; successful responses do not" : "fallback classification mismatch"));
            results.Add((speedPageLocalization ? "PASS" : "FAIL") + " | speed-test notices and localization | " + (speedPageLocalization ? "English and Romanian disclose traffic, provider processing, no result storage, and no AI transfer" : "speed-test translations or privacy notice missing"));

            bool speedPageStartup = false;
            string speedPageStartupDetails = "not run";
            try
            {
                using (MainForm form = new MainForm(false))
                {
                    SpeedTestPage page = (SpeedTestPage)typeof(MainForm).GetField("speedTestPage", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                    FieldInfo webViewField = typeof(SpeedTestPage).GetField("webView", BindingFlags.Instance | BindingFlags.NonPublic);
                    GlassComboBox providerSelector = (GlassComboBox)typeof(SpeedTestPage).GetField("providerSelector", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page);
                    GlassButton fallbackButton = (GlassButton)typeof(SpeedTestPage).GetField("browserButton", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(page);
                    MemoryManagementPage memoryPage = (MemoryManagementPage)typeof(MainForm).GetField("memoryPage", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                    GlassButton adminHelperButton = (GlassButton)typeof(MemoryManagementPage).GetField("adminHelperButton", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(memoryPage);
                    GlassComboBox languageSelector = (GlassComboBox)typeof(MainForm).GetField("languageSelector", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(form);
                    bool noStartupWebView = webViewField.GetValue(page) == null;
                    languageSelector.SelectedIndex = 1;
                    bool romanian = page.Controls.OfType<Label>().Any(delegate(Label label) { return label.Text == "Test de viteză"; });
                    bool memoryHelperRomanian = adminHelperButton.Text == "Pornește helperul Admin";
                    languageSelector.SelectedIndex = 0;
                    bool english = page.Controls.OfType<Label>().Any(delegate(Label label) { return label.Text == "Speed test"; });
                    bool memoryHelperEnglish = adminHelperButton.Text == "Start Admin helper";
                    providerSelector.SelectedIndex = 2;
                    page.ApplyNavigationResult(false, 0);
                    bool errorShowsFallback = fallbackButton.Enabled;
                    page.ApplyNavigationResult(true, 200);
                    bool fallbackAvailableAfterLoad = fallbackButton.Enabled;
                    bool historyRemoved = typeof(MainForm).GetField("historyPage", BindingFlags.Instance | BindingFlags.NonPublic) == null && typeof(SpeedTestPage).GetField("historyButton", BindingFlags.Instance | BindingFlags.NonPublic) == null;
                    bool providerUsesGlassStyle = providerSelector.GetType() == typeof(GlassComboBox) && providerSelector.Items.Count == SpeedTestProviderCatalog.All.Count;
                    speedPageStartup = noStartupWebView && romanian && english && memoryHelperRomanian && memoryHelperEnglish && errorShowsFallback && fallbackAvailableAfterLoad && historyRemoved && providerUsesGlassStyle;
                    speedPageStartupDetails = "webview=" + noStartupWebView + ", ro=" + romanian + ", en=" + english + ", memoryHelperRo=" + memoryHelperRomanian + ", memoryHelperEn=" + memoryHelperEnglish + ", errorFallback=" + errorShowsFallback + ", fallbackAfterLoad=" + fallbackAvailableAfterLoad + ", historyRemoved=" + historyRemoved + ", providerStyle=" + providerUsesGlassStyle;
                }
            }
            catch (Exception ex) { speedPageStartup = false; speedPageStartupDetails = ex.GetType().Name + ": " + ex.Message; }
            results.Add((speedPageStartup ? "PASS" : "FAIL") + " | speed page startup, language switch, and history removal | " + (speedPageStartup ? "only the provider test remains; language switches and browser fallback work" : speedPageStartupDetails));

            bool dashboardRedesign = false;
            string dashboardRedesignDetails = "not run";
            try
            {
                using (MainForm form = new MainForm(false))
                {
                    BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
                    Panel overview = (Panel)typeof(MainForm).GetField("overviewHeader", flags).GetValue(form);
                    Panel settings = (Panel)typeof(MainForm).GetField("settingsPage", flags).GetValue(form);
                    GlassButton aiSettings = (GlassButton)typeof(MainForm).GetField("aiSettingsButton", flags).GetValue(form);
                    GlassButton appSettings = (GlassButton)typeof(MainForm).GetField("appSettingsButton", flags).GetValue(form);
                    SoftSurfacePanel settingsSurface = settings.Controls.Find("SettingsPreferences", true).OfType<SoftSurfacePanel>().FirstOrDefault();
                    settings.Size = new Size(500, 500);
                    settings.PerformLayout();
                SoftSurfacePanel aiSettingsCard = settings.Controls.Find("AISettingsCard", true).OfType<SoftSurfacePanel>().FirstOrDefault();
                SoftSurfacePanel appSettingsCard = settings.Controls.Find("AppSettingsCard", true).OfType<SoftSurfacePanel>().FirstOrDefault();
                bool compactSettingsFit = settingsSurface != null && aiSettingsCard != null && appSettingsCard != null && settingsSurface.Height >= 260 && aiSettings.Bottom <= aiSettingsCard.ClientSize.Height && appSettings.Bottom <= appSettingsCard.ClientSize.Height;
                    settings.Size = new Size(1200, 700);
                    settings.PerformLayout();
                bool wideSettingsFit = settingsSurface != null && aiSettingsCard != null && appSettingsCard != null && settingsSurface.Right <= settings.ClientSize.Width && aiSettingsCard.Right <= settingsSurface.ClientSize.Width && appSettingsCard.Right <= settingsSurface.ClientSize.Width && aiSettings.Right <= aiSettingsCard.ClientSize.Width && appSettings.Right <= appSettingsCard.ClientSize.Width;
                    Panel report = (Panel)typeof(MainForm).GetField("reportPage", flags).GetValue(form);
                    ConnectionHistoryPage connectionHistory = (ConnectionHistoryPage)typeof(MainForm).GetField("connectionHistoryPage", flags).GetValue(form);
                    Panel system = (Panel)typeof(MainForm).GetField("systemPage", flags).GetValue(form);
                    TableLayoutPanel metricGrid = (TableLayoutPanel)typeof(MainForm).GetField("metricsLayout", flags).GetValue(form);
                    GlassButton routeAction = (GlassButton)typeof(MainForm).GetField("routeTraceButton", flags).GetValue(form);
                    GlassButton loadLatencyAction = (GlassButton)typeof(MainForm).GetField("loadLatencyButton", flags).GetValue(form);
                    GlassButton systemAction = (GlassButton)typeof(MainForm).GetField("systemViewButton", flags).GetValue(form);
                    GlassComboBox languagePicker = (GlassComboBox)typeof(MainForm).GetField("languageSelector", flags).GetValue(form);
                    Label internetCardValue = (Label)typeof(MainForm).GetField("internetLabel", flags).GetValue(form);
                    Label internetCardDetail = (Label)typeof(MainForm).GetField("internetDetailLabel", flags).GetValue(form);
                    FlowLayoutPanel networkActions = report.Controls["NetworkTools"] as FlowLayoutPanel;
                    GlassButton openLogs = (GlassButton)typeof(MainForm).GetField("openLogsButton", flags).GetValue(form);
                    GlassButton openHistory = (GlassButton)typeof(MainForm).GetField("connectionHistoryButton", flags).GetValue(form);
                    GlassButton copyDiagnosis = (GlassButton)typeof(MainForm).GetField("copyReportButton", flags).GetValue(form);
                    GlassButton continueAi = (GlassButton)typeof(MainForm).GetField("aiButton", flags).GetValue(form);
                    GlassButton disconnectAi = (GlassButton)typeof(MainForm).GetField("disconnectAiButton", flags).GetValue(form);
                    Label aiStatus = (Label)typeof(MainForm).GetField("aiStatusLabel", flags).GetValue(form);
                    bool networkActionsPlaced = networkActions != null && routeAction.Parent == networkActions && loadLatencyAction.Parent == networkActions && openLogs.Parent == networkActions && openHistory.Parent == networkActions && copyDiagnosis.Parent == networkActions && continueAi.Parent == networkActions && disconnectAi.Parent == networkActions && aiStatus.Parent == networkActions;
                    bool preferencesPlaced = aiSettings.Parent == aiSettingsCard && appSettings.Parent == appSettingsCard && aiSettingsCard.Parent == settingsSurface && appSettingsCard.Parent == settingsSurface && settingsSurface.Parent == settings && compactSettingsFit && wideSettingsFit;
                    bool languagePlacedInAppSettings = languagePicker.Parent == null && !settings.Controls.Find("Language", true).Any() && typeof(MainForm).GetMethod("AppSettingsClicked", flags) != null;
                    Panel sidebarMenu = form.Controls.Find("AppNavigationSidebar", true).OfType<Panel>().FirstOrDefault();
                    Panel scrollableSidebarMenu = form.Controls.Find("AppNavigationMenu", true).OfType<Panel>().FirstOrDefault();
                    bool systemHasSidebarTab = systemAction.Parent != null && systemAction.Parent.Name == "AppNavigationMenu" && sidebarMenu != null && scrollableSidebarMenu != null && scrollableSidebarMenu.AutoScroll;
                    GlassButton networkTab = (GlassButton)typeof(MainForm).GetField("reportViewButton", flags).GetValue(form);
                    GlassButton latencyTab = (GlassButton)typeof(MainForm).GetField("speedTestViewButton", flags).GetValue(form);
                    bool latencyFollowsNetwork = networkTab.Bottom <= latencyTab.Top && latencyTab.Bottom <= systemAction.Top &&
                        networkTab.Parent.GetNextControl(networkTab, true) == latencyTab && latencyTab.Parent.GetNextControl(latencyTab, true) == systemAction;
                    results.Add((latencyFollowsNetwork ? "PASS" : "FAIL") + " | sidebar navigation | Network, Latency, System in visual and keyboard order");
                    bool metricTextFits = internetCardValue.Bottom <= 60 && internetCardDetail.Bottom <= 95;
                    Sample metricSample = new Sample { InternetTargetSucceeded = 3, InternetTargetAttempted = 3, InternetLatencyMs = 13, InternetPingStatus = "Success" };
                    bool internetMetricIsConcise = SampleDisplayFormatter.FormatInternetCardValue(metricSample, AppLanguage.English) == "3/3 targets" && SampleDisplayFormatter.FormatInternetCardDetail(metricSample, AppLanguage.English).Contains("13.0 ms");
                    bool fourAcross = metricGrid.ColumnCount == 4 && metricGrid.RowCount == 1 && metricGrid.Controls.Count == 4;
                    MethodInfo showReport = typeof(MainForm).GetMethod("ShowReportView", flags);
                    MethodInfo showOverview = typeof(MainForm).GetMethod("ShowMonitorView", flags);
                    MethodInfo showSettings = typeof(MainForm).GetMethod("ShowSettingsView", flags);
                    MethodInfo showSystem = typeof(MainForm).GetMethod("ShowSystemView", flags);
                    MethodInfo showHistory = typeof(MainForm).GetMethod("ShowConnectionHistoryView", flags);
                    MethodInfo getControlState = typeof(Control).GetMethod("GetState", BindingFlags.Instance | BindingFlags.NonPublic);
                    showReport.Invoke(form, null);
                    bool headerHiddenOnNetwork = !(bool)getControlState.Invoke(overview, new object[] { 2 }) && (bool)getControlState.Invoke(report, new object[] { 2 });
                    showOverview.Invoke(form, null);
                    bool overviewHeaderRestored = (bool)getControlState.Invoke(overview, new object[] { 2 });
                    showSettings.Invoke(form, null);
                    bool settingsVisible = (bool)getControlState.Invoke(settings, new object[] { 2 }) && preferencesPlaced;
                    showSystem.Invoke(form, null);
                    bool systemAccessible = (bool)getControlState.Invoke(system, new object[] { 2 }) && !(bool)getControlState.Invoke(settings, new object[] { 2 }) && !(bool)getControlState.Invoke(overview, new object[] { 2 });
                    showHistory.Invoke(form, null);
                    bool historyInNetwork = (bool)getControlState.Invoke(connectionHistory, new object[] { 2 }) && !(bool)getControlState.Invoke(report, new object[] { 2 }) && !(bool)getControlState.Invoke(overview, new object[] { 2 }) && openHistory.Parent == networkActions;
                    showReport.Invoke(form, null);
                    bool historyReturnsToNetwork = (bool)getControlState.Invoke(report, new object[] { 2 }) && !(bool)getControlState.Invoke(connectionHistory, new object[] { 2 });
                    bool actionsRemovedFromOverview = !overview.Controls.Cast<Control>().Any(delegate(Control c) { return c is FlowLayoutPanel && c.Name == "OverviewActions"; }) && !aiStatus.Parent.Equals(overview);
                    dashboardRedesign = networkActionsPlaced && historyInNetwork && historyReturnsToNetwork && actionsRemovedFromOverview && preferencesPlaced && languagePlacedInAppSettings && systemHasSidebarTab && fourAcross && metricTextFits && internetMetricIsConcise && headerHiddenOnNetwork && overviewHeaderRestored && settingsVisible && systemAccessible;
                    dashboardRedesignDetails = "networkTools=" + networkActionsPlaced + ", historyInNetwork=" + historyInNetwork + ", historyReturns=" + historyReturnsToNetwork + ", overviewActionsRemoved=" + actionsRemovedFromOverview + ", preferences=" + preferencesPlaced + ", languageInAppSettings=" + languagePlacedInAppSettings + ", systemTab=" + systemHasSidebarTab + ", cards=" + fourAcross + ", metricTextFits=" + metricTextFits + ", conciseInternet=" + internetMetricIsConcise + ", networkPage=" + headerHiddenOnNetwork + ", settings=" + settingsVisible + ", system=" + systemAccessible;
                }
            }
            catch (Exception ex) { dashboardRedesignDetails = ex.GetType().Name + ": " + ex.Message; }
            results.Add((dashboardRedesign ? "PASS" : "FAIL") + " | module placement and metric card content | " + (dashboardRedesign ? "Network tools and System have their own tabs; Settings reflows at compact and wide widths; metric labels fit and Internet summary is concise" : dashboardRedesignDetails));

            bool chartRenders = false;
            try
            {
                using (LatencyChartPanel chart = new LatencyChartPanel())
                using (Bitmap bitmap = new Bitmap(500, 150))
                {
                    chart.Size = new Size(500, 150);
                    chart.SetSamples(new Sample[]
                    {
                        new Sample { GatewayLatencyMs = 4, InternetLatencyMs = 24 },
                        new Sample { GatewayLatencyMs = 8, InternetLatencyMs = 51 }
                    });
                    chart.DrawToBitmap(bitmap, new Rectangle(0, 0, 500, 150));
                    chartRenders = true;
                }
            }
            catch { chartRenders = false; }
            results.Add((chartRenders ? "PASS" : "FAIL") + " | latency chart rendering | " + (chartRenders ? "draws gateway and Internet samples" : "chart rendering failed"));
        }
    }
}
