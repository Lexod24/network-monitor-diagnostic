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
    internal sealed class MemoryUsageBar : Control
    {
        private double usedPercent;
        internal double UsedPercent
        {
            get { return usedPercent; }
            set { usedPercent = Math.Max(0, Math.Min(100, value)); Invalidate(); }
        }

        internal MemoryUsageBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = LiquidGlassTheme.Window;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 1, Math.Max(0, ClientSize.Width - 1), Math.Max(1, ClientSize.Height - 2));
            if (bounds.Width < 2) return;
            int radius = Math.Max(2, bounds.Height / 2);
            using (System.Drawing.Drawing2D.GraphicsPath trackPath = RoundedTrack(bounds, radius))
            using (SolidBrush track = new SolidBrush(Color.FromArgb(150, 6, 10, 15))) e.Graphics.FillPath(track, trackPath);
            int width = (int)Math.Round(bounds.Width * usedPercent / 100.0);
            if (width > 0)
            {
                Rectangle fillBounds = new Rectangle(bounds.Left, bounds.Top, Math.Min(bounds.Width, Math.Max(bounds.Height, width)), bounds.Height);
                using (System.Drawing.Drawing2D.GraphicsPath fillPath = RoundedTrack(fillBounds, radius))
                using (System.Drawing.Drawing2D.LinearGradientBrush fill = new System.Drawing.Drawing2D.LinearGradientBrush(fillBounds, usedPercent >= 90 ? LiquidGlassTheme.Danger : LiquidGlassTheme.SapphireHover, usedPercent >= 90 ? LiquidGlassTheme.Danger : LiquidGlassTheme.Sapphire, 0F))
                    e.Graphics.FillPath(fill, fillPath);
            }
            base.OnPaint(e);
        }

        private static System.Drawing.Drawing2D.GraphicsPath RoundedTrack(Rectangle bounds, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 90, 180);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 180);
            path.CloseFigure();
            return path;
        }
    }
}
