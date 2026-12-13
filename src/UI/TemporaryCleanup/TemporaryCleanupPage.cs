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
    internal sealed partial class TemporaryCleanupPage : LiquidBackdropPanel
    {
        private readonly List<CleanupCategory> categories = new List<CleanupCategory>();
        private readonly Panel content;
        private readonly Panel categoryList;
        private readonly Label heading;
        private readonly Label subtitle;
        private readonly Label selectedValue;
        private readonly Label selectedDetails;
        private readonly Label status;
        private readonly Label categoriesHeading;
        private Label browserSectionHeading;
        private Panel browserSectionRule;
        private readonly Label previewHeading;
        private readonly TextBox previewText;
        private readonly CheckBox selectAllCheckBox;
        private bool synchronizingSelectAll;
        private readonly GlassButton scanButton;
        private readonly GlassButton cleanButton;
        private AppLanguage language = AppLanguage.English;
        private bool busy;
        private bool hasScanned;
        private readonly ICleanupRuntime runtime;
        private readonly CleanupScanner scanner;
        private readonly CleanupRemoval removal;
        internal bool IsBusy { get { return busy; } }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            LiquidBackdropPainter.Paint(e.Graphics, ClientRectangle);
        }

        internal TemporaryCleanupPage() : this(new WindowsCleanupStorage(), new CleanupRuntime()) { }

        internal TemporaryCleanupPage(ICleanupStorage storage, ICleanupRuntime runtime)
        {
            this.runtime = runtime;
            scanner = new CleanupScanner(storage, runtime);
            removal = new CleanupRemoval(storage, runtime);
            Dock = DockStyle.Fill;
            AutoScroll = true;
            BackColor = LiquidGlassTheme.Window;

            content = new Panel { Location = new Point(24, 18), Size = new Size(1160, 1120), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, BackColor = Color.Transparent };
            Controls.Add(content);
            heading = new Label { Location = new Point(4, 0), Size = new Size(800, 38), Font = new Font("Segoe UI Semibold", 21F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            content.Controls.Add(heading);
            subtitle = new Label { Location = new Point(6, 39), Size = new Size(900, 32), Font = new Font("Segoe UI", 9.5F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
            content.Controls.Add(subtitle);

            SoftSurfacePanel summary = new SoftSurfacePanel { Location = new Point(0, 88), Size = new Size(content.Width, 132), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 16, Padding = new Padding(18) };
            content.Controls.Add(summary);
            selectedDetails = new Label { Location = new Point(18, 14), Size = new Size(600, 20), Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent };
            summary.Controls.Add(selectedDetails);
            selectedValue = new Label { Location = new Point(18, 36), Size = new Size(620, 48), Font = new Font("Segoe UI Semibold", 25F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
            summary.Controls.Add(selectedValue);
            scanButton = new GlassButton { Size = new Size(118, 38), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), Cursor = Cursors.Hand };
            scanButton.Click += delegate { Scan(); };
            summary.Controls.Add(scanButton);
            cleanButton = new GlassButton { Size = new Size(166, 38), Anchor = AnchorStyles.Top | AnchorStyles.Right, BackColor = LiquidGlassTheme.Sapphire, ForeColor = Color.FromArgb(9, 15, 24), Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), Cursor = Cursors.Hand, Enabled = false };
            cleanButton.Click += CleanSelected;
            summary.Controls.Add(cleanButton);
            summary.Resize += delegate
            {
                cleanButton.Location = new Point(Math.Max(12, summary.ClientSize.Width - cleanButton.Width - 16), 44);
                scanButton.Location = new Point(cleanButton.Left - scanButton.Width - 10, 44);
                selectedValue.Width = Math.Max(220, scanButton.Left - 34);
            };
            cleanButton.Location = new Point(summary.ClientSize.Width - cleanButton.Width - 16, 44);
            scanButton.Location = new Point(cleanButton.Left - scanButton.Width - 10, 44);

            status = new Label { Location = new Point(4, 236), Size = new Size(content.Width - 8, 46), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 8.5F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
            content.Controls.Add(status);
            categoriesHeading = new Label { Location = new Point(4, 290), Size = new Size(content.Width - 208, 26), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            content.Controls.Add(categoriesHeading);
            selectAllCheckBox = new CheckBox { Location = new Point(content.Width - 190, 289), Size = new Size(184, 28), Anchor = AnchorStyles.Top | AnchorStyles.Right, AutoSize = false, Checked = false, BackColor = Color.Transparent, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), Cursor = Cursors.Hand, FlatStyle = FlatStyle.Flat, CheckAlign = ContentAlignment.MiddleLeft, TextAlign = ContentAlignment.MiddleLeft };
            selectAllCheckBox.CheckedChanged += SelectAllCheckedChanged;
            content.Controls.Add(selectAllCheckBox);

            categoryList = new Panel { Location = new Point(0, 322), Size = new Size(content.Width, 510), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, AutoScroll = true, BackColor = Color.Transparent };
            content.Controls.Add(categoryList);
            scanner.Catalog.CreateCategories(categories);
            CreateCategoryCards();

            SoftSurfacePanel previewCard = new SoftSurfacePanel { Location = new Point(0, 848), Size = new Size(content.Width, 240), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 16, Padding = new Padding(14) };
            content.Controls.Add(previewCard);
            previewHeading = new Label { Location = new Point(14, 10), Size = new Size(previewCard.ClientSize.Width - 28, 24), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
            previewCard.Controls.Add(previewHeading);
            previewText = new TextBox { Location = new Point(12, 40), Size = new Size(previewCard.ClientSize.Width - 24, previewCard.ClientSize.Height - 52), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = false, BorderStyle = BorderStyle.None, BackColor = LiquidGlassTheme.Window, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Consolas", 8.5F) };
            previewCard.Controls.Add(previewText);
            previewCard.Resize += delegate { previewHeading.Width = Math.Max(200, previewCard.ClientSize.Width - 28); previewText.Width = Math.Max(220, previewCard.ClientSize.Width - 24); previewText.Height = Math.Max(100, previewCard.ClientSize.Height - 52); };
            SizeChanged += delegate { content.Width = Math.Max(600, ClientSize.Width - 48); ResizeCategoryCards(); };
            Disposed += delegate { foreach (CleanupCategory category in categories) if (category.Card != null) category.Card.Dispose(); };
            RefreshLanguage();
            UpdateSelectionSummary();
            GlassWindowEffects.ApplyDarkScrollbars(this);
        }

        internal AppLanguage Language
        {
            get { return language; }
            set { language = value; RefreshLanguage(); }
        }

        private void PostToUi(MethodInvoker action)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(action); } catch (InvalidOperationException) { }
        }
    }
}
