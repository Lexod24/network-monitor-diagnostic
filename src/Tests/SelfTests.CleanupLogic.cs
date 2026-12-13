using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class CleanupFixture : ICleanupRuntime, ICleanupStorage
        {
            internal sealed class Entry : IReviewedFile
            {
                public bool Exists { get; set; }
                public FileAttributes Attributes { get; set; }
                public long Length { get; set; }
                public DateTime LastWriteTimeUtc { get; set; }
                internal bool Locked;
                public void Delete()
                {
                    if (Locked) throw new IOException();
                    Exists = false;
                }
            }

            private sealed class Clock : ICleanupTimer
            {
                public bool IsRunning { get; set; }
                public long ElapsedMilliseconds { get { return 250; } }
                public void Restart() { IsRunning = true; }
            }

            public ICleanupTimer Timer(bool start) { return new Clock { IsRunning = start }; }
            public string Local { get { return @"C:\Fixture\Local"; } }
            public string Roaming { get { return @"C:\Fixture\Roaming"; } }
            public DateTime UtcNow { get { return new DateTime(2020, 1, 15, 0, 0, 0, DateTimeKind.Utc); } }
            internal string Downloads = @"C:\Fixture\Downloads";
            internal bool Browser, Stremio, Denied;
            internal string Link;
            public string Known(Environment.SpecialFolder id)
            {
                return id == Environment.SpecialFolder.MyDocuments ? @"C:\Fixture\Docs" : "";
            }
            public string DownloadsPath() { return Downloads; }
            public bool BrowserMayBeRunning() { return Browser; }
            public bool StremioRunning() { return Stremio; }
            internal readonly Dictionary<string, Entry> Entries = new Dictionary<string, Entry>();
            private readonly HashSet<string> directories = new HashSet<string>();
            internal Entry Add(string path)
            {
                for (string dir = Path.GetDirectoryName(path); !String.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
                    directories.Add(dir);
                return Entries[path] = new Entry { Exists = true, LastWriteTimeUtc = UtcNow.AddDays(-8), Length = 90 };
            }
            public bool DirectoryExists(string path) { return directories.Contains(path); }
            public bool FileExists(string path) { return Entries.ContainsKey(path) && Entries[path].Exists; }
            public string[] Children(string path) { return Directories(path).ToArray(); }
            public IEnumerable<string> Directories(string path) { return directories.Where(x => Path.GetDirectoryName(x) == path); }
            public IEnumerable<string> Files(string path) { return Entries.Keys.Where(x => Path.GetDirectoryName(x) == path && FileExists(x)); }
            public IEnumerable<FileAttributes> Ancestors(string path)
            {
                if (Denied) throw new UnauthorizedAccessException();
                for (string dir = path; !String.IsNullOrEmpty(dir); dir = Path.GetDirectoryName(dir))
                    yield return Attributes(dir);
            }
            public FileAttributes Attributes(string path)
            {
                if (Link == path) return FileAttributes.Directory | FileAttributes.ReparsePoint;
                return DirectoryExists(path) ? FileAttributes.Directory : Entries[path].Attributes;
            }
            public DateTime Modified(string path) { return Entries[path].LastWriteTimeUtc; }
            public long Length(string path) { return Entries[path].Length; }
            public IReviewedFile Inspect(string path) { return Entries[path]; }
        }

        private static void TestCleanupLogic(List<string> results)
        {
            Action<bool, string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | cleanup: " + name);
            var f = new CleanupFixture();
            var scanner = new CleanupScanner(f, f);
            var paths = new CleanupPaths(f, f);
            var removal = new CleanupRemoval(f, f);
            var categories = new List<CleanupCategory>();
            string profile = Path.Combine(f.Local, @"Google\Chrome\User Data\Default");
            string cache = Path.Combine(profile, "Cache");
            string oldPath = Path.Combine(cache, @"nested\old");
            var old = f.Add(oldPath);
            var recent = f.Add(Path.Combine(cache, "recent"));
            recent.LastWriteTimeUtc = f.UtcNow.AddDays(-7);
            var link = f.Add(Path.Combine(cache, "link"));
            link.Attributes = FileAttributes.ReparsePoint;
            var protectedFile = f.Add(Path.Combine(cache, @"Discord\settings"));
            var cookies = f.Add(Path.Combine(profile, @"Network\Cookies"));
            var history = f.Add(Path.Combine(profile, "History"));
            var shader = f.Add(Path.Combine(f.Local, @"D3DSCache\shader"));
            var stream = f.Add(Path.Combine(f.Local, @"Stremio\stremio-cache\video"));
            f.Add(Path.Combine(f.Roaming, @"Mozilla\Firefox\Profiles\default\cookies.sqlite"));
            f.Add(Path.Combine(f.Local, @"Mozilla\Firefox\Profiles\default\cache2\data"));
            f.Add(Path.Combine(f.Local, @"Opera Software\Opera Stable\Cache\data"));
            scanner.Catalog.CreateCategories(categories);
            check(categories.Count == 10 && categories.First().Id == "stremio-cache", "category order");
            check(CleanupCatalog.DiskCategories("relative").Count() == 1, "reject relative data roots");
            check(categories.Where(CleanupSelection.IncludedByDefault).All(x => !x.ConfirmHistory && !x.ConfirmCookies)
                && categories.Count(CleanupSelection.IncludedByDefault) == 8, "exclude cookies and history from select all");
            check(paths.ProtectedTempLocation(@"C:\Fixture\Docs\Temp") && paths.ProtectedTempLocation(@"C:\Fixture"), "protected parent and child");
            check(paths.ProtectedTempLocation(f.Downloads), "protect downloads");
            f.Downloads = null;
            check(paths.ProtectedTempLocation(cache), "block unknown downloads location");
            f.Downloads = @"C:\Fixture\Downloads";
            bool running;
            var scan = scanner.Scan(categories, out running);
            check(!running && scan["browser-cache"].Count == 3, "three browser caches, skip recent and links");
            check(scan["browser-cookies"].Count == 2 && scan["browser-history"].Count == 1, "exact browser files");
            check(scan["browser-cache"].Any(x => x.Path == oldPath) && protectedFile.Exists, "recursive scan preserves protected app");
            var token = CancellationToken.None;
            var found = scanner.FindDiskCandidates(@"C:\", f.Local, false, false, token, null);
            check(found.Count == 3 && found.Any(x => x.Id == "directx"), "disk categories with eligible files");
            check(scanner.FindDiskCandidates(@"D:\", f.Local, false, false, token, null).Count == 0, "drive isolation");
            check(scanner.FindDiskCandidates(@"C:\", f.Local, true, true, token, null).Single().Id == "directx", "blocked categories");
            bool cancelled = false;
            try { scanner.FindDiskCandidates(@"C:\", f.Local, false, false, new CancellationToken(true), null); }
            catch (OperationCanceledException) { cancelled = true; }
            check(cancelled, "cancel disk scan");
            var item = scan["browser-cache"].Single(x => x.Path == oldPath);
            old.Length++;
            check(!paths.DeleteReviewedFile(item) && old.Exists, "changed size");
            old.Length--;
            old.LastWriteTimeUtc = old.LastWriteTimeUtc.AddTicks(1);
            check(!paths.DeleteReviewedFile(item) && old.Exists, "changed timestamp");
            old.LastWriteTimeUtc = item.LastWriteUtc;
            f.Link = cache;
            check(!paths.DeleteReviewedFile(item) && old.Exists, "parent replaced by link");
            f.Link = null;
            f.Denied = true;
            check(!paths.DeleteReviewedFile(item) && old.Exists, "deny unreadable ancestry");
            f.Denied = false;
            old.Attributes = FileAttributes.ReparsePoint;
            check(!paths.DeleteReviewedFile(item) && old.Exists, "file replaced by link");
            old.Attributes = FileAttributes.Normal;
            string root = item.Root;
            item.Root = cache + "2";
            check(!paths.DeleteReviewedFile(item) && old.Exists, "root boundary");
            item.Root = root;
            var browser = found.Single(x => x.Id == "browser-cache");
            f.Browser = true;
            check(scanner.Scan(categories, out running)["browser-cache"].Count == 0 && running, "skip running browser");
            var blocked = removal.DeleteCategoryFiles(new[] { browser }, browser.Files);
            check(blocked.Skipped == 3 && old.Exists, "browser reopened before manual deletion");
            var progress = new List<string>();
            var auto = removal.CleanAutomaticOnExit(categories, token, progress.Add);
            check(auto.SkippedBrowserCategories == 1 && auto.DeletedFiles == 0 && progress.Last() == "complete", "automatic skip");
            f.Browser = false;
            int polls = 0;
            old.Locked = true;
            auto = new AutomaticCleanupResult();
            removal.DeleteAutomaticFiles(true, new[] { item, item }, token, auto, () => ++polls == 2);
            check(polls == 2 && auto.SkippedBrowserCategories == 1 && old.Exists, "recheck at 250 ms after locked file");
            old.Locked = false;
            auto = removal.CleanAutomaticOnExit(categories, token, null);
            check(auto.DeletedFiles == 3 && !old.Exists && recent.Exists && link.Exists && protectedFile.Exists, "only eligible old caches");
            check(cookies.Exists && history.Exists && stream.Exists && shader.Exists, "automatic exclusions");
            var stremio = found.Single(x => x.Id == "stremio-cache");
            f.Stremio = true;
            check(removal.DeleteCategoryFiles(new[] { stremio }, stremio.Files).Skipped == 1 && stream.Exists, "running Stremio");
            f.Stremio = false;
            f.Link = f.Local;
            check(removal.DeleteCategoryFiles(new[] { stremio }, stremio.Files).Skipped == 1 && stream.Exists, "Stremio link");
            f.Link = null;
            var result = removal.DeleteCategoryFiles(new[] { stremio }, stremio.Files);
            check(!stream.Exists && result.Freed == 90 && result.DeletedPaths.Count == 1, "confirmed removal accounting");
            check(removal.DeleteCategoryFiles(new[] { stremio }, stremio.Files).Skipped == 1, "missing file not counted twice");
            var selection = new CleanupSelection(found);
            f.Browser = f.Stremio = true;
            check(selection.RequiresBrowserClose(f) && selection.RequiresStremioClose(f), "running app prompts");
            check(!selection.ConfirmCookies && !selection.ConfirmHistory && selection.Bytes == 450, "disk selection excludes sensitive data");
            var sensitive = categories.Where(x => x.ConfirmCookies || x.ConfirmHistory).ToList();
            foreach (var category in sensitive) category.Files.AddRange(scan[category.Id]);
            var manual = new CleanupSelection(sensitive);
            check(manual.ConfirmCookies && manual.ConfirmHistory && manual.Files.Count == 3, "separate manual confirmations");
            var en = AppLanguage.English;
            int count;
            string amount;
            check(CleanupText.Selection(found, 10, true, en, out count, out amount).Contains("3 of 10") && count == 5, "selection summary");
            check(CleanupText.Count(browser, true, en).StartsWith("3") && CleanupText.Count(new CleanupCategory(), false, en) == "—", "count before and after scan");
            check(CleanupText.Confirm(5, 3, 450, en).Contains("5 temporary files"), "confirmation count");
            check(CleanupText.ScanSummary(found, en, true).Contains("Close open browsers"), "scan warning");
            check(CleanupText.PreviewFiles(browser, en).Contains(oldPath), "preview path");
            check(CleanupSelection.Apply(stremio, new[] { stremio }, result) && stremio.Files.Count == 0
                && !CleanupSelection.Apply(browser, new[] { stremio }, result) && browser.Files.Count == 3, "remove only deleted entries");
            check(!CleanupRuntime.MayBeRunning(new[] { "fixture" }, name => new Process[0]), "empty process list");
        }
    }
}
