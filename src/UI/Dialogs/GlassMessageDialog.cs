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
    internal static class GlassMessageDialog
    {
        private static AppLanguage language = AppLanguage.English;

        internal static void SetLanguage(AppLanguage value) { language = value; }

        internal static DialogResult Show(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            return Show(null, text, caption, buttons, icon);
        }

        internal static DialogResult Show(IWin32Window owner, string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            using (GlassMessageForm dialog = new GlassMessageForm(text, caption, buttons, icon, language))
                return owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
        }

        private sealed class GlassMessageForm : Form
        {
            private readonly AppLanguage language;
            private readonly DialogResult closeResult;
            private readonly Font messageFont = new Font("Segoe UI", 10.5F);

            internal GlassMessageForm(string message, string caption, MessageBoxButtons buttons, MessageBoxIcon icon, AppLanguage selectedLanguage)
            {
                language = selectedLanguage;
                string safeCaption = String.IsNullOrWhiteSpace(caption) ? Localization.Get(language, "AppTitle") : caption;
                string safeMessage = message ?? String.Empty;
                Text = safeCaption;
                StartPosition = FormStartPosition.CenterParent;
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                ShowIcon = false;
                ControlBox = false;
                MinimizeBox = false;
                MaximizeBox = false;
                BackColor = LiquidGlassTheme.Window;
                ForeColor = LiquidGlassTheme.Text;
                Font = new Font("Segoe UI", 9F);

                DialogResult safeClose = SafeCloseResult(buttons);
                closeResult = safeClose;
                Size working = GetWorkingAreaSize(Owner);
                int width = Math.Min(580, Math.Max(420, working.Width - 48));
                int messageWidth = width - 104;
                Size measured = TextRenderer.MeasureText(safeMessage, messageFont, new Size(messageWidth, Int32.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                int messageHeight = Math.Max(34, measured.Height + 2);
                int desiredHeight = 44 + Math.Max(88, messageHeight + 38) + 72;
                int height = Math.Min(desiredHeight, Math.Max(220, working.Height - 48));
                ClientSize = new Size(width, height);
                BuildContents(safeCaption, safeMessage, messageFont, messageWidth, messageHeight, buttons, icon, safeClose);

                FormClosing += delegate { if (DialogResult == DialogResult.None) DialogResult = closeResult; };
                GlassWindowEffects.Attach(this, true);
            }

            protected override void Dispose(bool disposing)
            {
                base.Dispose(disposing);
                if (disposing) messageFont.Dispose();
            }

            private void BuildContents(string caption, string message, Font messageFont, int messageWidth, int messageHeight, MessageBoxButtons buttons, MessageBoxIcon icon, DialogResult safeClose)
            {
                TableLayoutPanel shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty };
                shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 44F));
                shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 72F));

                Panel titleBar = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Padding = new Padding(18, 0, 8, 0), Margin = Padding.Empty };
                Label title = new Label { Text = caption, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = new Font("Segoe UI Semibold", 11F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, BackColor = LiquidGlassTheme.WindowRaised, AutoEllipsis = true };
                GlassButton close = new GlassButton { Text = "×", Size = new Size(34, 30), Dock = DockStyle.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI", 15F), Cursor = Cursors.Hand, AccessibleName = Localization.Pair(language, "Close", "Închide") };
                close.Click += delegate { DialogResult = safeClose; Close(); };
                titleBar.Controls.Add(title);
                titleBar.Controls.Add(close);
                titleBar.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(this); };
                title.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(this); };
                shell.Controls.Add(titleBar, 0, 0);

                Panel body = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.Window, AutoScroll = true, Margin = Padding.Empty };
                Label glyph = new Label { Text = IconGlyph(icon), Location = new Point(22, 20), Size = new Size(38, 38), TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI Semibold", 19F, FontStyle.Bold), ForeColor = IconColor(icon), BackColor = LiquidGlassTheme.Window, AccessibleName = IconName(icon, language) };
                Label text = new Label { Text = message, Location = new Point(74, 22), Size = new Size(messageWidth, messageHeight), Font = messageFont, ForeColor = LiquidGlassTheme.Text, BackColor = LiquidGlassTheme.Window, UseMnemonic = false, AutoEllipsis = false, AccessibleRole = AccessibleRole.StaticText };
                body.Controls.Add(glyph);
                body.Controls.Add(text);
                shell.Controls.Add(body, 0, 1);

                Panel footer = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 18, 14), BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
                FlowLayoutPanel actions = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, FlowDirection = FlowDirection.RightToLeft, BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
                List<GlassButton> created = CreateButtons(buttons, language);
                foreach (GlassButton button in created)
                {
                    button.Margin = new Padding(7, 0, 0, 0);
                    actions.Controls.Add(button);
                    if (button.DialogResult == PrimaryResult(buttons)) AcceptButton = button;
                    if (button.DialogResult == safeClose) CancelButton = button;
                }
                footer.Controls.Add(actions);
                shell.Controls.Add(footer, 0, 2);
                Controls.Add(shell);
            }

            private static List<GlassButton> CreateButtons(MessageBoxButtons buttons, AppLanguage language)
            {
                List<GlassButton> result = new List<GlassButton>();
                DialogResult[] values;
                switch (buttons)
                {
                    case MessageBoxButtons.OKCancel: values = new[] { DialogResult.OK, DialogResult.Cancel }; break;
                    case MessageBoxButtons.YesNo: values = new[] { DialogResult.Yes, DialogResult.No }; break;
                    case MessageBoxButtons.YesNoCancel: values = new[] { DialogResult.Yes, DialogResult.No, DialogResult.Cancel }; break;
                    case MessageBoxButtons.RetryCancel: values = new[] { DialogResult.Retry, DialogResult.Cancel }; break;
                    case MessageBoxButtons.AbortRetryIgnore: values = new[] { DialogResult.Abort, DialogResult.Retry, DialogResult.Ignore }; break;
                    default: values = new[] { DialogResult.OK }; break;
                }
                DialogResult primary = PrimaryResult(buttons);
                foreach (DialogResult value in values)
                {
                    bool isPrimary = value == primary;
                    GlassButton button = new GlassButton
                    {
                        Name = "message" + value + "Button",
                        Text = ButtonText(value, language),
                        Size = new Size(value == DialogResult.Cancel ? 108 : 96, 38),
                        DialogResult = value,
                        BackColor = isPrimary ? LiquidGlassTheme.Sapphire : LiquidGlassTheme.GlassInset,
                        ForeColor = isPrimary ? Color.FromArgb(9, 15, 24) : LiquidGlassTheme.Text,
                        Font = new Font("Segoe UI Semibold", 9F, isPrimary ? FontStyle.Bold : FontStyle.Regular),
                        Cursor = Cursors.Hand,
                        AccessibleName = ButtonText(value, language)
                    };
                    result.Add(button);
                }
                return result;
            }

            private static DialogResult PrimaryResult(MessageBoxButtons buttons)
            {
                switch (buttons)
                {
                    case MessageBoxButtons.YesNo:
                    case MessageBoxButtons.YesNoCancel: return DialogResult.Yes;
                    case MessageBoxButtons.RetryCancel: return DialogResult.Retry;
                    case MessageBoxButtons.AbortRetryIgnore: return DialogResult.Retry;
                    default: return DialogResult.OK;
                }
            }

            private static DialogResult SafeCloseResult(MessageBoxButtons buttons)
            {
                switch (buttons)
                {
                    case MessageBoxButtons.YesNo: return DialogResult.No;
                    case MessageBoxButtons.YesNoCancel:
                    case MessageBoxButtons.OKCancel:
                    case MessageBoxButtons.RetryCancel: return DialogResult.Cancel;
                    case MessageBoxButtons.AbortRetryIgnore: return DialogResult.Abort;
                    default: return DialogResult.OK;
                }
            }

            private static string ButtonText(DialogResult result, AppLanguage language)
            {
                bool ro = language == AppLanguage.Romanian;
                switch (result)
                {
                    case DialogResult.Yes: return Localization.Pair(language, "Yes", "Da");
                    case DialogResult.No: return Localization.Pair(language, "No", "Nu");
                    case DialogResult.Cancel: return Localization.Get(language, "Cancel");
                    case DialogResult.Retry: return Localization.Pair(language, "Retry", "Reîncearcă");
                    case DialogResult.Abort: return Localization.Pair(language, "Abort", "Abandonează");
                    case DialogResult.Ignore: return Localization.Pair(language, "Ignore", "Ignoră");
                    default: return ro ? "OK" : "OK";
                }
            }

            private static string IconGlyph(MessageBoxIcon icon)
            {
                if (icon == MessageBoxIcon.Warning || icon == MessageBoxIcon.Exclamation) return "!";
                if (icon == MessageBoxIcon.Error || icon == MessageBoxIcon.Hand || icon == MessageBoxIcon.Stop) return "×";
                if (icon == MessageBoxIcon.Question) return "?";
                return "i";
            }

            private static Color IconColor(MessageBoxIcon icon)
            {
                if (icon == MessageBoxIcon.Warning || icon == MessageBoxIcon.Exclamation) return LiquidGlassTheme.Warning;
                if (icon == MessageBoxIcon.Error || icon == MessageBoxIcon.Hand || icon == MessageBoxIcon.Stop) return LiquidGlassTheme.Danger;
                if (icon == MessageBoxIcon.Question) return LiquidGlassTheme.Sapphire;
                return LiquidGlassTheme.Good;
            }

            private static string IconName(MessageBoxIcon icon, AppLanguage language)
            {
                bool ro = language == AppLanguage.Romanian;
                if (icon == MessageBoxIcon.Warning || icon == MessageBoxIcon.Exclamation) return Localization.Pair(language, "Warning", "Avertisment");
                if (icon == MessageBoxIcon.Error || icon == MessageBoxIcon.Hand || icon == MessageBoxIcon.Stop) return Localization.Pair(language, "Error", "Eroare");
                if (icon == MessageBoxIcon.Question) return Localization.Pair(language, "Question", "Întrebare");
                return Localization.Pair(language, "Information", "Informație");
            }

            private static Size GetWorkingAreaSize(IWin32Window owner)
            {
                Control control = owner as Control;
                Screen screen = control != null && control.IsHandleCreated ? Screen.FromControl(control) : Screen.PrimaryScreen;
                return screen == null ? new Size(1024, 768) : screen.WorkingArea.Size;
            }
        }
    }
}
