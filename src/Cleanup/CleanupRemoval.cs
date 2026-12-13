using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace NetworkMonitorApp
{
    internal sealed class CleanupRemoval
    {
        private readonly ICleanupRuntime runtime;
        private readonly ICleanupStorage storage;
        private readonly CleanupPaths paths;
        private readonly CleanupScanner scanner;

        internal CleanupRemoval(ICleanupStorage storage, ICleanupRuntime runtime)
        {
            this.runtime = runtime;
            this.storage = storage;
            paths = new CleanupPaths(storage, runtime);
            scanner = new CleanupScanner(storage, runtime);
        }

        internal AutomaticCleanupResult CleanAutomaticOnExit(List<CleanupCategory> categories, CancellationToken cancellationToken, Action<string> reportProgress)
        {
            AutomaticCleanupResult result = new AutomaticCleanupResult();
            scanner.Catalog.RefreshBrowserLocations(categories);
            cancellationToken.ThrowIfCancellationRequested();
            bool browserMayBeRunning = runtime.BrowserMayBeRunning();

            foreach (CleanupCategory category in categories.Where(delegate(CleanupCategory item) { return item.Id == "browser-cache"; }))
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (reportProgress != null) reportProgress(category.Id);
                if (!AutomaticCleanupPolicy.IsCategoryEligible(category.Id, browserMayBeRunning))
                {
                    result.SkippedBrowserCategories++;
                    continue;
                }
                List<CleanupFileCandidate> files = new List<CleanupFileCandidate>();
                DateTime cutoff = runtime.UtcNow.Subtract(category.MinimumAge);
                foreach (string root in category.Roots)
                {
                    if (files.Count >= CleanupScanner.MaximumFilesPerCategory) break;
                    if (!storage.DirectoryExists(root) || paths.ProtectedTempLocation(root) || !paths.SafeDirectoryTree(root)) continue;
                    scanner.ScanDirectory(root, root, cutoff, files, cancellationToken);
                }
                DeleteAutomaticFiles(category.IsBrowserCategory, files, cancellationToken, result,
                    delegate { return runtime.BrowserMayBeRunning(); });
            }
            if (reportProgress != null) reportProgress("complete");
            return result;
        }

        internal void DeleteAutomaticFiles(bool browserCache, IEnumerable<CleanupFileCandidate> files,
            CancellationToken token, AutomaticCleanupResult result, Func<bool> browserRunning)
        {
            var check = runtime.Timer(false);
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                if (browserCache && (!check.IsRunning || check.ElapsedMilliseconds >= 250))
                {
                    if (browserRunning()) { result.SkippedBrowserCategories++; return; }
                    check.Restart();
                }
                try
                {
                    if (paths.DeleteReviewedFile(file)) result.DeletedFiles++;
                    else result.Skipped++;
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (System.Security.SecurityException) { }
            }
        }

        internal ReviewedCleanupResult DeleteCategoryFiles(IList<CleanupCategory> selected, IList<CleanupFileCandidate> files)
        {
            var result = new ReviewedCleanupResult();

            var stremioPaths = new HashSet<string>(selected.Where(c => c.Id == "stremio-cache").SelectMany(c => c.Files).Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
            var stremioCheck = runtime.Timer(false);
            bool stremioOpen = false;

            HashSet<string> browserPaths = new HashSet<string>(selected.Where(delegate(CleanupCategory item) { return item.IsBrowserCategory; }).SelectMany(delegate(CleanupCategory item) { return item.Files; }).Select(delegate(CleanupFileCandidate file) { return file.Path; }), StringComparer.OrdinalIgnoreCase);
            ICleanupTimer browserProcessCheck = runtime.Timer(true);
            bool browserProcessRunning = browserPaths.Count > 0 && runtime.BrowserMayBeRunning();
            foreach (CleanupFileCandidate file in files)
            {
                try
                {
                    if (stremioPaths.Contains(file.Path))
                    {
                        if (!stremioCheck.IsRunning || stremioCheck.ElapsedMilliseconds >= 250)
                        {
                            stremioOpen = runtime.StremioRunning();
                            stremioCheck.Restart();
                        }
                        if (stremioOpen || !paths.IsSafeNonReparsePath(file.Path, runtime.Local)) { result.Skipped++; continue; }
                    }
                    if (browserPaths.Contains(file.Path))
                    {
                        if (browserProcessCheck.ElapsedMilliseconds >= 250)
                        {
                            browserProcessRunning = runtime.BrowserMayBeRunning();
                            browserProcessCheck.Restart();
                        }
                        if (browserProcessRunning) { result.Skipped++; continue; }
                    }
                    if (!paths.DeleteReviewedFile(file)) { result.Skipped++; continue; }

                    result.Freed += file.Length;
                    result.DeletedPaths.Add(file.Path);
                }
                catch { result.Skipped++; }
            }
            return result;
        }
    }
}
