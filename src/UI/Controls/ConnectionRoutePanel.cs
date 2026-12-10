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
    internal sealed class ConnectionRoutePanel : Control
    {
        private Sample sample;
        private Sample dnsSample;
        private AppLanguage language;

        internal ConnectionRoutePanel()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Font = new Font("Segoe UI", 8F);
        }

        internal void SetSample(Sample value, AppLanguage selectedLanguage, Sample latestDnsSample = null)
        {
            sample = value;
            dnsSample = latestDnsSample ?? value;
            language = selectedLanguage;
            Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            SoftSurfacePanel parent = Parent as SoftSurfacePanel;
            if (parent != null) parent.PaintBackgroundForChild(e.Graphics, this);
            else base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            bool ro = language == AppLanguage.Romanian;
            TextRenderer.DrawText(e.Graphics, ro ? "TRASEUL CONEXIUNII" : "CONNECTION PATH", Font, new Rectangle(14, 5, ClientSize.Width - 28, 16), LiquidGlassTheme.MutedText,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            string[] names = ro ? new[] { "Acest PC", "Gateway", "Internet", "DNS" } : new[] { "This PC", "Gateway", "Internet", "DNS" };
            string[] values =
            {
                sample == null ? "—" : Localization.Status(language, sample.WifiState),
                sample == null || !sample.GatewayLatencyMs.HasValue ? "—" : sample.GatewayLatencyMs.Value.ToString("0.0", CultureInfo.CurrentCulture) + " ms",
                sample == null || !sample.InternetLatencyMs.HasValue ? "—" : sample.InternetLatencyMs.Value.ToString("0.0", CultureInfo.CurrentCulture) + " ms",
                dnsSample == null || !dnsSample.DnsLatencyMs.HasValue ? "—" : dnsSample.DnsLatencyMs.Value.ToString("0.0", CultureInfo.CurrentCulture) + " ms"
            };
            Color[] nodeColors =
            {
                sample == null ? LiquidGlassTheme.MutedText : LiquidGlassTheme.Sapphire,
                sample != null && sample.GatewayLatencyMs.HasValue ? LiquidGlassTheme.Good : LiquidGlassTheme.MutedText,
                sample != null && sample.InternetLatencyMs.HasValue ? LiquidGlassTheme.Good : LiquidGlassTheme.MutedText,
                dnsSample != null && String.Equals(dnsSample.DnsStatus, "Success", StringComparison.OrdinalIgnoreCase) ? LiquidGlassTheme.Good : LiquidGlassTheme.MutedText
            };
            int left = 88;
            int right = Math.Max(left + 1, ClientSize.Width - 88);
            int step = (right - left) / 3;
            int nodeY = 39;
            using (Pen route = new Pen(Color.FromArgb(145, LiquidGlassTheme.Good.R, LiquidGlassTheme.Good.G, LiquidGlassTheme.Good.B), 2F))
            using (Pen halo = new Pen(Color.FromArgb(38, LiquidGlassTheme.Good.R, LiquidGlassTheme.Good.G, LiquidGlassTheme.Good.B), 9F))
            using (Font nodeFont = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold))
            {
                e.Graphics.DrawLine(halo, left, nodeY, right, nodeY);
                e.Graphics.DrawLine(route, left, nodeY, right, nodeY);
                for (int i = 0; i < names.Length; i++)
                {
                    int x = left + step * i;
                    Rectangle iconBounds = new Rectangle(x - 18, nodeY - 18, 36, 36);
                    Rectangle nameBounds = new Rectangle(x - 84, 57, 168, 16);
                    Rectangle valueBounds = new Rectangle(x - 84, 72, 168, 14);
                    using (GraphicsPath tile = CreateNodeTile(iconBounds, 11))
                    using (LinearGradientBrush tileFill = new LinearGradientBrush(iconBounds, Color.FromArgb(255, 24, 39, 61), Color.FromArgb(255, 10, 17, 29), 90F))
                    using (SolidBrush bloom = new SolidBrush(Color.FromArgb(35, nodeColors[i].R, nodeColors[i].G, nodeColors[i].B)))
                    using (Pen rim = new Pen(Color.FromArgb(150, nodeColors[i].R, nodeColors[i].G, nodeColors[i].B), 1F))
                    {
                        e.Graphics.FillPath(bloom, tile);
                        e.Graphics.FillPath(tileFill, tile);
                        e.Graphics.DrawPath(rim, tile);
                    }
                    DrawRouteGlyph(e.Graphics, iconBounds, i, nodeColors[i]);
                    TextRenderer.DrawText(e.Graphics, names[i], nodeFont, nameBounds, LiquidGlassTheme.Text,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(e.Graphics, values[i], Font, valueBounds, LiquidGlassTheme.SecondaryText,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                }
            }
        }

        private static GraphicsPath CreateNodeTile(Rectangle bounds, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = radius * 2;
            path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static void DrawRouteGlyph(Graphics graphics, Rectangle bounds, int kind, Color color)
        {
            float scale = Math.Min(bounds.Width, bounds.Height) / 36F;
            GraphicsState state = graphics.Save();
            graphics.TranslateTransform(bounds.Left, bounds.Top);
            graphics.ScaleTransform(scale, scale);
            using (Pen line = new Pen(Color.FromArgb(242, color), 1.7F))
            using (Pen soft = new Pen(Color.FromArgb(204, color), 1.25F))
            using (SolidBrush dot = new SolidBrush(color))
            {
                if (kind == 0)
                {
                    using (GraphicsPath body = CreateNodeTile(new Rectangle(8, 17, 20, 10), 3)) graphics.DrawPath(line, body);
                    graphics.DrawLine(line, 13, 17, 13, 10); graphics.DrawLine(line, 23, 17, 23, 10); graphics.DrawArc(soft, 13, 7, 10, 7, 205, 130);
                    graphics.FillEllipse(dot, 12, 21, 2, 2); graphics.FillEllipse(dot, 17, 21, 2, 2); graphics.FillEllipse(dot, 22, 21, 2, 2);
                }
                else if (kind == 1)
                {
                    graphics.DrawRectangle(line, 9, 8, 18, 15); graphics.DrawLine(line, 7, 27, 29, 27); graphics.DrawLine(soft, 11, 24, 25, 24);
                }
                else if (kind == 2)
                {
                    graphics.DrawEllipse(line, 8, 8, 20, 20); graphics.DrawLine(soft, 8, 18, 28, 18); graphics.DrawArc(soft, 13, 8, 10, 20, 90, 180); graphics.DrawArc(soft, 13, 8, 10, 20, 270, 180);
                }
                else
                {
                    graphics.DrawRectangle(line, 10, 9, 16, 7); graphics.DrawRectangle(soft, 10, 17, 16, 7); graphics.DrawRectangle(soft, 10, 25, 16, 5);
                    graphics.FillEllipse(dot, 13, 11, 2, 2); graphics.FillEllipse(dot, 13, 19, 2, 2); graphics.FillEllipse(dot, 13, 26, 2, 2);
                }
            }
            graphics.Restore(state);
        }
    }
}
