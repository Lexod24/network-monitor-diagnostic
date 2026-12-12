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
    internal sealed class SystemConfigurationPanel : Control
    {
        private sealed class Entry
        {
            internal string Name;
            internal string Value;
        }

        private sealed class Group
        {
            internal string Title;
            internal readonly List<Entry> Entries = new List<Entry>();
        }

        private readonly List<Group> groups = new List<Group>();
        private AppLanguage language = AppLanguage.English;

        internal SystemConfigurationPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
        }

        internal void SetConfiguration(string configuration, AppLanguage currentLanguage)
        {
            language = currentLanguage;
            groups.Clear();
            for (int i = 0; i < 4; i++) groups.Add(new Group());
            groups[0].Title = Localization.Pair(language, "Core components", "Componente principale");
            groups[1].Title = Localization.Pair(language, "Storage", "Stocare");
            groups[2].Title = Localization.Pair(language, "Connectivity", "Conectivitate");
            groups[3].Title = Localization.Pair(language, "Ports & peripherals", "Porturi și periferice");

            string[] lines = (configuration ?? String.Empty).Split(new[] { Environment.NewLine }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string line in lines)
            {
                int separator = line.IndexOf(':');
                string name = separator >= 0 ? line.Substring(0, separator).Trim() : Localization.Pair(language, "Ports", "Porturi");
                string value = separator >= 0 ? line.Substring(separator + 1).Trim() : line.Trim();
                string key = name.ToLowerInvariant();
                int groupIndex = key.Contains("drive") || key.Contains("disc") ? 1 :
                    key.Contains("audio") || key.Contains("wired") || key.Contains("wireless") || key.Contains("network") || key.Contains("rețea") || key.Contains("wi-fi") || key.Contains("adapto") ? 2 :
                    key.Contains("usb") || key.Contains("hdmi") || key.Contains("port") ? 3 : 0;
                groups[groupIndex].Entries.Add(new Entry { Name = name, Value = String.IsNullOrWhiteSpace(value) ? "—" : value });
            }
            Invalidate();
        }

        internal int PreferredHeight(int width)
        {
            if (groups.Count < 4) return 170;
            width = Math.Max(280, width);
            int columns = width < 650 ? 1 : 2;
            int columnWidth = columns == 1 ? width : (width - 12) / 2;
            int left = GroupHeight(groups[0], columnWidth) + 10 + GroupHeight(groups[1], columnWidth);
            int right = GroupHeight(groups[2], columnWidth) + 10 + GroupHeight(groups[3], columnWidth);
            if (columns == 1)
                return Math.Max(170, GroupHeight(groups[0], width) + 10 + GroupHeight(groups[1], width) + 10 + GroupHeight(groups[2], width) + 10 + GroupHeight(groups[3], width));
            return Math.Max(170, Math.Max(left, right));
        }

        private static int GroupHeight(Group group, int width)
        {
            int height = 37;
            using (Font keyFont = new Font("Segoe UI Semibold", 8F, FontStyle.Bold))
            using (Font valueFont = new Font("Segoe UI", 9F))
            {
                foreach (Entry entry in group.Entries)
                {
                    Size measured = TextRenderer.MeasureText(entry.Value, valueFont, new Size(Math.Max(100, width - 28), 1000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
                    height += 13 + Math.Max(18, measured.Height) + 9;
                }
            }
            return Math.Max(54, height + 10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (groups.Count < 4) return;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            int columns = ClientSize.Width < 650 ? 1 : 2;
            int gap = 12;
            int columnWidth = columns == 1 ? ClientSize.Width - 2 : (ClientSize.Width - gap - 2) / 2;
            if (columnWidth < 80) return;
            if (columns == 1)
            {
                int y = 1;
                for (int i = 0; i < groups.Count; i++)
                {
                    int height = GroupHeight(groups[i], columnWidth);
                    DrawGroup(e.Graphics, groups[i], new Rectangle(1, y, columnWidth, height));
                    y += height + 10;
                }
                return;
            }

            int leftY = 1, rightY = 1;
            int firstHeight = GroupHeight(groups[0], columnWidth);
            DrawGroup(e.Graphics, groups[0], new Rectangle(1, leftY, columnWidth, firstHeight));
            leftY += firstHeight + 10;
            int secondHeight = GroupHeight(groups[1], columnWidth);
            DrawGroup(e.Graphics, groups[1], new Rectangle(1, leftY, columnWidth, secondHeight));
            DrawGroup(e.Graphics, groups[2], new Rectangle(columnWidth + gap + 1, rightY, columnWidth, GroupHeight(groups[2], columnWidth)));
            rightY += GroupHeight(groups[2], columnWidth) + 10;
            DrawGroup(e.Graphics, groups[3], new Rectangle(columnWidth + gap + 1, rightY, columnWidth, GroupHeight(groups[3], columnWidth)));
        }

        private static void DrawGroup(Graphics graphics, Group group, Rectangle bounds)
        {
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (System.Drawing.Drawing2D.GraphicsPath path = RoundedPanelPath(bounds, 12))
            using (System.Drawing.Drawing2D.LinearGradientBrush fill = new System.Drawing.Drawing2D.LinearGradientBrush(bounds, Color.FromArgb(255, 22, 33, 50), Color.FromArgb(255, 10, 16, 27), 90F))
            using (Pen border = new Pen(Color.FromArgb(92, 139, 149, 160)))
            {
                graphics.FillPath(fill, path);
                graphics.DrawPath(border, path);
                using (SolidBrush accent = new SolidBrush(LiquidGlassTheme.Sapphire)) graphics.FillEllipse(accent, bounds.Left + 13, bounds.Top + 14, 6, 6);
                using (SolidBrush title = new SolidBrush(LiquidGlassTheme.SecondaryText))
                using (Font titleFont = new Font("Segoe UI Semibold", 8F, FontStyle.Bold))
                    graphics.DrawString(group.Title.ToUpperInvariant(), titleFont, title, bounds.Left + 26, bounds.Top + 10);
            }

            int y = bounds.Top + 34;
            using (Font keyFont = new Font("Segoe UI Semibold", 8F, FontStyle.Bold))
            using (Font valueFont = new Font("Segoe UI", 9F))
            using (SolidBrush keyBrush = new SolidBrush(Color.FromArgb(255, 165, 177, 191)))
            using (SolidBrush valueBrush = new SolidBrush(LiquidGlassTheme.Text))
            using (Pen separator = new Pen(Color.FromArgb(38, 210, 218, 227)))
            {
                foreach (Entry entry in group.Entries)
                {
                    Rectangle nameRect = new Rectangle(bounds.Left + 13, y, bounds.Width - 26, 13);
                    TextRenderer.DrawText(graphics, entry.Name.ToUpperInvariant(), keyFont, nameRect, keyBrush.Color, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter);
                    y += 14;
                    Rectangle valueRect = new Rectangle(bounds.Left + 13, y, bounds.Width - 26, Math.Max(18, TextRenderer.MeasureText(entry.Value, valueFont, new Size(Math.Max(100, bounds.Width - 28), 1000), TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding).Height));
                    TextRenderer.DrawText(graphics, entry.Value, valueFont, valueRect, valueBrush.Color, TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPadding);
                    y = valueRect.Bottom + 8;
                    if (entry != group.Entries[group.Entries.Count - 1]) graphics.DrawLine(separator, bounds.Left + 13, y - 3, bounds.Right - 13, y - 3);
                }
            }
        }

        private static System.Drawing.Drawing2D.GraphicsPath RoundedPanelPath(Rectangle bounds, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
            path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
