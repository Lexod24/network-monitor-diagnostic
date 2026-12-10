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
    internal sealed class DashboardGlyph : Control
    {
        private readonly int kind;
        private readonly Color accent;

        internal DashboardGlyph(int kind, Color accent)
        {
            this.kind = kind;
            this.accent = accent;
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (ClientSize.Width < 4 || ClientSize.Height < 4) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float scale = Math.Min(ClientSize.Width, ClientSize.Height) / 36F;
            e.Graphics.TranslateTransform((ClientSize.Width - 36F * scale) / 2F, (ClientSize.Height - 36F * scale) / 2F);
            e.Graphics.ScaleTransform(scale, scale);
            using (SolidBrush bloom = new SolidBrush(Color.FromArgb(22, accent)))
            using (SolidBrush glass = new SolidBrush(Color.FromArgb(255, 13, 23, 39)))
            using (Pen rim = new Pen(Color.FromArgb(115, accent), 1F))
            using (Pen glyph = new Pen(Color.FromArgb(242, accent), 1.8F))
            using (Pen softGlyph = new Pen(Color.FromArgb(194, accent), 1.4F))
            {
                RectangleF tile = new RectangleF(2, 2, 32, 32);
                using (GraphicsPath tilePath = RoundedPath(tile, 10))
                {
                    e.Graphics.FillPath(bloom, tilePath);
                    e.Graphics.FillPath(glass, tilePath);
                    e.Graphics.DrawPath(rim, tilePath);
                }
                if (kind == 0) // Gateway/router
                {
                    using (GraphicsPath body = RoundedPath(new RectangleF(9, 17, 18, 9), 3)) e.Graphics.DrawPath(glyph, body);
                    e.Graphics.DrawLine(glyph, 13, 17, 13, 11); e.Graphics.DrawLine(glyph, 23, 17, 23, 11);
                    e.Graphics.DrawArc(softGlyph, 13, 8, 10, 7, 205, 130);
                    using (SolidBrush dots = new SolidBrush(accent))
                    {
                        e.Graphics.FillEllipse(dots, 12, 21, 2, 2);
                        e.Graphics.FillEllipse(dots, 17, 21, 2, 2);
                        e.Graphics.FillEllipse(dots, 22, 21, 2, 2);
                    }
                }
                else if (kind == 1) // Internet/globe
                {
                    e.Graphics.DrawEllipse(glyph, 8, 8, 20, 20);
                    e.Graphics.DrawLine(softGlyph, 8, 18, 28, 18);
                    e.Graphics.DrawArc(softGlyph, 13, 8, 10, 20, 90, 180);
                    e.Graphics.DrawArc(softGlyph, 13, 8, 10, 20, 270, 180);
                    e.Graphics.DrawArc(softGlyph, 9, 12, 18, 7, 180, 180);
                    e.Graphics.DrawArc(softGlyph, 9, 17, 18, 7, 0, 180);
                }
                else if (kind == 2) // DNS/stack
                {
                    PointF[] top = { new PointF(18, 9), new PointF(27, 14), new PointF(18, 19), new PointF(9, 14), new PointF(18, 9) };
                    e.Graphics.DrawLines(glyph, top);
                    e.Graphics.DrawLines(softGlyph, new[] { new PointF(10, 19), new PointF(18, 24), new PointF(26, 19) });
                    e.Graphics.DrawLines(softGlyph, new[] { new PointF(10, 23), new PointF(18, 28), new PointF(26, 23) });
                }
                else if (kind == 4) // Processor chip
                {
                    using (GraphicsPath chip = RoundedPath(new RectangleF(10, 10, 16, 16), 3)) e.Graphics.DrawPath(glyph, chip);
                    e.Graphics.DrawRectangle(softGlyph, 14, 14, 8, 8);
                    for (int i = 0; i < 4; i++)
                    {
                        float p = 12 + i * 4;
                        e.Graphics.DrawLine(softGlyph, p, 6, p, 10); e.Graphics.DrawLine(softGlyph, p, 26, p, 30);
                        e.Graphics.DrawLine(softGlyph, 6, p, 10, p); e.Graphics.DrawLine(softGlyph, 26, p, 30, p);
                    }
                }
                else if (kind == 5) // Graphics adapter
                {
                    using (GraphicsPath board = RoundedPath(new RectangleF(7, 11, 22, 14), 3)) e.Graphics.DrawPath(glyph, board);
                    e.Graphics.DrawEllipse(softGlyph, 11, 13, 9, 9); e.Graphics.DrawEllipse(softGlyph, 13, 15, 5, 5);
                    e.Graphics.DrawLine(softGlyph, 22, 16, 27, 16); e.Graphics.DrawLine(softGlyph, 22, 20, 27, 20);
                    e.Graphics.DrawLine(glyph, 13, 25, 13, 29); e.Graphics.DrawLine(glyph, 23, 25, 23, 29);
                }
                else // Activity/down and up
                {
                    e.Graphics.DrawLine(glyph, 12, 9, 12, 25); e.Graphics.DrawLine(glyph, 8, 21, 12, 25); e.Graphics.DrawLine(glyph, 16, 21, 12, 25);
                    e.Graphics.DrawLine(softGlyph, 24, 27, 24, 11); e.Graphics.DrawLine(softGlyph, 20, 15, 24, 11); e.Graphics.DrawLine(softGlyph, 28, 15, 24, 11);
                }
            }
        }

        private static GraphicsPath RoundedPath(RectangleF bounds, float radius)
        {
            GraphicsPath path = new GraphicsPath();
            float d = radius * 2F;
            path.AddArc(bounds.Left, bounds.Top, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Top, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.Left, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
