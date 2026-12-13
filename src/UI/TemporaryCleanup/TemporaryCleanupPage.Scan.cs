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
        internal static string LimitNotice(int count, AppLanguage language)
        {
            return CleanupText.LimitNotice(count, language);
        }

        private void Scan()
        {
            if (busy) return;
            scanner.Catalog.RefreshBrowserLocations(categories);
            busy = true;
            selectAllCheckBox.Enabled = false;
            scanButton.Enabled = false;
            cleanButton.Enabled = false;
            foreach (CleanupCategory category in categories) category.PreviewButton.Enabled = false;
            status.Text = Localization.Pair(language, "Scanning temporary locations...", "Scanez locațiile temporare...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool browserMayBeRunning;
                var results = scanner.Scan(categories, out browserMayBeRunning);
                PostToUi(delegate
                {
                    hasScanned = true;
                    foreach (CleanupCategory category in categories)
                    {
                        category.Files.Clear();
                        category.Files.AddRange(results[category.Id]);
                        category.SizeLabel.Text = GetCategoryCountText(category);
                        category.PreviewButton.Enabled = category.Files.Count > 0;
                    }
                    busy = false;
                    scanButton.Enabled = true;
                    status.Text = CleanupText.ScanSummary(categories, language, browserMayBeRunning);
                    UpdateSelectionSummary();
                });
            });
        }
    }
}
