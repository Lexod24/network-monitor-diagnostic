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
    internal sealed class GlassComboBox : UserControl
    {
        private readonly ComboBox combo;
        private const int CornerRadius = 10;

        public GlassComboBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.Selectable, true);
            TabStop = true;
            AccessibleRole = AccessibleRole.ComboBox;
            AccessibleName = "Language";
            BackColor = Color.FromArgb(255, 17, 19, 23);
            ForeColor = LiquidGlassTheme.Text;
            combo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawFixed, FlatStyle = FlatStyle.Flat, IntegralHeight = false, ItemHeight = 22, BackColor = BackColor, ForeColor = ForeColor };
            combo.DrawItem += DrawGlassItem;
            combo.Visible = false;
            combo.DropDown += delegate
            {
                combo.Region = null;
                try
                {
                    BeginInvoke(new MethodInvoker(delegate
                    {
                        if (IsDisposed || Disposing || !combo.IsHandleCreated || !combo.DroppedDown) return;
                        Rectangle anchor, viewport;
                        if (TryGetPopupViewport(out anchor, out viewport))
                            GlassWindowEffects.ApplyRoundedComboPopup(combo.Handle, anchor, viewport);
                        else combo.DroppedDown = false;
                    }));
                }
                catch (InvalidOperationException) { }
            };
            combo.DropDownClosed += delegate
            {
                if (Disposing || IsDisposed) return;
                Form owner = FindForm();
                bool keepFocusInApp = owner != null && owner.ContainsFocus;
                combo.Visible = false;
                if (keepFocusInApp) Focus();
                Invalidate();
            };
            combo.SelectedIndexChanged += delegate { Invalidate(); };
            Controls.Add(combo);
            LayoutChildren();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            Control ancestor = Parent;
            while (ancestor != null && ancestor.BackColor.A == 0) ancestor = ancestor.Parent;
            Color surface = ancestor == null ? LiquidGlassTheme.Window : ancestor.BackColor;
            using (SolidBrush brush = new SolidBrush(surface)) e.Graphics.FillRectangle(brush, ClientRectangle);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle bounds = new Rectangle(0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
            using (GraphicsPath path = RoundedPath(bounds, CornerRadius))
            using (SolidBrush fill = new SolidBrush(BackColor))
            using (Pen edge = new Pen(LiquidGlassTheme.Stroke))
            using (Pen sheen = new Pen(LiquidGlassTheme.Highlight))
            using (Pen divider = new Pen(Color.FromArgb(48, 221, 233, 249)))
            using (Pen chevron = new Pen(Enabled ? LiquidGlassTheme.SecondaryText : LiquidGlassTheme.MutedText, 1.6F))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(edge, path);
                e.Graphics.DrawLine(sheen, bounds.Left + CornerRadius, bounds.Top + 1, bounds.Right - CornerRadius, bounds.Top + 1);
                int arrowX = bounds.Right - 30;
                int centerY = bounds.Height / 2;
                e.Graphics.DrawLine(divider, arrowX, 6, arrowX, bounds.Bottom - 6);
                e.Graphics.DrawLine(chevron, arrowX + 11, centerY - 2, arrowX + 15, centerY + 2);
                e.Graphics.DrawLine(chevron, arrowX + 15, centerY + 2, arrowX + 19, centerY - 2);
            }
            string selectedText = combo.SelectedIndex >= 0 ? combo.GetItemText(combo.SelectedItem) : Text;
            Rectangle textBounds = new Rectangle(13, 1, Math.Max(1, ClientSize.Width - 49), ClientSize.Height - 2);
            TextRenderer.DrawText(e.Graphics, selectedText, Font, textBounds,
                Enabled ? ForeColor : LiquidGlassTheme.MutedText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            OpenDropDown();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter || e.KeyCode == Keys.Down)
            {
                OpenDropDown();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        protected override bool IsInputKey(Keys keyData)
        {
            if (keyData == Keys.Space || keyData == Keys.Enter || keyData == Keys.Down) return true;
            return base.IsInputKey(keyData);
        }

        private void OpenDropDown()
        {
            if (!Enabled || combo.Items.Count == 0 || combo.DroppedDown) return;
            Rectangle anchor, viewport;
            if (!TryGetPopupViewport(out anchor, out viewport)) return;
            const int ListBorderHeight = 4;
            int desiredHeight = Math.Min(combo.Items.Count, combo.MaxDropDownItems) * combo.ItemHeight + ListBorderHeight;
            Rectangle popup = GlassWindowEffects.FitComboPopup(anchor, viewport, desiredHeight);
            if (popup.Height < combo.ItemHeight + ListBorderHeight) return;
            Point left = PointToClient(anchor.Location);
            // Windows takes the larger of the native control width and DropDownWidth.
            combo.SetBounds(left.X, 0, anchor.Width, ClientSize.Height);
            combo.DropDownWidth = anchor.Width;
            int completeItems = (popup.Height - ListBorderHeight) / combo.ItemHeight;
            combo.DropDownHeight = completeItems * combo.ItemHeight + ListBorderHeight;
            combo.Visible = true;
            combo.BringToFront();
            combo.Focus();
            combo.DroppedDown = true;
        }

        private bool TryGetPopupViewport(out Rectangle anchor, out Rectangle viewport)
        {
            anchor = RectangleToScreen(ClientRectangle);
            Form owner = FindForm();
            if (owner == null || owner.IsDisposed || !owner.Visible)
            {
                viewport = Rectangle.Empty;
                return false;
            }
            viewport = Rectangle.Intersect(owner.RectangleToScreen(owner.ClientRectangle),
                Screen.FromRectangle(anchor).WorkingArea);
            anchor = Rectangle.Intersect(anchor, viewport);
            for (Control parent = Parent; parent != null && parent != owner && !anchor.IsEmpty; parent = parent.Parent)
                anchor = Rectangle.Intersect(anchor, parent.RectangleToScreen(parent.ClientRectangle));
            return anchor.Width >= 24 && anchor.Height >= 10;
        }

        private static void DrawGlassItem(object sender, DrawItemEventArgs e)
        {
            if (e.Bounds.Width < 1 || e.Bounds.Height < 1) return;
            ComboBox combo = (ComboBox)sender;
            bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
            Color fill = selected ? Color.FromArgb(255, 43, 51, 60) : Color.FromArgb(255, 19, 22, 26);
            using (SolidBrush brush = new SolidBrush(fill)) e.Graphics.FillRectangle(brush, e.Bounds);
            string label = e.Index >= 0 ? combo.GetItemText(combo.Items[e.Index]) : combo.Text;
            TextRenderer.DrawText(e.Graphics, label, combo.Font,
                Rectangle.Inflate(e.Bounds, -8, 0), LiquidGlassTheme.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            if ((e.State & DrawItemState.Focus) == DrawItemState.Focus) e.DrawFocusRectangle();
        }

        private void LayoutChildren()
        {
            if (combo == null) return;
            if (combo.IsHandleCreated && combo.DroppedDown) combo.DroppedDown = false;
            combo.Bounds = ClientRectangle;
            combo.Visible = false;
            UpdateRoundedRegion();
        }

        private static GraphicsPath RoundedPath(Rectangle rect, int radius)
        {
            GraphicsPath path = new GraphicsPath();
            int diameter = Math.Max(2, Math.Min(radius * 2, Math.Min(rect.Width, rect.Height)));
            path.AddArc(rect.Left, rect.Top, diameter, diameter, 180, 90);
            path.AddArc(rect.Right - diameter, rect.Top, diameter, diameter, 270, 90);
            path.AddArc(rect.Right - diameter, rect.Bottom - diameter, diameter, diameter, 0, 90);
            path.AddArc(rect.Left, rect.Bottom - diameter, diameter, diameter, 90, 90);
            path.CloseFigure();
            return path;
        }

        protected override void OnSizeChanged(EventArgs e) { base.OnSizeChanged(e); LayoutChildren(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (combo != null) combo.Font = Font; }
        protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e); if (combo != null) combo.ForeColor = ForeColor; }
        protected override void OnBackColorChanged(EventArgs e) { base.OnBackColorChanged(e); if (combo != null) combo.BackColor = BackColor; }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }

        private void UpdateRoundedRegion()
        {
            if (ClientSize.Width < 2 || ClientSize.Height < 2) return;
            using (GraphicsPath path = RoundedPath(new Rectangle(0, 0, ClientSize.Width, ClientSize.Height), CornerRadius))
            {
                Region old = Region;
                Region = new Region(path);
                if (old != null) old.Dispose();
            }
        }

        public ComboBox.ObjectCollection Items { get { return combo.Items; } }
        public int SelectedIndex { get { return combo.SelectedIndex; } set { combo.SelectedIndex = value; Invalidate(); } }
        public int MaxLength { get { return combo.MaxLength; } set { combo.MaxLength = value; } }
        public object SelectedItem { get { return combo.SelectedItem; } }
        public ComboBoxStyle DropDownStyle { get { return combo.DropDownStyle; } set { combo.DropDownStyle = value; } }
        public FlatStyle FlatStyle { get { return combo.FlatStyle; } set { combo.FlatStyle = value; } }
        public bool IntegralHeight { get { return combo.IntegralHeight; } set { combo.IntegralHeight = value; } }
        public int ItemHeight { get { return combo.ItemHeight; } set { combo.ItemHeight = value; } }
        public event EventHandler SelectedIndexChanged { add { combo.SelectedIndexChanged += value; } remove { combo.SelectedIndexChanged -= value; } }

        public override string Text { get { return combo == null || combo.SelectedIndex < 0 ? base.Text : combo.GetItemText(combo.SelectedItem); } set { if (combo == null) base.Text = value; else { combo.Text = value; Invalidate(); } } }
    }
}
