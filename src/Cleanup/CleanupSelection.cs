using System;
using System.Collections.Generic;
using System.Linq;

namespace NetworkMonitorApp
{
    internal sealed class CleanupSelection
    {
        internal readonly List<CleanupCategory> Categories;
        internal readonly List<CleanupFileCandidate> Files;

        internal CleanupSelection(IEnumerable<CleanupCategory> selected)
        {
            Categories = selected.Where(item => item.Files.Count > 0).ToList();
            Files = Categories.SelectMany(item => item.Files).ToList();
        }

        internal static bool IncludedByDefault(CleanupCategory category)
        {
            return !category.ConfirmCookies && !category.ConfirmHistory;
        }

        internal bool RequiresStremioClose(ICleanupRuntime runtime)
        {
            return Categories.Any(item => item.Id == "stremio-cache") && runtime.StremioRunning();
        }

        internal bool RequiresBrowserClose(ICleanupRuntime runtime)
        {
            return Categories.Any(item => item.IsBrowserCategory) && runtime.BrowserMayBeRunning();
        }

        internal bool ConfirmCookies { get { return Categories.Any(item => item.ConfirmCookies); } }
        internal bool ConfirmHistory { get { return Categories.Any(item => item.ConfirmHistory); } }
        internal long Bytes { get { return Files.Sum(file => file.Length); } }

        internal static bool Apply(CleanupCategory category, IList<CleanupCategory> cleaned, ReviewedCleanupResult result)
        {
            category.Files.RemoveAll(f => result.DeletedPaths.Contains(f.Path));
            return cleaned.Any(c => c.Id == category.Id);
        }
    }
}
