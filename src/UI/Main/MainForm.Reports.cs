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
                foreach (object[] row in FormatSampleGridRows(values, language))
                {
                    int rowIndex = grid.Rows.Add(row);
                    DataGridViewRow added = grid.Rows[rowIndex];
                    foreach (DataGridViewCell cell in added.Cells)
                        if (cell.Value != null) cell.ToolTipText = Convert.ToString(cell.Value, CultureInfo.CurrentCulture);
                }
            }
            finally { grid.ResumeLayout(); }
        }

        internal static List<object[]> FormatSampleGridRows(IList<Sample> values, AppLanguage language)
        {
            List<object[]> rows = new List<object[]>();
            if (values == null) return rows;
            int first = Math.Max(0, values.Count - 1000);
            for (int i = values.Count - 1; i >= first; i--) rows.Add(FormatSampleGridRow(values[i], language));
            return rows;
        }

        internal static object[] FormatSampleGridRow(Sample sample, AppLanguage language)
        {
            string gateway = FormatProbe(sample.GatewayLatencyMs, sample.GatewayPingStatus, language);
            string internet = FormatInternetProbe(sample, language);
            string signal = sample.WifiSignalPercent.HasValue
                ? sample.WifiSignalPercent.Value.ToString(CultureInfo.InvariantCulture) + "%"
                : Localization.Get(language, "NoValue");
            string noReply = Localization.Get(language, "IcmpNoReply");
            string[] events = (sample.Events ?? String.Empty).Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(delegate(string code) { return Localization.Event(language, code); }).ToArray();
            return new object[]
            {
                sample.Timestamp.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                Localization.Status(language, sample.WifiState),
                signal,
                gateway + " / " + noReply + Format(sample.GatewayLossPct) + "%",
                internet + " / IPv4 " + noReply + Format(sample.InternetLossPct) + "%",
                NetworkProbe.FormatInternetTargets(sample.InternetTargetResults, sample.Ipv6TargetResults, language),
                Localization.Status(language, sample.DnsStatus),
                Localization.Status(language, sample.Connectivity),
                String.Join("; ", events)
            };
        }

        private string BuildLocalizedReport(IList<Sample> values)
        {
            string report = BuildLocalizedLocalReport(values);
            if (reportAiAttempted)
            {
                if (reportAiFailed)
                    report += Environment.NewLine + Localization.Get(language, "AIFailedPrefix") +
                        (String.IsNullOrWhiteSpace(reportAiFailureDetails) ? String.Empty : Environment.NewLine + reportAiFailureDetails);
                else if (!String.IsNullOrWhiteSpace(reportAiExplanation))
                {
                    report += Environment.NewLine + Localization.Get(language, "AIExplanationHeader") + " (" + reportAiProvider + ")";
                    if (reportAiLanguage != language)
                        report += " " + Localization.Format(language, "AIExplanationLanguageNote", Localization.Get(reportAiLanguage, reportAiLanguage == AppLanguage.Romanian ? "Romanian" : "English"));
                    report += Environment.NewLine + reportAiExplanation;
                }
            }
            else report += Environment.NewLine + Localization.Get(language, "AIDataNotice");
            return report;
        }

        private string BuildLocalizedLocalReport(IList<Sample> values)
        {
            string report = DiagnosticEngine.Analyze(values, language);
            List<LoadLatencySessionMarker> markers;
            bool truncated;
            lock (samplesGate)
            {
                markers = new List<LoadLatencySessionMarker>(loadLatencyMarkers);
                truncated = sessionSamplesTruncated;
            }
            if (truncated)
                report += Environment.NewLine + Environment.NewLine + Localization.Pair(language,
                    "Only about the most recent 24 hours are included in this report; the complete CSV log remains available.",
                    "Raportul include doar ultimele 24 de ore; jurnalul CSV complet rămâne disponibil.");
            string loadTimeline = LoadLatencyTestPolicy.FormatTimeline(markers, language);
            if (!String.IsNullOrEmpty(loadTimeline)) report += Environment.NewLine + Environment.NewLine + loadTimeline;
            return report;
        }

        private void UpdateAiExplanationPanel()
        {
            bool visible = reportAiAttempted && !reportAiDismissed && reportReady;
            aiExplanationGroup.Visible = visible;
            if (!visible) return;
            aiExplanationCloseButton.Text = Localization.Get(language, "Close");
            aiExplanationHeading.Text = Localization.Get(language, "AIExplanationHeader") +
                (String.IsNullOrWhiteSpace(reportAiProvider) ? String.Empty : " · " + reportAiProvider);
            if (aiAnalysisInProgress)
                aiExplanationBox.Text = Localization.Get(language, "AIAnalyzingStatus");
            else if (reportAiFailed)
                aiExplanationBox.Text = Localization.Get(language, "AIFailedPrefix") +
                    (String.IsNullOrWhiteSpace(reportAiFailureDetails) ? String.Empty : Environment.NewLine + reportAiFailureDetails);
            else
            {
                string text = reportAiExplanation ?? String.Empty;
                if (!String.IsNullOrWhiteSpace(text) && reportAiLanguage != language)
                    text += Environment.NewLine + Environment.NewLine + Localization.Format(language, "AIExplanationLanguageNote", Localization.Get(reportAiLanguage, reportAiLanguage == AppLanguage.Romanian ? "Romanian" : "English"));
                aiExplanationBox.Text = text;
            }
        }

        private void OpenLogsClicked(object sender, EventArgs e)
        {
            DateTime now = DateTime.UtcNow;
            if (!ShouldLaunchLogs(now, ref lastOpenLogsLaunchUtc)) return;
            try
            {
                Directory.CreateDirectory(CsvLogger.LogDirectory);
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + CsvLogger.LogDirectory + "\"") { UseShellExecute = true });
            }
                    catch (Exception)
            {
                        GlassMessageDialog.Show(Localization.Get(language, "OpenLogsError"), Localization.Get(language, "AppTitle"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        internal static bool ShouldLaunchLogs(DateTime nowUtc, ref DateTime lastLaunchUtc)
        {
            if ((nowUtc - lastLaunchUtc).TotalMilliseconds < 1200) return false;
            lastLaunchUtc = nowUtc;
            return true;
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
                    List<Sample> session;
                    lock (samplesGate) session = new List<Sample>(samples);
                    preview.Text = ReportExportFormatter.BuildPreview(reportReady ? BuildLocalizedReport(session) : diagnosisBox.Text, session, disclose.Checked, language);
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
                        try { File.WriteAllText(save.FileName, preview.Text, new UTF8Encoding(true)); }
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
