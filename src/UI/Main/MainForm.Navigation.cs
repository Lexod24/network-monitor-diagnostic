using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal sealed partial class MainForm
    {
        private static GlassButton CreateToolbarButton(string text, int width)
        {
            return new GlassButton { Text = text, Size = new Size(width, 34), Margin = new Padding(0, 0, 8, 0), BackColor = LiquidGlassTheme.GlassInset, ForeColor = Color.FromArgb(255, 244, 246, 250), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), Cursor = Cursors.Hand };
        }

        internal static Image LoadEmbeddedBrandLogo()
        {
            using (Stream stream = typeof(MainForm).Assembly.GetManifestResourceStream("NetworkMonitorApp.BrandLogo.png"))
            {
                if (stream == null) throw new InvalidOperationException("The embedded application brand image is missing.");
                using (Image source = Image.FromStream(stream)) return new Bitmap(source);
            }
        }

        private static GlassButton CreatePrimaryButton(string text, int width, int height)
        {
            return new GlassButton { Text = text, Size = new Size(width, height), BackColor = LiquidGlassTheme.Sapphire, ForeColor = Color.FromArgb(9, 15, 24), Font = new Font("Segoe UI Semibold", 9.5F, FontStyle.Bold), Cursor = Cursors.Hand };
        }

        private static GlassButton CreateNavigationButton(string text)
        {
            return new GlassButton { Text = text, Size = new Size(102, 34), CornerRadius = 14, TextLeftAligned = true, BackColor = LiquidGlassTheme.NavigationInactive, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI", 10F), Cursor = Cursors.Hand };
        }

        private static Label AddDashboardMetric(TableLayoutPanel layout, int column, string title, out Label value)
        {
            Label unusedTitle;
            Label unusedValue;
            return AddDashboardMetric(layout, column, title, out value, null, out unusedValue, out unusedTitle);
        }

        private static Label AddDashboardMetric(TableLayoutPanel layout, int column, string title, out Label value, string secondaryTitle, out Label secondaryValue, out Label secondaryCaption)
        {
            Color[] accents = { LiquidGlassTheme.Good, LiquidGlassTheme.Sapphire, LiquidGlassTheme.ChartViolet, Color.FromArgb(117, 204, 255) };
            SoftSurfacePanel card = new SoftSurfacePanel { Dock = DockStyle.Fill, Margin = new Padding(6), CornerRadius = 20, Padding = new Padding(12, 8, 10, 7), FillTopColor = Color.FromArgb(255, 25, 39, 62), FillBottomColor = Color.FromArgb(255, 9, 15, 27), BorderColor = Color.FromArgb(125, 111, 143, 191), HighlightColor = Color.FromArgb(58, accents[column % accents.Length].R, accents[column % accents.Length].G, accents[column % accents.Length].B) };
            DashboardGlyph icon = new DashboardGlyph(column, accents[column % accents.Length]) { Location = new Point(12, 34), Size = new Size(40, 40) };
            card.Controls.Add(icon);
            Label caption = new Label { Text = title, Location = new Point(60, 12), Size = new Size(240, 17), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), ForeColor = LiquidGlassTheme.SecondaryText, AutoEllipsis = true };
            value = new Label { Text = "—", Location = new Point(60, 28), Size = new Size(240, 30), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 20F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, AutoEllipsis = true };
            card.Controls.Add(caption);
            card.Controls.Add(value);
            secondaryCaption = null;
            secondaryValue = null;
            if (!String.IsNullOrWhiteSpace(secondaryTitle))
            {
                secondaryCaption = new Label { Text = secondaryTitle, Location = new Point(60, 67), Size = new Size(240, 13), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI", 7.8F), ForeColor = LiquidGlassTheme.MutedText, AutoEllipsis = true };
                secondaryValue = new Label { Text = "—", Location = new Point(60, 78), Size = new Size(240, 16), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), ForeColor = LiquidGlassTheme.SecondaryText, AutoEllipsis = true };
                card.Controls.Add(secondaryCaption);
                card.Controls.Add(secondaryValue);
            }
            layout.Controls.Add(card, column, 0);
            Label primaryValue = value;
            Label subCaption = secondaryCaption;
            Label subValue = secondaryValue;
            card.Resize += delegate { int textWidth = Math.Max(42, card.ClientSize.Width - 78); caption.Width = textWidth; primaryValue.Width = textWidth; if (subCaption != null) { subCaption.Width = textWidth; subValue.Width = textWidth; } };
            return caption;
        }

        private static GraphicsPath BuildRoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, radius * 2);
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        internal static Label AddMetricCell(TableLayoutPanel layout, int column, int row, string title, out Label value)
        {
            SoftSurfacePanel card = new SoftSurfacePanel { Dock = DockStyle.Fill, Margin = new Padding(5), CornerRadius = 16, BorderColor = LiquidGlassTheme.Stroke, Padding = new Padding(11, 5, 8, 4) };
            Label caption = new Label { Text = title, Dock = DockStyle.Top, Height = 20, Font = new Font("Segoe UI", 8F), ForeColor = LiquidGlassTheme.MutedText, AutoEllipsis = true };
            value = new Label { Text = "—", Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, AutoEllipsis = true };
            card.Controls.Add(value);
            card.Controls.Add(caption);
            layout.Controls.Add(card, column, row);
            return caption;
        }

        private static void SetMetricTitle(Label label, string text)
        {
            if (label != null) label.Text = text;
        }

        private void ShowMonitorView()
        {
            ActivateWorkspacePage(monitorPage, true);
            SynchronizeMonitorView();
            StyleNavigationButton(monitorViewButton, true);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void SynchronizeMonitorView()
        {
            if (!monitorPage.Visible) return;
            List<Sample> snapshot = this.session.Snapshot();
            if (snapshot.Count == 0) return;

            Sample latest = snapshot[snapshot.Count - 1];
            if (lastMonitorSampleRendered.HasValue && lastMonitorSampleRendered.Value == latest.Timestamp) return;

            UpdateMetricValues(latest);
            statusLabel.Text = SampleDisplayFormatter.ConnectivityLabel(latest.Connectivity, language);
            overviewSummary.Text = SampleDisplayFormatter.NextStepSummary(latest, language);
            RebuildSampleGrid(snapshot);
            latencyChart.SetSamples(snapshot);
            lastMonitorSampleRendered = latest.Timestamp;
        }

        private void ShowReportView()
        {
            ActivateWorkspacePage(reportPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, true);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowSpeedTestView()
        {
            ActivateWorkspacePage(speedTestPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, true);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowMemoryView()
        {
            ActivateWorkspacePage(memoryPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, true);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowCleanupView()
        {
            ActivateWorkspacePage(cleanupPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, true);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
        }

        private void ShowSystemView()
        {
            ActivateWorkspacePage(systemPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
            StyleNavigationButton(systemViewButton, true);
        }

        private readonly GlassButton uninstallViewButton;
        private readonly UninstallPage uninstallPage;

        private void ShowUninstallView()
        {
            ActivateWorkspacePage(uninstallPage, false);
            foreach (var button in new[] { monitorViewButton, reportViewButton, speedTestViewButton, systemViewButton,
                memoryViewButton, cleanupViewButton, gameBoosterViewButton, settingsViewButton })
                StyleNavigationButton(button, false);
            uninstallPage.EnsureLoaded();
        }

        private void ShowGameBoosterView()
        {
            ActivateWorkspacePage(gameBoosterPage, false);
            foreach (GlassButton button in new[] { monitorViewButton, reportViewButton, speedTestViewButton, systemViewButton, memoryViewButton, cleanupViewButton, settingsViewButton }) StyleNavigationButton(button, false);
            StyleNavigationButton(gameBoosterViewButton, true);
        }

        private void ShowSettingsView()
        {
            ActivateWorkspacePage(settingsPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, false);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, true);
            StyleNavigationButton(systemViewButton, false);
        }

        private void ShowConnectionHistoryView()
        {
            ActivateWorkspacePage(connectionHistoryPage, false);
            StyleNavigationButton(monitorViewButton, false);
            StyleNavigationButton(reportViewButton, true);
            StyleNavigationButton(speedTestViewButton, false);
            StyleNavigationButton(systemViewButton, false);
            StyleNavigationButton(memoryViewButton, false);
            StyleNavigationButton(cleanupViewButton, false);
            StyleNavigationButton(gameBoosterViewButton, false);
            StyleNavigationButton(settingsViewButton, false);
            connectionHistoryPage.Reload();
        }

        private void ActivateWorkspacePage(Control page, bool showOverviewHeader)
        {
            StyleNavigationButton(uninstallViewButton, page == uninstallPage);
            activeWorkspacePage = WorkspacePageTransition.Activate(activeWorkspacePage, page, viewHost, overviewHeader, showOverviewHeader);
        }

        private static void StyleNavigationButton(GlassButton button, bool active)
        {
            button.BackColor = active ? LiquidGlassTheme.NavigationActive : LiquidGlassTheme.NavigationInactive;
            button.ForeColor = active ? Color.White : LiquidGlassTheme.SecondaryText;
        }
    }
}
