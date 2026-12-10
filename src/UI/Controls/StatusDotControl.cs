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
    internal sealed class StatusDotControl : Control
    {
        internal Color Color = LiquidGlassTheme.Good;

        internal StatusDotControl()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(2, 2, Math.Max(1, ClientSize.Width - 5), Math.Max(1, ClientSize.Height - 5));
            using (SolidBrush glow = new SolidBrush(Color.FromArgb(42, Color)))
            using (SolidBrush dot = new SolidBrush(Color))
            using (Pen edge = new Pen(Color.FromArgb(210, Color), 1F))
            {
                e.Graphics.FillEllipse(glow, bounds);
                Rectangle core = new Rectangle(bounds.X + bounds.Width / 4, bounds.Y + bounds.Height / 4, Math.Max(1, bounds.Width / 2), Math.Max(1, bounds.Height / 2));
                e.Graphics.FillEllipse(dot, core);
                e.Graphics.DrawEllipse(edge, core);
            }
        }
    }
}
