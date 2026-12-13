using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace NetworkMonitorApp
{
    internal sealed partial class LoadLatencyTestDialog : Form
    {
        private readonly AppLanguage language;
        private readonly WebView2 webView;
        private readonly GlassButton cancelButton;
        private readonly GlassButton startButton;
        private readonly Label statusLabel;
        private readonly System.Windows.Forms.Timer timeoutTimer;
        private readonly System.Windows.Forms.Timer startupTimer;
        private readonly Label unloadedValue;
        private readonly Label downloadValue;
        private readonly Label uploadValue;
        private readonly Label downloadRateLabel;
        private readonly Label uploadRateLabel;
        private readonly Func<Task<bool>> beforeStart;
        private bool completed;
        private bool startRequested;
        private bool started;
        private DateTimeOffset startedAt;
        private string startupDiagnostic;
        internal LoadLatencyResult Result { get; private set; }

        internal LoadLatencyTestDialog(AppLanguage selectedLanguage, Func<Task<bool>> onStart)
        {
            language = selectedLanguage;
            beforeStart = onStart;
            Text = T("LoadTitle");
            StartPosition = FormStartPosition.CenterParent;
            Rectangle workArea = Screen.FromPoint(Cursor.Position).WorkingArea;
            int windowWidth = Math.Min(900, Math.Max(640, workArea.Width - 40));
            int windowHeight = Math.Min(780, Math.Max(540, workArea.Height - 40));
            ClientSize = new Size(windowWidth, windowHeight);
            MinimumSize = new Size(Math.Min(740, windowWidth), Math.Min(620, windowHeight));
            FormBorderStyle = FormBorderStyle.None;
            BackColor = LiquidGlassTheme.Window;
            ForeColor = LiquidGlassTheme.Text;
            Font = new Font("Segoe UI", 9F);

            // The embedded browser runs the pinned measurement SDK only. Native controls
            // own the visible UI so a WebView rendering failure never hides the controls.
            webView = new WebView2 { Location = new Point(-2, -2), Size = new Size(1, 1), Visible = false, DefaultBackgroundColor = Color.FromArgb(9, 13, 20) };
            Controls.Add(webView);

            TableLayoutPanel shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 48F));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));

            Panel titleBar = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Padding = new Padding(20, 0, 12, 0), Margin = Padding.Empty };
            Label windowTitle = new Label { Text = T("LoadTitle"), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
            GlassButton closeButton = new GlassButton { Text = "×", Size = new Size(36, 32), Dock = DockStyle.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 16F), Cursor = Cursors.Hand, AccessibleName = T("LoadCancel") };
            closeButton.Click += delegate { CancelTest(); };
            titleBar.Controls.Add(windowTitle);
            titleBar.Controls.Add(closeButton);
            titleBar.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(this); };
            windowTitle.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(this); };
            shell.Controls.Add(titleBar, 0, 0);

            Panel root = new Panel { Dock = DockStyle.Fill, Padding = new Padding(22), BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty, AutoScroll = true };
            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Top, Height = 596, ColumnCount = 1, RowCount = 5, BackColor = Color.Transparent, Margin = Padding.Empty };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 62F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 164F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 146F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 78F));
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 146F));

            Panel header = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 8) };
            Label title = new Label { Text = T("LoadHeading"), Location = new Point(2, 0), Size = new Size(800, 31), Font = new Font("Segoe UI Semibold", 17F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, AutoEllipsis = true };
            Label subtitle = new Label { Text = T("LoadSubtitle"), Location = new Point(3, 34), Size = new Size(800, 22), Font = new Font("Segoe UI", 9F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
            header.Controls.Add(title);
            header.Controls.Add(subtitle);
            layout.Controls.Add(header, 0, 0);

            SoftSurfacePanel disclosure = new SoftSurfacePanel { Dock = DockStyle.Fill, CornerRadius = 18, Margin = new Padding(0, 4, 0, 8), Padding = new Padding(18, 14, 18, 14) };
            Label disclosureHeading = new Label { Text = T("LoadDisclosureTitle"), Dock = DockStyle.Top, Height = 25, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent };
            Label disclosureText = new Label { Text = LoadLatencyTestPolicy.GetDisclosure(language), Dock = DockStyle.Fill, Font = new Font("Segoe UI", 8.5F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = false, UseMnemonic = false };
            disclosure.Controls.Add(disclosureText);
            disclosure.Controls.Add(disclosureHeading);
            layout.Controls.Add(disclosure, 0, 1);

            TableLayoutPanel metrics = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 8) };
            for (int i = 0; i < 3; i++) metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333F));
            metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            unloadedValue = AddMetricCard(metrics, 0, T("LoadBaseline"));
            downloadValue = AddMetricCard(metrics, 1, T("LoadDownload"));
            uploadValue = AddMetricCard(metrics, 2, T("LoadUpload"));
            layout.Controls.Add(metrics, 0, 2);

            SoftSurfacePanel statusCard = new SoftSurfacePanel { Dock = DockStyle.Fill, CornerRadius = 16, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(16, 10, 16, 10) };
            statusLabel = new Label { Dock = DockStyle.Fill, Text = T("LoadReady"), TextAlign = ContentAlignment.MiddleLeft, ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
            statusCard.Controls.Add(statusLabel);
            layout.Controls.Add(statusCard, 0, 3);

            TableLayoutPanel rates = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = Color.Transparent, Margin = new Padding(0, 0, 0, 8) };
            rates.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            rates.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50F));
            rates.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            downloadRateLabel = AddMetricCard(rates, 0, T("LoadDownloadRate"));
            uploadRateLabel = AddMetricCard(rates, 1, T("LoadUploadRate"));
            layout.Controls.Add(rates, 0, 4);
            root.Controls.Add(layout);

            Panel footer = new Panel { Dock = DockStyle.Fill, Padding = new Padding(22, 12, 22, 16), BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            cancelButton = new GlassButton { Name = "loadCancelButton", Text = T("LoadCancel"), Size = new Size(150, 38), Dock = DockStyle.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), Cursor = Cursors.Hand, AccessibleName = T("LoadCancel") };
            startButton = new GlassButton { Name = "loadStartButton", Text = T("LoadStartButton"), Size = new Size(160, 38), Dock = DockStyle.Right, Margin = new Padding(0, 0, 10, 0), BackColor = LiquidGlassTheme.Sapphire, ForeColor = Color.FromArgb(9, 15, 24), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), Cursor = Cursors.Hand, AccessibleName = T("LoadStartButton") };
            startButton.Click += StartTestClicked;
            cancelButton.Click += delegate { CancelTest(); };
            footer.Controls.Add(cancelButton);
            footer.Controls.Add(startButton);
            shell.Controls.Add(root, 0, 1);
            shell.Controls.Add(footer, 0, 2);
            Controls.Add(shell);

            timeoutTimer = new System.Windows.Forms.Timer { Interval = LoadLatencyTestPolicy.MaximumDurationSeconds * 1000 };
            timeoutTimer.Tick += delegate
            {
                timeoutTimer.Stop();
                try { if (webView.CoreWebView2 != null) webView.CoreWebView2.PostWebMessageAsString("cancel"); } catch { }
                Finish("timeout", T("LoadTimeout"));
            };
            startupTimer = new System.Windows.Forms.Timer { Interval = 30000 };
            startupTimer.Tick += delegate
            {
                startupTimer.Stop();
                if (startRequested && !started && !completed)
                {
                    string detail = String.IsNullOrWhiteSpace(startupDiagnostic)
                        ? "WebView2 did not report that the embedded page was ready within 30 seconds."
                        : "WebView2: " + startupDiagnostic;
                    Finish("unavailable", T("LoadStartFailed") + " " + detail);
                }
            };
            FormClosing += delegate { if (!completed) CancelTest(); };
            Shown += delegate { GlassWindowEffects.ApplyDarkScrollbars(this); };
            GlassWindowEffects.Attach(this, true);
        }

        private Label AddMetricCard(TableLayoutPanel metrics, int column, string caption)
        {
            SoftSurfacePanel card = new SoftSurfacePanel { Dock = DockStyle.Fill, CornerRadius = 16, Margin = new Padding(column == 0 ? 0 : 6, 2, column == metrics.ColumnCount - 1 ? 0 : 6, 2), Padding = new Padding(14, 12, 14, 10) };
            Label label = new Label { Text = caption, Dock = DockStyle.Top, Height = 37, Font = new Font("Segoe UI", 8.5F), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = Color.Transparent, AutoEllipsis = true };
            Label value = new Label { Text = "—", Dock = DockStyle.Fill, Font = new Font("Segoe UI Semibold", 20F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, AccessibleName = caption };
            card.Controls.Add(value);
            card.Controls.Add(label);
            metrics.Controls.Add(card, column, 0);
            return value;
        }
    }
}
