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
    internal sealed class SoftSurfacePanel : Panel
    {
        public Color BorderColor = LiquidGlassTheme.Stroke;
        public Color? FillTopColor;
        public Color? FillBottomColor;
        public Color? HighlightColor;
        public int CornerRadius = 22;

        public SoftSurfacePanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            PaintSurface(e.Graphics);
        }

        internal void PaintBackgroundForChild(Graphics graphics, Control child)
        {
            GraphicsState state = graphics.Save();
            try
            {
                graphics.TranslateTransform(-child.Left, -child.Top);
                using (SolidBrush baseLayer = new SolidBrush(LiquidGlassTheme.Window))
                    graphics.FillRectangle(baseLayer, ClientRectangle);
                PaintSurface(graphics);
            }
            finally { graphics.Restore(state); }
        }

        private void PaintSurface(Graphics graphics)
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(2, 2, ClientSize.Width - 5, ClientSize.Height - 6);
            Rectangle shadowBounds = new Rectangle(bounds.Left, bounds.Top + 3, bounds.Width, bounds.Height);
            using (System.Drawing.Drawing2D.GraphicsPath shadowPath = CreateSurfacePath(shadowBounds, CornerRadius))
            using (SolidBrush shadow = new SolidBrush(Color.FromArgb(82, 0, 0, 0)))
            using (System.Drawing.Drawing2D.GraphicsPath path = CreateSurfacePath(bounds, CornerRadius))
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds, FillTopColor ?? LiquidGlassTheme.GlassTop, FillBottomColor ?? LiquidGlassTheme.GlassBottom, 90F))
            using (LinearGradientBrush sheen = new LinearGradientBrush(new Rectangle(bounds.Left, bounds.Top, bounds.Width, Math.Max(2, bounds.Height / 2)), Color.FromArgb(32, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), 90F))
            using (Pen pen = new Pen(BorderColor, 1F))
            using (Pen highlight = new Pen(HighlightColor ?? LiquidGlassTheme.Highlight, 1F))
            using (Pen innerEdge = new Pen(Color.FromArgb(24, 255, 255, 255), 1F))
            {
                graphics.FillPath(shadow, shadowPath);
                graphics.FillPath(fill, path);
                System.Drawing.Drawing2D.GraphicsState state = graphics.Save();
                graphics.SetClip(path);
                Color accent = HighlightColor ?? LiquidGlassTheme.Highlight;
                using (Pen softGlow = new Pen(Color.FromArgb(34, accent.R, accent.G, accent.B), 11F))
                using (Pen edgeGlow = new Pen(Color.FromArgb(92, accent.R, accent.G, accent.B), 1.2F))
                {
                    float glowLeft = bounds.Left + Math.Min(CornerRadius, bounds.Width / 4);
                    float glowRight = bounds.Right - Math.Min(CornerRadius, bounds.Width / 4);
                    graphics.DrawLine(softGlow, glowLeft, bounds.Top + 1, glowRight, bounds.Top + 1);
                    graphics.DrawLine(edgeGlow, glowLeft, bounds.Top + 1, glowRight, bounds.Top + 1);
                }
                graphics.FillRectangle(sheen, bounds.Left, bounds.Top, bounds.Width, Math.Max(2, bounds.Height / 2));
                graphics.Restore(state);
                graphics.DrawPath(pen, path);
                graphics.DrawLine(highlight, bounds.Left + CornerRadius, bounds.Top + 1, bounds.Right - CornerRadius, bounds.Top + 1);
                Rectangle innerBounds = Rectangle.Inflate(bounds, -1, -1);
                using (System.Drawing.Drawing2D.GraphicsPath innerPath = CreateSurfacePath(innerBounds, Math.Max(2, CornerRadius - 1)))
                    graphics.DrawPath(innerEdge, innerPath);
            }
        }

        private static System.Drawing.Drawing2D.GraphicsPath CreateSurfacePath(Rectangle bounds, int radius)
        {
            System.Drawing.Drawing2D.GraphicsPath path = new System.Drawing.Drawing2D.GraphicsPath();
            int diameter = Math.Min(Math.Max(2, radius * 2), Math.Min(bounds.Width, bounds.Height));
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 180, 90);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270, 90);
            path.AddArc(bounds.Right - diameter, bounds.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
