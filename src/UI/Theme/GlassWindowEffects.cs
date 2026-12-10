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
    internal static class GlassWindowEffects
    {
        private const int DwmwaUseImmersiveDarkMode = 20;
        private const int DwmwaWindowCornerPreference = 33;
        private const int DwmwaSystemBackdropType = 38;
        private const int DwmwcpRound = 2;
        private const int DwmsbtMainWindow = 2;
        private const int DwmsbtTransientWindow = 3;

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { public int Left; public int Top; public int Right; public int Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct ComboBoxInfo
        {
            public int Size;
            public NativeRect ItemRect;
            public NativeRect ButtonRect;
            public uint ButtonState;
            public IntPtr ComboHandle;
            public IntPtr ItemHandle;
            public IntPtr ListHandle;
        }

        [DllImport("dwmapi.dll", PreserveSig = true)]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int valueSize);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SetWindowTheme(IntPtr hwnd, string appName, string idList);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetComboBoxInfo(IntPtr hwndCombo, ref ComboBoxInfo info);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int width, int height, uint flags);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);

        [DllImport("gdi32.dll", SetLastError = true)]
        private static extern bool DeleteObject(IntPtr handle);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool ReleaseCapture();

        [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern IntPtr SendMessage(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam);

        private const int WmNcLButtonDown = 0x00A1;
        private static readonly IntPtr HtCaption = new IntPtr(2);

        internal static void Attach(Form form, bool transient)
        {
            if (transient)
            {
                form.SizeChanged += delegate { ApplyRoundedFormRegion(form, 18); };
                form.Shown += delegate { ApplyRoundedFormRegion(form, 18); };
            }
            form.Shown += delegate { Apply(form.Handle, transient); };
        }

        internal static void BeginWindowDrag(Form form)
        {
            if (form == null || !form.IsHandleCreated) return;
            ReleaseCapture();
            SendMessage(form.Handle, WmNcLButtonDown, HtCaption, IntPtr.Zero);
        }

        private static void ApplyRoundedFormRegion(Form form, int radius)
        {
            if (form == null || form.ClientSize.Width < 2 || form.ClientSize.Height < 2) return;
            try
            {
                Rectangle bounds = new Rectangle(0, 0, form.ClientSize.Width, form.ClientSize.Height);
                using (GraphicsPath path = RoundedPath(bounds, radius))
                {
                    Region old = form.Region;
                    form.Region = new Region(path);
                    if (old != null) old.Dispose();
                }
            }
            catch { /* Native window corners remain a fallback on Windows versions that reject a custom region. */ }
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

        private static void Apply(IntPtr handle, bool transient)
        {
            try
            {
                int dark = 1;
                int corners = DwmwcpRound;
                int backdrop = transient ? DwmsbtTransientWindow : DwmsbtMainWindow;
                DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref dark, sizeof(int));
                DwmSetWindowAttribute(handle, DwmwaWindowCornerPreference, ref corners, sizeof(int));
                DwmSetWindowAttribute(handle, DwmwaSystemBackdropType, ref backdrop, sizeof(int));
            }
            catch { /* DWM materials are optional; the painted glass theme remains available. */ }
        }

        internal static Rectangle FitComboPopup(Rectangle anchor, Rectangle viewport, int desiredHeight)
        {
            anchor = Rectangle.Intersect(anchor, viewport);
            if (anchor.Width < 1 || anchor.Height < 1 || desiredHeight < 1) return Rectangle.Empty;
            int below = viewport.Bottom - anchor.Bottom;
            int above = anchor.Top - viewport.Top;
            bool openBelow = below >= desiredHeight || below >= above;
            int height = Math.Min(desiredHeight, openBelow ? below : above);
            if (height < 1) return Rectangle.Empty;
            return new Rectangle(anchor.Left, openBelow ? anchor.Bottom : anchor.Top - height, anchor.Width, height);
        }

        internal static void ApplyRoundedComboPopup(IntPtr comboHandle, Rectangle anchor, Rectangle viewport)
        {
            try
            {
                ComboBoxInfo info = new ComboBoxInfo();
                info.Size = Marshal.SizeOf(typeof(ComboBoxInfo));
                if (!GetComboBoxInfo(comboHandle, ref info) || info.ListHandle == IntPtr.Zero) return;
                int corners = DwmwcpRound;
                DwmSetWindowAttribute(info.ListHandle, DwmwaWindowCornerPreference, ref corners, sizeof(int));
                NativeRect rect;
                if (!GetWindowRect(info.ListHandle, out rect)) return;
                Rectangle actual = Rectangle.FromLTRB(rect.Left, rect.Top, rect.Right, rect.Bottom);
                Rectangle bounded = FitComboPopup(anchor, viewport, actual.Height);
                const uint DoNotActivateOrReorder = 0x0010 | 0x0004 | 0x0200;
                if (!bounded.IsEmpty && bounded != actual &&
                    SetWindowPos(info.ListHandle, IntPtr.Zero, bounded.X, bounded.Y, bounded.Width, bounded.Height, DoNotActivateOrReorder))
                    actual = bounded;
                int width = Math.Max(1, actual.Width);
                int height = Math.Max(1, actual.Height);
                IntPtr region = CreateRoundRectRgn(0, 0, width + 1, height + 1, 20, 20);
                if (region == IntPtr.Zero) return;
                if (SetWindowRgn(info.ListHandle, region, true) == 0) DeleteObject(region);
            }
            catch { /* Rounded popup corners are cosmetic; keep the native list usable on older Windows. */ }
        }

        internal static void ApplyDarkScrollbars(Control root)
        {
            if (root == null) return;
            ScrollableControl scrollable = root as ScrollableControl;
            if (scrollable != null && scrollable.AutoScroll)
            {
                try { SetWindowTheme(scrollable.Handle, "DarkMode_Explorer", null); }
                catch { /* The painted interface remains usable if Windows ignores dark scrollbar themes. */ }
            }
            TextBox textBox = root as TextBox;
            if (textBox != null && textBox.Multiline && textBox.ScrollBars != ScrollBars.None)
            {
                try { SetWindowTheme(textBox.Handle, "DarkMode_Explorer", null); }
                catch { /* Older Windows versions keep the native scrollbar if the theme is unavailable. */ }
            }
            DataGridView grid = root as DataGridView;
            if (grid != null && grid.ScrollBars != ScrollBars.None)
            {
                try { SetWindowTheme(grid.Handle, "DarkMode_Explorer", null); }
                catch { /* Keep the native grid scrollbar if this Windows version ignores dark theming. */ }
            }
            foreach (Control child in root.Controls) ApplyDarkScrollbars(child);
        }
    }
}
