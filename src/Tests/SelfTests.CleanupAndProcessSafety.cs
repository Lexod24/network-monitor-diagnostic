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
        private static void TestCleanupAndProcessSafety(List<string> results)
        {
            TestMemoryLogic(results);
            bool blocked = TemporaryCleanupPage.MayBeRunning(new[] { "test" }, name => { throw new UnauthorizedAccessException(); });
            results.Add((blocked ? "PASS" : "FAIL") + " | cleanup preserves files when process state is unknown");
            using (Process current = Process.GetCurrentProcess())
            {
                long ticks = current.StartTime.ToUniversalTime().Ticks;
                bool identity = WindowsMemory.MatchesCreationTime(current.Handle, ticks) && !WindowsMemory.MatchesCreationTime(current.Handle, ticks + 1);
                results.Add((identity ? "PASS" : "FAIL") + " | RAM trim verifies identity on the actual process handle");
            }
            using (Process self = Process.GetCurrentProcess())
            {
                string executable = ProcessPath.Read(self.Id);
                var paths = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
                var detected = GameDetection.ScanGames(new GameProcesses(), new[] { executable }, paths, 0, null);
                var tracked = GameDetection.ScanGames(new GameProcesses(), new[] { executable }, paths, detected.ProcessId, detected.Executable);
                string unrelated = Path.Combine(Path.GetTempPath(), Path.GetFileName(executable));
                var rejected = GameDetection.ScanGames(new GameProcesses(), new[] { unrelated }, paths, 0, null);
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
        }
    }
}
