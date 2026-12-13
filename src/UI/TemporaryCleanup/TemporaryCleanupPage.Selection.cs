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
        private void CreateCategoryCards()
        {
            int y = 0;
            bool browserSectionCreated = false;
            foreach (CleanupCategory category in categories)
            {
                if (category.IsBrowserCategory && !browserSectionCreated)
                {
                    browserSectionCreated = true;
                    browserSectionHeading = new Label { Location = new Point(8, y), Size = new Size(190, 22), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Sapphire, BackColor = LiquidGlassTheme.Window, AutoEllipsis = true };
                    categoryList.Controls.Add(browserSectionHeading);
                    browserSectionRule = new Panel { Location = new Point(8, y + 25), Size = new Size(Math.Max(220, categoryList.ClientSize.Width - 26), 1), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = LiquidGlassTheme.Stroke };
                    categoryList.Controls.Add(browserSectionRule);
                    y += 34;
                }
                SoftSurfacePanel card = new SoftSurfacePanel { Location = new Point(0, y), Size = new Size(Math.Max(400, categoryList.ClientSize.Width - 18), 66), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 12, Padding = new Padding(10) };
                category.Card = card;
                category.Selected = new CheckBox { Location = new Point(12, 18), Size = new Size(22, 24), AutoSize = false, Checked = false, BackColor = Color.Transparent, ForeColor = LiquidGlassTheme.Text, Cursor = Cursors.Hand };
                category.Selected.CheckedChanged += delegate { UpdateSelectionSummary(); };
                card.Controls.Add(category.Selected);
                category.NameLabel = new Label { Location = new Point(44, 10), Size = new Size(480, 22), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
                card.Controls.Add(category.NameLabel);
                category.DescriptionLabel = new Label { Location = new Point(44, 33), Size = new Size(480, 20), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
                card.Controls.Add(category.DescriptionLabel);
                category.SizeLabel = new Label { Location = new Point(550, 19), Size = new Size(170, 22), Anchor = AnchorStyles.Top | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleRight, AutoEllipsis = true };
                card.Controls.Add(category.SizeLabel);
                category.PreviewButton = new GlassButton { Location = new Point(card.ClientSize.Width - 110, 17), Size = new Size(96, 30), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 8F), Cursor = Cursors.Hand };
                CleanupCategory selectedCategory = category;
                category.PreviewButton.Click += delegate { ShowPreview(selectedCategory); };
                card.Controls.Add(category.PreviewButton);
                card.Resize += delegate
                {
                    category.PreviewButton.Left = Math.Max(12, card.ClientSize.Width - category.PreviewButton.Width - 12);
                    category.SizeLabel.Left = Math.Max(300, category.PreviewButton.Left - 184);
                    category.NameLabel.Width = Math.Max(160, category.SizeLabel.Left - 54);
                    category.DescriptionLabel.Width = category.NameLabel.Width;
                };
                categoryList.Controls.Add(card);
                y += 74;
            }
            ResizeCategoryCards();
        }

        private void ResizeCategoryCards()
        {
            if (categoryList == null) return;
            int width = Math.Max(400, categoryList.ClientSize.Width - 18 - (categoryList.VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));
            foreach (CleanupCategory category in categories) if (category.Card != null) category.Card.Width = width;
        }

        private void RefreshLanguage()
        {
            heading.Text = Localization.Pair(language, "Temporary file cleanup", "Curățare fișiere temporare");
            subtitle.Text = Localization.Pair(language, "Scan and preview files first. Only categories you select are deleted.", "Scanează și previzualizează fișierele. Se șterg numai categoriile bifate de tine.");
            categoriesHeading.Text = Localization.Pair(language, "Temporary file categories", "Categorii temporare");
            if (browserSectionHeading != null) browserSectionHeading.Text = Localization.Pair(language, "Browser data", "Date din browser");
            scanButton.Text = Localization.Pair(language, "Scan", "Scanează");
            cleanButton.Text = Localization.Pair(language, "Clean selected", "Șterge selecția");
            selectAllCheckBox.Text = Localization.Pair(language, "Select all", "Selectează tot");
            status.Text = Localization.Pair(language, "Not scanned yet. Scanning stays local; documents, Downloads, and the Recycle Bin are not included.", "Nu s-a scanat încă. Scanarea este locală; nu include documente, Descărcări sau Coșul de reciclare.");
            previewHeading.Text = Localization.Pair(language, "File preview", "Previzualizare fișiere");
            previewText.Text = Localization.Pair(language, "Choose Preview after scanning to see the paths of found files.", "Alege Previzualizare după scanare pentru a vedea căile fișierelor găsite.");
            foreach (CleanupCategory category in categories)
            {
                category.NameLabel.Text = Localization.Pair(language, category.NameEnglish, category.NameRomanian);
                category.DescriptionLabel.Text = Localization.Pair(language, category.DescriptionEnglish, category.DescriptionRomanian);
                category.PreviewButton.Text = Localization.Pair(language, "Preview", "Previzualizare");
                category.PreviewButton.Enabled = !busy && category.Files.Count > 0;
                category.SizeLabel.Text = GetCategoryCountText(category);
            }
            UpdateSelectionSummary();
        }

        private string GetCategoryCountText(CleanupCategory category)
        {
            return CleanupText.Count(category, hasScanned, language);
        }

        private void UpdateSelectionSummary()
        {
            List<CleanupCategory> selected = categories.Where(delegate(CleanupCategory item) { return item.Selected != null && item.Selected.Checked; }).ToList();
            int count;
            string amount;
            string details = CleanupText.Selection(selected, categories.Count, hasScanned, language, out count, out amount);
            selectedValue.Text = amount;
            selectedDetails.Text = details;
            bool allSelected = categories.Where(CleanupSelection.IncludedByDefault).All(c => c.Selected.Checked);
            selectAllCheckBox.Text = allSelected
                ? Localization.Pair(language, "Deselect all", "Deselectează tot")
                : Localization.Pair(language, "Select all", "Selectează tot");
            selectAllCheckBox.Enabled = !busy;
            if (selectAllCheckBox.Checked != allSelected)
            {
                synchronizingSelectAll = true;
                selectAllCheckBox.Checked = allSelected;
                synchronizingSelectAll = false;
            }
            cleanButton.Enabled = !busy && hasScanned && count > 0;
        }

        private void SelectAllCheckedChanged(object sender, EventArgs e)
        {
            if (synchronizingSelectAll || busy) return;
            bool select = selectAllCheckBox.Checked;
            foreach (CleanupCategory category in categories) if (category.Selected != null && (!select || CleanupSelection.IncludedByDefault(category))) category.Selected.Checked = select;
            UpdateSelectionSummary();
        }

        private void ShowPreview(CleanupCategory category)
        {
            previewHeading.Text = Localization.Pair(language, "Found files · ", "Fișiere găsite · ") + Localization.Pair(language, category.NameEnglish, category.NameRomanian);
            previewText.Text = PreviewFiles(category, language);
        }

        internal static string PreviewFiles(CleanupCategory category, AppLanguage language)
        {
            return CleanupText.PreviewFiles(category, language);
        }
    }
}
