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
    internal sealed class ResponsiveFontScaleController : IDisposable
    {
        private readonly Form form;
        private readonly Size referenceClientSize;
        private readonly Dictionary<Control, Font> referenceFonts = new Dictionary<Control, Font>();
        private readonly Dictionary<Control, Font> appliedFonts = new Dictionary<Control, Font>();
        private readonly System.Windows.Forms.Timer resizeDebounce;
        private bool disposed;

        internal ResponsiveFontScaleController(Form form)
        {
            if (form == null) throw new ArgumentNullException("form");
            this.form = form;
            referenceClientSize = form.ClientSize;
            CaptureFonts(form);
            resizeDebounce = new System.Windows.Forms.Timer { Interval = 140 };
            resizeDebounce.Tick += delegate { resizeDebounce.Stop(); ApplyScale(); };
            form.Resize += FormResized;
        }

        private void CaptureFonts(Control parent)
        {
            foreach (Control control in parent.Controls)
            {
                referenceFonts[control] = control.Font;
                CaptureFonts(control);
            }
        }

        private void FormResized(object sender, EventArgs e)
        {
            if (disposed || form.IsDisposed) return;
            resizeDebounce.Stop();
            resizeDebounce.Start();
        }

        private void ApplyScale()
        {
            if (disposed || form.IsDisposed || referenceClientSize.Width < 1 || referenceClientSize.Height < 1) return;
            double widthRatio = (double)form.ClientSize.Width / referenceClientSize.Width;
            double heightRatio = (double)form.ClientSize.Height / referenceClientSize.Height;
            float scale = (float)Math.Sqrt(Math.Max(0.01, widthRatio * heightRatio));
            scale = Math.Max(0.85F, Math.Min(1.12F, scale));

            foreach (KeyValuePair<Control, Font> entry in referenceFonts)
            {
                Control control = entry.Key;
                if (control.IsDisposed || entry.Value == null) continue;
                float size = Math.Max(7.5F, Math.Min(24F, entry.Value.Size * scale));
                Font current;
                if (appliedFonts.TryGetValue(control, out current) && Math.Abs(current.Size - size) < 0.05F) continue;
                Font scaled = new Font(entry.Value.FontFamily, size, entry.Value.Style, entry.Value.Unit, entry.Value.GdiCharSet, entry.Value.GdiVerticalFont);
                control.Font = scaled;
                if (appliedFonts.TryGetValue(control, out current)) current.Dispose();
                appliedFonts[control] = scaled;
            }
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            form.Resize -= FormResized;
            resizeDebounce.Stop();
            resizeDebounce.Dispose();
            foreach (KeyValuePair<Control, Font> entry in appliedFonts)
            {
                if (!entry.Key.IsDisposed && referenceFonts.ContainsKey(entry.Key)) entry.Key.Font = referenceFonts[entry.Key];
                entry.Value.Dispose();
            }
            appliedFonts.Clear();
            referenceFonts.Clear();
        }
    }
}
