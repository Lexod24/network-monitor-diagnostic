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
        public static int Run(string outputPath)
        {
            List<string> results = new List<string>();
            bool blocked = TemporaryCleanupPage.MayBeRunning(new[] { "test" }, name => { throw new UnauthorizedAccessException(); });
            results.Add((blocked ? "PASS" : "FAIL") + " | cleanup preserves files when process state is unknown");
            using (Process current = Process.GetCurrentProcess())
            {
                long ticks = current.StartTime.ToUniversalTime().Ticks;
                bool identity = MemoryManagementPage.MatchesCreationTime(current.Handle, ticks) && !MemoryManagementPage.MatchesCreationTime(current.Handle, ticks + 1);
                results.Add((identity ? "PASS" : "FAIL") + " | RAM trim verifies identity on the actual process handle");
            }
            using (Process self = Process.GetCurrentProcess())
            {
                string executable = GameBoosterPage.ProcessPath.Read(self.Id);
                var paths = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
                var detected = GameBoosterPage.ScanGames(new[] { executable }, paths, 0, null);
                var tracked = GameBoosterPage.ScanGames(new[] { executable }, paths, detected.ProcessId, detected.Executable);
                string unrelated = Path.Combine(Path.GetTempPath(), Path.GetFileName(executable));
                var rejected = GameBoosterPage.ScanGames(new[] { unrelated }, paths, 0, null);
                bool valid = detected.ProcessId == self.Id && tracked.ProcessId == self.Id && rejected.ProcessId == 0;
                results.Add((valid ? "PASS" : "FAIL") + " | game detection, active session and same-name path rejection");
            }
            bool confirmLanguages = Enum.GetValues(typeof(AppLanguage)).Cast<AppLanguage>().All(lang =>
                lang == AppLanguage.English || Localization.Pair(lang, "Confirm force stop", "Confirmă oprirea forțată") != "Confirm force stop");
            results.Add((confirmLanguages ? "PASS" : "FAIL") + " | force stop confirmation available in seven languages");
            bool upgrade = AutoUpdater.IsUpgrade(new Version("2.3.15.0"), new Version("2.3.16")) &&
                !AutoUpdater.IsUpgrade(new Version("2.3.15"), new Version("2.3.15.0")) &&
                !AutoUpdater.IsUpgrade(new Version("2.3.16"), new Version("2.3.15"));
            results.Add((upgrade ? "PASS" : "FAIL") + " | updater compares installed and staged product versions");
            string fixture = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "NetworkMonitor-update-test-" + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                string target = Path.Combine(fixture, "old"), staged = Path.Combine(fixture, "next");
                File.WriteAllText(target, "old"); File.WriteAllText(staged, "next");
                try { AutoUpdater.ReplaceAndRestart(target, staged, exe => { throw new IOException("test"); }); } catch (IOException) { }
                bool restored = File.ReadAllText(target) == "old";
                bool launched = false;
                AutoUpdater.ReplaceAndRestart(target, staged, exe => launched = File.ReadAllText(exe) == "next");
                results.Add((restored && launched ? "PASS" : "FAIL") + " | staged replacement and rollback in an isolated folder");
            }
            finally { Directory.Delete(fixture, true); }
            using (StringReader oversized = new StringReader(new string('x', 500)))
            {
                bool limited = !HttpsProbe.MatchesConnectTest(oversized) && oversized.Peek() == 'x' &&
                    HttpsProbe.MatchesConnectTest(new StringReader("Microsoft Connect Test\r\n"));
                results.Add((limited ? "PASS" : "FAIL") + " | connectivity probe reads a bounded response");
            }
            string diskFixture = Path.Combine(Path.GetTempPath(), "NSM-DiskTest-" + Guid.NewGuid().ToString("N"));
            string cache = Path.Combine(diskFixture, "stremio-cache");
            string video = Path.Combine(cache, "chunk");
            string keep = Path.Combine(diskFixture, "keep.txt");
            Directory.CreateDirectory(cache);
            try
            {
                File.WriteAllBytes(video, new byte[512]);
                File.WriteAllBytes(keep, new byte[16]);
                string copyDir = Path.Combine(diskFixture, "second");
                string copy = Path.Combine(copyDir, "chunk");
                Directory.CreateDirectory(copyDir);
                bool ranked;
                try
                {
                    File.Copy(video, copy);
                    var inventory = new DuplicateInventory();
                    inventory.Read(diskFixture, CancellationToken.None, null);
                    results.Add((inventory.FilesHashed == 2 ? "PASS" : "FAIL") + " | duplicate scan skips payload with unique length");
                    ranked = inventory.Groups.Count == 2 && inventory.Groups.All(g => g.Count == 2 && g[0].Bytes == 512);
                    var changed = new byte[512];
                    changed[0] = 1;
                    File.WriteAllBytes(copy, changed);
                    var different = new DuplicateInventory();
                    different.Read(diskFixture, CancellationToken.None, null);
                    ranked &= different.Groups.Count == 0;
                }
                finally { File.Delete(copy); Directory.Delete(copyDir); }
                var entry = new CleanupFileCandidate { Root = cache, Path = keep, Length = 16, LastWriteUtc = File.GetLastWriteTimeUtc(keep), CutoffUtc = DateTime.UtcNow.AddMinutes(1) };
                bool outsideKept = !TemporaryCleanupPage.DeleteReviewedFile(entry);
                entry.Path = video;
                entry.LastWriteUtc = File.GetLastWriteTimeUtc(video);
                bool changedKept = !TemporaryCleanupPage.DeleteReviewedFile(entry);
                entry.Length = 512;
                bool deleted = TemporaryCleanupPage.DeleteReviewedFile(entry);
                results.Add((ranked && outsideKept && changedKept && deleted && File.Exists(keep) && !File.Exists(video) &&
                    !AutomaticCleanupPolicy.IsCategoryEligible("stremio-cache", false) ? "PASS" : "FAIL") + " | duplicate files, complete folder contents and reviewed manual cache cleanup");
            }
            finally { File.Delete(video); File.Delete(keep); Directory.Delete(cache); Directory.Delete(diskFixture); }
            string discoveryFixture = Path.Combine(Path.GetTempPath(), "NSM-Discovery-" + Guid.NewGuid().ToString("N"));
            string mockLocal = Path.Combine(discoveryFixture, "Profil Élodie", "Local");
            string redirected = Path.Combine(discoveryFixture, "Redirected", "Tmp");
            string firefoxCache = Path.Combine(mockLocal, "Mozilla", "Firefox", "Profiles", "random.default", "cache2");
            string shaderCache = Path.Combine(mockLocal, "D3DSCache");
            try
            {
                foreach (string directory in new[] { redirected, firefoxCache, shaderCache })
                {
                    Directory.CreateDirectory(directory);
                    string file = Path.Combine(directory, "old-cache");
                    File.WriteAllText(file, "cache");
                    File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddDays(-10));
                }
                File.WriteAllText(Path.Combine(redirected, "recent"), "keep");
                string root = Path.GetPathRoot(discoveryFixture);
                bool appFilesPreserved = true;
                foreach (string appFolder in new[] { "xlog_logitech", "LGHUB", "DiscordPTB" })
                {
                    string appDir = Directory.CreateDirectory(Path.Combine(redirected, appFolder)).FullName;
                    string appFile = Path.Combine(appDir, "settings.db");
                    File.WriteAllText(appFile, "fixture");
                    File.SetLastWriteTimeUtc(appFile, DateTime.UtcNow.AddDays(-10));
                    var reviewed = new CleanupFileCandidate { Path = appFile, Root = redirected, Length = 7,
                        LastWriteUtc = File.GetLastWriteTimeUtc(appFile), CutoffUtc = DateTime.UtcNow.AddDays(-1) };
                    appFilesPreserved &= !TemporaryCleanupPage.DeleteReviewedFile(reviewed) && File.Exists(appFile);
                }
                results.Add((appFilesPreserved ? "PASS" : "FAIL") + " | Logitech and Discord data protected even inside redirected TEMP");
                string unknownRoot = Directory.CreateDirectory(Path.Combine(mockLocal, "Temp", "UnlistedApp", "profile")).FullName;
                string unknownFile = Path.Combine(unknownRoot, "preferences.tmp");
                File.WriteAllText(unknownFile, "keep preferences");
                File.SetLastWriteTimeUtc(unknownFile, DateTime.UtcNow.AddYears(-1));
                var detected = TemporaryCleanupPage.FindDiskCandidates(root, mockLocal, false, false, CancellationToken.None, null);
                var closed = detected.Select(c => c.Id).OrderBy(id => id).SequenceEqual(new[] { "browser-cache", "directx" }) &&
                    detected.All(c => c.Files.Count == 1 && c.Files[0].Length == 5);
                results.Add((detected.All(c => c.Files.All(f => f.Path != unknownFile)) && File.Exists(unknownFile) &&
                    !AutomaticCleanupPolicy.IsCategoryEligible("user-temp", false) ? "PASS" : "FAIL") + " | unknown application preferences in shared TEMP never selected");
                var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments, Environment.SpecialFolderOption.DoNotVerify);
                if (!String.IsNullOrEmpty(docs))
                    results.Add((TemporaryCleanupPage.ProtectedTempLocation(Path.Combine(docs, "Temp")) ? "PASS" : "FAIL") +
                        " | redirected TEMP inside personal documents excluded");
                using (var page = new TemporaryCleanupPage())
                {
                    var snapshot = detected.First(c => c.Id == "directx");
                    var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    var catalog = (List<CleanupCategory>)typeof(TemporaryCleanupPage).GetField("categories", flags).GetValue(page);
                    var target = catalog.First(c => c.Id == snapshot.Id);
                    target.Files.AddRange(snapshot.Files);
                    target.Selected.Checked = true;
                    var result = TemporaryCleanupPage.DeleteCategoryFiles(new[] { snapshot }, snapshot.Files);
                    page.ApplyCleanupResult(new[] { snapshot }, result);
                    var preview = (TextBox)typeof(TemporaryCleanupPage).GetField("previewText", flags).GetValue(page);
                    results.Add((result.DeletedPaths.Count == snapshot.Files.Count && result.Freed == 5 && !target.Selected.Checked &&
                        target.Files.Count == 0 && !target.PreviewButton.Enabled && preview.Text == result.Summary(page.Language)
                        ? "PASS" : "FAIL") + " | one-step cleanup reconciles selection, result and stale preview");
                }
                string downloads = TemporaryCleanupPage.DownloadsPath();
                results.Add((!String.IsNullOrEmpty(downloads) && TemporaryCleanupPage.ProtectedTempLocation(Path.Combine(downloads, "Temp"))
                    ? "PASS" : "FAIL") + " | redirected TEMP inside Windows Downloads excluded");

                string nested = Path.Combine(redirected, "Temp");
                Directory.CreateDirectory(nested);
                string single = Path.Combine(nested, "one.tmp");
                File.WriteAllText(single, "test");
                File.SetLastWriteTimeUtc(single, DateTime.UtcNow.AddDays(-3));
                var once = detected.First(c => c.Id == "browser-cache").Files;
                var stopped = new AutomaticCleanupResult();
                TemporaryCleanupPage.DeleteAutomaticFiles(true, once, CancellationToken.None, stopped, delegate { return true; });
                results.Add((stopped.DeletedFiles == 0 && stopped.SkippedBrowserCategories == 1 && File.Exists(once[0].Path) ? "PASS" : "FAIL") +
                    " | browser opened after scan preserves cache");
                results.Add((TemporaryCleanupPage.LimitNotice(49999, AppLanguage.Romanian).Length == 0 &&
                    TemporaryCleanupPage.LimitNotice(50000, AppLanguage.Romanian).Contains("Limită") ? "PASS" : "FAIL") + " | scan limit visible at threshold");
                var open = TemporaryCleanupPage.FindDiskCandidates(root, mockLocal, true, false, CancellationToken.None, null);

                string otherDrive = String.Equals(root, @"D:\", StringComparison.OrdinalIgnoreCase) ? @"C:\" : @"D:\";
                var other = TemporaryCleanupPage.FindDiskCandidates(otherDrive, mockLocal, false, false, CancellationToken.None, null);
                results.Add((closed && open.All(c => !c.IsBrowserCategory) && detected.All(c => c.Id != "user-temp") && other.Count == 0 ? "PASS" : "FAIL") +
                    " | disk cleanup discovery with relocated profile, redirected temp, Firefox, missing optional software, and volume selection");
            }
            finally { if (Directory.Exists(discoveryFixture)) Directory.Delete(discoveryFixture, true); }
            bool cleanupBulkSelection = false;
            try
            {
                using (TemporaryCleanupPage cleanupPage = new TemporaryCleanupPage())
                {
                    System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                    System.Reflection.FieldInfo selectField = typeof(TemporaryCleanupPage).GetField("selectAllCheckBox", flags);
                    System.Reflection.FieldInfo categoriesField = typeof(TemporaryCleanupPage).GetField("categories", flags);
                    CheckBox selectAll = selectField == null ? null : selectField.GetValue(cleanupPage) as CheckBox;
                    List<CleanupCategory> cleanupCategories = categoriesField == null ? null : categoriesField.GetValue(cleanupPage) as List<CleanupCategory>;
                    if (selectAll != null && cleanupCategories != null && cleanupCategories.Count > 0)
                    {
                        selectAll.Checked = true;
                        bool allChecked = cleanupCategories.All(delegate(CleanupCategory category) { return category.Selected.Checked == (!category.ConfirmCookies && !category.ConfirmHistory); });
                        selectAll.Checked = false;
                        bool allUnchecked = cleanupCategories.All(delegate(CleanupCategory category) { return !category.Selected.Checked; });
                        cleanupBulkSelection = allChecked && allUnchecked;
                    }
                }
            }
            catch { }
            results.Add((cleanupBulkSelection ? "PASS" : "FAIL") + " | cleanup select/deselect all | " + (cleanupBulkSelection ? "master control updates every cleanup category in both directions" : "bulk category selection did not complete"));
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
            bool gameProfileMatching = GameBoosterPage.Matches(@"C:\Games\WorldOfTanks\WorldOfTanks.exe", @"c:\games\worldoftanks\worldoftanks.EXE") && !GameBoosterPage.Matches(@"C:\Games\WorldOfTanks\WorldOfTanks.exe", @"D:\Other\WorldOfTanks.exe") && !GameBoosterPage.Matches(null, @"C:\Games\game.exe");
            results.Add((gameProfileMatching ? "PASS" : "FAIL") + " | game profile process matching | configured executable path is matched case-insensitively and rejects a different install path");
            List<string> normalizedGameProfiles = GameBoosterPage.NormalizeProfiles(new[] { @"C:\Games\A.exe", @"c:\games\a.EXE", "", @"C:\Games\readme.txt" });
            bool gameProfiles = normalizedGameProfiles.Count == 1 && String.Equals(normalizedGameProfiles[0], @"C:\Games\A.exe", StringComparison.OrdinalIgnoreCase);
            results.Add((gameProfiles ? "PASS" : "FAIL") + " | multiple game profile validation | de-duplicates paths case-insensitively and rejects non-executable entries");
            VerifyInstalledGameDiscovery(results);
            bool gameBoosterLayout = VerifyGameBoosterLayout();
            results.Add((gameBoosterLayout ? "PASS" : "FAIL") + " | Game Booster layout | panels and the Remove button stay inside the viewport when shrinking and expanding");
            bool benchmarkModeSelection = VerifyBenchmarkModeSelection();
            results.Add((benchmarkModeSelection ? "PASS" : "FAIL") + " | game benchmark mode selection | one-click capture uses current settings, and optional comparison controls fit when expanded");
            bool updateProgressStrip = VerifyUpdateProgressStrip();
            results.Add((updateProgressStrip ? "PASS" : "FAIL") + " | update progress strip | localized stage text fits from compact to wide windows");
            bool comboPopupBounds = VerifyGlassComboPopupBounds();
            results.Add((comboPopupBounds ? "PASS" : "FAIL") + " | selector popup bounds | wide, compact and secondary-monitor lists stay inside the owning window");
            bool boostDefaults = GameBoosterPage.ResolveBoostSetting(null) && GameBoosterPage.ResolveBoostSetting(1) &&
                !GameBoosterPage.ResolveBoostSetting(0) && !GameBoosterPage.ResolveBoostSetting("invalid");
            results.Add((boostDefaults ? "PASS" : "FAIL") + " | default Game Booster options | both options default to enabled and explicit opt-outs are preserved");
            bool gamePriorityPolicy = GameBoosterPage.CanPromotePriority(ProcessPriorityClass.Normal) && GameBoosterPage.CanPromotePriority(ProcessPriorityClass.BelowNormal) &&
                !GameBoosterPage.CanPromotePriority(ProcessPriorityClass.Idle) && !GameBoosterPage.CanPromotePriority(ProcessPriorityClass.AboveNormal) &&
                !GameBoosterPage.CanPromotePriority(ProcessPriorityClass.High) && !GameBoosterPage.CanPromotePriority(ProcessPriorityClass.RealTime);
            results.Add((gamePriorityPolicy ? "PASS" : "FAIL") + " | game priority boost policy | only Normal or BelowNormal can be temporarily raised; elevated and Idle priorities remain unchanged");
            string priorityRoundTrip = VerifyGamePriorityRoundTrip();
            results.Add(priorityRoundTrip + " | native game priority round trip | exercises only the running self-test process");
            bool powerPlanRestorePolicy = GameBoosterPage.ShouldRestorePowerPlan(new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"), new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")) &&
                !GameBoosterPage.ShouldRestorePowerPlan(new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"), new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"));
            results.Add((powerPlanRestorePolicy ? "PASS" : "FAIL") + " | temporary game power plan restore policy | restores only while the app's temporary plan is still active, preserving a user-changed plan");
            Guid originalScheme = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
            bool powerRecoveryRecord = GameBoosterPage.ParsePowerRecovery(originalScheme.ToString("D")) == originalScheme &&
                GameBoosterPage.ParsePowerRecovery("unknown") == null &&
                GameBoosterPage.ParsePowerRecovery("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c") == null &&
                GameBoosterPage.ParsePowerRecovery(Guid.Empty.ToString("D")) == null;
            results.Add((powerRecoveryRecord ? "PASS" : "FAIL") + " | game power plan recovery record | reads a saved previous plan and rejects invalid or temporary plan values");
            string[] boosterTabNames = Enum.GetValues(typeof(AppLanguage)).Cast<AppLanguage>().Select(delegate(AppLanguage value) { return Localization.Get(value, "GameBoosterTab"); }).ToArray();
            bool boosterNavigationLocalized = boosterTabNames.Length == 7 && boosterTabNames.All(delegate(string value) { return !String.IsNullOrWhiteSpace(value); }) && boosterTabNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 7;
            results.Add((boosterNavigationLocalized ? "PASS" : "FAIL") + " | Game Booster navigation localization | all seven app languages have a distinct non-empty module label");
            double frameInterval;
            double p95 = PresentMonCapture.HistogramPercentile(new long[] { 0, 1, 0, 1, 1 }, 3, .95);
            bool frameTimingParsing = PresentMonCapture.TryParseFrameInterval(new[] { "60.000" }, 0, out frameInterval) && Math.Abs(frameInterval - 60.0) < .001 &&
                !PresentMonCapture.TryParseFrameInterval(new[] { "0" }, 0, out frameInterval) &&
                !PresentMonCapture.TryParseFrameInterval(new[] { "1001" }, 0, out frameInterval) && Math.Abs(p95 - .4) < .001;
            results.Add((frameTimingParsing ? "PASS" : "FAIL") + " | game frame timing metrics | parses bounded invariant-culture frame intervals and computes p95 correctly");
            PresentStreamStatistics streams = new PresentStreamStatistics();
            streams.Add("0x1234", 10);
            streams.Add("0x2345", 100);
            streams.Add("0x1234", 30);
            FrameMetrics mainStream = streams.Snapshot();
            bool separatePresentStreams = mainStream.Frames == 2 && Math.Abs(mainStream.AverageFps - 50) < .001 &&
                Math.Abs(mainStream.P95FrameTimeMs - 30) < .001;
            results.Add((separatePresentStreams ? "PASS" : "FAIL") + " | separate game swap-chain metrics | average and p95 use the stream with the most measured presents");
            PresentStreamStatistics benchmarkFrames = new PresentStreamStatistics();
            benchmarkFrames.Add("0x1234", 1505);
            bool longDisplayFrame = Math.Abs(benchmarkFrames.Snapshot().P99FrameTimeMs - 1510) < .001 &&
                PresentMonCapture.TryParseFrameInterval(new[] { "1505" }, 0, out frameInterval, true) &&
                !PresentMonCapture.TryParseFrameInterval(new[] { "NA" }, 0, out frameInterval, true);
            results.Add((longDisplayFrame ? "PASS" : "FAIL") + " | displayed-frame benchmark | keeps long displayed intervals and rejects non-displayed frames");
            GameBenchmarkRun[] referenceRuns = MakeBenchmarkRuns(BenchmarkMode.Reference, 60, 16, 59, 17, 61, 18);
            GameBenchmarkRun[] clearImprovement = MakeBenchmarkRuns(BenchmarkMode.Priority, 65, 14, 64, 13, 66, 14);
            GameBenchmarkRun[] mixed = MakeBenchmarkRuns(BenchmarkMode.Priority, 65, 20, 64, 22, 66, 21);
            GameBenchmarkRun[] overlapping = MakeBenchmarkRuns(BenchmarkMode.Priority, 60, 17, 61, 15, 62, 16);
            GameBenchmarkRun decodedRun = GameBenchmarkRun.Parse(referenceRuns[0].Serialize());
            bool benchmarkComparison =
                GameBenchmarkRun.Compare(referenceRuns, clearImprovement) == BenchmarkOutcome.Better &&
                GameBenchmarkRun.Compare(clearImprovement, referenceRuns) == BenchmarkOutcome.Worse &&
                GameBenchmarkRun.Compare(referenceRuns, mixed) == BenchmarkOutcome.Mixed &&
                GameBenchmarkRun.Compare(referenceRuns, overlapping) == BenchmarkOutcome.NoClearChange &&
                GameBenchmarkRun.Compare(referenceRuns, clearImprovement.Take(2).ToArray()) == BenchmarkOutcome.NeedMoreRuns &&
                decodedRun != null && decodedRun.Mode == BenchmarkMode.Reference && decodedRun.Context == "sample" &&
                Math.Abs(decodedRun.Fps - 60) < .001 && Math.Abs(decodedRun.P99 - 16) < .001 &&
                GameBenchmarkRun.Parse("1|sample|NaN|10") == null;
            results.Add((benchmarkComparison ? "PASS" : "FAIL") + " | game benchmark comparison | requires three runs, accounts for variation and rejects corrupted summaries");
            bool workspaceSwitchFillsHost = false;
            try
            {
                using (Panel workspace = new Panel { Size = new Size(800, 600) })
                using (Panel header = new Panel { Dock = DockStyle.Top, Height = 100 })
                using (Panel host = new Panel { Dock = DockStyle.Fill })
                using (Panel oldPage = new Panel { Dock = DockStyle.Fill })
                using (Panel newPage = new Panel { Dock = DockStyle.Fill, Visible = false })
                {
                    workspace.Controls.Add(host);
                    workspace.Controls.Add(header);
                    host.Controls.Add(oldPage);
                    host.Controls.Add(newPage);
                    workspace.PerformLayout();
                    host.PerformLayout();
                    Control active = WorkspacePageTransition.Activate(oldPage, newPage, host, header, false);
                    workspaceSwitchFillsHost = active == newPage && !header.Visible && !oldPage.Visible && newPage.Visible &&
                        newPage.Bounds == host.ClientRectangle && host.ClientSize.Width > 500 && host.ClientSize.Height > 300;
                }
            }
            catch { workspaceSwitchFillsHost = false; }
            results.Add((workspaceSwitchFillsHost ? "PASS" : "FAIL") + " | workspace navigation fills page host | " + (workspaceSwitchFillsHost ? "switch hides the old page, recalculates the parent layout, and stretches the new page to the full content area" : "the selected page remained undersized or the header layout did not update"));
            bool bufferedWorkspaceBackground = false;
            try
            {
                using (LiquidBackdropPanel page = new LiquidBackdropPanel())
                using (BufferedWorkspacePanel host = new BufferedWorkspacePanel())
                using (Bitmap target = new Bitmap(320, 180))
                using (Graphics graphics = Graphics.FromImage(target))
                {
                    MethodInfo getStyle = typeof(Control).GetMethod("GetStyle", BindingFlags.Instance | BindingFlags.NonPublic);
                    bool pageBuffered = getStyle != null && (bool)getStyle.Invoke(page, new object[] { ControlStyles.OptimizedDoubleBuffer });
                    bool hostBuffered = getStyle != null && (bool)getStyle.Invoke(host, new object[] { ControlStyles.OptimizedDoubleBuffer });
                    Rectangle bounds = new Rectangle(0, 0, target.Width, target.Height);
                    LiquidBackdropPainter.Paint(graphics, bounds);
                    FieldInfo backgroundField = typeof(LiquidBackdropPainter).GetField("Backgrounds", BindingFlags.Static | BindingFlags.NonPublic);
                    Dictionary<Size, Bitmap> backgrounds = backgroundField == null ? null : backgroundField.GetValue(null) as Dictionary<Size, Bitmap>;
                    Bitmap firstBackground = backgrounds != null && backgrounds.ContainsKey(bounds.Size) ? backgrounds[bounds.Size] : null;
                    LiquidBackdropPainter.Paint(graphics, bounds);
                    Bitmap secondBackground = backgrounds != null && backgrounds.ContainsKey(bounds.Size) ? backgrounds[bounds.Size] : null;
                    bufferedWorkspaceBackground = pageBuffered && hostBuffered && firstBackground != null && Object.ReferenceEquals(firstBackground, secondBackground);
                }
            }
            catch { bufferedWorkspaceBackground = false; }
            results.Add((bufferedWorkspaceBackground ? "PASS" : "FAIL") + " | buffered page transitions and cached backdrop | " + (bufferedWorkspaceBackground ? "workspace and page use double buffering; repeated page paints reuse the rendered background" : "workspace buffering or background cache is missing"));
            bool resizeScalingIsDebounced = typeof(ResponsiveFontScaleController).GetField("resizeDebounce", BindingFlags.Instance | BindingFlags.NonPublic) != null &&
                typeof(ResponsiveFontScaleController).GetMethod("ScaleChildren", BindingFlags.Instance | BindingFlags.NonPublic) == null;
            results.Add((resizeScalingIsDebounced ? "PASS" : "FAIL") + " | responsive resize workload | " + (resizeScalingIsDebounced ? "font scaling is debounced and anchored control geometry is left to WinForms" : "resize path still recursively scales every child"));
            bool overviewMetricValuesVisible = false;
            try
            {
                using (TableLayoutPanel layout = new TableLayoutPanel { Size = new Size(800, 108), ColumnCount = 4, RowCount = 2, Padding = Padding.Empty })
                {
                    for (int i = 0; i < 4; i++) layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25F));
                    layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
                    layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54F));
                    List<Label> values = new List<Label>();
                    for (int row = 0; row < 2; row++)
                        for (int column = 0; column < 4; column++)
                        {
                            Label value;
                            MainForm.AddMetricCell(layout, column, row, "Metric", out value);
                            values.Add(value);
                        }
                    layout.CreateControl();
                    layout.PerformLayout();
                    foreach (Control cell in layout.Controls) cell.PerformLayout();
                    overviewMetricValuesVisible = values.All(delegate(Label value) { return value.Text == "—" && value.Height >= 14; });
                }
            }
            catch { }
            results.Add((overviewMetricValuesVisible ? "PASS" : "FAIL") + " | overview metric card value layout | " + (overviewMetricValuesVisible ? "both dashboard rows reserve enough height for the displayed values" : "metric values are clipped by their card rows"));
            bool helperImageSizePolicy = MemoryAdminHelperClient.IsValidHelperImageLength(11776) &&
                MemoryAdminHelperClient.IsValidHelperImageLength(4096) && !MemoryAdminHelperClient.IsValidHelperImageLength(4095) &&
                MemoryAdminHelperClient.IsValidHelperImageLength(8L * 1024 * 1024) && !MemoryAdminHelperClient.IsValidHelperImageLength(8L * 1024 * 1024 + 1);
            results.Add((helperImageSizePolicy ? "PASS" : "FAIL") + " | elevated helper image validation | " + (helperImageSizePolicy ? "accepts the compiled helper size and rejects out-of-range images" : "helper image size policy mismatch"));
            bool productIconValid = false;
            string productIconDetails = "icon not checked";
            try
            {
                string iconPath = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "assets", "NetworkMonitor.ico"));
                using (BinaryReader iconReader = new BinaryReader(File.OpenRead(iconPath)))
                {
                    ushort reserved = iconReader.ReadUInt16();
                    ushort type = iconReader.ReadUInt16();
                    ushort count = iconReader.ReadUInt16();
                    HashSet<int> sizes = new HashSet<int>();
                    bool entriesValid = reserved == 0 && type == 1 && count == 7;
                    for (int i = 0; i < count; i++)
                    {
                        int width = iconReader.ReadByte();
                        int height = iconReader.ReadByte();
                        iconReader.ReadBytes(2);
                        ushort planes = iconReader.ReadUInt16();
                        ushort bitsPerPixel = iconReader.ReadUInt16();
                        uint byteCount = iconReader.ReadUInt32();
                        uint offset = iconReader.ReadUInt32();
                        int size = width == 0 ? 256 : width;
                        sizes.Add(size);
                        entriesValid = entriesValid && height == width && planes == 1 && bitsPerPixel == 32 && byteCount > 0 && offset >= 6 + (16 * count) && offset + byteCount <= iconReader.BaseStream.Length;
                    }
                    int[] requiredIconSizes = new int[] { 16, 24, 32, 48, 64, 128, 256 };
                    productIconValid = entriesValid && requiredIconSizes.All(delegate(int size) { return sizes.Contains(size); });
                    productIconDetails = "reserved=" + reserved + ", type=" + type + ", frames=" + count + ", sizes=" + String.Join(",", sizes.OrderBy(delegate(int size) { return size; }).Select(delegate(int size) { return size.ToString(CultureInfo.InvariantCulture); }).ToArray());
                }
            }
            catch (Exception ex) { productIconDetails = ex.GetType().Name + ": " + ex.Message; }
            results.Add((productIconValid ? "PASS" : "FAIL") + " | multi-resolution product icon | " + (productIconValid ? "ICO directory contains valid 32-bit frames for 16–256 px" : productIconDetails));
            DateTime cleanupCutoff = new DateTime(2026, 11, 30, 12, 0, 0, DateTimeKind.Utc);
            bool automaticCleanupPolicy =
                AutomaticCleanupPolicy.ShouldRunOnExit(1) &&
                !AutomaticCleanupPolicy.ShouldRunOnExit(0) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("user-temp", true) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("user-temp", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("browser-cache", true) &&
                AutomaticCleanupPolicy.IsCategoryEligible("browser-cache", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("browser-cookies", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("browser-history", false) &&
                !AutomaticCleanupPolicy.IsCategoryEligible("unknown", false) &&
                AutomaticCleanupPolicy.IsOldEnough(cleanupCutoff.AddTicks(-1), cleanupCutoff) &&
                !AutomaticCleanupPolicy.IsOldEnough(cleanupCutoff, cleanupCutoff) &&
                !AutomaticCleanupPolicy.IsOldEnough(cleanupCutoff.AddTicks(1), cleanupCutoff);
            results.Add((automaticCleanupPolicy ? "PASS" : "FAIL") + " | automatic exit cleanup safety policy | " + (automaticCleanupPolicy ? "only approved temp/cache categories qualify, browser cache waits for browsers to close, and age cutoff is strict" : "automatic cleanup eligibility or age boundary mismatch"));
            bool settingsTranslations = new[] { AppLanguage.English, AppLanguage.Romanian, AppLanguage.French, AppLanguage.Spanish, AppLanguage.Italian, AppLanguage.German, AppLanguage.Portuguese }.All(delegate(AppLanguage item)
            {
                return !String.IsNullOrWhiteSpace(Localization.Get(item, "StartWithWindows")) &&
                    !String.IsNullOrWhiteSpace(Localization.Get(item, "CleanTemporaryFilesOnExit")) &&
                    !String.IsNullOrWhiteSpace(Localization.Get(item, "CleanTemporaryFilesOnExitDetails"));
            });
            results.Add((settingsTranslations ? "PASS" : "FAIL") + " | startup and exit-cleanup settings labels | " + (settingsTranslations ? "all seven supported languages have translated labels and cleanup details" : "a settings translation is missing"));
            DateTime memoryNow = new DateTime(2026, 1, 1, 0, 1, 0, DateTimeKind.Local);
            bool memoryPolicy = !MemoryOptimizerPolicy.ShouldOptimize(false, 5, 15, memoryNow.AddSeconds(-40), memoryNow, null, 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 15, 15, memoryNow.AddSeconds(-40), memoryNow, null, 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-29), memoryNow, null, 5, false) &&
                MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-30), memoryNow, null, 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-40), memoryNow, memoryNow.AddMinutes(-4), 5, false) &&
                !MemoryOptimizerPolicy.ShouldOptimize(true, 5, 15, memoryNow.AddSeconds(-40), memoryNow, null, 5, true) &&
                MemoryOptimizerPolicy.CanTrimProcess(123, 999, 456, "ordinaryapp") &&
                !MemoryOptimizerPolicy.CanTrimProcess(123, 999, 456, "svchost") &&
                !MemoryOptimizerPolicy.CanTrimProcess(456, 999, 456, "ordinaryapp") &&
                !MemoryOptimizerPolicy.CanTrimProcess(999, 999, 456, "ordinaryapp");
            results.Add((memoryPolicy ? "PASS" : "FAIL") + " | memory optimizer policy | " + (memoryPolicy ? "sustained threshold, cooldown, fullscreen pause, and protected-process exclusions enforced" : "memory optimizer policy mismatch"));
            WifiTelemetry parsedWifi = WifiTelemetryReader.Parse("Signal : 87%\r\nRadio type : 802.11ax\r\nChannel : 44\r\nBand : 5 GHz\r\nReceive rate (Mbps) : 1201\r\nTransmit rate (Mbps) : 960\r\nBSSID : AA-BB-CC-DD-EE-FF\r\nSSID : PrivateNetwork");
            bool wifiTelemetryParsing = parsedWifi.SignalPercent == 87 && parsedWifi.Channel == 44 && parsedWifi.Band == "5 GHz" &&
                parsedWifi.RadioType == "802.11ax" && parsedWifi.ReceiveRateMbps == 1201 && parsedWifi.TransmitRateMbps == 960;
            WifiTelemetry selectedWifi = WifiTelemetryReader.Parse("Name : Wi-Fi\r\nSignal : 30%\r\nChannel : 6\r\n\r\nName : Wi-Fi 2\r\nSignal : 87%\r\nChannel : 44\r\n", "Wi-Fi 2");
            wifiTelemetryParsing = wifiTelemetryParsing && selectedWifi.SignalPercent == 87 && selectedWifi.Channel == 44 && selectedWifi.Band == null &&
                WifiTelemetryReader.Parse("Channel : 999").Channel == null && WifiTelemetryReader.Parse("Signal : 120%").SignalPercent == null;
            results.Add((wifiTelemetryParsing ? "PASS" : "FAIL") + " | Wi-Fi telemetry parsing | " + (wifiTelemetryParsing ? "signal, channel, band and link rates parsed without storing BSSID/SSID" : "parsed Wi-Fi telemetry mismatch"));
            bool nativeWifiRules = NativeWifiReader.BandFromCenterFrequencyKHz(2437000) == "2.4 GHz" &&
                NativeWifiReader.BandFromCenterFrequencyKHz(5180000) == "5 GHz" &&
                NativeWifiReader.BandFromCenterFrequencyKHz(5975000) == "6 GHz" &&
                NativeWifiReader.BandFromCenterFrequencyKHz(0) == null &&
                NativeWifiReader.PhyName(10) == "802.11ax / HE" && NativeWifiReader.PhyName(11) == "802.11be / EHT" &&
                NativeWifiReader.PhyName(999) == null;
            results.Add((nativeWifiRules ? "PASS" : "FAIL") + " | native Wi-Fi frequency and PHY interpretation | " + (nativeWifiRules ? "band uses native frequency, not an ambiguous channel; unknown values stay unavailable" : "native frequency/PHY mapping mismatch"));
            LoadLatencyRequestBudget loadBudget = new LoadLatencyRequestBudget();
            Uri downloadRequest = new Uri(LoadLatencyTestPolicy.Origin + "/__down?bytes=" + LoadLatencyTestPolicy.DownloadBytesPerRequest.ToString(CultureInfo.InvariantCulture));
            bool boundedDownload = LoadLatencyTestPolicy.TryReserve(downloadRequest, "GET", 0, loadBudget) &&
                LoadLatencyTestPolicy.TryReserve(downloadRequest, "GET", 0, loadBudget) &&
                !LoadLatencyTestPolicy.TryReserve(downloadRequest, "GET", 0, loadBudget);
            Uri uploadRequest = new Uri(LoadLatencyTestPolicy.Origin + "/__up?bytes=" + LoadLatencyTestPolicy.UploadBytesPerRequest.ToString(CultureInfo.InvariantCulture));
            bool boundedUpload = LoadLatencyTestPolicy.TryReserve(uploadRequest, "POST", LoadLatencyTestPolicy.UploadBytesPerRequest, loadBudget) &&
                LoadLatencyTestPolicy.TryReserve(uploadRequest, "POST", LoadLatencyTestPolicy.UploadBytesPerRequest, loadBudget) &&
                !LoadLatencyTestPolicy.TryReserve(uploadRequest, "POST", LoadLatencyTestPolicy.UploadBytesPerRequest, loadBudget);
            bool loadTargetGuard = !LoadLatencyTestPolicy.TryReserve(new Uri("https://example.com/__down?bytes=8388608"), "GET", 0, new LoadLatencyRequestBudget()) &&
                !LoadLatencyTestPolicy.TryReserve(new Uri(LoadLatencyTestPolicy.Origin + "/__results?bytes=0"), "GET", 0, new LoadLatencyRequestBudget()) &&
                !LoadLatencyTestPolicy.TryReserve(downloadRequest, "POST", 0, new LoadLatencyRequestBudget()) &&
                !LoadLatencyTestPolicy.TryReserve(uploadRequest, "POST", 1, new LoadLatencyRequestBudget()) &&
                loadBudget.PayloadBytes == LoadLatencyTestPolicy.MaximumPayloadBytes;
            LoadLatencyRequestBudget zeroBudget = new LoadLatencyRequestBudget();
            bool boundedZeroRequests = true;
            for (int i = 0; i < LoadLatencyTestPolicy.MaximumZeroByteRequests; i++)
                boundedZeroRequests = boundedZeroRequests && LoadLatencyTestPolicy.TryReserve(new Uri(LoadLatencyTestPolicy.Origin + "/__down?bytes=0"), "GET", 0, zeroBudget);
            boundedZeroRequests = boundedZeroRequests && !LoadLatencyTestPolicy.TryReserve(new Uri(LoadLatencyTestPolicy.Origin + "/__down?bytes=0"), "GET", 0, zeroBudget);
            bool loadBudgetRules = boundedDownload && boundedUpload && loadTargetGuard && boundedZeroRequests &&
                LoadLatencyTestPolicy.MaximumPayloadBytes == 24 * 1024 * 1024 && LoadLatencyTestPolicy.MaximumDurationSeconds == 60;
            results.Add((loadBudgetRules ? "PASS" : "FAIL") + " | loaded-latency destination and traffic budget | " + (loadBudgetRules ? "only documented Cloudflare endpoints, fixed transfer sizes/counts, 24 MiB payload and zero-byte probes capped" : "loaded-latency request policy did not enforce its bounds"));
            DateTime logClickTime = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            DateTime lastLogLaunch = DateTime.MinValue;
            bool firstLogClick = MainForm.ShouldLaunchLogs(logClickTime, ref lastLogLaunch);
            bool duplicateLogClick = MainForm.ShouldLaunchLogs(logClickTime.AddMilliseconds(150), ref lastLogLaunch);
            bool laterLogClick = MainForm.ShouldLaunchLogs(logClickTime.AddMilliseconds(1300), ref lastLogLaunch);
            bool logLaunchDebounce = firstLogClick && !duplicateLogClick && laterLogClick;
            results.Add((logLaunchDebounce ? "PASS" : "FAIL") + " | open-logs click debounce | " + (logLaunchDebounce ? "a double click launches Explorer once; a later intentional click still works" : "duplicate Explorer launch was not suppressed"));
            string loadModule = LoadLatencyTestPolicy.BuildModule(AppLanguage.English);
            string loadModuleRo = LoadLatencyTestPolicy.BuildModule(AppLanguage.Romanian);
            bool loadPrivacy = loadModule.Contains("logAimApiUrl:null") && loadModule.Contains("logMeasurementApiUrl:null") &&
                loadModule.Contains("connect-src 'self'") && LoadLatencyTestPolicy.BootstrapUri == LoadLatencyTestPolicy.Origin + "/robots.txt" && loadModule.Contains("redirect:'error'") &&
                loadModule.Contains("measurements:[{type:'latency',numPackets:10}") &&
                loadModule.Contains("event.data==='cancel'") && loadModule.Contains("event.data==='start'") && loadModule.Contains("send('ready')") &&
                loadModule.Contains("engine.pause()") && loadModule.Contains("policy.durationSeconds*1000") &&
                loadModule.Contains("bandwidthAbortRequestDuration:policy.requestAbortMs") && loadModule.Contains("engine.onError=") && loadModule.Contains("send('progress'") &&
                LoadLatencyTestPolicy.GetConfirmation(AppLanguage.English).Contains("No account, API key, or payment") &&
                LoadLatencyTestPolicy.GetConfirmation(AppLanguage.Romanian).Contains("Nu cere cont, cheie API sau plată") &&
                loadModuleRo.Contains("rezultatele nu sunt păstrate de aplicație") && !loadModule.Contains("fetch('https://") &&
                !loadModule.Contains("send('results')");
            bool loadStartsOnlyOnExplicitStart = loadModule.Contains("if(event.data==='start'&&engine&&!done&&!started)") &&
                loadModule.Contains("send('ready');");
            bool loadDialogControls = false;
            string loadDialogControlDetails = "not inspected";
            try
            {
                bool startCallbackCalled = false;
                using (LoadLatencyTestDialog dialog = new LoadLatencyTestDialog(AppLanguage.English, delegate()
                {
                    startCallbackCalled = true;
                    return Task.FromResult(true);
                }))
                {
                    Control[] startControls = dialog.Controls.Find("loadStartButton", true);
                    Control[] cancelControls = dialog.Controls.Find("loadCancelButton", true);
                    loadDialogControls = startControls.Length == 1 && cancelControls.Length == 1 && startControls[0].Enabled && cancelControls[0].Enabled &&
                        startControls[0].Text == Localization.Get(AppLanguage.English, "LoadStartButton") &&
                        cancelControls[0].Text == Localization.Get(AppLanguage.English, "LoadCancel") && !startCallbackCalled;
                    loadDialogControls = loadDialogControls && !startCallbackCalled;
                    loadDialogControlDetails = "start=" + startControls.Length + ", cancel=" + cancelControls.Length + ", callback=" + startCallbackCalled;
                }
            }
            catch { loadDialogControls = false; }
            bool loadDisclosureLocalized = LoadLatencyTestPolicy.GetDisclosure(AppLanguage.Romanian).Contains("Cloudflare") &&
                !LoadLatencyTestPolicy.GetDisclosure(AppLanguage.Romanian).EndsWith("Continui?", StringComparison.Ordinal) &&
                LoadLatencyTestPolicy.GetDisclosure(AppLanguage.English).Contains("your Internet plan may count the traffic");
            bool loadPreflightSafe = loadStartsOnlyOnExplicitStart && loadDialogControls && loadDisclosureLocalized;
            results.Add((loadPreflightSafe ? "PASS" : "FAIL") + " | loaded-latency preflight UI | " +
                (loadPreflightSafe ? "native localized Start and Cancel controls; closing before Start sends no test traffic" : "preflight controls, start gate, or disclosure missing (gate=" + loadStartsOnlyOnExplicitStart + ", controls=" + loadDialogControls + ", details=" + loadDialogControlDetails + ", disclosure=" + loadDisclosureLocalized + ")"));
            List<LoadLatencySessionMarker> loadMarkers = new List<LoadLatencySessionMarker>
            {
                new LoadLatencySessionMarker { Timestamp = DateTimeOffset.Parse("2026-01-02T03:04:05Z", CultureInfo.InvariantCulture), Kind = "start", Outcome = "running" },
                new LoadLatencySessionMarker { Timestamp = DateTimeOffset.Parse("2026-01-02T03:05:05Z", CultureInfo.InvariantCulture), Kind = "end", Outcome = "cancelled" }
            };
            string loadTimeline = LoadLatencyTestPolicy.FormatTimeline(loadMarkers, AppLanguage.English);
            bool loadTimelineSafe = loadTimeline.Contains("ordinary probes were paused") && loadTimeline.Contains("cancelled") &&
                !loadTimeline.Contains("Mbps") && !loadTimeline.Contains("ms") && !loadTimeline.Contains("bytes");
            results.Add((loadPrivacy && loadTimelineSafe ? "PASS" : "FAIL") + " | loaded-latency disclosure, no result upload, and report separation | " + (loadPrivacy && loadTimelineSafe ? "both languages disclose provider traffic and app payment/account requirements; report retains interval markers only" : "loaded-latency privacy/language/timeline regression"));
            Sample wifiPrivacySample = BaseSample();
            wifiPrivacySample.WifiSsid = "PrivateNetwork-DoNotExport";
            wifiPrivacySample.WifiBssid = "AA-BB-CC-DD-EE-FF";
            wifiPrivacySample.WifiSignalSource = "Windows Native Wi-Fi API";
            wifiPrivacySample.WifiSignalPrecision = "Driver-reported percentage";
            string wifiPrivacyCsv = CsvLogger.FormatSampleRow(wifiPrivacySample);
            bool wifiIdentifiersExcluded = !wifiPrivacyCsv.Contains(wifiPrivacySample.WifiSsid) && !wifiPrivacyCsv.Contains(wifiPrivacySample.WifiBssid) &&
                wifiPrivacyCsv.Contains(wifiPrivacySample.WifiSignalSource) && wifiPrivacyCsv.Contains(wifiPrivacySample.WifiSignalPrecision);
            results.Add((wifiIdentifiersExcluded ? "PASS" : "FAIL") + " | Wi-Fi telemetry CSV provenance and identifier exclusion | " + (wifiIdentifiersExcluded ? "source and precision export without SSID/BSSID" : "Wi-Fi export privacy/provenance mismatch"));
            bool eventMapping = WindowsNetworkEvents.Classify("Microsoft-Windows-WLAN-AutoConfig/Operational", "Microsoft-Windows-WLAN-AutoConfig", 8003) == "WindowsWifiDisconnected" &&
                WindowsNetworkEvents.Classify("System", "Microsoft-Windows-DNS-Client", 1014) == "WindowsDnsTimeout" &&
                WindowsNetworkEvents.Classify("Microsoft-Windows-Dhcp-Client/Operational", "Microsoft-Windows-Dhcp-Client", 1001, 2) == "WindowsDhcpIssue" &&
                WindowsNetworkEvents.Classify("System", "Microsoft-Windows-NDIS", 10400, 3) == "WindowsAdapterReset" &&
                WindowsNetworkEvents.Classify("Microsoft-Windows-Dhcp-Client/Operational", "Microsoft-Windows-Dhcp-Client", 1001, 4) == null &&
                WindowsNetworkEvents.Classify("System", "UnrelatedProvider", 9999) == null;
            results.Add((eventMapping ? "PASS" : "FAIL") + " | Windows event classification and filtering | " + (eventMapping ? "known WLAN/DNS categories retained; unrelated IDs ignored" : "event classification mismatch"));
            WindowsNetworkEvents.BeginSession(DateTimeOffset.Now);
            List<string> readableWindowsEvents = WindowsNetworkEvents.Capture(DateTimeOffset.Now);
            bool eventReaderSafe = readableWindowsEvents.All(delegate(string value) { return Regex.IsMatch(value, @"^Windows[A-Za-z]+:\d+$", RegexOptions.CultureInvariant); });
            results.Add((eventReaderSafe ? "PASS" : "FAIL") + " | Windows event log read-only fallback | " + (eventReaderSafe ? (WindowsNetworkEvents.ReadableThisSession ? "accessible channels return categories only" : "unavailable channels degrade gracefully without admin") : "unexpected event payload shape"));
            bool eventPermissionStates = WindowsNetworkEvents.AccessStatusKey(false, false, false) == "WindowsEventAccessNotConsented" &&
                WindowsNetworkEvents.AccessStatusKey(true, true, false) == "WindowsEventAccessDenied" &&
                WindowsNetworkEvents.AccessStatusKey(true, false, false) == "WindowsEventAccessUnavailable" &&
                WindowsNetworkEvents.AccessStatusKey(true, false, true) == "WindowsEventAccessReadable";
            results.Add((eventPermissionStates ? "PASS" : "FAIL") + " | event consent and permission reporting | " + (eventPermissionStates ? "not-consented, denied, unavailable, and readable are distinct" : "event access states collapsed"));
            bool newEventLocalization = Localization.Event(AppLanguage.English, "WindowsWifiDisconnected:2").Contains("Wi-Fi disconnected ×2") &&
                Localization.Event(AppLanguage.Romanian, "WifiAccessPointChanged").Contains("Punctul de acces Wi-Fi s-a schimbat");
            results.Add((newEventLocalization ? "PASS" : "FAIL") + " | new diagnostic event localization | " + (newEventLocalization ? "English and Romanian strings render event categories" : "new event translation missing"));
            bool aiDataDisclosure = Localization.Get(AppLanguage.English, "AIDataNotice").Contains("counts by Windows event category") &&
                Localization.Get(AppLanguage.English, "AIConsentPrompt").Contains("does not send raw CSV") &&
                Localization.Get(AppLanguage.Romanian, "AIDataNotice").Contains("numarul pe categorii de evenimente Windows") &&
                Localization.Get(AppLanguage.Romanian, "AIConsentPrompt").Contains("BSSID") &&
                !Localization.Get(AppLanguage.English, "AIConsentPrompt").Contains("event message contents");
            results.Add((aiDataDisclosure ? "PASS" : "FAIL") + " | AI data disclosure for new evidence | " + (aiDataDisclosure ? "both languages disclose aggregate Wi-Fi/event fields and excluded identifiers" : "AI data consent notice omits new aggregate fields"));
            bool stopGate = !MonitoringSessionPolicy.CanStop(true, false) &&
                MonitoringSessionPolicy.CanStop(true, true) && !MonitoringSessionPolicy.CanStop(false, true);
            bool duplicateClickGate = MonitoringSessionPolicy.ShouldAcceptToggle(0, 100, 1000, 500) &&
                !MonitoringSessionPolicy.ShouldAcceptToggle(1000, 1400, 1000, 500) &&
                MonitoringSessionPolicy.ShouldAcceptToggle(1000, 1600, 1000, 500);
            results.Add((stopGate && duplicateClickGate ? "PASS" : "FAIL") + " | monitoring start cannot immediately stop into an empty diagnosis | " +
                (stopGate && duplicateClickGate ? "first sample gate and double-click debounce prevent an empty report" : "startup protection mismatch"));
            Test(results, "healthy window", HealthyWindow(), "Nu s-au detectat intreruperi");
            Test(results, "wifi disconnect", WindowWith(delegate(Sample s) { s.WifiState = "Disconnected"; }), "Wi-Fi");
            Test(results, "weak signal", WindowWith(delegate(Sample s) { s.WifiSignalPercent = 20; }), "Semnal Wi-Fi");
            IList<Sample> windowsEvidence = WindowWith(delegate(Sample s)
            {
                s.WifiChannel = 44; s.WifiBand = "5 GHz"; s.WifiRadioType = "802.11ax"; s.WifiReceiveRateMbps = 1201; s.WifiTransmitRateMbps = 960;
                s.Events = "WindowsWifiDisconnected:1;WindowsDhcpIssue:2;WifiAccessPointChanged";
            });
            string windowsEvidenceReport = DiagnosticEngine.Analyze(windowsEvidence, AppLanguage.English);
            string windowsEvidenceRomanian = DiagnosticEngine.Analyze(windowsEvidence, AppLanguage.Romanian);
            bool windowsEvidenceReported = windowsEvidenceReport.Contains("channel 44") && windowsEvidenceReport.Contains("Windows log: Wi-Fi disconnected ×6") &&
                windowsEvidenceReport.Contains("Windows logs:") && windowsEvidenceRomanian.Contains("canal 44") && windowsEvidenceRomanian.Contains("Jurnal Windows: Wi-Fi deconectat ×6");
            results.Add((windowsEvidenceReported ? "PASS" : "FAIL") + " | Wi-Fi and Windows evidence report | " + (windowsEvidenceReported ? "radio details and event categories appear in English and Romanian" : "channel=" + windowsEvidenceReport.Contains("channel 44") + ", count=" + windowsEvidenceReport.Contains("Windows log: Wi-Fi disconnected ×6") + ", access=" + windowsEvidenceReport.Contains("Windows logs:") + ", roChannel=" + windowsEvidenceRomanian.Contains("canal 44") + ", roCount=" + windowsEvidenceRomanian.Contains("Jurnal Windows: Wi-Fi deconectat ×6")));
            Test(results, "gateway ICMP non-response", WindowWith(delegate(Sample s) { s.GatewayPingStatus = "TimedOut"; s.GatewayLatencyMs = null; }), "probele ICMP nu au primit răspuns");
            Test(results, "all independent probes fail", WindowWith(delegate(Sample s) { s.InternetPingStatus = "TimedOut"; s.HttpsStatus = "AllFailed"; s.HttpsSucceeded = 0; s.HttpsAttempted = 3; }), "toate tintele ICMP IPv4/IPv6 si cele trei endpointuri HTTPS au esuat impreuna");
            Test(results, "one HTTPS endpoint fails but others work", WindowWith(delegate(Sample s) { s.InternetPingStatus = "TimedOut"; s.HttpsStatus = "Success"; s.HttpsSucceeded = 2; s.HttpsAttempted = 3; }), "nu confirma o cadere de Internet");
            Test(results, "dns failure", WindowWith(delegate(Sample s) { s.DnsStatus = "Failed"; }), "DNS");
            Test(results, "all DNS names fail", WindowWith(delegate(Sample s) { s.DnsStatus = "AllFailed"; s.DnsSucceeded = 0; s.DnsAttempted = 3; }), "toate cele trei nume de test");
            Test(results, "partial DNS results", WindowWith(delegate(Sample s) { s.DnsSucceeded = 2; s.DnsAttempted = 3; }), "raspunsuri diferite");
            Test(results, "per endpoint breakdown", WindowWith(delegate(Sample s) { s.HttpsEndpointResults = "www.msftconnecttest.com=Timeout;www.google.com=Success@24ms;cp.cloudflare.com=Failed"; s.HttpsAttempted = 3; s.HttpsSucceeded = 1; }), "www.google.com 6/6");
            Test(results, "icmp filtered but https works", WindowWith(delegate(Sample s) { s.InternetPingStatus = "Unavailable"; s.HttpsStatus = "Success"; }), "nu confirma o cadere de Internet");
            IList<Sample> gatewaySpikeWindow = HealthyWindow().Cast<Sample>().ToList();
            for (int i = 0; i < gatewaySpikeWindow.Count; i++) gatewaySpikeWindow[i].GatewayLatencyMs = i == gatewaySpikeWindow.Count - 1 ? 180 : 8;
            gatewaySpikeWindow[gatewaySpikeWindow.Count - 1].Events = String.Join(";", NetworkProbe.FindSampleEvents(gatewaySpikeWindow[gatewaySpikeWindow.Count - 1],
                gatewaySpikeWindow.Take(gatewaySpikeWindow.Count - 1).ToList()));
            Test(results, "gateway latency spike relative to recent baseline", gatewaySpikeWindow, "Creștere bruscă a latenței locale");
            ProbeResult majorityTargets = NetworkProbe.AggregateInternetTargets(new InternetTargetObservation[]
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                new InternetTargetObservation { Name = "Google", Status = "Success", LatencyMs = 40 },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            });
            bool majorityTargetAggregation = majorityTargets.Status == "Success" && majorityTargets.LatencyMs == 30;
            results.Add((majorityTargetAggregation ? "PASS" : "FAIL") + " | multi-target majority and median | " + (majorityTargetAggregation ? "2/3 targets reachable; median latency selected" : "target aggregation mismatch"));
            ProbeResult oneTarget = NetworkProbe.AggregateInternetTargets(new InternetTargetObservation[]
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 18 },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            });
            ProbeResult noTargets = NetworkProbe.AggregateInternetTargets(new InternetTargetObservation[]
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            });
            bool targetFailureStates = oneTarget.Status == "Partial" && oneTarget.LatencyMs == 18 && noTargets.Status == "AllFailed" && !noTargets.LatencyMs.HasValue;
            results.Add((targetFailureStates ? "PASS" : "FAIL") + " | partial and total target failure | " + (targetFailureStates ? "single target stays reachable; all-failed stays distinct" : "target failure classification mismatch"));
            Sample filteredTarget = BaseSample();
            filteredTarget.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                new InternetTargetObservation { Name = "Google", Status = "Success", LatencyMs = 24 },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            filteredTarget.Events = "InternetTargetDisagreement";
            Sample oneTargetNoHttps = BaseSample();
            oneTargetNoHttps.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            oneTargetNoHttps.HttpsStatus = "AllFailed";
            oneTargetNoHttps.Events = "InternetTargetDisagreement";
            Sample allUnavailable = BaseSample();
            allUnavailable.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            allUnavailable.HttpsStatus = "AllFailed";
            bool connectivityConsensus = NetworkProbe.DetermineConnectivity(filteredTarget) == "Partial" &&
                NetworkProbe.DetermineConnectivity(oneTargetNoHttps) == "Partial" && NetworkProbe.DetermineConnectivity(allUnavailable) == "OutageSuspected";
            results.Add((connectivityConsensus ? "PASS" : "FAIL") + " | endpoint disagreement and outage states | " + (connectivityConsensus ? "partial endpoint reachability is separated from suspected total outage" : "connectivity consensus mismatch"));
            IList<Sample> differingTargets = WindowWith(delegate(Sample s)
            {
                s.InternetPingStatus = "Success";
                s.InternetTargetResults = new List<InternetTargetObservation>
                {
                    new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                    new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Quad9", Status = "Success", LatencyMs = 24 }
                };
            });
            bool destinationFinding = DiagnosticEngine.AssessLikelySegment(differingTargets, AppLanguage.English).IndexOf("Some external destinations", StringComparison.Ordinal) >= 0;
            results.Add((destinationFinding ? "PASS" : "FAIL") + " | destination-specific response disagreement | " + (destinationFinding ? "does not mislabel a single filtered target as full outage" : "destination disagreement not diagnosed"));
            IList<Sample> upstreamOutage = WindowWith(delegate(Sample s)
            {
                s.InternetPingStatus = "AllFailed";
                s.InternetTargetResults = new List<InternetTargetObservation>
                {
                    new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
                };
                s.HttpsStatus = "AllFailed";
            });
            bool upstreamFinding = DiagnosticEngine.AssessLikelySegment(upstreamOutage, AppLanguage.English).IndexOf("Beyond the gateway", StringComparison.Ordinal) >= 0;
            results.Add((upstreamFinding ? "PASS" : "FAIL") + " | gateway-isolated external outage | " + (upstreamFinding ? "gateway success separates upstream-path suspicion" : "upstream segment not identified"));
            IList<Sample> localOutage = WindowWith(delegate(Sample s)
            {
                s.GatewayPingStatus = "TimedOut";
                s.GatewayLatencyMs = null;
                s.InternetPingStatus = "AllFailed";
                s.InternetTargetResults = new List<InternetTargetObservation>
                {
                    new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
                };
                s.HttpsStatus = "AllFailed";
            });
            bool localFinding = DiagnosticEngine.AssessLikelySegment(localOutage, AppLanguage.English).IndexOf("Local link to gateway", StringComparison.Ordinal) >= 0;
            results.Add((localFinding ? "PASS" : "FAIL") + " | local gateway-correlated outage | " + (localFinding ? "classifies the first failing segment as local" : "local segment not identified"));
            IList<Sample> routeSwitch = WindowWith(delegate(Sample s) { s.ActiveInterfaceChanged = true; });
            bool routeSwitchFinding = DiagnosticEngine.AssessLikelySegment(routeSwitch, AppLanguage.English).IndexOf("switched the active route interface", StringComparison.Ordinal) >= 0;
            results.Add((routeSwitchFinding ? "PASS" : "FAIL") + " | active route switch diagnosis | " + (routeSwitchFinding ? "notes route transitions without inferring cause" : "route switch not surfaced"));
            IList<Sample> dnsOnly = WindowWith(delegate(Sample s) { s.DnsStatus = "AllFailed"; s.InternetPingStatus = "Success"; });
            bool dnsFinding = DiagnosticEngine.AssessLikelySegment(dnsOnly, AppLanguage.English).IndexOf("DNS", StringComparison.Ordinal) >= 0;
            results.Add((dnsFinding ? "PASS" : "FAIL") + " | DNS failure while external IP remains reachable | " + (dnsFinding ? "separates name resolution from IP reachability" : "DNS segment not identified"));
            bool traceArgumentsSafe = RouteTrace.BuildArguments() == "/d /4 /h 8 /w 350 1.1.1.1" &&
                RouteTrace.BuildArguments(true) == "/d /6 /h 8 /w 350 2606:4700:4700::1111" &&
                RouteTrace.SelectIpv6Route(false, true) && !RouteTrace.SelectIpv6Route(true, true);
            results.Add((traceArgumentsSafe ? "PASS" : "FAIL") + " | bounded route trace arguments | " + (traceArgumentsSafe ? "fixed target; eight hops; 350 ms per probe" : "route trace options changed"));
            string traceFixture = "Tracing route to 1.1.1.1 over a maximum of 8 hops\r\n  1    1 ms    2 ms    3 ms  192.168.1.1\r\n  2     *       *       *     Request timed out.\r\n  3    8 ms    9 ms   10 ms  1.1.1.1\r\nTrace complete.";
            List<RouteTraceHop> parsedTrace = RouteTrace.ParseHops(traceFixture);
            bool traceParser = parsedTrace.Count == 3 && parsedTrace[0].Responded && parsedTrace[0].Address == "192.168.1.1" &&
                !parsedTrace[1].Responded && String.IsNullOrEmpty(parsedTrace[1].Address) && parsedTrace[2].Responded &&
                RouteTrace.Summarize(parsedTrace, "1.1.1.1", AppLanguage.English) == Localization.Get(AppLanguage.English, "RouteTraceSummaryReached");
            results.Add((traceParser ? "PASS" : "FAIL") + " | route trace hop parsing | " + (traceParser ? "latencies, addresses, and unanswered hops are separated" : "route trace rows were not parsed correctly"));
            List<RouteTraceHop> partialTrace = RouteTrace.ParseHops("  1    2 ms    3 ms    4 ms  192.168.1.1\r\n  2     *       *       *     Request timed out.");
            string partialTraceSummary = RouteTrace.Summarize(partialTrace, "1.1.1.1", AppLanguage.English);
            bool partialTraceIsCautious = partialTrace.Count == 2 && partialTraceSummary.IndexOf("not reached", StringComparison.OrdinalIgnoreCase) >= 0 &&
                partialTraceSummary.IndexOf("outage", StringComparison.OrdinalIgnoreCase) < 0;
            results.Add((partialTraceIsCautious ? "PASS" : "FAIL") + " | route trace partial result interpretation | " + (partialTraceIsCautious ? "timeouts are described without claiming an outage" : "partial trace was overinterpreted"));
            List<RouteTraceHop> noReplyTrace = RouteTrace.ParseHops("  1     *       *       *     Request timed out.");
            bool noReplyTraceIsCautious = noReplyTrace.Count == 1 &&
                RouteTrace.Summarize(noReplyTrace, "1.1.1.1", AppLanguage.Romanian) == Localization.Get(AppLanguage.Romanian, "RouteTraceSummaryNoReplies") &&
                RouteTrace.Summarize(new List<RouteTraceHop>(), "1.1.1.1", AppLanguage.English) == Localization.Get(AppLanguage.English, "RouteTraceSummaryUnavailable");
            results.Add((noReplyTraceIsCautious ? "PASS" : "FAIL") + " | route trace no-response and empty states | " + (noReplyTraceIsCautious ? "both states are explained without a false outage diagnosis" : "route trace empty-state handling mismatch"));
            bool interfaceTypes = NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Wireless80211) == "Wi-Fi" &&
                NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Ethernet) == "Ethernet" &&
                NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Tunnel) == "Tunnel" &&
                NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Loopback) == "Other";
            results.Add((interfaceTypes ? "PASS" : "FAIL") + " | active interface categories | " + (interfaceTypes ? "Wi-Fi, Ethernet, and other types distinguished without names" : "interface type mapping mismatch"));
            Sample ethernetWifiOff = BaseSample(); ethernetWifiOff.ActiveInterfaceType = "Ethernet"; ethernetWifiOff.WifiRelevant = false; ethernetWifiOff.WifiState = "Disconnected";
            ethernetWifiOff.Events = String.Join(";", NetworkProbe.FindSampleEvents(ethernetWifiOff, new List<Sample>()));
            bool ethernetIgnoresWifi = !NetworkProbe.HasWifiIssue(ethernetWifiOff) &&
                DiagnosticEngine.Analyze(new List<Sample> { ethernetWifiOff }).IndexOf("adaptorul deconectat", StringComparison.OrdinalIgnoreCase) < 0 &&
                NetworkProbe.DetermineConnectivity(ethernetWifiOff) == "OK";
            results.Add((ethernetIgnoresWifi ? "PASS" : "FAIL") + " | Ethernet with Wi-Fi disconnected | " + (ethernetIgnoresWifi ? "inactive Wi-Fi is not diagnosed as the active fault" : "inactive Wi-Fi created a false finding"));
            Sample wifiDisconnected = BaseSample(); wifiDisconnected.WifiState = "Disconnected"; wifiDisconnected.ActiveInterfaceType = "Wi-Fi"; wifiDisconnected.WifiRelevant = true;
            wifiDisconnected.Events = String.Join(";", NetworkProbe.FindSampleEvents(wifiDisconnected, new List<Sample>()));
            bool activeWifiRecognized = NetworkProbe.HasWifiIssue(wifiDisconnected) && wifiDisconnected.Events.Contains("WiFiDisconnected") &&
                NetworkProbe.DetermineConnectivity(wifiDisconnected) == "Degraded";
            results.Add((activeWifiRecognized ? "PASS" : "FAIL") + " | active Wi-Fi disconnect | " + (activeWifiRecognized ? "disconnect affects status only when Wi-Fi is the active route" : "active Wi-Fi disconnect not diagnosed"));
            Sample partialHttps = BaseSample(); partialHttps.HttpsStatus = "Success"; partialHttps.HttpsSucceeded = 2; partialHttps.HttpsAttempted = 3; partialHttps.Events = "HTTPSProbeDisagreement";
            bool partialHttpsIsPartial = NetworkProbe.DetermineConnectivity(partialHttps) == "Partial";
            results.Add((partialHttpsIsPartial ? "PASS" : "FAIL") + " | one HTTPS endpoint fails, others succeed | " + (partialHttpsIsPartial ? "reports partial endpoint evidence, not degraded Internet" : "partial HTTPS was overclassified"));
            Sample gatewayPingFiltered = BaseSample(); gatewayPingFiltered.GatewayPingStatus = "TimedOut"; gatewayPingFiltered.Events = "GatewayUnreachable";
            bool gatewayFilterIsNotOutage = NetworkProbe.DetermineConnectivity(gatewayPingFiltered) == "OK";
            results.Add((gatewayFilterIsNotOutage ? "PASS" : "FAIL") + " | gateway ICMP filtered but Internet works | " + (gatewayFilterIsNotOutage ? "gateway ping alone does not lower Internet status" : "gateway ICMP was overinterpreted"));
            Sample ipv6Only = BaseSample();
            ipv6Only.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            ipv6Only.InternetPingStatus = "AllFailed"; ipv6Only.InternetLatencyMs = null;
            ipv6Only.Ipv6TargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare IPv6", Status = "Success", LatencyMs = 31 },
                new InternetTargetObservation { Name = "Google IPv6", Status = "Success", LatencyMs = 35 },
                new InternetTargetObservation { Name = "Quad9 IPv6", Status = "Unavailable" }
            };
            ipv6Only.Ipv6LatencyMs = 33;
            ipv6Only.Events = String.Join(";", NetworkProbe.FindSampleEvents(ipv6Only, new List<Sample>()));
            bool ipv6Reachable = NetworkProbe.CountExternalSuccesses(ipv6Only) == 2 &&
                NetworkProbe.DetermineConnectivity(ipv6Only) == "OK" &&
                DiagnosticEngine.Analyze(new List<Sample> { ipv6Only }).Contains("Cloudflare IPv6");
            results.Add((ipv6Reachable ? "PASS" : "FAIL") + " | IPv6-only Internet reachability | " + (ipv6Reachable ? "IPv6 success prevents a false total outage" : "IPv6 reachability was lost or mislabeled"));
            bool scheduledHttps = NetworkProbe.ShouldCheckHttps(true, 3) && NetworkProbe.ShouldCheckHttps(false, 0) &&
                !NetworkProbe.ShouldCheckHttps(false, 2);
            results.Add((scheduledHttps ? "PASS" : "FAIL") + " | periodic HTTPS verification | " + (scheduledHttps ? "HTTPS runs every DNS interval and sooner on weak IP evidence" : "HTTPS schedule mismatch"));
            bool portalResponse = HttpsProbe.ClassifyUnexpectedHttpsResponse(302, "text/html", false) == "PortalOrIntercept" &&
                HttpsProbe.ClassifyUnexpectedHttpsResponse(200, "text/html; charset=utf-8", false) == "PortalOrIntercept" &&
                HttpsProbe.ClassifyUnexpectedHttpsResponse(200, "text/plain", false) == "HTTP_200" &&
                HttpsProbe.ClassifyUnexpectedHttpsResponse(204, "", true) == "Success";
            results.Add((portalResponse ? "PASS" : "FAIL") + " | captive portal/interception response classification | " + (portalResponse ? "redirect/HTML flagged as a clue without treating it as success" : "HTTP response classification mismatch"));
            bool portalConsensus = NetworkProbe.IsCaptivePortalSuspected(new ProbeResult[]
            {
                new ProbeResult { Status = "PortalOrIntercept" },
                new ProbeResult { Status = "PortalOrIntercept" },
                new ProbeResult { Status = "HTTP_403" }
            }) && !NetworkProbe.IsCaptivePortalSuspected(new ProbeResult[] { new ProbeResult { Status = "PortalOrIntercept" }, new ProbeResult { Status = "Success" } });
            Sample portalSample = BaseSample(); portalSample.InternetTargetResults = null; portalSample.InternetPingStatus = "AllFailed";
            portalSample.HttpsStatus = "AllFailed"; portalSample.CaptivePortalSuspected = true; portalSample.Events = "CaptivePortalSuspected";
            portalConsensus = portalConsensus && NetworkProbe.DetermineConnectivity(portalSample) == "Degraded" &&
                DiagnosticEngine.AssessLikelySegment(new List<Sample> { portalSample }, AppLanguage.Romanian).IndexOf("Portal captiv", StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((portalConsensus ? "PASS" : "FAIL") + " | portal needs multiple independent indications | " + (portalConsensus ? "single endpoint is not enough; portal is separated from total outage" : "portal evidence was over/under-classified"));
            bool proxyDetection = HttpsProbe.IsUsingProxy(new WebProxy("http://127.0.0.1:8888"), new Uri("https://example.com/")) &&
                !HttpsProbe.IsUsingProxy(new WebProxy(), new Uri("https://example.com/"));
            results.Add((proxyDetection ? "PASS" : "FAIL") + " | system proxy use detection | " + (proxyDetection ? "records only proxy use, not its address" : "proxy mode detection mismatch"));
            bool relativeSpike = NetworkProbe.IsLatencySpike(220, new double?[] { 78, 82, 80, 79 }) &&
                !NetworkProbe.IsLatencySpike(180, new double?[] { 178, 181, 179, 180 }) &&
                !NetworkProbe.IsLatencySpike(180, new double?[] { 25, 27 });
            results.Add((relativeSpike ? "PASS" : "FAIL") + " | relative latency spike baseline | " + (relativeSpike ? "detects a jump, not a stable high RTT or a short baseline" : "relative latency classification mismatch"));
            Sample ipv6Unavailable = BaseSample();
            ipv6Unavailable.InternetPingStatus = "AllFailed";
            ipv6Unavailable.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            ipv6Unavailable.Ipv6TargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare IPv6", Status = "Unavailable" },
                new InternetTargetObservation { Name = "Google IPv6", Status = "Unavailable" },
                new InternetTargetObservation { Name = "Quad9 IPv6", Status = "Unavailable" }
            };
            bool unsupportedIpv6IsNotLoss = NetworkProbe.CountExternalSuccesses(ipv6Unavailable) == 0 &&
                !ipv6Unavailable.Ipv6TargetResults.Any(delegate(InternetTargetObservation result) { return result.Status != "Unavailable"; }) &&
                NetworkProbe.Ipv6SockAddrSize() == 28;
            results.Add((unsupportedIpv6IsNotLoss ? "PASS" : "FAIL") + " | IPv6 unavailable and sockaddr layout | " + (unsupportedIpv6IsNotLoss ? "unsupported IPv6 targets are excluded; Windows sockaddr layout is correct" : "IPv6 unavailable status or native layout mismatch"));
            List<Sample> loadWindow = new List<Sample>();
            for (int i = 0; i < 6; i++)
            {
                Sample quiet = BaseSample(); quiet.DownloadMbps = 0.1; quiet.UploadMbps = 0.1; quiet.InternetLatencyMs = 20; loadWindow.Add(quiet);
                Sample active = BaseSample(); active.DownloadMbps = 5.0; active.UploadMbps = 0.1; active.InternetLatencyMs = 100; loadWindow.Add(active);
            }
            LoadLatencyComparison loadComparison = LoadLatencyAnalysis.Compare(loadWindow);
            bool loadCorrelation = loadComparison.QuietSamples == 6 && loadComparison.ActiveSamples == 6 && loadComparison.QuietMedianMs == 20 && loadComparison.ActiveMedianMs == 100;
            results.Add((loadCorrelation ? "PASS" : "FAIL") + " | passive quiet-vs-active latency comparison | " + (loadCorrelation ? "medians split by this PC's observed traffic; no generated test traffic" : "load correlation mismatch"));
            bool loadReportCaveat = DiagnosticEngine.Analyze(loadWindow, AppLanguage.English).IndexOf("not a controlled test", StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((loadReportCaveat ? "PASS" : "FAIL") + " | load comparison limits | " + (loadReportCaveat ? "clearly labels correlation as observational" : "missing observational limitation"));
            bool englishReport = DiagnosticEngine.Analyze(HealthyWindow(), AppLanguage.English).IndexOf("NETWORK SESSION DIAGNOSIS", StringComparison.Ordinal) >= 0;
            results.Add((englishReport ? "PASS" : "FAIL") + " | English report | " + (englishReport ? "default report language available" : "English report missing"));
            string romanianReport = DiagnosticEngine.Analyze(HealthyWindow(), AppLanguage.Romanian);
            bool romanianUi = Localization.Get(AppLanguage.Romanian, "ContinueChatGPT") == "Continuă cu ChatGPT" &&
                Localization.Get(AppLanguage.Romanian, "Romanian") == "Română" &&
                Localization.Get(AppLanguage.Romanian, "MetricGateway") == "Router" &&
                Localization.Get(AppLanguage.Romanian, "NoValue") == "—" &&
                Localization.Get(AppLanguage.Romanian, "MetricHeading") != Localization.Get(AppLanguage.English, "MetricHeading");
            results.Add((romanianUi ? "PASS" : "FAIL") + " | Romanian UI labels | " + (romanianUi ? "previously hardcoded controls now have Romanian labels" : "one or more Romanian labels are missing"));
            bool toolbarLabelsRomanian = Localization.Get(AppLanguage.Romanian, "RouteTraceButton") == "Testează ruta" &&
                Localization.Get(AppLanguage.Romanian, "LoadButton") == "Latență sub sarcină" &&
                Localization.Get(AppLanguage.Romanian, "OpenLogs") == "Deschide jurnalele" &&
                Localization.Get(AppLanguage.Romanian, "CopyReport") == "Copiază diagnosticul" &&
                Localization.Get(AppLanguage.Romanian, "AISettings") == "Setări AI" &&
                Localization.Get(AppLanguage.Romanian, "ContinueChatGPT") == "Continuă cu ChatGPT" &&
                Localization.Get(AppLanguage.Romanian, "DisconnectChatGPT") == "Deconectează ChatGPT";
            results.Add((toolbarLabelsRomanian ? "PASS" : "FAIL") + " | Romanian toolbar action labels | " + (toolbarLabelsRomanian ? "all visible actions have Romanian labels" : "one or more toolbar labels are untranslated"));
            Sample localizedRowSample = BaseSample();
            localizedRowSample.WifiState = "Disconnected";
            localizedRowSample.DnsStatus = "Failed";
            localizedRowSample.Connectivity = "Degraded";
            localizedRowSample.Events = "WiFiDisconnected;DNSFailure";
            List<object[]> englishGridRows = SampleDisplayFormatter.FormatSampleGridRows(new List<Sample> { localizedRowSample }, AppLanguage.English);
            List<object[]> romanianGridRows = SampleDisplayFormatter.FormatSampleGridRows(new List<Sample> { localizedRowSample }, AppLanguage.Romanian);
            bool historicalGridRowsRelocalize = englishGridRows.Count == 1 && romanianGridRows.Count == 1 &&
                Convert.ToString(englishGridRows[0][1]) == "Disconnected" && Convert.ToString(romanianGridRows[0][1]) == "Deconectat" &&
                Convert.ToString(englishGridRows[0][8]).Contains("DNS failure") && Convert.ToString(romanianGridRows[0][8]).Contains("Esec DNS") &&
                Convert.ToString(englishGridRows[0][8]) != Convert.ToString(romanianGridRows[0][8]);
            results.Add((historicalGridRowsRelocalize ? "PASS" : "FAIL") + " | historical activity rows relocalize | " + (historicalGridRowsRelocalize ? "existing samples can be rendered in either selected language" : "sample rows retain their original language"));
            bool customControlsInvalidateOnLocalizationChange = false;
            try
            {
                bool buttonInvalidated = false;
                bool chartInvalidated = false;
                using (GlassButton button = new GlassButton())
                {
                    IntPtr buttonHandle = button.Handle;
                    button.Invalidated += delegate { buttonInvalidated = true; };
                    button.Text = Localization.Get(AppLanguage.Romanian, "OpenLogs");
                }
                using (LatencyChartPanel chart = new LatencyChartPanel())
                {
                    IntPtr chartHandle = chart.Handle;
                    chart.Invalidated += delegate { chartInvalidated = true; };
                    chart.Language = AppLanguage.Romanian;
                }
                customControlsInvalidateOnLocalizationChange = buttonInvalidated && chartInvalidated;
            }
            catch { customControlsInvalidateOnLocalizationChange = false; }
            results.Add((customControlsInvalidateOnLocalizationChange ? "PASS" : "FAIL") + " | instant custom-control localization repaint | " + (customControlsInvalidateOnLocalizationChange ? "button text and chart invalidate immediately" : "a custom control did not request repaint"));
            bool updateManifestValid = false;
            bool updateManifestRejectsBadHash = false;
            try
            {
                UpdateManifest parsedUpdate = AutoUpdater.ParseManifest("{\"version\":\"1.2.3\",\"sha256\":\"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa\"}");
                updateManifestValid = parsedUpdate.Version == new Version(1, 2, 3) && parsedUpdate.Sha256.Length == 64;
                try { AutoUpdater.ParseManifest("{\"version\":\"1.2.3\",\"sha256\":\"not-a-hash\"}"); }
                catch (InvalidDataException) { updateManifestRejectsBadHash = true; }
            }
            catch { }
            bool updateMetadataValidation = updateManifestValid && updateManifestRejectsBadHash;
            results.Add((updateMetadataValidation ? "PASS" : "FAIL") + " | updater manifest validation | " + (updateMetadataValidation ? "semantic version and SHA-256 checked; malformed hash rejected" : "manifest validation mismatch"));
            Uri trustedReleaseUri, trustedRawUri, untrustedUpdateUri;
            bool updaterReleaseRouting = AutoUpdater.IsTrustedUpdateUrl(AutoUpdater.GetPackageUrl(new Version(2, 1, 0)), out trustedReleaseUri) &&
                trustedReleaseUri.AbsolutePath == "/Lexod24/network-monitor-diagnostic/releases/download/v2.1.0/NetworkMonitor-Portable.zip" &&
                AutoUpdater.IsTrustedUpdateUrl("https://raw.githubusercontent.com/Lexod24/network-monitor-diagnostic/main/update.json", out trustedRawUri) &&
                !AutoUpdater.IsTrustedUpdateUrl("https://github.com/attacker/example/releases/download/v2.1.0/NetworkMonitor-Portable.zip", out untrustedUpdateUri) &&
                !AutoUpdater.IsTrustedUpdateUrl("http://github.com/Lexod24/network-monitor-diagnostic/releases/download/v2.1.0/NetworkMonitor-Portable.zip", out untrustedUpdateUri);
            results.Add((updaterReleaseRouting ? "PASS" : "FAIL") + " | updater release asset routing | " + (updaterReleaseRouting ? "portable updates use this repository's HTTPS release asset; only the update manifest uses its trusted raw source" : "release asset URL or HTTPS host validation mismatch"));
            byte[] hashInput = Encoding.ASCII.GetBytes("abc");
            string knownHash;
            using (MemoryStream hashStream = new MemoryStream(hashInput)) knownHash = AutoUpdater.ComputeSha256(hashStream);
            bool updateHashCorrect = knownHash == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad";
            results.Add((updateHashCorrect ? "PASS" : "FAIL") + " | updater SHA-256 verification | " + (updateHashCorrect ? "matches the published standard test vector" : "SHA-256 mismatch"));
            string[] untranslatedReportLabels = new string[] { "gateway", " median ", "jitter", "n/a", "success/attempts", "no successful samples" }
                .Where(delegate(string englishText) { return romanianReport.IndexOf(englishText, StringComparison.OrdinalIgnoreCase) >= 0; }).ToArray();
            bool romanianReportLocalized = untranslatedReportLabels.Length == 0;
            results.Add((romanianReportLocalized ? "PASS" : "FAIL") + " | Romanian report localization | " + (romanianReportLocalized ? "statistics and endpoint summaries do not leak English labels" : "untranslated labels: " + String.Join(", ", untranslatedReportLabels)));
            string romanianLoadReport = DiagnosticEngine.Analyze(loadWindow, AppLanguage.Romanian);
            string[] untranslatedLoadLabels = new string[] { "gateway", " median ", "jitter", "n/a", "success/attempts", "no successful samples" }
                .Where(delegate(string englishText) { return romanianLoadReport.IndexOf(englishText, StringComparison.OrdinalIgnoreCase) >= 0; }).ToArray();
            bool romanianLoadLocalized = untranslatedLoadLabels.Length == 0 && romanianLoadReport.Contains("Mediana routerului");
            results.Add((romanianLoadLocalized ? "PASS" : "FAIL") + " | Romanian load comparison localization | " + (romanianLoadLocalized ? "active and quiet period labels are Romanian" : "untranslated load report text: " + String.Join(", ", untranslatedLoadLabels)));
            bool pkce = ChatGptPlanClient.CreateCodeChallenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk") == "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
            results.Add((pkce ? "PASS" : "FAIL") + " | PKCE S256 | " + (pkce ? "RFC challenge vector matches" : "challenge mismatch"));
            bool loopbackCallback = false;
            string loopbackError = "";
            try { loopbackCallback = ChatGptPlanClient.SelfTestLoopbackCallback(); }
            catch (Exception exception) { loopbackError = exception.Message; }
            results.Add((loopbackCallback ? "PASS" : "FAIL") + " | OAuth loopback callback | " + (loopbackCallback ? "local callback received and parsed" : "local callback failed: " + loopbackError));
            bool pendingClientIdRetained = ChatGptPlanClient.ResolveIssuedClientId(null, "issued-client", "new-callback-client") == "issued-client" &&
                ChatGptPlanClient.ResolveIssuedClientId("saved-client", "pending-client", "callback-client") == "saved-client";
            results.Add((pendingClientIdRetained ? "PASS" : "FAIL") + " | OAuth client registration retry | " + (pendingClientIdRetained ? "saved registration ID wins on retry" : "retry registration ID selection failed"));
            string invalidGrantMessage = ChatGptPlanClient.BuildSignInFailureMessage("invalid_grant", "exchanging the authorization code", "(HTTP 400; OAuth error: invalid_grant)");
            bool actionableInvalidGrant = invalidGrantMessage.IndexOf("fresh sign-in", StringComparison.OrdinalIgnoreCase) >= 0 &&
                invalidGrantMessage.IndexOf("kept", StringComparison.OrdinalIgnoreCase) >= 0 &&
                invalidGrantMessage.IndexOf("expired or was already used", StringComparison.OrdinalIgnoreCase) < 0;
            results.Add((actionableInvalidGrant ? "PASS" : "FAIL") + " | OAuth invalid_grant recovery | " + (actionableInvalidGrant ? "retry guidance preserves registration" : "invalid_grant retry guidance missing"));
            bool requestIdSanitized = ChatGptPlanClient.SanitizeRequestId("req_ABC-123") == "req_ABC-123" &&
                ChatGptPlanClient.SanitizeRequestId("req_ABC;secret") == null;
            results.Add((requestIdSanitized ? "PASS" : "FAIL") + " | OAuth request ID display | " + (requestIdSanitized ? "safe request IDs retained; other text rejected" : "request ID sanitization failed"));
            TestOidc(results);
            IList<Sample> privacySamples = HealthyWindow();
            privacySamples[0].Ipv6TargetResults = new List<InternetTargetObservation> { new InternetTargetObservation { Name = "Cloudflare IPv6", Status = "Success" } };
            privacySamples[0].WifiChannel = 44; privacySamples[0].WifiBand = "5 GHz"; privacySamples[0].WifiRadioType = "802.11ax";
            privacySamples[0].WifiReceiveRateMbps = 1201; privacySamples[0].WifiTransmitRateMbps = 960;
            privacySamples[0].Events = "WindowsWifiDisconnected:2;WindowsDhcpIssue:1;WifiAccessPointChanged;MyPrivateWifi;WindowsRawMessage:secret";
            string summary = ChatGptPlanClient.BuildAggregatedSummary(privacySamples, AppLanguage.English);
            bool sanitized = summary.IndexOf("192.0.2.45", StringComparison.Ordinal) < 0 && summary.IndexOf("MyPrivateWifi", StringComparison.Ordinal) < 0 &&
                summary.IndexOf("1.1.1.1", StringComparison.Ordinal) < 0 && summary.IndexOf("8.8.8.8", StringComparison.Ordinal) < 0 &&
                summary.IndexOf("2606:4700:4700::1111", StringComparison.Ordinal) < 0 && summary.IndexOf("AA-BB-CC-DD-EE-FF", StringComparison.Ordinal) < 0 &&
                summary.IndexOf("WindowsRawMessage", StringComparison.Ordinal) < 0 && summary.Contains("WindowsWifiDisconnected:2") && summary.Contains("wifi_channel=44");
            results.Add((sanitized ? "PASS" : "FAIL") + " | AI summary privacy | " + (sanitized ? "no raw network identifiers" : "raw identifier present"));
            privacySamples[privacySamples.Count - 1].WifiSsid = "Private Test Network";
            privacySamples[privacySamples.Count - 1].WifiBssid = "AA-BB-CC-DD-EE-FF";
            string reportPreviewDefault = ReportExportFormatter.BuildPreview("base report", privacySamples, false, AppLanguage.English);
            string reportPreviewDisclosed = ReportExportFormatter.BuildPreview("base report", privacySamples, true, AppLanguage.English);
            bool reportPrivacyGate = reportPreviewDefault == "base report" && reportPreviewDisclosed.Contains("Private Test Network") && reportPreviewDisclosed.Contains("AA-BB-CC-DD-EE-FF");
            results.Add((reportPrivacyGate ? "PASS" : "FAIL") + " | report export identifier disclosure | " + (reportPrivacyGate ? "identifiers hidden by default and revealed only by explicit preview choice" : "report identifier disclosure policy failed"));
            Dictionary<string, object> aiPayload = ChatGptPlanClient.CreateResponsesPayload("test-model",
                new Dictionary<string, object> { { "role", "developer" }, { "content", "instructions" } },
                new Dictionary<string, object> { { "role", "user" }, { "content", summary } });
            bool noStoreStreaming = aiPayload.ContainsKey("store") && aiPayload["store"].Equals(false) && aiPayload.ContainsKey("stream") && aiPayload["stream"].Equals(true);
            results.Add((noStoreStreaming ? "PASS" : "FAIL") + " | Responses privacy flags | " + (noStoreStreaming ? "store=false and stream=true" : "required request flags missing"));
            bool aiEndpoints = AiProviderClient.GetEndpoint(AiProvider.Ollama) == "http://127.0.0.1:11434/api/chat" &&
                AiProviderClient.GetEndpoint(AiProvider.Gemini).StartsWith("https://generativelanguage.googleapis.com/", StringComparison.Ordinal) &&
                AiProviderClient.GetEndpoint(AiProvider.Groq) == "https://api.groq.com/openai/v1/chat/completions";
            results.Add((aiEndpoints ? "PASS" : "FAIL") + " | alternate AI provider endpoints | " + (aiEndpoints ? "local Ollama and HTTPS cloud providers configured" : "provider endpoint mismatch"));
            bool aiPrompt = AiProviderClient.BuildPrompt("aggregate-only-test", AppLanguage.Romanian).StartsWith("Explain this network-monitoring report in plain Romanian.", StringComparison.Ordinal) &&
                AiProviderClient.BuildPrompt("aggregate-only-test", AppLanguage.English).Contains("aggregate-only-test");
            results.Add((aiPrompt ? "PASS" : "FAIL") + " | alternate AI prompt language and report | " + (aiPrompt ? "language and aggregated report included" : "prompt content mismatch"));
            bool rejectsMissingCloudKey = false;
            try { AiProviderClient.Validate(new AiProviderSettings { Provider = AiProvider.Groq, Model = "test-model", ApiKey = "" }); }
            catch (InvalidOperationException) { rejectsMissingCloudKey = true; }
            bool acceptsOllamaWithoutKey = true;
            try { AiProviderClient.Validate(new AiProviderSettings { Provider = AiProvider.Ollama, Model = "qwen3:4b", ApiKey = "" }); }
            catch { acceptsOllamaWithoutKey = false; }
            bool providerValidation = rejectsMissingCloudKey && acceptsOllamaWithoutKey;
            results.Add((providerValidation ? "PASS" : "FAIL") + " | alternate AI credential validation | " + (providerValidation ? "cloud key required; local Ollama key not required" : "provider credential validation failed"));
            bool aiResponseParsing = AiProviderClient.ParseOllamaResponse("{\"message\":{\"content\":\"local answer\"}}") == "local answer" &&
                AiProviderClient.ParseGeminiResponse("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"gemini answer\"}]}}]}") == "gemini answer" &&
                AiProviderClient.ParseOpenAiCompatibleResponse("{\"choices\":[{\"message\":{\"content\":\"groq answer\"}}]}") == "groq answer";
            results.Add((aiResponseParsing ? "PASS" : "FAIL") + " | alternate AI response parsing | " + (aiResponseParsing ? "Ollama, Gemini, and Groq response shapes parsed" : "provider response parsing mismatch"));
            bool dpapiSettingsRoundTrip = false;
            try
            {
                string testSettings = "{\"provider\":\"Groq\",\"apiKey\":\"test-secret\"}";
                byte[] protectedSettings = AiProviderClient.ProtectSettings(testSettings);
                dpapiSettingsRoundTrip = Encoding.UTF8.GetString(protectedSettings) != testSettings && AiProviderClient.UnprotectSettings(protectedSettings) == testSettings;
            }
            catch { dpapiSettingsRoundTrip = false; }
            results.Add((dpapiSettingsRoundTrip ? "PASS" : "FAIL") + " | AI settings DPAPI protection | " + (dpapiSettingsRoundTrip ? "per-user encrypted settings round trip" : "settings encryption round trip failed"));
            LatencyStatistics latencyStats = LatencyStatistics.Calculate(new double?[] { 10, 20, null, 40, 50 });
            bool robustLatencyStats = latencyStats.Count == 4 && latencyStats.Minimum == 10 && latencyStats.Median == 30 && latencyStats.P95 == 50 && latencyStats.Maximum == 50 && latencyStats.Jitter == 10;
            results.Add((robustLatencyStats ? "PASS" : "FAIL") + " | latency percentile and jitter calculations | " + (robustLatencyStats ? "median/p95 and gap-aware jitter match known values" : "latency statistics mismatch"));
            string statsReport = DiagnosticEngine.Analyze(new List<Sample> { HealthyWindow()[0], HealthyWindow()[1] }, AppLanguage.English);
            bool reportIncludesStats = statsReport.IndexOf("median", StringComparison.OrdinalIgnoreCase) >= 0 && statsReport.IndexOf("p95", StringComparison.OrdinalIgnoreCase) >= 0 && statsReport.IndexOf("jitter", StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((reportIncludesStats ? "PASS" : "FAIL") + " | local report latency statistics | " + (reportIncludesStats ? "percentiles and jitter included" : "latency statistics missing"));
            bool rateCalculation = NetworkProbe.CalculateMegabitsPerSecond(2000000, 1000000, 1) == 8.0 &&
                !NetworkProbe.CalculateMegabitsPerSecond(100, 200, 1).HasValue &&
                !NetworkProbe.CalculateMegabitsPerSecond(200, 100, 0).HasValue;
            results.Add((rateCalculation ? "PASS" : "FAIL") + " | passive network traffic rates | " + (rateCalculation ? "Mbps conversion and counter resets handled" : "traffic rate calculation mismatch"));
            bool csvSchema = CsvLogger.HeaderMatches("\uFEFF" + "TimestampLocal,WifiState,WifiSignalPercent,WifiChannel,WifiBand,WifiRadioType,WifiReceiveRateMbps,WifiTransmitRateMbps,WifiSignalSource,WifiSignalPrecision,WifiChannelSource,WifiChannelPrecision,WifiBandSource,WifiBandPrecision,WifiRadioSource,WifiRadioPrecision,WifiRateSource,WifiRatePrecision,ActiveInterfaceType,GatewayPingStatus,GatewayLatencyMs,GatewayIcmpNonResponsePctRolling60s,InternetPingStatus,InternetIpv4LatencyMs,InternetIpv4IcmpNonResponsePctRolling60s,InternetIpv4Targets,InternetIpv4TargetsSucceeded,InternetIpv4TargetsAttempted,InternetIpv6LatencyMs,InternetIpv6Targets,InternetIpv6TargetsSucceeded,InternetIpv6TargetsAttempted,HttpsStatus,HttpsLatencyMs,HttpsEndpoints,HttpsSucceeded,HttpsAttempted,HttpsUsedWindowsProxy,CaptivePortalSuspected,DnsStatus,DnsLatencyMs,DnsEndpoints,DnsSucceeded,DnsAttempted,Connectivity,Events,WindowsEventAccess,WindowsEventMarkers,NetworkDownloadMbps,NetworkUploadMbps") &&
                !CsvLogger.HeaderMatches("TimestampLocal,WifiState,Events");
            Sample csvPrivacy = BaseSample();
            csvPrivacy.InternetTargetResults = new List<InternetTargetObservation> { new InternetTargetObservation { Name = "Cloudflare", Status = "Success" } };
            csvPrivacy.Ipv6TargetResults = new List<InternetTargetObservation> { new InternetTargetObservation { Name = "Cloudflare IPv6", Status = "Success" } };
            string csvRow = CsvLogger.FormatSampleRow(csvPrivacy);
            csvSchema = csvSchema && CsvLogger.CsvColumnCount == csvRow.Split(',').Length &&
                csvRow.IndexOf("1.1.1.1", StringComparison.Ordinal) < 0 && csvRow.IndexOf("2606:4700:4700::1111", StringComparison.Ordinal) < 0 &&
                csvRow.IndexOf("PrivateNetwork", StringComparison.Ordinal) < 0 && csvRow.IndexOf("AA-BB-CC-DD-EE-FF", StringComparison.Ordinal) < 0;
            results.Add((csvSchema ? "PASS" : "FAIL") + " | CSV schema migration guard | " + (csvSchema ? "new schema recognized; old file will be rotated intact" : "CSV schema guard failed"));

            DateTimeOffset historyStart = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            List<ConnectionIncident> groupedHistory = ConnectionHistoryReader.BuildIncidents(new ConnectionHistorySample[]
            {
                new ConnectionHistorySample { Timestamp = historyStart.AddSeconds(10), State = "OK" },
                new ConnectionHistorySample { Timestamp = historyStart.AddSeconds(5), State = "Degraded", Events = "DNSFailure" },
                new ConnectionHistorySample { Timestamp = historyStart, State = "OutageSuspected", GatewayMs = 12 }
            });
            bool historyGroupsRecovery = groupedHistory.Count == 1 && groupedHistory[0].State == "OutageSuspected" && groupedHistory[0].Samples == 2 && groupedHistory[0].RecoveredAt == historyStart.AddSeconds(10);
            results.Add((historyGroupsRecovery ? "PASS" : "FAIL") + " | connection history episode grouping | " + (historyGroupsRecovery ? "consecutive degraded/outage samples combine and close on a normal sample" : "episode grouping or recovery boundary mismatch"));
            List<ConnectionIncident> historyGap = ConnectionHistoryReader.BuildIncidents(new ConnectionHistorySample[]
            {
                new ConnectionHistorySample { Timestamp = historyStart, State = "OutageSuspected" },
                new ConnectionHistorySample { Timestamp = historyStart.AddSeconds(45), State = "Degraded" }
            });
            bool gapSplitsHistory = historyGap.Count == 2 && historyGap[1].HasDataGap && !historyGap[1].RecoveredAt.HasValue;
            results.Add((gapSplitsHistory ? "PASS" : "FAIL") + " | connection history monitoring gaps | " + (gapSplitsHistory ? "long gaps split episodes without claiming recovery" : "a monitoring gap was treated as continuous connectivity"));
            bool historyCsv = false;
            string historyTestDirectory = Path.Combine(Path.GetTempPath(), "NetworkMonitor-History-Test-" + Guid.NewGuid().ToString("N"));
            try
            {
                Directory.CreateDirectory(historyTestDirectory);
                string historyCsvPath = Path.Combine(historyTestDirectory, "connection-monitor-app.csv");
                string historyCsvText = "Events,Connectivity,TimestampLocal,GatewayLatencyMs,InternetIpv4LatencyMs,DnsStatus,WifiState\r\n\"DNSFailure, note \"\"quoted\"\"\",Degraded,2026-01-01 00:00:00.000 +00:00,7.5,,AllFailed,Connected\r\n,OK,2026-01-01 00:00:05.000 +00:00,4.0,12.0,Success,Connected\r\n";
                File.WriteAllText(historyCsvPath, historyCsvText, new UTF8Encoding(true));
                ConnectionHistoryData historyData = ConnectionHistoryReader.Load(historyTestDirectory);
                historyCsv = historyData.FilesRead == 1 && historyData.SamplesRead == 2 && historyData.Incidents.Count == 1 && historyData.Incidents[0].Events.Contains("DNSFailure, note \"quoted\"") && historyData.Incidents[0].RecoveredAt.HasValue;
            }
            catch { historyCsv = false; }
            finally { try { if (Directory.Exists(historyTestDirectory)) Directory.Delete(historyTestDirectory, true); } catch { } }
            results.Add((historyCsv ? "PASS" : "FAIL") + " | connection history CSV compatibility | " + (historyCsv ? "reordered columns and quoted commas/quotes are parsed; only local episode records are created" : "CSV parser failed on a valid quoted record"));

            DateTimeOffset alertStart = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
            ConnectionAlertTracker alertTracker = new ConnectionAlertTracker();
            bool alertDebounced = alertTracker.Observe("OutageSuspected", alertStart, true) == ConnectionAlertKind.None &&
                alertTracker.Observe("OutageSuspected", alertStart.AddSeconds(5), true) == ConnectionAlertKind.OutageStarted &&
                alertTracker.Observe("OutageSuspected", alertStart.AddSeconds(10), true) == ConnectionAlertKind.None;
            results.Add((alertDebounced ? "PASS" : "FAIL") + " | connection alert outage debounce | " + (alertDebounced ? "requires two consecutive suspected-outage samples and emits once per episode" : "single or repeated samples were announced incorrectly"));
            bool alertRecovery = alertTracker.Observe("Connected", alertStart.AddSeconds(15), true) == ConnectionAlertKind.None &&
                alertTracker.Observe("Connected", alertStart.AddSeconds(20), true) == ConnectionAlertKind.Recovered &&
                alertTracker.Observe("Connected", alertStart.AddSeconds(25), true) == ConnectionAlertKind.None;
            results.Add((alertRecovery ? "PASS" : "FAIL") + " | connection alert recovery debounce | " + (alertRecovery ? "recovery requires two normal samples and emits once" : "recovery alert threshold mismatch"));
            ConnectionAlertTracker gapTracker = new ConnectionAlertTracker();
            ConnectionAlertKind gapFirst = gapTracker.Observe("OutageSuspected", alertStart, true);
            ConnectionAlertKind gapSecond = gapTracker.Observe("OutageSuspected", alertStart.AddSeconds(31), true);
            ConnectionAlertKind gapThird = gapTracker.Observe("OutageSuspected", alertStart.AddSeconds(36), true);
            ConnectionAlertKind gapRecoveryFirst = gapTracker.Observe("Connected", alertStart.AddSeconds(41), true);
            ConnectionAlertKind gapRecoverySecond = gapTracker.Observe("Connected", alertStart.AddSeconds(46), true);
            bool alertGapAndCooldown = gapFirst == ConnectionAlertKind.None && gapSecond == ConnectionAlertKind.None && gapThird == ConnectionAlertKind.OutageStarted &&
                gapRecoveryFirst == ConnectionAlertKind.None && gapRecoverySecond == ConnectionAlertKind.Recovered;
            ConnectionAlertKind cooldownFirst = gapTracker.Observe("OutageSuspected", alertStart.AddSeconds(50), true);
            ConnectionAlertKind cooldownSecond = gapTracker.Observe("OutageSuspected", alertStart.AddSeconds(55), true);
            alertGapAndCooldown = alertGapAndCooldown && cooldownFirst == ConnectionAlertKind.None && cooldownSecond == ConnectionAlertKind.None;
            results.Add((alertGapAndCooldown ? "PASS" : "FAIL") + " | connection alert gap and cooldown | " + (alertGapAndCooldown ? "long sample gaps reset the streak and repeated outages inside cooldown do not spam" : "gap=" + gapFirst + "/" + gapSecond + "/" + gapThird + ", recovery=" + gapRecoveryFirst + "/" + gapRecoverySecond + ", cooldown=" + cooldownFirst + "/" + cooldownSecond));
            AppLanguage[] alertLanguages = new[] { AppLanguage.English, AppLanguage.Romanian, AppLanguage.French, AppLanguage.Spanish, AppLanguage.Italian, AppLanguage.German, AppLanguage.Portuguese };
            bool alertLocalization = alertLanguages.All(delegate(AppLanguage item)
            {
                return Localization.Get(item, "ConnectionAlertsEnabled") != "ConnectionAlertsEnabled" &&
                    Localization.Get(item, "ConnectionAlertsDetails") != "ConnectionAlertsDetails" &&
                    Localization.Get(item, "ConnectionAlertOutageTitle") != "ConnectionAlertOutageTitle" &&
                    Localization.Get(item, "ConnectionAlertRecoveredTitle") != "ConnectionAlertRecoveredTitle" &&
                    Localization.Get(item, "ApplicationSettings") != "ApplicationSettings";
            });
            results.Add((alertLocalization ? "PASS" : "FAIL") + " | connection alerts localization | " + (alertLocalization ? "settings and interruption/recovery notifications are translated in all seven app languages" : "a connection-alert translation is missing"));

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
            string text = String.Join(Environment.NewLine, results.ToArray());
            if (!String.IsNullOrWhiteSpace(outputPath))
                File.WriteAllText(outputPath, text, new UTF8Encoding(true));
            else
                Console.WriteLine(text);

            return results.Any(delegate(string line) { return line.StartsWith("FAIL", StringComparison.Ordinal); }) ? 1 : 0;
        }
    }
}
