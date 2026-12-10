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
    internal sealed class GlassButton : Control, IButtonControl
    {
        private bool hovering;
        private bool pressed;
        private bool isDefault;
        private DialogResult dialogResult;
        private int cornerRadius;
        internal bool TextLeftAligned;

        internal int CornerRadius
        {
            get { return cornerRadius; }
            set { cornerRadius = Math.Max(0, value); UpdateRoundedRegion(); Invalidate(); }
        }

        public DialogResult DialogResult { get { return dialogResult; } set { dialogResult = value; } }

        public GlassButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable | ControlStyles.UserMouse | ControlStyles.SupportsTransparentBackColor, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
            Font = new Font("Segoe UI", 9F);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hovering = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hovering = false; pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left && Enabled) { pressed = true; Focus(); Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { bool click = pressed && e.Button == MouseButtons.Left && ClientRectangle.Contains(e.Location); pressed = false; Invalidate(); base.OnMouseUp(e); if (click) PerformClick(); }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnBackColorChanged(EventArgs e) { Invalidate(); base.OnBackColorChanged(e); }
        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); UpdateRoundedRegion(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter)) { pressed = true; Invalidate(); e.Handled = true; e.SuppressKeyPress = true; }
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            bool click = pressed && Enabled && (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter);
            pressed = false;
            Invalidate();
            base.OnKeyUp(e);
            if (click) PerformClick();
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            Form form = FindForm();
            if (form != null && DialogResult != DialogResult.None) form.DialogResult = DialogResult;
        }

        public void NotifyDefault(bool value) { isDefault = value; Invalidate(); }
        public void PerformClick() { if (Enabled && CanSelect) { Focus(); OnClick(EventArgs.Empty); } }

        private void UpdateRoundedRegion()
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            int radius = cornerRadius > 0 ? cornerRadius : Math.Max(8, ClientSize.Height / 2);
            using (GraphicsPath path = RoundedPath(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), radius))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            SoftSurfacePanel glassParent = Parent as SoftSurfacePanel;
            if (glassParent != null)
            {
                glassParent.PaintBackgroundForChild(e.Graphics, this);
                return;
            }

            Control ancestor = Parent;
            while (ancestor != null && ancestor.BackColor.A == 0) ancestor = ancestor.Parent;
            Color surface = ancestor == null ? LiquidGlassTheme.Window : ancestor.BackColor;
            using (SolidBrush brush = new SolidBrush(surface)) e.Graphics.FillRectangle(brush, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(1, 1, ClientSize.Width - 3, ClientSize.Height - 3);
            int radius = cornerRadius > 0 ? Math.Min(cornerRadius, bounds.Height / 2) : Math.Min(15, Math.Max(8, bounds.Height / 2));
            Color buttonAccent = BackColor == LiquidGlassTheme.NavigationActive ? LiquidGlassTheme.Good : LiquidGlassTheme.Sapphire;
            using (GraphicsPath path = RoundedPath(bounds, radius))
            using (LinearGradientBrush fill = new LinearGradientBrush(bounds,
                Enabled ? (pressed ? Darken(BackColor, 12) : (hovering ? Lighten(BackColor, 12) : Lighten(BackColor, 4))) : Color.FromArgb(255, 28, 39, 57),
                Enabled ? (hovering && !pressed ? BackColor : Darken(BackColor, 8)) : Color.FromArgb(255, 14, 21, 34), 90F))
            using (Pen glow = new Pen(Color.FromArgb(48, buttonAccent.R, buttonAccent.G, buttonAccent.B), 7F))
            using (Pen edge = new Pen(Enabled ? (BackColor == LiquidGlassTheme.Sapphire || BackColor == LiquidGlassTheme.SapphireHover ? Color.FromArgb(190, 198, 216, 255) : (BackColor == LiquidGlassTheme.NavigationActive ? Color.FromArgb(175, LiquidGlassTheme.Good.R, LiquidGlassTheme.Good.G, LiquidGlassTheme.Good.B) : LiquidGlassTheme.Stroke)) : Color.FromArgb(50, 160, 170, 185), isDefault ? 1.5F : 1F))
            using (Pen sheen = new Pen(Color.FromArgb(34, 255, 255, 255)))
            {
                e.Graphics.FillPath(fill, path);
                if (Enabled && (BackColor == LiquidGlassTheme.Sapphire || BackColor == LiquidGlassTheme.NavigationActive)) e.Graphics.DrawPath(glow, path);
                e.Graphics.DrawPath(edge, path);
                e.Graphics.DrawLine(sheen, bounds.Left + radius, bounds.Top + 1, bounds.Right - radius, bounds.Top + 1);
            }
            Color textColor = Enabled ? ForeColor : LiquidGlassTheme.MutedText;
            TextFormatFlags alignment = TextLeftAligned ? TextFormatFlags.Left : TextFormatFlags.HorizontalCenter;
            Rectangle textBounds = TextLeftAligned ? new Rectangle(bounds.Left + 20, bounds.Top, Math.Max(0, bounds.Width - 28), bounds.Height) : bounds;
            TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, textColor,
                alignment | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
            if (Focused || isDefault)
            {
                Rectangle focusBounds = Rectangle.Inflate(bounds, -2, -2);
                using (GraphicsPath focusPath = RoundedPath(focusBounds, Math.Max(7, focusBounds.Height / 2)))
                using (Pen focusRing = new Pen(Color.FromArgb(210, LiquidGlassTheme.Sapphire.R, LiquidGlassTheme.Sapphire.G, LiquidGlassTheme.Sapphire.B), 1.4F))
                    e.Graphics.DrawPath(focusRing, focusPath);
            }
        }

        private static Color Lighten(Color color, int amount)
        {
            return Color.FromArgb(color.A, Math.Min(255, color.R + amount), Math.Min(255, color.G + amount), Math.Min(255, color.B + amount));
        }

        private static Color Darken(Color color, int amount)
        {
            return Color.FromArgb(color.A, Math.Max(0, color.R - amount), Math.Max(0, color.G - amount), Math.Max(0, color.B - amount));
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
