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
                if (CleanupSelection.Apply(category, cleaned, result)) category.Selected.Checked = false;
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
            var selection = new CleanupSelection(categories.Where(item => item.Selected.Checked));
            var selected = selection.Categories;
            var files = selection.Files;
            if (files.Count == 0) return;
            if (selection.RequiresStremioClose(runtime))
            {
                GlassMessageDialog.Show(this, Localization.Pair(language, "Close Stremio before cleaning its cache.", "Închide Stremio înainte de a-i curăța cache-ul."), Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (selection.RequiresBrowserClose(runtime))
            {
                GlassMessageDialog.Show(this, Localization.Pair(language, "Close all open browsers and rescan before cleanup. Nothing was deleted.", "Închide toate browserele deschise și rescanează înainte de curățare. Nu am șters nimic."), Localization.Pair(language, "Browser still open", "Browser încă deschis"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            long bytes = selection.Bytes;
            if (selection.ConfirmCookies)
            {
                string cookiePrompt = Localization.Pair(language, "Deleting cookies can sign you out of websites and remove sign-in preferences. Continue?", "Ștergerea cookie-urilor te poate deconecta de pe site-uri și poate șterge preferințele de autentificare. Vrei să continui?");
                if (GlassMessageDialog.Show(this, cookiePrompt, Localization.Pair(language, "Confirm cookie deletion", "Confirmă ștergerea cookie-urilor"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            if (selection.ConfirmHistory)
            {
                string historyPrompt = Localization.Pair(language, "Deleting Chromium history also removes its download list. Bookmarks and saved passwords are not included. Firefox is excluded because it stores history and bookmarks together. Continue?", "Ștergerea istoricului Chromium șterge și lista de descărcări. Marcajele și parolele salvate nu sunt incluse. Firefox nu este inclus aici, deoarece baza lui de date combină istoricul cu marcajele. Continui?");
                if (GlassMessageDialog.Show(this, historyPrompt, Localization.Pair(language, "Confirm history deletion", "Confirmă ștergerea istoricului"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;
            }
            string prompt = CleanupText.Confirm(files.Count, selected.Count, bytes, language);
            if (GlassMessageDialog.Show(this, prompt, Localization.Pair(language, "Confirm cleanup", "Confirmă curățarea"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            busy = true;
            selectAllCheckBox.Enabled = false;
            scanButton.Enabled = false;
            cleanButton.Enabled = false;
            foreach (CleanupCategory category in categories) category.PreviewButton.Enabled = false;
            status.Text = Localization.Pair(language, "Deleting the selected temporary files...", "Șterg fișierele temporare selectate...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                var result = removal.DeleteCategoryFiles(selected, files);
                PostToUi(delegate
                {
                    busy = false;
                    scanButton.Enabled = true;
                    ApplyCleanupResult(selected, result);
                });
            });
        }
    }
}
