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
        private static void TestSystemAndWidget(List<string> results)
        {
            int wheelRemainder = 0;
            int partialWheelDown = AutoScrollWheelFilter.CalculateNextVerticalOffset(100, 500, -30, 3, 120, ref wheelRemainder);
            int partialWheelUp = AutoScrollWheelFilter.CalculateNextVerticalOffset(partialWheelDown, 500, 30, 3, 120, ref wheelRemainder);
            int wheelAtBottom = AutoScrollWheelFilter.CalculateNextVerticalOffset(495, 500, -120, 3, 120, ref wheelRemainder);
            bool scrollWheelRouting = partialWheelDown == 115 && partialWheelUp == 100 && wheelAtBottom == 500;
            results.Add((scrollWheelRouting ? "PASS" : "FAIL") + " | scroll wheel routing | " + (scrollWheelRouting ? "partial wheel deltas scroll smoothly and offsets clamp to the content range" : "wheel delta or scroll boundary mismatch"));
            bool versionAndBranding = AppVersion.Current == typeof(MainForm).Assembly.GetName().Version.ToString(3) &&
                typeof(MainForm).Assembly.GetName().Version.Major == 2 &&
                Localization.Get(AppLanguage.English, "AppTitle") == "Network & System Monitor" &&
                Localization.Get(AppLanguage.Romanian, "AppTitle") == "Network & System Monitor";
            results.Add((versionAndBranding ? "PASS" : "FAIL") + " | product identity | " + (versionAndBranding ? "application version and localized product title match the CPU/GPU usage and expanded system details" : "version or product title mismatch"));
            bool gpuCounterQuery = HardwareUsagePolicy.GpuEngineQuery.IndexOf("Name", StringComparison.OrdinalIgnoreCase) >= 0 && HardwareUsagePolicy.GpuEngineQuery.IndexOf("UtilizationPercentage", StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((gpuCounterQuery ? "PASS" : "FAIL") + " | GPU counter query fields | " + (gpuCounterQuery ? "reads adapter engine names and utilization values required for aggregation" : "GPU engine names are not selected"));
            bool systemLabels = Localization.Get(AppLanguage.English, "SystemHealthTitle") == "System health" && Localization.Get(AppLanguage.English, "SystemGraphics") == "GRAPHICS" && Localization.Get(AppLanguage.Romanian, "SystemGraphics") == "PLACĂ VIDEO";
            results.Add((systemLabels ? "PASS" : "FAIL") + " | system page core labels | " + (systemLabels ? "English and Romanian health headings resolve to display text" : "system page localization key missing"));
            AppLanguage[] systemLanguages = new[] { AppLanguage.French, AppLanguage.Spanish, AppLanguage.Italian, AppLanguage.German, AppLanguage.Portuguese };
            bool systemGroupTranslations = systemLanguages.All(delegate(AppLanguage item)
            {
                return Localization.Pair(item, "Core components", "Componente principale") != "Core components" &&
                    Localization.Pair(item, "Connectivity", "Conectivitate") != "Connectivity" &&
                    Localization.Pair(item, "Ports & peripherals", "Porturi și periferice") != "Ports & peripherals";
            });
            results.Add((systemGroupTranslations ? "PASS" : "FAIL") + " | system configuration section translations | " + (systemGroupTranslations ? "hardware sections are translated in all five additional languages" : "a system configuration section is missing a translation"));
            bool hardwareAlertRules =
                HardwareAlertPolicy.DiskSeverity(null, 100L * 1024 * 1024 * 1024, true) == 0 &&
                HardwareAlertPolicy.DiskSeverity(4L * 1024 * 1024 * 1024, 100L * 1024 * 1024 * 1024, true) == 2 &&
                HardwareAlertPolicy.DiskSeverity(10L * 1024 * 1024 * 1024, 100L * 1024 * 1024 * 1024, true) == 1 &&
                HardwareAlertPolicy.DiskSeverity(20L * 1024 * 1024 * 1024, 100L * 1024 * 1024 * 1024, true) == 0 &&
                HardwareAlertPolicy.DiskSeverity(1L * 1024 * 1024 * 1024, 100L * 1024 * 1024 * 1024, false) == 2 &&
                HardwareAlertPolicy.ShouldNotify(0, 1, DateTime.MinValue, DateTime.UtcNow, TimeSpan.FromMinutes(30)) &&
                !HardwareAlertPolicy.ShouldNotify(1, 1, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(2), TimeSpan.FromMinutes(30)) &&
                HardwareAlertPolicy.ShouldNotify(1, 2, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(2), TimeSpan.FromMinutes(30)) &&
                !HardwareAlertPolicy.ShouldNotify(2, 1, DateTime.UtcNow, DateTime.UtcNow.AddMinutes(40), TimeSpan.FromMinutes(30));
            results.Add((hardwareAlertRules ? "PASS" : "FAIL") + " | disk space alert policy | " + (hardwareAlertRules ? "disk warning/critical thresholds and notification cooldown behave as specified" : "disk alert policy boundary mismatch"));
            double? gpuEnginePeak = HardwareUsagePolicy.AggregateGpuEngineUsage(new[]
            {
                new KeyValuePair<string, double>("pid_1_luid_A_phys_0_eng_0_engtype_3D", 30),
                new KeyValuePair<string, double>("pid_2_luid_A_phys_0_eng_0_engtype_3D", 45),
                new KeyValuePair<string, double>("pid_1_luid_A_phys_0_eng_1_engtype_Copy", 60),
                new KeyValuePair<string, double>("pid_1_luid_B_phys_0_eng_0_engtype_3D", 10)
            });
            bool gpuUsageAggregation = gpuEnginePeak.HasValue && gpuEnginePeak.Value == 75 &&
                HardwareUsagePolicy.AggregateGpuEngineUsage(new[] { new KeyValuePair<string, double>("pid_1_luid_A_phys_0_eng_0_engtype_3D", 80), new KeyValuePair<string, double>("pid_2_luid_A_phys_0_eng_0_engtype_3D", 80) }).Value == 100 &&
                !HardwareUsagePolicy.AggregateGpuEngineUsage(new[] { new KeyValuePair<string, double>("x", Double.NaN), new KeyValuePair<string, double>("y", Double.PositiveInfinity), new KeyValuePair<string, double>("z", -1), new KeyValuePair<string, double>("w", 101) }).HasValue &&
                !HardwareUsagePolicy.AggregateGpuEngineUsage(new KeyValuePair<string, double>[0]).HasValue;
            results.Add((gpuUsageAggregation ? "PASS" : "FAIL") + " | GPU engine utilization aggregation | " + (gpuUsageAggregation ? "aggregates utilization across processes on each physical engine, caps at 100%, and selects the busiest engine" : "GPU utilization aggregation mismatch"));
            bool systemPageLocalization = Localization.Get(AppLanguage.English, "SystemTab") == "System" && Localization.Get(AppLanguage.Romanian, "SystemTab") == "Sistem";
            results.Add((systemPageLocalization ? "PASS" : "FAIL") + " | system module navigation localization | " + (systemPageLocalization ? "system page has English and Romanian navigation labels" : "system page navigation translation missing"));
            bool additionalLanguages = Localization.Get(AppLanguage.French, "MonitorOverview") == "Vue d’ensemble" &&
                Localization.Get(AppLanguage.Spanish, "MonitorOverview") == "Resumen" &&
                Localization.Get(AppLanguage.Italian, "MonitorOverview") == "Panoramica" &&
                Localization.Get(AppLanguage.German, "MonitorOverview") == "Übersicht" &&
                Localization.Get(AppLanguage.Portuguese, "MonitorOverview") == "Visão geral" &&
                Localization.Get(AppLanguage.French, "NetworkTab") == "Réseau" &&
                Localization.Get(AppLanguage.Spanish, "LatencyTab") == "Latencia" &&
                Localization.Get(AppLanguage.Italian, "SettingsTab") == "Impostazioni" &&
                Localization.Get(AppLanguage.German, "SettingsTab") == "Einstellungen" &&
                Localization.Get(AppLanguage.Portuguese, "SettingsHeading") == "Definições" &&
                Localization.Get(AppLanguage.French, "UpdateAvailableTitle") == "Mise à jour disponible" &&
                Localization.Get(AppLanguage.German, "UpdateAvailableTitle") == "Update verfügbar";
            results.Add((additionalLanguages ? "PASS" : "FAIL") + " | additional UI languages | " + (additionalLanguages ? "French, Spanish, Italian, German, and European Portuguese translate key navigation and update messages" : "additional language resource missing or incorrect"));
            bool cleanupTranslations = Localization.Pair(AppLanguage.French, "Select all", "Selectează tot") != "Select all" &&
                Localization.Pair(AppLanguage.Spanish, "Deselect all", "Deselectează tot") != "Deselect all" &&
                Localization.Pair(AppLanguage.Italian, "Confirm cookie deletion", "Confirmă ștergerea cookie-urilor") != "Confirm cookie deletion" &&
                Localization.Pair(AppLanguage.German, "Confirm history deletion", "Confirmă ștergerea istoricului") != "Confirm history deletion" &&
                Localization.Pair(AppLanguage.Portuguese, "Confirm cleanup", "Confirmă curățarea") != "Confirm cleanup" &&
                Localization.Text(AppLanguage.French, "Close open browsers and rescan before cleanup. Nothing was deleted.") != "Close open browsers and rescan before cleanup. Nothing was deleted." &&
                Localization.Text(AppLanguage.Spanish, "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.") != "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.";
            string cleanupTranslationDetails = String.Join(",", new[]
            {
                (Localization.Pair(AppLanguage.French, "Select all", "RO") != "Select all").ToString(),
                (Localization.Pair(AppLanguage.Spanish, "Deselect all", "RO") != "Deselect all").ToString(),
                (Localization.Pair(AppLanguage.Italian, "Confirm cookie deletion", "RO") != "Confirm cookie deletion").ToString(),
                (Localization.Pair(AppLanguage.German, "Confirm history deletion", "RO") != "Confirm history deletion").ToString(),
                (Localization.Pair(AppLanguage.Portuguese, "Confirm cleanup", "RO") != "Confirm cleanup").ToString(),
                (Localization.Text(AppLanguage.French, "Close all open browsers and rescan before cleanup. Nothing was deleted.") != "Close all open browsers and rescan before cleanup. Nothing was deleted.").ToString(),
                (Localization.Text(AppLanguage.Spanish, "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.") != "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.").ToString()
            });
            cleanupTranslations = cleanupTranslationDetails == "True,True,True,True,True,True,True";
            results.Add((cleanupTranslations ? "PASS" : "FAIL") + " | cleanup safety translations | " + (cleanupTranslations ? "translated" : cleanupTranslationDetails));
            bool widgetFormatting = PerformanceWidgetFormatting.FormatPercent(118.0) == "100%" &&
                PerformanceWidgetFormatting.FormatPercent(null) == "—" &&
                PerformanceWidgetFormatting.FormatRate(125.0) == "1Kbps" &&
                PerformanceWidgetFormatting.FormatRate(125000.0) == "1Mbps" &&
                PerformanceWidgetFormatting.FormatRate(-1.0) == "—";
            results.Add((widgetFormatting ? "PASS" : "FAIL") + " | compact performance widget values | " + (widgetFormatting ? "CPU/GPU/RAM percentages and network bit rates are formatted safely" : "widget values or rate units are incorrect"));
            bool widgetUsesOpaqueSurface = typeof(PerformanceWidgetForm).GetNestedType("WidgetUsageBar", BindingFlags.Instance | BindingFlags.NonPublic) == null;
            try
            {
                using (CompactPerformanceWidgetSurface widgetSurface = new CompactPerformanceWidgetSurface())
                {
                    MethodInfo getStyle = typeof(Control).GetMethod("GetStyle", BindingFlags.Instance | BindingFlags.NonPublic);
                    bool supportsTransparentBackColor = getStyle != null && (bool)getStyle.Invoke(widgetSurface, new object[] { ControlStyles.SupportsTransparentBackColor });
                    widgetUsesOpaqueSurface = widgetUsesOpaqueSurface && !supportsTransparentBackColor && widgetSurface.BackColor.A == 255;
                }
            }
            catch { widgetUsesOpaqueSurface = false; }
            results.Add((widgetUsesOpaqueSurface ? "PASS" : "FAIL") + " | widget opens without transparency exception | " + (widgetUsesOpaqueSurface ? "the compact widget paints on an opaque custom surface" : "the widget surface enables unsupported transparent backgrounds"));
            bool pearlWidgetChrome = false;
            try
            {
                PearlWidgetMenuColorTable colors = new PearlWidgetMenuColorTable();
                pearlWidgetChrome = typeof(PearlWidgetMenuRenderer).IsSubclassOf(typeof(ToolStripProfessionalRenderer)) &&
                    colors.ToolStripDropDownBackground.R < 40 && colors.MenuItemSelected.R > colors.ToolStripDropDownBackground.R &&
                    colors.MenuItemSelected.G > colors.ToolStripDropDownBackground.G;
                using (PearlProgressTrack progressTrack = new PearlProgressTrack { Size = new Size(240, 18) })
                using (Bitmap rendered = new Bitmap(240, 18)) progressTrack.DrawToBitmap(rendered, new Rectangle(0, 0, 240, 18));
            }
            catch { pearlWidgetChrome = false; }
            results.Add((pearlWidgetChrome ? "PASS" : "FAIL") + " | black-pearl popup and progress styling | " + (pearlWidgetChrome ? "widget menu palette and custom progress surface initialize and paint" : "premium popup or progress renderer failed to initialize"));
            bool widgetCloseHitTest = false;
            try
            {
                using (CompactPerformanceWidgetSurface widgetSurface = new CompactPerformanceWidgetSurface())
                {
                    widgetSurface.Size = new Size(322, 58);
                    widgetCloseHitTest = widgetSurface.IsCloseButton(new Point(widgetSurface.Width - 12, widgetSurface.Height / 2)) && !widgetSurface.IsCloseButton(new Point(18, widgetSurface.Height / 2));
                }
            }
            catch { }
            results.Add((widgetCloseHitTest ? "PASS" : "FAIL") + " | visible widget close control | " + (widgetCloseHitTest ? "the X hit area is separate from the drag area" : "the widget close hit-test overlaps its metrics or misses the X"));
            bool widgetOptimizeHitTest = false;
            try
            {
                using (CompactPerformanceWidgetSurface widgetSurface = new CompactPerformanceWidgetSurface())
                {
                    widgetSurface.Size = new Size(422, 58);
                    Point optimizeCenter = new Point(widgetSurface.Width - CompactPerformanceWidgetSurface.CloseButtonWidth - CompactPerformanceWidgetSurface.OptimizeButtonWidth / 2 - 8, widgetSurface.Height / 2);
                    widgetOptimizeHitTest = widgetSurface.IsOptimizeButton(optimizeCenter) && !widgetSurface.IsCloseButton(optimizeCenter) &&
                        !widgetSurface.IsOptimizeButton(new Point(18, widgetSurface.Height / 2)) && widgetSurface.IsCloseButton(new Point(widgetSurface.Width - 12, widgetSurface.Height / 2)) &&
                        typeof(MemoryManagementPage).GetMethod("OptimizeFromWidget", BindingFlags.Instance | BindingFlags.NonPublic) != null;
                }
            }
            catch { widgetOptimizeHitTest = false; }
            results.Add((widgetOptimizeHitTest ? "PASS" : "FAIL") + " | widget memory optimization action | " + (widgetOptimizeHitTest ? "the RAM optimization button has a distinct hit area and calls the existing memory optimizer" : "widget optimization action is missing or overlaps the close control"));
            bool widgetGameBooster = false;
            try { widgetGameBooster = VerifyWidgetGameBoosterIndicator(); }
            catch { }
            results.Add((widgetGameBooster ? "PASS" : "FAIL") + " | widget Game Booster indicator | paints both states with and without a battery, leaves both buttons separate and localizes the status");
        }
    }
}
