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
    internal static class LiquidGlassTheme
    {
        internal static readonly Color Window = Color.FromArgb(7, 9, 15);
        internal static readonly Color WindowRaised = Color.FromArgb(255, 11, 15, 23);
        internal static readonly Color GlassTop = Color.FromArgb(255, 32, 46, 65);
        internal static readonly Color GlassBottom = Color.FromArgb(255, 11, 16, 25);
        internal static readonly Color GlassInset = Color.FromArgb(255, 17, 25, 39);
        internal static readonly Color Stroke = Color.FromArgb(116, 135, 165, 205);
        internal static readonly Color Highlight = Color.FromArgb(50, 165, 197, 255);
        internal static readonly Color Text = Color.FromArgb(248, 249, 250);
        internal static readonly Color SecondaryText = Color.FromArgb(197, 210, 230);
        internal static readonly Color MutedText = Color.FromArgb(139, 158, 188);
        internal static readonly Color Sapphire = Color.FromArgb(126, 163, 255);
        internal static readonly Color SapphireHover = Color.FromArgb(168, 197, 255);
        internal static readonly Color Good = Color.FromArgb(105, 235, 198);
        internal static readonly Color Warning = Color.FromArgb(255, 195, 112);
        internal static readonly Color Danger = Color.FromArgb(255, 139, 158);
        internal static readonly Color NavigationActive = Color.FromArgb(255, 20, 49, 51);
        internal static readonly Color NavigationInactive = Color.FromArgb(255, 12, 18, 29);
        internal static readonly Color ChartViolet = Color.FromArgb(195, 164, 255);
        internal static Color Opaque(Color color) { return Color.FromArgb(255, color.R, color.G, color.B); }

        internal static void ApplyTree(Control root, GlassButton primaryButton)
        {
            foreach (Control control in root.Controls)
            {
                if (control is Label)
                {
                    control.ForeColor = control.Font.Size <= 9.5F ? MutedText : Text;
                    control.BackColor = Color.Transparent;
                }
                else if (control is GlassButton)
                {
                    GlassButton button = (GlassButton)control;
                    if (Object.ReferenceEquals(button, primaryButton))
                    {
                        button.BackColor = Sapphire;
                        button.ForeColor = Color.FromArgb(9, 15, 24);
                    }
                    else
                    {
                        button.BackColor = GlassInset;
                        button.ForeColor = Text;
                    }
                }
                else if (control is ComboBox || control is TextBox || control is NumericUpDown)
                {
                    control.BackColor = Color.FromArgb(255, 11, 15, 23);
                    control.ForeColor = Text;
                }
                else if (control is DataGridView)
                {
                    DataGridView data = (DataGridView)control;
                    data.BackgroundColor = WindowRaised;
                    data.GridColor = Color.FromArgb(55, 74, 103);
                    data.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(255, 17, 26, 42);
                    data.ColumnHeadersDefaultCellStyle.ForeColor = SecondaryText;
                    data.DefaultCellStyle.BackColor = Color.FromArgb(255, 12, 18, 29);
                    data.DefaultCellStyle.ForeColor = Text;
                    data.DefaultCellStyle.SelectionBackColor = Color.FromArgb(255, 34, 52, 82);
                    data.DefaultCellStyle.SelectionForeColor = Text;
                    data.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(255, 15, 22, 35);
                    data.RowHeadersDefaultCellStyle.BackColor = WindowRaised;
                    data.RowHeadersDefaultCellStyle.ForeColor = MutedText;
                }
                else if (control is TableLayoutPanel)
                {
                    control.BackColor = Color.Transparent;
                }
                else if (String.Equals(control.Name, "AppBrandLogo", StringComparison.Ordinal))
                    control.BackColor = WindowRaised;
                else if (String.Equals(control.Name, "AppSidebarDivider", StringComparison.Ordinal))
                    control.BackColor = Stroke;
                else if (String.Equals(control.Name, "AppNavigationSidebar", StringComparison.Ordinal) || (control is Panel && control.Dock == DockStyle.Top) || control is FlowLayoutPanel)
                {
                    control.BackColor = WindowRaised;
                }
                else if (!(control is SoftSurfacePanel) && !(control is LiquidBackdropPanel))
                {
                    if (control.BackColor.A != 0) control.BackColor = Window;
                }
                ApplyTree(control, primaryButton);
            }
        }
    }
}
