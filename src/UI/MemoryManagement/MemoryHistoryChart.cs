using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed class MemoryHistoryChart : Control
    {
        private double[] values = new double[0];
        private AppLanguage language;

        internal AppLanguage Language { get { return language; } set { language = value; Invalidate(); } }
        internal double[] Values { get { return values; } set { values = value ?? new double[0]; Invalidate(); } }

        internal MemoryHistoryChart()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics graphics = e.Graphics;
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            graphics.Clear(LiquidGlassTheme.Window);
            if (ClientSize.Width < 80 || ClientSize.Height < 70) return;
            Rectangle bounds = new Rectangle(2, 2, ClientSize.Width - 5, ClientSize.Height - 5);
            using (System.Drawing.Drawing2D.GraphicsPath card = RoundedChartPath(bounds, 16))
            using (System.Drawing.Drawing2D.LinearGradientBrush background = new System.Drawing.Drawing2D.LinearGradientBrush(bounds, Color.FromArgb(255, 25, 37, 55), Color.FromArgb(255, 9, 13, 22), 90F))
            using (Pen outline = new Pen(Color.FromArgb(115, 139, 149, 161)))
            {
                graphics.FillPath(background, card);
                graphics.DrawPath(outline, card);
            }
            string title = language == AppLanguage.Romanian ? "Memorie RAM utilizată · ultimele 2 minute" : "Memory in use · last 2 minutes";
            using (SolidBrush titleBrush = new SolidBrush(LiquidGlassTheme.SecondaryText))
            using (Font titleFont = new Font("Segoe UI Semibold", 8F, FontStyle.Bold))
            using (SolidBrush accent = new SolidBrush(LiquidGlassTheme.Sapphire))
            {
                graphics.FillEllipse(accent, 15, 15, 6, 6);
                graphics.DrawString(title, titleFont, titleBrush, 28, 10);
            }
            Rectangle plot = new Rectangle(54, 35, Math.Max(1, ClientSize.Width - 72), Math.Max(1, ClientSize.Height - 52));
            int[] levels = new[] { 100, 67, 33, 0 };
            using (Pen grid = new Pen(Color.FromArgb(52, 200, 210, 221)))
            using (SolidBrush axis = new SolidBrush(LiquidGlassTheme.MutedText))
            using (Font axisFont = new Font("Segoe UI", 7F))
                for (int i = 0; i < levels.Length; i++)
                {
                    int y = plot.Top + i * plot.Height / (levels.Length - 1);
                    graphics.DrawLine(grid, plot.Left, y, plot.Right, y);
                    graphics.DrawString(levels[i].ToString(CultureInfo.InvariantCulture) + "%", axisFont, axis, 13, y - 7);
                }
            if (values.Length > 1)
            {
                PointF[] points = new PointF[values.Length];
                for (int i = 0; i < values.Length; i++)
                {
                    float x = plot.Left + (float)i * plot.Width / (values.Length - 1);
                    float y = plot.Bottom - (float)Math.Max(0, Math.Min(100, values[i])) * plot.Height / 100F;
                    points[i] = new PointF(x, y);
                }
                using (System.Drawing.Drawing2D.GraphicsPath area = new System.Drawing.Drawing2D.GraphicsPath())
                {
                    area.AddLines(points);
                    area.AddLine(points[points.Length - 1], new PointF(points[points.Length - 1].X, plot.Bottom));
                    area.AddLine(new PointF(points[0].X, plot.Bottom), points[0]);
                    area.CloseFigure();
                    using (System.Drawing.Drawing2D.LinearGradientBrush fill = new System.Drawing.Drawing2D.LinearGradientBrush(new Rectangle(plot.Left, plot.Top, plot.Width, plot.Height), Color.FromArgb(48, LiquidGlassTheme.Sapphire), Color.FromArgb(0, LiquidGlassTheme.Sapphire), 90F))
                        graphics.FillPath(fill, area);
                }
                using (Pen glow = new Pen(Color.FromArgb(45, LiquidGlassTheme.Sapphire), 6F))
                using (Pen line = new Pen(LiquidGlassTheme.Sapphire, 2F))
                {
                    glow.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                    line.LineJoin = System.Drawing.Drawing2D.LineJoin.Round;
                    graphics.DrawLines(glow, points);
                    graphics.DrawLines(line, points);
                }
            }
            base.OnPaint(e);
        }

        private static System.Drawing.Drawing2D.GraphicsPath RoundedChartPath(Rectangle bounds, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
