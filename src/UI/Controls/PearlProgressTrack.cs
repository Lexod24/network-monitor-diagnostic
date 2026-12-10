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
    internal sealed class PearlProgressTrack : Control
    {
        private readonly System.Windows.Forms.Timer animation;
        private int offset;

        internal PearlProgressTrack()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AccessibleRole = AccessibleRole.ProgressBar;
            BackColor = LiquidGlassTheme.Window;
            animation = new System.Windows.Forms.Timer { Interval = 24 };
            animation.Tick += delegate { offset = (offset + 7) % Math.Max(1, Width + 110); Invalidate(); };
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (animation == null) return;
            if (Visible) animation.Start(); else animation.Stop();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 4 || Height < 4) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(1, 2, Width - 3, Height - 4);
            using (GraphicsPath path = RoundedPath(bounds))
            using (SolidBrush track = new SolidBrush(Color.FromArgb(255, 25, 34, 48)))
            using (Pen edge = new Pen(Color.FromArgb(115, LiquidGlassTheme.Stroke), 1F))
            {
                e.Graphics.FillPath(track, path);
                e.Graphics.DrawPath(edge, path);
                GraphicsState state = e.Graphics.Save();
                e.Graphics.SetClip(path);
                int segmentWidth = Math.Max(70, Width / 3);
                int x = offset - segmentWidth;
                Rectangle segment = new Rectangle(x, bounds.Top, segmentWidth, bounds.Height);
                using (LinearGradientBrush glow = new LinearGradientBrush(segment,
                    Color.FromArgb(0, LiquidGlassTheme.Good), Color.FromArgb(230, LiquidGlassTheme.Good), 0F))
                {
                    glow.SetBlendTriangularShape(0.5F);
                    e.Graphics.FillRectangle(glow, segment);
                }
                e.Graphics.Restore(state);
            }
        }

        private static GraphicsPath RoundedPath(Rectangle bounds)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = Math.Max(2, bounds.Height);
            path.AddArc(bounds.Left, bounds.Top, diameter, diameter, 90F, 180F);
            path.AddArc(bounds.Right - diameter, bounds.Top, diameter, diameter, 270F, 180F);
            path.CloseFigure();
            return path;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { animation.Stop(); animation.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
