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
    internal static class WorkspacePageTransition
    {
        internal static Control Activate(Control activePage, Control page, Panel host, Control header, bool showHeader)
        {
            if (page == null || page.IsDisposed || host == null || host.IsDisposed || header == null || header.IsDisposed)
                return activePage;
            if (activePage == page && page.Visible && header.Visible == showHeader) return activePage;

            Control layoutParent = header.Parent;
            if (layoutParent != null) layoutParent.SuspendLayout();
            host.SuspendLayout();
            try
            {
                header.Visible = showHeader;
                if (activePage != null && !activePage.IsDisposed) activePage.Visible = false;
                page.Visible = true;
                page.BringToFront();
            }
            finally
            {
                // The workspace must first resize the fill-docked host after its
                // header changes. Then lay out that host once so its fill-docked
                // page receives the host's final bounds. Skipping this nested
                // pass leaves every page at WinForms' initial 200x100 size.
                host.ResumeLayout(layoutParent == null);
                if (layoutParent != null)
                {
                    layoutParent.ResumeLayout(true);
                    host.PerformLayout();
                }
            }
            return page;
        }
    }
}
