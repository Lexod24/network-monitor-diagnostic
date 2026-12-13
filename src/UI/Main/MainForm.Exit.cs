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
    internal sealed partial class MainForm
    {
        private void MainFormClosing(object sender, FormClosingEventArgs e)
        {
            if (!exitCleanupCompleted && preferences.IsAutomaticCleanupOnExitEnabled())
            {
                e.Cancel = true;
                if (exitCleanupInProgress) return;
                exitCleanupInProgress = true;
                monitoring = false;
                if (updateCheckTimer != null) updateCheckTimer.Stop();
                if (timer != null) { timer.Dispose(); timer = null; }
                ShowAutomaticCleanupBeforeExit();
                return;
            }
            monitoring = false;
            if (updateCheckTimer != null) updateCheckTimer.Stop();
            if (timer != null)
            {
                timer.Dispose();
                timer = null;
            }
        }

        private void ShowAutomaticCleanupBeforeExit()
        {
            Form progress = new Form
            {
                Text = Localization.Get(language, "AppTitle"), FormBorderStyle = FormBorderStyle.None,
                StartPosition = FormStartPosition.CenterParent, ClientSize = new Size(520, 250),
                MinimizeBox = false, MaximizeBox = false, ControlBox = false, ShowIcon = false, ShowInTaskbar = false,
                BackColor = LiquidGlassTheme.Window, ForeColor = LiquidGlassTheme.Text,
                Font = new Font("Segoe UI", 9F), Padding = new Padding(0)
            };
            TableLayoutPanel shell = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty, Padding = Padding.Empty };
            shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 42F));
            shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 58F));

            Panel titleBar = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Padding = new Padding(18, 0, 8, 0), Margin = Padding.Empty };
            Label caption = new Label { Text = Localization.Get(language, "AppTitle"), Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, ForeColor = LiquidGlassTheme.SecondaryText, BackColor = LiquidGlassTheme.WindowRaised, Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), AutoEllipsis = true };
            GlassButton close = new GlassButton { Text = "×", Size = new Size(34, 30), Dock = DockStyle.Right, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI", 15F), Cursor = Cursors.Hand, AccessibleName = Localization.Get(language, "Close") };
            titleBar.Controls.Add(caption);
            titleBar.Controls.Add(close);
            titleBar.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(progress); };
            caption.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(progress); };

            Panel body = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.Window, Margin = Padding.Empty };
            Panel accent = new Panel { BackColor = LiquidGlassTheme.Good, Location = new Point(0, 0), Size = new Size(3, 150), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left };
            Label eyebrow = new Label { Text = Localization.Pair(language, "SYSTEM TASK", "SARCINĂ DE SISTEM"), Location = new Point(24, 12), Size = new Size(450, 16), ForeColor = LiquidGlassTheme.Good, BackColor = LiquidGlassTheme.Window, Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold) };
            Label heading = new Label { Text = MonitorLabels.ExitText(language, "title"), Location = new Point(24, 31), Size = new Size(460, 28), ForeColor = LiquidGlassTheme.Text, BackColor = LiquidGlassTheme.Window, Font = new Font("Segoe UI Semibold", 14F, FontStyle.Bold), AutoEllipsis = true };
            Label message = new Label { Text = MonitorLabels.ExitText(language, "working"), Location = new Point(25, 68), Size = new Size(470, 32), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = LiquidGlassTheme.Window, AutoEllipsis = true };
            PearlProgressTrack bar = new PearlProgressTrack { Location = new Point(25, 106), Size = new Size(470, 16), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            Label privacy = new Label { Text = MonitorLabels.ExitText(language, "privacy"), Location = new Point(25, 128), Size = new Size(470, 16), ForeColor = LiquidGlassTheme.MutedText, BackColor = LiquidGlassTheme.Window, Font = new Font("Segoe UI", 8F), AutoEllipsis = true };
            body.Controls.Add(accent);
            body.Controls.Add(eyebrow);
            body.Controls.Add(heading);
            body.Controls.Add(message);
            body.Controls.Add(bar);
            body.Controls.Add(privacy);

            Panel footer = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 9, 16, 9), BackColor = LiquidGlassTheme.WindowRaised, Margin = Padding.Empty };
            GlassButton cancel = new GlassButton { Text = MonitorLabels.ExitText(language, "cancel"), Size = new Size(112, 38), CornerRadius = 14, BackColor = LiquidGlassTheme.GlassInset, Anchor = AnchorStyles.Right | AnchorStyles.Top };
            footer.Controls.Add(cancel);
            footer.Resize += delegate { cancel.Location = new Point(Math.Max(0, footer.ClientSize.Width - footer.Padding.Right - cancel.Width), (footer.ClientSize.Height - cancel.Height) / 2); };

            shell.Controls.Add(titleBar, 0, 0);
            shell.Controls.Add(body, 0, 1);
            shell.Controls.Add(footer, 0, 2);
            progress.Controls.Add(shell);
            accent.BringToFront();
            CancellationTokenSource cancellation = new CancellationTokenSource();
            bool workerFinished = false;
            cancel.AccessibleName = MonitorLabels.ExitText(language, "cancel");
            MethodInvoker requestCancellation = delegate
            {
                if (workerFinished || cancellation.IsCancellationRequested) return;
                cancel.Enabled = false;
                close.Enabled = false;
                message.Text = MonitorLabels.ExitText(language, "cancelling");
                cancellation.Cancel();
            };
            cancel.Click += delegate { requestCancellation(); };
            close.Click += delegate { requestCancellation(); };
            progress.FormClosing += delegate(object sender, FormClosingEventArgs args)
            {
                if (workerFinished) return;
                args.Cancel = true;
                requestCancellation();
            };
            progress.CancelButton = cancel;
            GlassWindowEffects.Attach(progress, true);

            Task.Run(delegate
            {
                try
                {
                    cleanupPage.CleanAutomaticOnExit(cancellation.Token, delegate(string phase)
                    {
                        if (progress.IsDisposed || !progress.IsHandleCreated) return;
                        string text = MonitorLabels.ExitText(language, phase);
                        try { progress.BeginInvoke((MethodInvoker)delegate { if (!progress.IsDisposed) message.Text = text; }); }
                        catch (InvalidOperationException) { }
                    });
                }
                catch (OperationCanceledException) { }
                catch { }
            }).ContinueWith(delegate
            {
                if (IsDisposed || !IsHandleCreated) { cancellation.Dispose(); return; }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        workerFinished = true;
                        exitCleanupCompleted = true;
                        cancellation.Dispose();
                        progress.Close();
                        BeginInvoke((MethodInvoker)Close);
                    });
                }
                catch { cancellation.Dispose(); }
            });
            progress.ShowDialog(this);
            progress.Dispose();
        }

    }
}
