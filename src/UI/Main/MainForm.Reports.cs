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
        private void RebuildSampleGrid(IList<Sample> values)
        {
            if (grid == null) return;
            grid.SuspendLayout();
            try
            {
                grid.Rows.Clear();
                foreach (object[] row in SampleDisplayFormatter.FormatSampleGridRows(values, language))
                {
                    int rowIndex = grid.Rows.Add(row);
                    DataGridViewRow added = grid.Rows[rowIndex];
                    foreach (DataGridViewCell cell in added.Cells)
                        if (cell.Value != null) cell.ToolTipText = Convert.ToString(cell.Value, CultureInfo.CurrentCulture);
                }
            }
            finally { grid.ResumeLayout(); }
        }


        private void UpdateAiExplanationPanel()
        {
            bool visible = reportText.Attempted && !reportAiDismissed && reportReady;
            aiExplanationGroup.Visible = visible;
            if (!visible) return;
            aiExplanationCloseButton.Text = Localization.Get(language, "Close");
            aiExplanationHeading.Text = Localization.Get(language, "AIExplanationHeader") +
                (String.IsNullOrWhiteSpace(reportText.Provider) ? String.Empty : " · " + reportText.Provider);
            aiExplanationBox.Text = reportText.PanelText(language, aiAnalysisInProgress);
        }

        private void OpenLogsClicked(object sender, EventArgs e)
        {
            try
            {
                reportFiles.OpenLogs();
            }
                    catch (Exception)
            {
                        GlassMessageDialog.Show(Localization.Get(language, "OpenLogsError"), Localization.Get(language, "AppTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        internal static bool ShouldLaunchLogs(DateTime nowUtc, ref DateTime lastLaunchUtc)
        {
            return ReportFiles.ShouldLaunchLogs(nowUtc, ref lastLaunchUtc);
        }

        private void CopyReportClicked(object sender, EventArgs e)
        {
            if (String.IsNullOrWhiteSpace(diagnosisBox.Text)) return;
            bool ro = language == AppLanguage.Romanian;
            using (Form dialog = new Form())
            {
                dialog.Text = ro ? "Previzualizare raport" : "Report preview";
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.Size = new Size(840, 660);
                dialog.MinimumSize = new Size(640, 480);
                dialog.BackColor = LiquidGlassTheme.Window;
                dialog.ForeColor = LiquidGlassTheme.Text;
                dialog.Font = new Font("Segoe UI", 9F);

                Label privacy = new Label
                {
                    Text = ro ? "Raportul rămâne pe acest PC până alegi Copiază sau Exportă. Identificatorii sunt ascunși implicit." : "The report stays on this PC until you choose Copy or Export. Identifiers are hidden by default.",
                    Dock = DockStyle.Top, Height = 42, Padding = new Padding(14, 12, 14, 4), ForeColor = LiquidGlassTheme.SecondaryText, BackColor = LiquidGlassTheme.Window
                };
                CheckBox disclose = new CheckBox
                {
                    Text = ro ? "Include SSID și BSSID în raport" : "Include Wi-Fi SSID and BSSID in the report",
                    Dock = DockStyle.Top, Height = 34, Padding = new Padding(14, 3, 4, 3), ForeColor = LiquidGlassTheme.Text, BackColor = LiquidGlassTheme.Window
                };
                TextBox preview = new TextBox
                {
                    Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both,
                    WordWrap = false, BackColor = LiquidGlassTheme.Opaque(LiquidGlassTheme.GlassInset), ForeColor = LiquidGlassTheme.Text,
                    Font = new Font("Consolas", 9F), BorderStyle = BorderStyle.FixedSingle
                };
                Panel actions = new Panel { Dock = DockStyle.Bottom, Height = 56, Padding = new Padding(12), BackColor = LiquidGlassTheme.Window };
                GlassButton cancel = CreateNavigationButton(ro ? "Închide" : "Close");
                GlassButton export = CreateNavigationButton(ro ? "Exportă…" : "Export…");
                GlassButton copy = CreatePrimaryButton(ro ? "Copiază" : "Copy", 112, 34);
                Label copyStatus = new Label { Location = new Point(12, 17), Size = new Size(240, 22), ForeColor = LiquidGlassTheme.MutedText, BackColor = LiquidGlassTheme.Window, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
                cancel.DialogResult = DialogResult.Cancel;
                cancel.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                export.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                copy.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                actions.Controls.Add(cancel); actions.Controls.Add(export); actions.Controls.Add(copy);
                Action refreshPreview = delegate
                {
                    List<Sample> session = this.session.Snapshot();
                    preview.Text = ReportExportFormatter.BuildPreview(reportReady ? reportText.BuildLocalizedReport(session, language) : diagnosisBox.Text, session, disclose.Checked, language);
                };
                disclose.CheckedChanged += delegate { refreshPreview(); };
                refreshPreview();
                actions.Resize += delegate
                {
                    cancel.Location = new Point(actions.ClientSize.Width - cancel.Width, 8);
                    export.Location = new Point(cancel.Left - export.Width - 8, 8);
                    copy.Location = new Point(export.Left - copy.Width - 8, 8);
                    copyStatus.Width = Math.Max(0, copy.Left - copyStatus.Left - 12);
                };
                copy.Click += delegate
                {
                    try
                    {
                        Clipboard.SetText(preview.Text);
                        copyStatus.Text = ro ? "Raportul a fost copiat." : "Report copied.";
                        copyStatus.ForeColor = LiquidGlassTheme.Good;
                    }
                    catch (Exception ex)
                    {
                        copyStatus.Text = ex.Message;
                        copyStatus.ForeColor = LiquidGlassTheme.Danger;
                    }
                };
                export.Click += delegate
                {
                    using (SaveFileDialog save = new SaveFileDialog { Filter = "Text report (*.txt)|*.txt", DefaultExt = "txt", AddExtension = true, FileName = "network-diagnostic-report.txt", Title = ro ? "Exportă raportul" : "Export report" })
                    {
                        if (save.ShowDialog(dialog) != DialogResult.OK) return;
                        try { reportFiles.Save(save.FileName, preview.Text); }
                        catch (Exception ex) { copyStatus.Text = ex.Message; copyStatus.ForeColor = LiquidGlassTheme.Danger; }
                    }
                };
                actions.Controls.Add(copyStatus);
                dialog.Controls.Add(preview); dialog.Controls.Add(actions); dialog.Controls.Add(disclose); dialog.Controls.Add(privacy);
                dialog.CancelButton = cancel;
                GlassWindowEffects.Attach(dialog, true);
                dialog.ShowDialog(this);
            }
        }
    }
}
