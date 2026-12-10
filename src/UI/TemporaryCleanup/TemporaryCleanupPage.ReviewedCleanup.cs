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
        internal void ApplyCleanupResult(IList<CleanupCategory> cleaned, ReviewedCleanupResult result)
        {
            foreach (var category in categories)
            {
                category.Files.RemoveAll(f => result.DeletedPaths.Contains(f.Path));
                if (cleaned.Any(c => c.Id == category.Id)) category.Selected.Checked = false;
                category.SizeLabel.Text = GetCategoryCountText(category);
                category.PreviewButton.Enabled = category.Files.Count > 0;
            }
            previewHeading.Text = Localization.Pair(language, "File preview", "Previzualizare fișiere");
            previewText.Text = result.Summary(language);
            status.Text = previewText.Text;
            UpdateSelectionSummary();
        }

        private void CleanSelected(object sender, EventArgs e)
        {
            if (busy) return;
            List<CleanupCategory> selected = categories.Where(delegate(CleanupCategory item) { return item.Selected.Checked && item.Files.Count > 0; }).ToList();
            List<CleanupFileCandidate> files = selected.SelectMany(delegate(CleanupCategory item) { return item.Files; }).ToList();
            if (files.Count == 0) return;
            if (selected.Any(item => item.Id == "stremio-cache") && StremioRunning())
            {
                GlassMessageDialog.Show(this, Localization.Pair(language, "Close Stremio before cleaning its cache.", "Închide Stremio înainte de a-i curăța cache-ul."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (selected.Any(delegate(CleanupCategory item) { return item.IsBrowserCategory; }))
            {
                bool browserMayBeRunning = BrowserMayBeRunning();
                if (browserMayBeRunning)
                {
                    GlassMessageDialog.Show(this, Localization.Pair(language, "Close all open browsers and rescan before cleanup. Nothing was deleted.", "Închide toate browserele deschise și rescanează înainte de curățare. Nu am șters nimic."), Localization.Pair(language, "Browser still open", "Browser încă deschis"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }
            long bytes = files.Sum(delegate(CleanupFileCandidate file) { return file.Length; });
            bool ro = language == AppLanguage.Romanian;
            if (selected.Any(delegate(CleanupCategory item) { return item.ConfirmCookies; }))
            {
                string cookiePrompt = Localization.Pair(language, "Deleting cookies can sign you out of websites and remove sign-in preferences. Continue?", "Ștergerea cookie-urilor te poate deconecta de pe site-uri și poate șterge preferințele de autentificare. Vrei să continui?");
                if (GlassMessageDialog.Show(this, cookiePrompt, Localization.Pair(language, "Confirm cookie deletion", "Confirmă ștergerea cookie-urilor"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            if (selected.Any(delegate(CleanupCategory item) { return item.ConfirmHistory; }))
            {
                string historyPrompt = Localization.Pair(language, "Deleting Chromium history also removes its download list. Bookmarks and saved passwords are not included. Firefox is excluded because it stores history and bookmarks together. Continue?", "Ștergerea istoricului Chromium șterge și lista de descărcări. Marcajele și parolele salvate nu sunt incluse. Firefox nu este inclus aici, deoarece baza lui de date combină istoricul cu marcajele. Continui?");
                if (GlassMessageDialog.Show(this, historyPrompt, Localization.Pair(language, "Confirm history deletion", "Confirmă ștergerea istoricului"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            string prompt = String.Format(Localization.CultureFor(language), Localization.Pair(language, "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.", "Ștergi {0} fișiere temporare din {1} categorii (aproximativ {2})? Fișierele blocate, recente sau din afara categoriilor selectate vor fi păstrate."), files.Count.ToString("N0", Localization.CultureFor(language)), selected.Count.ToString(Localization.CultureFor(language)), MemoryOptimizerPolicy.FormatBytes(bytes, language));
            if (GlassMessageDialog.Show(this, prompt, Localization.Pair(language, "Confirm cleanup", "Confirmă curățarea"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            busy = true;
            selectAllCheckBox.Enabled = false;
            scanButton.Enabled = false;
            cleanButton.Enabled = false;
            foreach (CleanupCategory category in categories) category.PreviewButton.Enabled = false;
            status.Text = Localization.Pair(language, "Deleting the selected temporary files...", "Șterg fișierele temporare selectate...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                var result = DeleteCategoryFiles(selected, files);
                PostToUi(delegate
                {
                    busy = false;
                    scanButton.Enabled = true;
                    ApplyCleanupResult(selected, result);
                });
            });
        }

        internal static ReviewedCleanupResult DeleteCategoryFiles(IList<CleanupCategory> selected, IList<CleanupFileCandidate> files)
        {
            var result = new ReviewedCleanupResult();


            var stremioPaths = new HashSet<string>(selected.Where(c => c.Id == "stremio-cache").SelectMany(c => c.Files).Select(f => f.Path), StringComparer.OrdinalIgnoreCase);
            var stremioCheck = new Stopwatch();
            bool stremioOpen = false;

            HashSet<string> browserPaths = new HashSet<string>(selected.Where(delegate(CleanupCategory item) { return item.IsBrowserCategory; }).SelectMany(delegate(CleanupCategory item) { return item.Files; }).Select(delegate(CleanupFileCandidate file) { return file.Path; }), StringComparer.OrdinalIgnoreCase);
            Stopwatch browserProcessCheck = Stopwatch.StartNew();
            bool browserProcessRunning = browserPaths.Count > 0 && BrowserMayBeRunning();
            foreach (CleanupFileCandidate file in files)
            {
                try
                {
                    if (stremioPaths.Contains(file.Path))
                    {
                        if (!stremioCheck.IsRunning || stremioCheck.ElapsedMilliseconds >= 250)
                        {
                            stremioOpen = StremioRunning();
                            stremioCheck.Restart();
                        }
                        if (stremioOpen || !IsSafeNonReparsePath(file.Path, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData))) { result.Skipped++; continue; }
                    }
                    if (browserPaths.Contains(file.Path))
                    {
                        if (browserProcessCheck.ElapsedMilliseconds >= 250)
                        {
                            browserProcessRunning = BrowserMayBeRunning();
                            browserProcessCheck.Restart();
                        }
                        if (browserProcessRunning) { result.Skipped++; continue; }
                    }
                    if (!DeleteReviewedFile(file)) { result.Skipped++; continue; }

                    result.Freed += file.Length;
                    result.DeletedPaths.Add(file.Path);
                }
                catch { result.Skipped++; }
            }
            return result;
        }
    }
}
