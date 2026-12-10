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
    internal sealed class PearlWidgetMenuRenderer : ToolStripProfessionalRenderer
    {
        internal PearlWidgetMenuRenderer() : base(new PearlWidgetMenuColorTable()) { RoundedEdges = true; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            Rectangle bounds = e.AffectedBounds;
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds,
                Color.FromArgb(255, 22, 30, 43), Color.FromArgb(255, 10, 14, 22), 90F))
                e.Graphics.FillRectangle(fill, bounds);
            using (Pen border = new Pen(Color.FromArgb(135, 105, 128, 158), 1F))
                e.Graphics.DrawRectangle(border, 0, 0, Math.Max(0, e.ToolStrip.Width - 1), Math.Max(0, e.ToolStrip.Height - 1));
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected && !e.Item.Pressed) return;
            Rectangle bounds = new Rectangle(3, 1, Math.Max(0, e.Item.Bounds.Width - 7), Math.Max(0, e.Item.Bounds.Height - 2));
            if (bounds.Width < 2 || bounds.Height < 2) return;
            using (GraphicsPath path = RoundedPath(bounds, 7))
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds,
                Color.FromArgb(210, 26, 51, 57), Color.FromArgb(230, 18, 35, 44), 90F))
            using (Pen border = new Pen(Color.FromArgb(125, 105, 235, 198), 1F))
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(border, path);
            }
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.ContentRectangle.Top + e.Item.ContentRectangle.Height / 2;
            using (Pen line = new Pen(Color.FromArgb(80, 137, 157, 181), 1F))
                e.Graphics.DrawLine(line, 12, y, e.ToolStrip.Width - 12, y);
        }

        private static GraphicsPath RoundedPath(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height));
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180F, 90F);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270F, 90F);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0F, 90F);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90F, 90F);
            path.CloseFigure();
            return path;
        }
    }
}
