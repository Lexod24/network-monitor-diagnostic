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
    internal sealed class GlassTextBox : UserControl
    {
        private readonly TextBox input;
        private const int CornerRadius = 11;

        public GlassTextBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.FromArgb(255, 17, 19, 23);
            ForeColor = LiquidGlassTheme.Text;
            Height = 36;
            TabStop = false;
            AccessibleRole = AccessibleRole.Text;
            input = new TextBox
            {
                BorderStyle = BorderStyle.None,
                BackColor = BackColor,
                ForeColor = ForeColor,
                Font = Font,
                Location = new Point(12, 7),
                Width = Math.Max(20, Width - 24),
                Height = Math.Max(20, Height - 14),
                AutoSize = false
            };
            input.GotFocus += delegate { Invalidate(); };
            input.LostFocus += delegate { Invalidate(); };
            Controls.Add(input);
            LayoutInput();
        }

        public override string Text { get { return input == null ? base.Text : input.Text; } set { if (input == null) base.Text = value; else input.Text = value; } }
        public bool UseSystemPasswordChar { get { return input.UseSystemPasswordChar; } set { input.UseSystemPasswordChar = value; } }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            SoftSurfacePanel parent = Parent as SoftSurfacePanel;
            if (parent != null) parent.PaintBackgroundForChild(e.Graphics, this);
            else base.OnPaintBackground(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            using (GraphicsPath path = RoundedPath(bounds, CornerRadius))
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds, LiquidGlassTheme.GlassTop, BackColor, 90F))
            using (Pen edge = new Pen(input.Focused ? Color.FromArgb(220, LiquidGlassTheme.Sapphire.R, LiquidGlassTheme.Sapphire.G, LiquidGlassTheme.Sapphire.B) : LiquidGlassTheme.Stroke, input.Focused ? 1.5F : 1F))
            using (Pen sheen = new Pen(Color.FromArgb(30, 255, 255, 255)))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(edge, path);
                e.Graphics.DrawLine(sheen, bounds.Left + CornerRadius, bounds.Top + 1, bounds.Right - CornerRadius, bounds.Top + 1);
            }
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); LayoutInput(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (input != null) { input.Font = Font; LayoutInput(); } }
        protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e); if (input != null) input.ForeColor = ForeColor; }
        protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); if (input != null) input.BackColor = BackColor; }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); if (input != null) input.Enabled = Enabled; Invalidate(); }

        private void LayoutInput()
        {
            if (input == null) return;
            input.Bounds = new Rectangle(12, 6, Math.Max(20, ClientSize.Width - 24), Math.Max(20, ClientSize.Height - 12));
        }

        private static GraphicsPath RoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(rect.Width, rect.Height)));
            path.AddArc(rect.Left, rect.Top, d, d, 180, 90);
            path.AddArc(rect.Right - d, rect.Top, d, d, 270, 90);
            path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
