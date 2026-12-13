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
        private sealed class CleanupSandbox : IDisposable
        {
            internal readonly string Home = Path.Combine(Path.GetTempPath(), "NSM-Cleanup-" + Guid.NewGuid().ToString("N"));
            internal string Root { get { return Path.Combine(Home, "cache"); } }
            internal string Other { get { return Path.Combine(Home, "cache-other"); } }
            internal string Link { get { return Path.Combine(Root, "redirect"); } }
            internal readonly CleanupFixture Runtime = new CleanupFixture();
            internal DateTime Cutoff { get { return Runtime.UtcNow.AddDays(-1); } }
            private readonly List<string> files = new List<string>();
            private readonly List<string> folders = new List<string>();
            private readonly List<string> results;

            internal CleanupSandbox(List<string> results)
            {
                this.results = results;
                if (Directory.Exists(Home)) throw new IOException("Sandbox already exists");
                Directory.CreateDirectory(Home);
            }

            internal void Check(bool passed, string name)
            {
                results.Add((passed ? "PASS" : "FAIL") + " | isolated cleanup | " + name);
            }

            internal void Folder(string path)
            {
                Directory.CreateDirectory(path);
                folders.Add(path);
            }

            internal CleanupFileCandidate Create(string directory, string name)
            {
                string path = Path.Combine(directory, name);
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
                {
                    files.Add(path);
                    stream.WriteByte(42);
                }
                File.SetLastWriteTimeUtc(path, Cutoff.AddDays(-1));
                return new CleanupFileCandidate { Path = path, Root = Root, Length = 1,
                    LastWriteUtc = File.GetLastWriteTimeUtc(path), CutoffUtc = Cutoff };
            }

            internal void MakeJunction()
            {
                var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                    @"/d /c mklink /J redirect ..\cache-other")
                {
                    WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (var command = Process.Start(info))
                {
                    if (!command.WaitForExit(10000) || command.ExitCode != 0)
                        throw new IOException("Cannot create isolated junction");
                }
            }

            public void Dispose()
            {
                // Remove the link itself before touching either directory. Never recurse.
                if (Directory.Exists(Link) && (File.GetAttributes(Link) & FileAttributes.ReparsePoint) != 0)
                    Directory.Delete(Link, false);
                foreach (string file in files)
                {
                    if (!File.Exists(file)) continue;
                    File.SetAttributes(file, FileAttributes.Normal);
                    File.Delete(file);
                }
                for (int i = folders.Count - 1; i >= 0; i--)
                    if (Directory.Exists(folders[i])) Directory.Delete(folders[i], false);
                Directory.Delete(Home, false);
            }
        }

        private static void TestReviewedStorage(List<string> results)
        {
            using (var box = new CleanupSandbox(results))
            {
                box.Folder(box.Root);
                var storage = new WindowsCleanupStorage();
                var candidate = box.Create(box.Root, "review.tmp");
                var reviewed = storage.Inspect(candidate.Path);
                box.Check(reviewed.Exists && reviewed.Length == 1 && reviewed.LastWriteTimeUtc == candidate.LastWriteUtc,
                    "inspection returns disk metadata");
                reviewed.Delete();
                box.Check(!File.Exists(candidate.Path) && !storage.Inspect(candidate.Path).Exists, "reviewed delete removes the file");

                var readOnly = box.Create(box.Root, "readonly.tmp");
                var hidden = box.Create(box.Root, "hidden.tmp");
                var system = box.Create(box.Root, "system.tmp");
                File.SetAttributes(readOnly.Path, FileAttributes.ReadOnly);
                File.SetAttributes(hidden.Path, FileAttributes.Hidden);
                File.SetAttributes(system.Path, FileAttributes.System);
                box.Check((storage.Inspect(readOnly.Path).Attributes & FileAttributes.ReadOnly) != 0 &&
                    (storage.Inspect(hidden.Path).Attributes & FileAttributes.Hidden) != 0 &&
                    (storage.Inspect(system.Path).Attributes & FileAttributes.System) != 0, "inspection preserves attributes");

                var normal = box.Create(box.Root, "normal.tmp");
                var both = box.Create(box.Root, "both.tmp");
                File.SetAttributes(both.Path, FileAttributes.Hidden | FileAttributes.ReadOnly);
                var exact = new CleanupCategory { Id = "exact", Roots = new string[0] };
                exact.ExactFiles.AddRange(new[] { hidden.Path, system.Path, both.Path, normal.Path });
                bool running;
                var scanner = new CleanupScanner(storage, box.Runtime);
                var listed = scanner.Scan(new[] { exact }, out running)[exact.Id];
                box.Check(listed.Count == 1 && listed[0].Path == normal.Path, "exact scan excludes protected files");

                var category = new CleanupCategory { Id = "fixture", Roots = new[] { box.Root } };
                scanner.ScanDirectory(box.Root, box.Root, box.Cutoff, category.Files);
                box.Check(category.Files.Count == 2 && category.Files.Any(f => f.Path == readOnly.Path) &&
                    category.Files.Any(f => f.Path == normal.Path), "directory scan excludes protected files");
                var outcome = new CleanupRemoval(storage, box.Runtime).DeleteCategoryFiles(new[] { category }, category.Files);
                box.Check(File.Exists(readOnly.Path) && (File.GetAttributes(readOnly.Path) & FileAttributes.ReadOnly) != 0 &&
                    !outcome.DeletedPaths.Contains(readOnly.Path) && outcome.Skipped == 1, "read-only file retained");
                box.Check(File.Exists(hidden.Path) && !outcome.DeletedPaths.Contains(hidden.Path), "hidden retained");
                box.Check(File.Exists(system.Path) && !outcome.DeletedPaths.Contains(system.Path), "system retained");
                box.Check(File.Exists(both.Path) && !outcome.DeletedPaths.Contains(both.Path), "hidden read-only retained");
                box.Check(!File.Exists(normal.Path) && outcome.DeletedPaths.Contains(normal.Path), "normal sibling removed");
                box.Check(outcome.Freed == normal.Length && outcome.DeletedPaths.Count == 1, "only successful deletes counted");
            }
            TestChangedCleanupAttributes(results, false);
            TestChangedCleanupAttributes(results, true);
        }

        private static void TestChangedCleanupAttributes(List<string> results, bool automatic)
        {
            using (var box = new CleanupSandbox(results))
            {
                box.Folder(box.Root);
                var storage = new WindowsCleanupStorage();
                var removal = new CleanupRemoval(storage, box.Runtime);
                var category = new CleanupCategory { Id = "fixture", Roots = new[] { box.Root } };
                var hidden = box.Create(box.Root, "late-hidden.tmp");
                var system = box.Create(box.Root, "late-system.tmp");
                var normal = box.Create(box.Root, "normal.tmp");
                new CleanupScanner(storage, box.Runtime).ScanDirectory(box.Root, box.Root, box.Cutoff, category.Files);
                string flow = automatic ? "automatic" : "manual";
                box.Check(category.Files.Count == 3, flow + " initially scans all three files");
                File.SetAttributes(hidden.Path, FileAttributes.Hidden);
                File.SetAttributes(system.Path, FileAttributes.System);
                if (automatic)
                {
                    var status = new AutomaticCleanupResult();
                    removal.DeleteAutomaticFiles(false, category.Files, CancellationToken.None, status, () => false);
                    box.Check(status.DeletedFiles == 1 && status.SkippedBrowserCategories == 0, "automatic counts only normal file");
                }
                else
                {
                    var outcome = removal.DeleteCategoryFiles(new[] { category }, category.Files);
                    box.Check(outcome.Skipped == 2, "manual skips two changed files");
                    box.Check(outcome.Freed == normal.Length, "manual frees only normal bytes");
                    box.Check(outcome.DeletedPaths.SetEquals(new[] { normal.Path }), "manual reports only normal path");
                }
                box.Check(File.Exists(hidden.Path), flow + " retains newly hidden file");
                box.Check(File.Exists(system.Path), flow + " retains newly system file");
                box.Check(!File.Exists(normal.Path), flow + " removes unchanged normal sibling");
            }
        }

        private static void TestCleanupDirectoryAttributes(List<string> results)
        {
            using (var box = new CleanupSandbox(results))
            {
                box.Folder(box.Root);
                string hidden = Path.Combine(box.Root, "first");
                string system = Path.Combine(box.Root, "second");
                string normal = Path.Combine(box.Root, "third");
                box.Folder(hidden);
                box.Folder(system);
                box.Folder(normal);
                var first = box.Create(hidden, "eligible.tmp");
                var second = box.Create(system, "eligible.tmp");
                var third = box.Create(normal, "eligible.tmp");
                try
                {
                    File.SetAttributes(hidden, FileAttributes.Hidden);
                    File.SetAttributes(system, FileAttributes.System);
                    var files = new List<CleanupFileCandidate>();
                    new CleanupScanner(new WindowsCleanupStorage(), box.Runtime)
                        .ScanDirectory(box.Root, box.Root, box.Cutoff, files);
                    box.Check(!files.Any(f => f.Path == first.Path), "folder scan skips Hidden directory");
                    box.Check(!files.Any(f => f.Path == second.Path), "folder scan skips System directory");
                    box.Check(files.Count(f => f.Path == third.Path) == 1, "folder scan includes normal sibling once");
                }
                finally
                {
                    File.SetAttributes(hidden, FileAttributes.Normal);
                    File.SetAttributes(system, FileAttributes.Normal);
                }
            }
        }

        private static void TestCleanupBoundaries(List<string> results)
        {
            TestCleanupDirectoryAttributes(results);
            using (var box = new CleanupSandbox(results))
            {
                box.Folder(box.Root);
                box.Folder(box.Other);
                var storage = new WindowsCleanupStorage();
                var paths = new CleanupPaths(storage, box.Runtime);
                var outside = box.Create(box.Other, "outside.tmp");
                string original = outside.Path;
                box.Check(!paths.DeleteReviewedFile(outside) && File.Exists(original), "sibling sharing the root prefix");
                outside.Path = Path.Combine(box.Root, "..", "cache-other", "outside.tmp");
                box.Check(!paths.DeleteReviewedFile(outside) && File.Exists(original), "parent traversal rejected");
                var keep = box.Create(box.Root, "keep.tmp");
                keep.Root = box.Root + "\0";
                box.Check(!paths.DeleteReviewedFile(keep) && File.Exists(keep.Path), "invalid root rejected");
                box.Check(!paths.IsSafeNonReparsePath(box.Root + "\0", box.Root), "invalid path rejected");
                var category = new CleanupCategory { Id = "fixture" };
                var invalid = new CleanupFileCandidate { Root = box.Root, Path = box.Root + "\0" };
                category.Files.AddRange(new[] { outside, keep, invalid });
                var outcome = new CleanupRemoval(storage, box.Runtime).DeleteCategoryFiles(new[] { category }, category.Files);
                box.Check(outcome.Skipped == 3 && outcome.Freed == 0 && outcome.DeletedPaths.Count == 0 &&
                    File.Exists(original) && File.Exists(keep.Path), "invalid and escaped paths skipped");
                var after = box.Create(box.Root, "after.tmp");
                var before = box.Create(box.Root, "before.tmp");
                var last = box.Create(box.Root, "last.tmp");
                var otherInvalid = new CleanupFileCandidate { Root = box.Root, Path = box.Root + "\0second" };
                CheckAutomaticBatch(box, "invalid-valid", after, 1, invalid, after);
                CheckAutomaticBatch(box, "valid-invalid", before, 1, before, invalid);
                CheckAutomaticBatch(box, "invalid-invalid-valid", last, 2, invalid, otherInvalid, last);
                box.Check(File.Exists(keep.Path) && File.Exists(original), "automatic batch leaves unrelated files intact");
                box.Runtime.Downloads = box.Other;
                box.Check(paths.ProtectedTempLocation(box.Other) && paths.ProtectedTempLocation(box.Home) &&
                    !paths.ProtectedTempLocation(box.Root), "redirected downloads and its parent protected");
                string protectedDir = Path.Combine(box.Root, "Discord-fixture");
                box.Folder(protectedDir);
                var profile = box.Create(protectedDir, "settings.tmp");
                box.Check(!paths.DeleteReviewedFile(profile) && File.Exists(profile.Path), "protected app folder retained");
            }
        }

        private static void CheckAutomaticBatch(CleanupSandbox box, string order, CleanupFileCandidate valid,
            int expectedSkipped, params CleanupFileCandidate[] candidates)
        {
            var result = new AutomaticCleanupResult();
            bool completed = false;
            try
            {
                new CleanupRemoval(new WindowsCleanupStorage(), box.Runtime).DeleteAutomaticFiles(
                    false, candidates, CancellationToken.None, result, () => false);
                completed = true;
            }
            catch (ArgumentException) { }
            string label = "automatic batch " + order;
            box.Check(completed, label + " completes without exception");
            box.Check(result.Skipped == expectedSkipped, label + " counts invalid paths");
            box.Check(result.DeletedFiles == 1 && !File.Exists(valid.Path), label + " deletes only valid file");
        }

        private static void TestCleanupChanges(List<string> results)
        {
            using (var box = new CleanupSandbox(results))
            {
                box.Folder(box.Root);
                var storage = new WindowsCleanupStorage();
                var removal = new CleanupRemoval(storage, box.Runtime);
                var category = new CleanupCategory { Id = "fixture", Roots = new[] { box.Root } };
                var missing = box.Create(box.Root, "gone.tmp");
                var grown = box.Create(box.Root, "grown.tmp");
                var changed = box.Create(box.Root, "changed.tmp");
                var edge = box.Create(box.Root, "edge.tmp");
                var eligible = box.Create(box.Root, "old.tmp");
                File.SetLastWriteTimeUtc(edge.Path, box.Cutoff);
                new CleanupScanner(storage, box.Runtime).ScanDirectory(box.Root, box.Root, box.Cutoff, category.Files);
                box.Check(category.Files.Count == 4 && !category.Files.Any(f => f.Path == edge.Path), "cutoff excluded by scanner");
                File.Delete(missing.Path);
                File.AppendAllText(grown.Path, "extra");
                File.SetLastWriteTimeUtc(grown.Path, grown.LastWriteUtc);
                File.SetLastWriteTimeUtc(changed.Path, changed.LastWriteUtc.AddHours(1));
                var outcome = removal.DeleteCategoryFiles(new[] { category }, category.Files);
                box.Check(!outcome.DeletedPaths.Contains(missing.Path) && outcome.Skipped == 3, "missing after scan not counted as deleted");
                box.Check(File.Exists(grown.Path) && File.Exists(changed.Path), "size or timestamp changes block deletion");
                box.Check(File.Exists(edge.Path) && !File.Exists(eligible.Path) && outcome.DeletedPaths.SetEquals(new[] { eligible.Path }) &&
                    outcome.Freed == eligible.Length, "only the unchanged eligible file is removed");

                var auto = box.Create(box.Root, "auto.tmp");
                var status = new AutomaticCleanupResult();
                removal.DeleteAutomaticFiles(true, new[] { auto }, CancellationToken.None, status, () => true);
                box.Check(status.SkippedBrowserCategories == 1 && status.DeletedFiles == 0 && File.Exists(auto.Path), "open browser prevents removal");
                removal.DeleteAutomaticFiles(true, new[] { missing, auto }, CancellationToken.None, status, () => false);
                box.Check(status.DeletedFiles == 1 && !File.Exists(auto.Path), "automatic cleanup ignores a missing file");
            }
        }

        private static void TestCleanupJunction(List<string> results)
        {
            using (var box = new CleanupSandbox(results))
            {
                box.Folder(box.Root);
                box.Folder(box.Other);
                box.Folder(box.Link);
                var storage = new WindowsCleanupStorage();
                var paths = new CleanupPaths(storage, box.Runtime);
                var scanner = new CleanupScanner(storage, box.Runtime);
                var category = new CleanupCategory { Id = "fixture", Roots = new[] { box.Root } };
                var before = box.Create(box.Link, "match.tmp");
                var target = box.Create(box.Other, "match.tmp");
                scanner.ScanDirectory(box.Root, box.Root, box.Cutoff, category.Files);
                box.Check(category.Files.Count == 1 && paths.IsSafeNonReparsePath(before.Path, box.Root), "normal subdirectory scanned");
                File.Delete(before.Path);
                Directory.Delete(box.Link, false);
                box.MakeJunction();
                box.Check((storage.Attributes(box.Link) & FileAttributes.ReparsePoint) != 0 &&
                    File.Exists(before.Path) && storage.Modified(before.Path) == target.LastWriteUtc &&
                    storage.Length(before.Path) == target.Length, "real junction points to matching isolated file");
                box.Check(!paths.SafeDirectoryTree(box.Link) && !paths.IsSafeNonReparsePath(before.Path, box.Root),
                    "junction in ancestry rejected");
                var rescanned = new List<CleanupFileCandidate>();
                scanner.ScanDirectory(box.Root, box.Root, box.Cutoff, rescanned);
                box.Check(rescanned.Count == 0, "scan does not traverse junction");
                var outcome = new CleanupRemoval(storage, box.Runtime).DeleteCategoryFiles(new[] { category }, category.Files);
                box.Check(outcome.Skipped == 1 && outcome.Freed == 0 && outcome.DeletedPaths.Count == 0 &&
                    File.Exists(target.Path), "junction substituted after scan cannot redirect removal");
                before.Root = box.Link;
                box.Check(!paths.DeleteReviewedFile(before) && File.Exists(target.Path), "junction as root rejected");
            }
        }
    }
}
