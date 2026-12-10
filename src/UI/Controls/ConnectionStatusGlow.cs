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
    internal sealed class ConnectionStatusGlow : Control
    {
        private bool connected;
        internal bool Connected { get { return connected; } set { connected = value; Invalidate(); } }

        internal ConnectionStatusGlow()
        {
            DoubleBuffered = true;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            float side = Math.Min(ClientSize.Width, ClientSize.Height) * .68F;
            float x = (ClientSize.Width - side) / 2F, y = (ClientSize.Height - side) / 2F;
            Color c = connected ? LiquidGlassTheme.Good : LiquidGlassTheme.Sapphire;
            using (SolidBrush outer = new SolidBrush(Color.FromArgb(15, c)))
            using (Pen halo = new Pen(Color.FromArgb(22, c), 13F))
            using (Pen ring = new Pen(Color.FromArgb(205, c), 2F))
            using (SolidBrush core = new SolidBrush(Color.FromArgb(38, c)))
            using (Pen check = new Pen(Color.FromArgb(236, connected ? 174 : 211, connected ? 255 : 231, 255), 4F))
            {
                e.Graphics.FillEllipse(outer, x - 12, y - 12, side + 24, side + 24);
                e.Graphics.DrawEllipse(halo, x + 5, y + 5, side - 10, side - 10);
                e.Graphics.FillEllipse(core, x + 8, y + 8, side - 16, side - 16);
                e.Graphics.DrawEllipse(ring, x + 5, y + 5, side - 10, side - 10);
                if (connected)
                {
                    PointF p1 = new PointF(x + side * .30F, y + side * .52F);
                    PointF p2 = new PointF(x + side * .45F, y + side * .66F);
                    PointF p3 = new PointF(x + side * .73F, y + side * .36F);
                    e.Graphics.DrawLines(check, new[] { p1, p2, p3 });
                }
                else
                {
                    using (Pen dash = new Pen(Color.FromArgb(220, c), 3F))
                        e.Graphics.DrawArc(dash, x + side * .29F, y + side * .29F, side * .42F, side * .42F, 205, 250);
                }
            }
        }
    }
}
