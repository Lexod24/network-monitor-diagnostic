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
    internal sealed class UpdateOfferForm : Form
    {
        private readonly Image logo = MainForm.LoadEmbeddedBrandLogo();
        private readonly Font headingFont = new Font("Segoe UI Semibold", 19F);
        private readonly Font bodyFont = new Font("Segoe UI", 10.5F);

        internal UpdateOfferForm(AppLanguage language, Version version)
        {
            AutoScaleDimensions = new SizeF(96, 96);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = LiquidGlassTheme.WindowRaised;
            Text = Localization.Get(language, "UpdateAvailableTitle");
            ClientSize = new Size(484, 228);

            var brand = new PictureBox { Image = logo, SizeMode = PictureBoxSizeMode.Zoom, Bounds = new Rectangle(24, 22, 52, 52) };
            var product = new Label { Text = "Network & System Monitor", UseMnemonic = false, AutoSize = true, Location = new Point(90, 19), ForeColor = LiquidGlassTheme.SecondaryText };
            var heading = new Label { Text = Localization.Format(language, "UpdateOfferVersion", version), Font = headingFont, AutoSize = true, Location = new Point(86, 38), ForeColor = LiquidGlassTheme.Text };
            var body = new Label { Text = Localization.Get(language, "UpdateAvailablePrompt"), Font = bodyFont, UseMnemonic = false, ForeColor = LiquidGlassTheme.Text, MaximumSize = new Size(ClientSize.Width - 48, 0), AutoSize = true, Location = new Point(24, 96) };
            Controls.AddRange(new Control[] { brand, product, heading, body });
            int actionTop = body.Bottom + 24;
            var install = new GlassButton { Text = Localization.Get(language, "UpdateInstall"), DialogResult = DialogResult.Yes, BackColor = LiquidGlassTheme.Sapphire, ForeColor = LiquidGlassTheme.Window, CornerRadius = 11 };
            var later = new GlassButton { Text = Localization.Get(language, "UpdateLater"), DialogResult = DialogResult.No, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText, CornerRadius = 11 };
            int right = ClientSize.Width - 24;
            foreach (GlassButton button in new[] { install, later })
            {
                int width = Math.Max(106, TextRenderer.MeasureText(button.Text, button.Font).Width + 34);
                button.SetBounds(right - width, actionTop, width, 40);
                right = button.Left - 10;
                Controls.Add(button);
            }
            ClientSize = new Size(ClientSize.Width, install.Bottom + 22);
            AcceptButton = install;
            CancelButton = later;
            ActiveControl = later;
            MouseEventHandler drag = delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(this); };
            foreach (Control surface in new Control[] { this, product, heading, brand }) surface.MouseDown += drag;
            GlassWindowEffects.Attach(this, true);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { logo.Dispose(); headingFont.Dispose(); bodyFont.Dispose(); }
        }
    }
}
