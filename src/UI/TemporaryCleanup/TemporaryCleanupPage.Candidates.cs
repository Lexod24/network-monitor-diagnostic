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
        internal static List<CleanupCategory> FindDiskCandidates(string drive, CancellationToken token, IProgress<string> progress)
        {
            var runtime = new CleanupRuntime();
            return new CleanupScanner(new WindowsCleanupStorage(), runtime).FindDiskCandidates(drive, runtime.Local,
                runtime.BrowserMayBeRunning(), runtime.StremioRunning(), token, progress);
        }

        internal static List<CleanupCategory> FindDiskCandidates(string drive, string local,
            bool browserOpen, bool stremioOpen, CancellationToken token, IProgress<string> progress)
        {
            return new CleanupScanner(new WindowsCleanupStorage(), new CleanupRuntime())
                .FindDiskCandidates(drive, local, browserOpen, stremioOpen, token, progress);
        }

        internal static string DownloadsPath() { return new CleanupRuntime().DownloadsPath(); }

        internal static bool ProtectedTempLocation(string candidate)
        {
            return new CleanupPaths(new WindowsCleanupStorage(), new CleanupRuntime()).ProtectedTempLocation(candidate);
        }

        internal static bool IsProtectedAppPath(string path) { return CleanupPaths.IsProtectedAppPath(path); }

        internal static bool DeleteReviewedFile(CleanupFileCandidate file)
        {
            return new CleanupPaths(new WindowsCleanupStorage(), new CleanupRuntime()).DeleteReviewedFile(file);
        }

        internal static bool MayBeRunning(IEnumerable<string> names, Func<string, Process[]> find)
        {
            return CleanupRuntime.MayBeRunning(names, find);
        }
    }
}
