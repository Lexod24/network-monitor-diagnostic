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
    internal sealed class CompactPerformanceWidgetSurface : Control
    {
        internal const int CloseButtonWidth = 24;
        internal const int OptimizeButtonWidth = 78;
        internal const int GameBoosterIndicatorWidth = 34;
        private double? cpu, gpu;
        private int? ram, battery;
        private string download = "—", upload = "—";
        private bool closeHover;
        private bool optimizeHover;
        internal bool GameBoosterActive { get; private set; }

        internal CompactPerformanceWidgetSurface()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Color.FromArgb(14, 15, 17);
        }

        internal void SetUsage(double? cpuUsage, double? gpuUsage) { cpu = cpuUsage; gpu = gpuUsage; Invalidate(); }
        internal void SetMemory(int? percent) { ram = percent; Invalidate(); }
        internal void SetRates(string down, string up) { download = down ?? "—"; upload = up ?? "—"; Invalidate(); }
        internal void SetBattery(int? percent) { battery = percent; Invalidate(); }
        internal void SetGameBoosterActive(bool active)
        {
            if (GameBoosterActive == active) return;
            GameBoosterActive = active;
            Invalidate(GameBoosterIndicatorBounds());
        }
        internal bool IsCloseButton(Point point) { return new Rectangle(Math.Max(0, Width - CloseButtonWidth), 0, Math.Min(CloseButtonWidth, Width), Height).Contains(point); }
        internal bool IsOptimizeButton(Point point) { return OptimizeButtonBounds().Contains(point); }
        internal void SetCloseHover(bool value) { if (closeHover != value) { closeHover = value; Invalidate(); Cursor = value ? Cursors.Hand : Cursors.Default; } }
        internal void SetOptimizeHover(bool value) { if (optimizeHover != value) { optimizeHover = value; Invalidate(); if (value) Cursor = Cursors.Hand; else if (!closeHover) Cursor = Cursors.Default; } }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Graphics g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            Rectangle bounds = new Rectangle(1, 1, Math.Max(1, Width - 3), Math.Max(1, Height - 3));
            using (System.Drawing.Drawing2D.GraphicsPath pill = Rounded(bounds, bounds.Height / 2))
            using (System.Drawing.Drawing2D.LinearGradientBrush fill = new System.Drawing.Drawing2D.LinearGradientBrush(bounds, Color.FromArgb(245, 24, 26, 29), Color.FromArgb(252, 5, 6, 8), 90F))
            using (Pen edge = new Pen(Color.FromArgb(180, 86, 91, 98)))
            using (Pen shine = new Pen(Color.FromArgb(42, 255, 255, 255)))
            {
                g.FillPath(fill, pill);
                g.DrawPath(edge, pill);
                g.DrawLine(shine, bounds.Left + bounds.Height / 2, bounds.Top + 1, bounds.Right - bounds.Height / 2, bounds.Top + 1);
            }

            using (Font heading = new Font("Segoe UI", 7.1F, FontStyle.Regular))
            using (Font valueFont = new Font("Segoe UI Semibold", 8.2F, FontStyle.Bold))
            using (Font arrowFont = new Font("Segoe UI Semibold", 10F, FontStyle.Bold))
            using (SolidBrush headingBrush = new SolidBrush(Color.FromArgb(201, 211, 219)))
            using (SolidBrush valueBrush = new SolidBrush(Color.FromArgb(247, 248, 250)))
            using (SolidBrush downBrush = new SolidBrush(Color.FromArgb(126, 181, 255)))
            using (SolidBrush upBrush = new SolidBrush(Color.FromArgb(109, 224, 194)))
            using (Pen divider = new Pen(Color.FromArgb(65, 165, 174, 184)))
            {
                int x = 7;
                DrawMetric(g, ref x, 40, "CPU", PerformanceWidgetFormatting.FormatPercent(cpu), heading, valueFont, headingBrush, valueBrush, divider);
                DrawMetric(g, ref x, 40, "GPU", PerformanceWidgetFormatting.FormatPercent(gpu), heading, valueFont, headingBrush, valueBrush, divider);
                DrawMetric(g, ref x, 40, "RAM", ram.HasValue ? PerformanceWidgetFormatting.FormatPercent(ram.Value) : "—", heading, valueFont, headingBrush, valueBrush, divider);
                DrawRate(g, ref x, 55, "↓", download, arrowFont, valueFont, downBrush, divider);
                DrawRate(g, ref x, 55, "↑", upload, arrowFont, valueFont, upBrush, divider);
                if (battery.HasValue) DrawBattery(g, x, battery.Value, heading, valueFont, headingBrush, valueBrush);
            }
            DrawGameBoosterIndicator(g);
            DrawOptimizeButton(g);
            DrawCloseButton(g);
        }

        private Rectangle OptimizeButtonBounds()
        {
            return new Rectangle(Math.Max(0, Width - CloseButtonWidth - OptimizeButtonWidth - 8), 14, OptimizeButtonWidth, Math.Max(24, Height - 28));
        }

        internal Rectangle GameBoosterIndicatorBounds()
        {
            return new Rectangle(Math.Max(0, OptimizeButtonBounds().Left - GameBoosterIndicatorWidth), 0,
                GameBoosterIndicatorWidth, Height);
        }

        private void DrawGameBoosterIndicator(Graphics g)
        {
            Rectangle slot = GameBoosterIndicatorBounds();
            int x = slot.Left + slot.Width / 2;
            int y = slot.Top + slot.Height / 2;
            Color accent = GameBoosterActive ? Color.FromArgb(106, 239, 157) : Color.FromArgb(151, 168, 189);
            var badge = new Rectangle(x - 12, y - 12, 24, 24);
            using (var fill = new SolidBrush(Color.FromArgb(GameBoosterActive ? 37 : 19, accent)))
            using (var border = new Pen(Color.FromArgb(GameBoosterActive ? 150 : 78, accent)))
            using (var ink = new Pen(accent, 1.4F) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var dots = new SolidBrush(accent))
            using (var controller = new GraphicsPath())
            {
                g.FillEllipse(fill, badge);
                g.DrawEllipse(border, badge);
                controller.StartFigure();
                controller.AddBezier(x - 4, y - 5, x - 7, y - 5, x - 7, y - 2, x - 8, y + 2);
                controller.AddBezier(x - 8, y + 2, x - 9, y + 6, x - 6, y + 6, x - 3, y + 3);
                controller.AddLine(x - 3, y + 3, x + 3, y + 3);
                controller.AddBezier(x + 3, y + 3, x + 6, y + 6, x + 9, y + 6, x + 8, y + 2);
                controller.AddBezier(x + 8, y + 2, x + 7, y - 2, x + 7, y - 5, x + 4, y - 5);
                controller.CloseFigure();
                g.DrawPath(ink, controller);
                g.DrawLine(ink, x - 6, y - 1, x - 2, y - 1);
                g.DrawLine(ink, x - 4, y - 3, x - 4, y + 1);
                g.FillEllipse(dots, x + 2, y - 2, 2, 2);
                g.FillEllipse(dots, x + 5, y - 0.5F, 2, 2);
            }
        }


        private void DrawOptimizeButton(Graphics g)
        {
            Rectangle bounds = OptimizeButtonBounds();
            using (System.Drawing.Drawing2D.GraphicsPath path = Rounded(bounds, Math.Max(8, bounds.Height / 2)))
            using (System.Drawing.Drawing2D.LinearGradientBrush fill = new System.Drawing.Drawing2D.LinearGradientBrush(bounds,
                optimizeHover ? Color.FromArgb(230, 92, 207, 204) : Color.FromArgb(226, 43, 151, 155),
                optimizeHover ? Color.FromArgb(245, 37, 145, 149) : Color.FromArgb(242, 25, 82, 93), 90F))
            using (Pen edge = new Pen(optimizeHover ? Color.FromArgb(230, 127, 245, 220) : Color.FromArgb(170, 105, 220, 207), 1F))
            using (SolidBrush label = new SolidBrush(Color.FromArgb(255, 239, 251, 249)))
            using (Pen bolt = new Pen(Color.FromArgb(255, 225, 255, 247), 1.6F))
            {
                g.FillPath(fill, path);
                g.DrawPath(edge, path);
                float x = bounds.Left + 10, y = bounds.Top + 7;
                PointF[] points = new[] { new PointF(x + 5, y), new PointF(x + 1, y + 7), new PointF(x + 5, y + 7), new PointF(x + 3, y + 14), new PointF(x + 10, y + 5), new PointF(x + 6, y + 5) };
                g.DrawLines(bolt, points);
                TextRenderer.DrawText(g, "RAM+", SystemFonts.MessageBoxFont, new Rectangle(bounds.Left + 22, bounds.Top + 2, bounds.Width - 26, bounds.Height - 4), label.Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
        }

        private void DrawCloseButton(Graphics g)
        {
            int centerX = Width - (CloseButtonWidth / 2) - 1;
            int centerY = Height / 2;
            Rectangle bounds = new Rectangle(centerX - 7, centerY - 7, 14, 14);
            using (SolidBrush fill = new SolidBrush(closeHover ? Color.FromArgb(110, 255, 104, 120) : Color.FromArgb(24, 220, 226, 234)))
            using (Pen outline = new Pen(closeHover ? Color.FromArgb(210, 255, 129, 145) : Color.FromArgb(92, 207, 216, 226)))
            using (Pen cross = new Pen(closeHover ? Color.FromArgb(255, 255, 191, 197) : Color.FromArgb(205, 217, 224, 232), 1.4F))
            {
                g.FillEllipse(fill, bounds);
                g.DrawEllipse(outline, bounds);
                g.DrawLine(cross, centerX - 2, centerY - 2, centerX + 2, centerY + 2);
                g.DrawLine(cross, centerX + 2, centerY - 2, centerX - 2, centerY + 2);
            }
        }

        private void DrawMetric(Graphics g, ref int x, int width, string label, string value, Font heading, Font valueFont, Brush headingBrush, Brush valueBrush, Pen divider)
        {
            TextRenderer.DrawText(g, label, heading, new Rectangle(x + 2, 8, width - 4, 14), ((SolidBrush)headingBrush).Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, value, valueFont, new Rectangle(x + 2, 28, width - 4, 17), ((SolidBrush)valueBrush).Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            x += width + 3;
            g.DrawLine(divider, x - 2, 15, x - 2, Height - 15);
        }

        private void DrawRate(Graphics g, ref int x, int width, string arrow, string value, Font arrowFont, Font valueFont, Brush accent, Pen divider)
        {
            TextRenderer.DrawText(g, arrow, arrowFont, new Rectangle(x + 1, 6, width - 2, 18), ((SolidBrush)accent).Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, value, valueFont, new Rectangle(x + 1, 29, width - 2, 17), Color.FromArgb(247, 248, 250), TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            x += width + 3;
            g.DrawLine(divider, x - 2, 15, x - 2, Height - 15);
        }

        private void DrawBattery(Graphics g, int x, int percent, Font heading, Font valueFont, Brush headingBrush, Brush valueBrush)
        {
            int columnWidth = Math.Max(0, GameBoosterIndicatorBounds().Left - x - 4);
            int contentWidth = 41;
            int contentLeft = x + Math.Max(0, (columnWidth - contentWidth) / 2);
            TextRenderer.DrawText(g, "BAT", heading, new Rectangle(x, 8, columnWidth, 14), ((SolidBrush)headingBrush).Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            Rectangle body = new Rectangle(contentLeft, 31, 12, 9);
            using (Pen outline = new Pen(Color.FromArgb(210, 216, 222), 1F))
            using (SolidBrush fill = new SolidBrush(percent <= 15 ? Color.FromArgb(255, 111, 121) : Color.FromArgb(107, 218, 183)))
            using (SolidBrush terminal = new SolidBrush(Color.FromArgb(210, 216, 222)))
            {
                g.DrawRectangle(outline, body);
                g.FillRectangle(fill, body.X + 2, body.Y + 2, Math.Max(1, (body.Width - 4) * Math.Max(0, Math.Min(100, percent)) / 100), body.Height - 4);
                g.FillRectangle(terminal, body.Right + 1, body.Y + 2, 2, body.Height - 4);
            }
            TextRenderer.DrawText(g, percent.ToString(CultureInfo.CurrentCulture) + "%", valueFont, new Rectangle(contentLeft + 15, 29, 26, 17), ((SolidBrush)valueBrush).Color, TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
        }

        private static System.Drawing.Drawing2D.GraphicsPath Rounded(Rectangle rectangle, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int diameter = Math.Max(1, Math.Min(radius * 2, Math.Min(rectangle.Width, rectangle.Height)));
            path.AddArc(rectangle.Left, rectangle.Top, diameter, diameter, 180, 90);
            path.AddArc(rectangle.Right - diameter, rectangle.Top, diameter, diameter, 270, 90);
            path.AddArc(rectangle.Right - diameter, rectangle.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rectangle.Left, rectangle.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
