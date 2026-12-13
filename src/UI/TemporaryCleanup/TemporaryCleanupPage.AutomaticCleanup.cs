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
            return removal.CleanAutomaticOnExit(categories, cancellationToken, reportProgress);
        }

        internal static void DeleteAutomaticFiles(bool browserCache, IEnumerable<CleanupFileCandidate> files,
            CancellationToken token, AutomaticCleanupResult result, Func<bool> browserRunning)
        {
            new CleanupRemoval(new WindowsCleanupStorage(), new CleanupRuntime())
                .DeleteAutomaticFiles(browserCache, files, token, result, browserRunning);
        }

        internal static ReviewedCleanupResult DeleteCategoryFiles(IList<CleanupCategory> selected, IList<CleanupFileCandidate> files)
        {
            return new CleanupRemoval(new WindowsCleanupStorage(), new CleanupRuntime()).DeleteCategoryFiles(selected, files);
        }
    }
}
