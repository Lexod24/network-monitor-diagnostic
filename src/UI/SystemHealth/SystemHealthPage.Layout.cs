using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed partial class SystemHealthPage
    {
        private Control MakeCard(string caption, Color accent, out Label heading, out Label usage, out HardwareUsageBar usageBar)
        {
            SoftSurfacePanel card = new SoftSurfacePanel { CornerRadius = 24, BorderColor = Color.FromArgb(125, 112, 146, 198), FillTopColor = Color.FromArgb(255, 26, 42, 67), FillBottomColor = Color.FromArgb(255, 8, 14, 25), HighlightColor = Color.FromArgb(62, accent.R, accent.G, accent.B), Padding = new Padding(14) };
            DashboardGlyph symbol = new DashboardGlyph(String.Equals(caption, "PROCESSOR", StringComparison.OrdinalIgnoreCase) ? 4 : 5, accent) { Location = new Point(16, 40), Size = new Size(44, 44) };
            Label headingLabel = new Label { Text = caption, Location = new Point(72, 12), Size = new Size(280, 19), ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold), AutoEllipsis = true, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            Label usageLabel = new Label { Text = "—", Location = new Point(72, 32), Size = new Size(190, 49), ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 27F, FontStyle.Bold), AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            HardwareUsageBar bar = new HardwareUsageBar(accent) { Location = new Point(72, 85), Size = new Size(300, 9), Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
            heading = headingLabel;
            usage = usageLabel;
            usageBar = bar;
            card.Controls.Add(symbol); card.Controls.Add(headingLabel); card.Controls.Add(usageLabel); card.Controls.Add(bar); Controls.Add(card);
            card.Resize += delegate { int textWidth = Math.Max(84, card.ClientSize.Width - 100); headingLabel.Width = textWidth; usageLabel.Width = textWidth; bar.Width = Math.Max(96, card.ClientSize.Width - 92); };
            return card;
        }

        private Label MakeHeading(string text)
        {
            Label label = new Label { Size = new Size(500, 26), Text = text, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold) };
            return label;
        }

        private SystemConfigurationPanel MakeConfigurationSurface(out Control surfaceControl)
        {
            SoftSurfacePanel surface = new SoftSurfacePanel { CornerRadius = 22, BorderColor = Color.FromArgb(102, 117, 146, 184), FillTopColor = Color.FromArgb(255, 23, 35, 54), FillBottomColor = Color.FromArgb(255, 8, 14, 24), HighlightColor = Color.FromArgb(42, 147, 187, 255), Padding = new Padding(12) };
            SystemConfigurationPanel panel = new SystemConfigurationPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            surface.Controls.Add(panel); surfaceControl = surface; return panel;
        }

        private DriveOverviewPanel MakeDriveSurface(out Control surfaceControl)
        {
            SoftSurfacePanel surface = new SoftSurfacePanel { CornerRadius = 22, BorderColor = Color.FromArgb(102, 117, 146, 184), FillTopColor = Color.FromArgb(255, 23, 35, 54), FillBottomColor = Color.FromArgb(255, 8, 14, 24), HighlightColor = Color.FromArgb(36, 147, 187, 255), Padding = new Padding(10) };
            DriveOverviewPanel panel = new DriveOverviewPanel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            surface.Controls.Add(panel); surfaceControl = surface; return panel;
        }

        private void ArrangeLayout()
        {
            int width = Math.Max(360, ClientSize.Width - 48 - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));
            configurationHeight = configValue.PreferredHeight(Math.Max(280, width - 24)) + 24;
            performanceWidgetButton.Text = Localization.Get(language, "PerformanceWidgetOpen");
            performanceWidgetButton.Location = new Point(Math.Max(24, ClientSize.Width - performanceWidgetButton.Width - 28), 20);
            titleLabel.Width = Math.Max(240, ClientSize.Width - performanceWidgetButton.Width - 80);
            subtitleLabel.Width = Math.Max(240, ClientSize.Width - 52);
            int cardWidth = Math.Max(150, (width - 12) / 2);
            bool stacked = width < 620;
            const int cardHeight = 110;
            const int cardsY = 91;
            for (int i = 0; i < metricCards.Count; i++)
            {
                int row = stacked ? i : 0;
                int column = stacked ? 0 : i;
                Control card = metricCards[i];
                card.Location = new Point(24 + column * (cardWidth + 12), cardsY + row * (cardHeight + 12));
                card.Size = new Size(stacked ? width : cardWidth, cardHeight);
                Label heading = i == 0 ? cpuHeading : gpuHeading;
                HardwareUsageBar usageBar = i == 0 ? cpuUsageBar : gpuUsageBar;
                heading.Width = Math.Max(100, card.ClientSize.Width - 36);
                usageBar.Width = Math.Max(80, card.ClientSize.Width - usageBar.Left - 18);
                usageBar.Location = new Point(18, cardHeight - 23);
            }
            int storageY = cardsY + (stacked ? 2 * cardHeight + 12 : cardHeight) + 22;
            diskHeading.Location = new Point(24, storageY);
            analyzeDisk.SetBounds(24 + width - 146, storageY - 5, 146, 30);
            analyzeDisk.BringToFront();
            diskSurface.Location = new Point(24, storageY + 31);
            int driveCount = Math.Max(1, diskValue.DriveCount);
            int driveHeight = Math.Min(190, Math.Max(88, 23 + driveCount * 52));
            diskSurface.Size = new Size(width, driveHeight);
            int configY = storageY + 31 + driveHeight + 18;
            configHeading.Location = new Point(24, configY);
            configSurface.Location = new Point(24, configY + 31); configSurface.Size = new Size(width, configurationHeight);
            statusValue.Location = new Point(26, configY + 41 + configurationHeight); statusValue.Size = new Size(width - 4, 35);
            AutoScrollMinSize = new Size(0, configY + 81 + configurationHeight);
        }

        private void RefreshLanguage()
        {
            titleLabel.Text = Localization.Get(language, "SystemHealthTitle");
            subtitleLabel.Text = Localization.Get(language, "SystemHealthSubtitle");
            cpuHeading.Text = Localization.Get(language, "SystemProcessor");
            gpuHeading.Text = Localization.Get(language, "SystemGraphics");
            diskHeading.Text = Localization.Get(language, "SystemStorage");
            analyzeDisk.Text = new[] { "Analyze disk", "Analizează discul", "Analyser le disque", "Analizar disco", "Analizza disco", "Speicher analysieren", "Analisar disco" }[(int)language];
            configHeading.Text = Localization.Get(language, "SystemConfiguration");
            diskValue.Language = language;
        }
    }
}
