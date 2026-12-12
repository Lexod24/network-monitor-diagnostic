using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;

namespace NetworkMonitorApp
{
    internal sealed partial class TemporaryCleanupPage
    {
        internal AutomaticCleanupResult CleanAutomaticOnExit(CancellationToken cancellationToken, Action<string> reportProgress)
        {
            AutomaticCleanupResult result = new AutomaticCleanupResult();
            RefreshBrowserLocations();
            cancellationToken.ThrowIfCancellationRequested();
            bool browserMayBeRunning = BrowserMayBeRunning();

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
                DateTime cutoff = DateTime.UtcNow.Subtract(category.MinimumAge);
                foreach (string root in category.Roots)
                {
                    if (files.Count >= MaximumFilesPerCategory) break;
                    if (!Directory.Exists(root) || ProtectedTempLocation(root) || !SafeDirectoryTree(root)) continue;
                    ScanDirectory(root, root, cutoff, files, cancellationToken);
                }
                DeleteAutomaticFiles(category.IsBrowserCategory, files, cancellationToken, result,
                    delegate { return BrowserMayBeRunning(); });
            }
            if (reportProgress != null) reportProgress("complete");
            return result;
        }

        internal static void DeleteAutomaticFiles(bool browserCache, IEnumerable<CleanupFileCandidate> files,
            CancellationToken token, AutomaticCleanupResult result, Func<bool> browserRunning)
        {
            var check = new Stopwatch();
            foreach (var file in files)
            {
                token.ThrowIfCancellationRequested();
                if (browserCache && (!check.IsRunning || check.ElapsedMilliseconds >= 250))
                {
                    if (browserRunning()) { result.SkippedBrowserCategories++; return; }
                    check.Restart();
                }
                try { if (DeleteReviewedFile(file)) result.DeletedFiles++; }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                catch (System.Security.SecurityException) { }
            }
        }
    }
}
