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
    internal sealed class UpdateProgressStrip : Panel
    {
        private readonly Label heading = new Label();
        private readonly Label detail = new Label();
        private readonly PearlProgressTrack progress = new PearlProgressTrack();
        private readonly Font headingFont = new Font("Segoe UI Semibold", 10.5F, FontStyle.Bold);
        private readonly Font detailFont = new Font("Segoe UI", 9.5F);
        private bool arranging;

        internal UpdateProgressStrip()
        {
            Name = "UpdateProgressStrip";
            Dock = DockStyle.Bottom;
            BackColor = LiquidGlassTheme.WindowRaised;
            heading.Font = headingFont;
            heading.ForeColor = LiquidGlassTheme.Text;
            detail.Font = detailFont;
            detail.ForeColor = LiquidGlassTheme.SecondaryText;
            foreach (Label label in new[] { heading, detail })
            {
                label.UseMnemonic = false;
                label.AutoEllipsis = false;
                label.FontChanged += delegate { ArrangeContents(); };
                Controls.Add(label);
            }
            Controls.Add(progress);
            Visible = false;
            ClientSizeChanged += delegate { ArrangeContents(); };
        }

        internal void Render(AppLanguage language, UpdateProgressStage stage, Version version)
        {
            if (stage == UpdateProgressStage.Hidden || version == null)
            {
                Visible = false;
                return;
            }
            heading.Text = Localization.Format(language, "UpdateProgressTitle", version.ToString());
            detail.Text = Localization.Get(language, stage == UpdateProgressStage.Downloading ? "UpdateDownloading" :
                stage == UpdateProgressStage.Verifying ? "UpdateVerifying" : "UpdateRestarting");
            progress.AccessibleName = detail.Text;
            ArrangeContents();
            Visible = true;
        }

        private void ArrangeContents()
        {
            if (arranging || ClientSize.Width <= 26) return;
            arranging = true;
            try
            {
                int inset = ClientSize.Width < 360 ? 12 : 26;
                int width = ClientSize.Width - inset * 2;
                int top = 9;
                foreach (Label label in new[] { heading, detail })
                {
                    int height = label.GetPreferredSize(new Size(width, 0)).Height + 2;
                    label.SetBounds(inset, top, width, height);
                    top = label.Bottom + 3;
                }
                progress.SetBounds(inset, top + 2, width, 11);
                Height = progress.Bottom + 9;
            }
            finally { arranging = false; }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing)
            {
                headingFont.Dispose();
                detailFont.Dispose();
            }
        }
    }
}
