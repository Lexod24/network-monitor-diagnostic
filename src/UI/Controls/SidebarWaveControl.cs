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
    internal sealed class SidebarWaveControl : Control
    {
        internal SidebarWaveControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Enabled = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = ClientRectangle;
            using (GraphicsPath glowPath = CreateGlowEllipse(bounds))
            using (PathGradientBrush glow = new PathGradientBrush(glowPath))
            using (Pen distant = new Pen(Color.FromArgb(42, 94, 127, 244), 2F))
            using (Pen near = new Pen(Color.FromArgb(108, 110, 151, 255), 1.4F))
            {
                glow.CenterColor = Color.FromArgb(27, 86, 124, 255);
                glow.SurroundColors = new[] { Color.FromArgb(0, 40, 72, 170) };
                e.Graphics.FillRectangle(glow, bounds);
                e.Graphics.DrawBezier(distant, -20, bounds.Height - 28, bounds.Width * .22F, bounds.Height - 44, bounds.Width * .38F, bounds.Height - 12, bounds.Width + 10, bounds.Height - 138);
                e.Graphics.DrawBezier(near, -20, bounds.Height - 22, bounds.Width * .18F, bounds.Height - 42, bounds.Width * .42F, bounds.Height - 8, bounds.Width + 10, bounds.Height - 120);
            }
        }

        private static GraphicsPath CreateGlowEllipse(Rectangle bounds)
        {
            GraphicsPath path = new GraphicsPath();
            path.AddEllipse(bounds.Left - bounds.Width / 2, bounds.Top + bounds.Height / 4, bounds.Width * 2, bounds.Height * 2);
            return path;
        }
    }
}
