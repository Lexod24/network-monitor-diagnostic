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
    internal sealed class AutoScrollWheelFilter : IMessageFilter
    {
        private const int WmMouseWheel = 0x020A;
        private readonly Dictionary<ScrollableControl, int> wheelRemainders = new Dictionary<ScrollableControl, int>();
        private readonly Dictionary<DataGridView, int> gridRemainders = new Dictionary<DataGridView, int>();

        public bool PreFilterMessage(ref Message message)
        {
            if (message.Msg != WmMouseWheel) return false;
            Point pointer = Control.MousePosition;
            Form active = Form.ActiveForm;
            DataGridView grid = active != null && active.Visible ? FindDataGridViewAt(active, pointer) : null;
            if (grid == null)
            {
                for (int i = Application.OpenForms.Count - 1; i >= 0 && grid == null; i--)
                {
                    Form form = Application.OpenForms[i];
                    if (form != active && form.Visible) grid = FindDataGridViewAt(form, pointer);
                }
            }

            // DataGridView owns a separate native scrollbar. Route wheel input to it
            // before the outer AutoScroll page gets a chance to consume the message.
            if (grid != null && grid.Rows.Count > grid.DisplayedRowCount(false))
            {
                int gridDelta = unchecked((short)((message.WParam.ToInt64() >> 16) & 0xffff));
                int wheelDelta = Math.Max(1, SystemInformation.MouseWheelScrollDelta);
                int remainder;
                gridRemainders.TryGetValue(grid, out remainder);
                int accumulated = gridDelta + remainder;
                int notches = accumulated / wheelDelta;
                gridRemainders[grid] = accumulated % wheelDelta;
                int gridLines = SystemInformation.MouseWheelScrollLines;
                if (gridLines <= 0) gridLines = 3;
                int current = Math.Max(0, grid.FirstDisplayedScrollingRowIndex);
                int visibleRows = Math.Max(1, grid.DisplayedRowCount(false));
                int maximum = Math.Max(0, grid.Rows.Count - visibleRows);
                int next = Math.Max(0, Math.Min(maximum, current - notches * gridLines));
                if (next != current)
                {
                    try { grid.FirstDisplayedScrollingRowIndex = next; return true; }
                    catch (InvalidOperationException) { return false; }
                }
            }

            int delta = unchecked((short)((message.WParam.ToInt64() >> 16) & 0xffff));
            if (delta == 0) return false;
            List<ScrollableControl> scrollables = new List<ScrollableControl>();
            if (active != null && active.Visible) FindScrollablesAt(active, pointer, scrollables);
            if (scrollables.Count == 0)
            {
                for (int i = Application.OpenForms.Count - 1; i >= 0 && scrollables.Count == 0; i--)
                {
                    Form form = Application.OpenForms[i];
                    if (form != active && form.Visible) FindScrollablesAt(form, pointer, scrollables);
                }
            }
            if (scrollables.Count == 0) return false;
            int lines = SystemInformation.MouseWheelScrollLines;
            if (lines == 0) return false;
            foreach (ScrollableControl scrollable in scrollables)
            {
                if (lines < 0) lines = Math.Max(1, scrollable.ClientSize.Height / 20);
                int remainder;
                wheelRemainders.TryGetValue(scrollable, out remainder);
                int currentY = Math.Max(0, -scrollable.AutoScrollPosition.Y);
                int maximumY = Math.Max(0, scrollable.DisplayRectangle.Height - scrollable.ClientSize.Height);
                int nextY = CalculateNextVerticalOffset(currentY, maximumY, delta, lines,
                    Math.Max(1, SystemInformation.MouseWheelScrollDelta), ref remainder);
                wheelRemainders[scrollable] = remainder;
                if (nextY == currentY) continue;
                int currentX = Math.Max(0, -scrollable.AutoScrollPosition.X);
                scrollable.AutoScrollPosition = new Point(currentX, nextY);
                return true;
            }
            return false;
        }

        internal static int CalculateNextVerticalOffset(int current, int maximum, int delta, int lines, int wheelDelta, ref int remainder)
        {
            if (delta == 0 || lines <= 0) return Math.Max(0, Math.Min(Math.Max(0, maximum), current));
            wheelDelta = Math.Max(1, wheelDelta);
            long scaledDelta = (long)delta * lines * 20 + remainder;
            int pixelDelta = (int)(scaledDelta / wheelDelta);
            remainder = (int)(scaledDelta % wheelDelta);
            return Math.Max(0, Math.Min(Math.Max(0, maximum), current - pixelDelta));
        }

        private static void FindScrollablesAt(Control control, Point pointer, List<ScrollableControl> results)
        {
            if (control == null || control.IsDisposed || !control.Visible ||
                !control.RectangleToScreen(control.ClientRectangle).Contains(pointer)) return;

            ScrollableControl candidate = control as ScrollableControl;
            if (candidate != null && (!candidate.AutoScroll ||
                (!candidate.VerticalScroll.Visible && candidate.DisplayRectangle.Height <= candidate.ClientSize.Height))) candidate = null;
            foreach (Control child in control.Controls)
                FindScrollablesAt(child, pointer, results);
            if (candidate != null) results.Add(candidate);
        }

        private static DataGridView FindDataGridViewAt(Control control, Point pointer)
        {
            if (control == null || control.IsDisposed || !control.Visible ||
                !control.RectangleToScreen(control.ClientRectangle).Contains(pointer)) return null;
            DataGridView candidate = control as DataGridView;
            foreach (Control child in control.Controls)
            {
                DataGridView nested = FindDataGridViewAt(child, pointer);
                if (nested != null) candidate = nested;
            }
            return candidate;
        }
    }
}
