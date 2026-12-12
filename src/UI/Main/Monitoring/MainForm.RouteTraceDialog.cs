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
        private void ShowRouteTraceResult(string result)
        {
            List<RouteTraceHop> hops = RouteTrace.ParseHops(result);
            string target = RouteTrace.SelectedTarget;
            string summary = RouteTrace.Summarize(hops, target, language);
            bool reachedTarget = hops.Count > 0 && hops[hops.Count - 1].Responded &&
                !String.IsNullOrWhiteSpace(hops[hops.Count - 1].Address) &&
                hops[hops.Count - 1].Address.IndexOf(target, StringComparison.OrdinalIgnoreCase) >= 0;
            bool anyResponse = hops.Any(delegate(RouteTraceHop hop) { return hop.Responded; });
            using (Form dialog = new Form())
            {
                dialog.Text = Localization.Get(language, "RouteTraceDialogTitle") + " - " + target;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.None;
                dialog.Size = new Size(930, 660);
                dialog.MinimumSize = new Size(740, 520);
                dialog.BackColor = LiquidGlassTheme.Window;
                dialog.Font = new Font("Segoe UI", 9F);

                TableLayoutPanel layout = new TableLayoutPanel
                {
                    Dock = DockStyle.Fill,
                    BackColor = LiquidGlassTheme.Window,
                    Padding = new Padding(12),
                    ColumnCount = 1,
                    RowCount = 5
                };
                layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 64F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 68F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 76F));
                layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 56F));
                dialog.Controls.Add(layout);

                Panel titleBar = new Panel { Dock = DockStyle.Fill, BackColor = LiquidGlassTheme.WindowRaised, Padding = new Padding(18, 8, 10, 4) };
                Label title = new Label
                {
                    Text = Localization.Get(language, "RouteTraceDialogTitle"),
                    Location = new Point(16, 6),
                    Size = new Size(610, 27),
                    Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold),
                    ForeColor = LiquidGlassTheme.Text,
                    AutoEllipsis = true
                };
                Label subtitle = new Label
                {
                    Text = Localization.Format(language, "RouteTraceSubtitle", target),
                    Location = new Point(18, 34),
                    Size = new Size(610, 19),
                    Font = new Font("Segoe UI", 8.5F),
                    ForeColor = LiquidGlassTheme.MutedText,
                    AutoEllipsis = true
                };
                GlassButton titleClose = new GlassButton
                {
                    Text = "×",
                    Size = new Size(38, 38),
                    Anchor = AnchorStyles.Top | AnchorStyles.Right,
                    BackColor = LiquidGlassTheme.GlassInset,
                    ForeColor = LiquidGlassTheme.Text,
                    Font = new Font("Segoe UI", 16F),
                    Cursor = Cursors.Hand
                };
                titleClose.Location = new Point(Math.Max(18, titleBar.ClientSize.Width - 52), 9);
                titleBar.Resize += delegate { titleClose.Location = new Point(Math.Max(18, titleBar.ClientSize.Width - 52), 9); };
                titleClose.Click += delegate { dialog.Close(); };
                titleBar.Controls.Add(title);
                titleBar.Controls.Add(subtitle);
                titleBar.Controls.Add(titleClose);
                titleBar.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                title.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                subtitle.MouseDown += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                layout.Controls.Add(titleBar, 0, 0);

                SoftSurfacePanel privacy = new SoftSurfacePanel
                {
                    Dock = DockStyle.Fill,
                    CornerRadius = 15,
                    BorderColor = LiquidGlassTheme.Stroke,
                    Padding = new Padding(16, 8, 16, 8),
                    Margin = new Padding(0, 5, 0, 4)
                };
                Label privacyText = new Label
                {
                    Dock = DockStyle.Fill,
                    Text = Localization.Get(language, "RouteTracePrivacyNote"),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    Font = new Font("Segoe UI", 9F),
                    TextAlign = ContentAlignment.MiddleLeft,
                    AutoEllipsis = true
                };
                privacy.Controls.Add(privacyText);
                layout.Controls.Add(privacy, 0, 1);

                SoftSurfacePanel summaryCard = new SoftSurfacePanel
                {
                    Dock = DockStyle.Fill,
                    CornerRadius = 16,
                    BorderColor = LiquidGlassTheme.Stroke,
                    Padding = new Padding(15, 8, 15, 7),
                    Margin = new Padding(0, 3, 0, 4)
                };
                Label stateDot = new Label
                {
                    Text = "●",
                    Location = new Point(15, 20),
                    Size = new Size(20, 22),
                    Font = new Font("Segoe UI", 11F, FontStyle.Bold),
                    ForeColor = reachedTarget ? LiquidGlassTheme.Good : (anyResponse ? LiquidGlassTheme.Warning : LiquidGlassTheme.MutedText),
                    TextAlign = ContentAlignment.MiddleCenter
                };
                Label summaryLabel = new Label
                {
                    Text = summary,
                    Location = new Point(42, 11),
                    Size = new Size(650, 27),
                    Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold),
                    ForeColor = LiquidGlassTheme.Text,
                    AutoEllipsis = true
                };
                Label hopCount = new Label
                {
                    Text = Localization.Get(language, "RouteTraceHopCount") + "  ·  " + hops.Count.ToString(CultureInfo.InvariantCulture),
                    Location = new Point(43, 38),
                    Size = new Size(420, 17),
                    Font = new Font("Segoe UI", 8F),
                    ForeColor = LiquidGlassTheme.MutedText,
                    AutoEllipsis = true
                };
                summaryCard.Controls.Add(stateDot);
                summaryCard.Controls.Add(summaryLabel);
                summaryCard.Controls.Add(hopCount);
                layout.Controls.Add(summaryCard, 0, 2);

                SoftSurfacePanel resultsCard = new SoftSurfacePanel
                {
                    Dock = DockStyle.Fill,
                    CornerRadius = 18,
                    BorderColor = LiquidGlassTheme.Stroke,
                    Padding = new Padding(10),
                    Margin = new Padding(0, 3, 0, 4)
                };
                DataGridView grid = new DataGridView
                {
                    Dock = DockStyle.Fill,
                    BorderStyle = BorderStyle.None,
                    BackgroundColor = LiquidGlassTheme.WindowRaised,
                    GridColor = Color.FromArgb(55, 74, 103),
                    RowHeadersVisible = false,
                    ColumnHeadersVisible = true,
                    EnableHeadersVisualStyles = false,
                    ColumnHeadersHeight = 38,
                    ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
                    RowTemplate = { Height = 36 },
                    AllowUserToAddRows = false,
                    AllowUserToDeleteRows = false,
                    AllowUserToResizeRows = false,
                    AllowUserToResizeColumns = false,
                    ReadOnly = true,
                    MultiSelect = false,
                    SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                    AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
                    ScrollBars = ScrollBars.Vertical,
                    Font = new Font("Segoe UI", 9F),
                    CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal,
                    ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None,
                    DefaultCellStyle = new DataGridViewCellStyle
                    {
                        BackColor = LiquidGlassTheme.WindowRaised,
                        ForeColor = LiquidGlassTheme.Text,
                        SelectionBackColor = Color.FromArgb(255, 43, 51, 60),
                        SelectionForeColor = LiquidGlassTheme.Text,
                        Padding = new Padding(8, 2, 8, 2)
                    },
                    AlternatingRowsDefaultCellStyle = new DataGridViewCellStyle { BackColor = Color.FromArgb(255, 15, 22, 35), ForeColor = LiquidGlassTheme.Text, SelectionBackColor = Color.FromArgb(255, 43, 51, 60), SelectionForeColor = LiquidGlassTheme.Text }
                };
                grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(255, 17, 26, 42);
                grid.ColumnHeadersDefaultCellStyle.ForeColor = LiquidGlassTheme.SecondaryText;
                grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold);
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "hop", HeaderText = Localization.Get(language, "RouteTraceColumnHop"), Width = 62, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "probe1", HeaderText = Localization.Get(language, "RouteTraceColumnProbe1"), Width = 92, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "probe2", HeaderText = Localization.Get(language, "RouteTraceColumnProbe2"), Width = 92, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "probe3", HeaderText = Localization.Get(language, "RouteTraceColumnProbe3"), Width = 92, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "address", HeaderText = Localization.Get(language, "RouteTraceColumnAddress"), AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill, MinimumWidth = 120, SortMode = DataGridViewColumnSortMode.NotSortable });
                grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "response", HeaderText = Localization.Get(language, "RouteTraceColumnResponse"), Width = 112, SortMode = DataGridViewColumnSortMode.NotSortable });
                foreach (RouteTraceHop hop in hops)
                {
                    int row = grid.Rows.Add(hop.Number.ToString(CultureInfo.InvariantCulture), hop.Probe1, hop.Probe2, hop.Probe3,
                        String.IsNullOrWhiteSpace(hop.Address) ? "—" : hop.Address,
                        Localization.Get(language, hop.Responded ? "RouteTraceResponded" : "RouteTraceNoReply"));
                    grid.Rows[row].Cells[5].Style.ForeColor = hop.Responded ? LiquidGlassTheme.Good : LiquidGlassTheme.Warning;
                    if (!hop.Responded) grid.Rows[row].DefaultCellStyle.ForeColor = LiquidGlassTheme.MutedText;
                }
                grid.ClearSelection();
                Label emptyState = new Label
                {
                    Dock = DockStyle.Fill,
                    TextAlign = ContentAlignment.MiddleCenter,
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = LiquidGlassTheme.WindowRaised,
                    Font = new Font("Segoe UI", 9.5F),
                    Padding = new Padding(24),
                    AutoEllipsis = true,
                    Text = Localization.Get(language, "RouteTraceSummaryUnavailable")
                };
                grid.Visible = hops.Count > 0;
                emptyState.Visible = hops.Count == 0;
                resultsCard.Controls.Add(grid);
                resultsCard.Controls.Add(emptyState);
                layout.Controls.Add(resultsCard, 0, 3);

                Panel footer = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
                Label localLabel = new Label
                {
                    Text = Localization.Get(language, "RouteTraceLocalFooter"),
                    Location = new Point(8, 18),
                    Size = new Size(590, 24),
                    ForeColor = LiquidGlassTheme.MutedText,
                    Font = new Font("Segoe UI", 8F),
                    AutoEllipsis = true
                };
                GlassButton close = new GlassButton
                {
                    Text = Localization.Get(language, "RouteTraceClose"),
                    Size = new Size(112, 38),
                    Anchor = AnchorStyles.Top | AnchorStyles.Right,
                    BackColor = LiquidGlassTheme.Sapphire,
                    ForeColor = Color.FromArgb(9, 15, 24),
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold),
                    Cursor = Cursors.Hand,
                    DialogResult = DialogResult.OK
                };
                close.Location = new Point(Math.Max(8, footer.ClientSize.Width - close.Width - 6), 5);
                footer.Resize += delegate
                {
                    close.Location = new Point(Math.Max(8, footer.ClientSize.Width - close.Width - 6), 5);
                    localLabel.Width = Math.Max(80, close.Left - localLabel.Left - 14);
                };
                footer.Controls.Add(localLabel);
                footer.Controls.Add(close);
                layout.Controls.Add(footer, 0, 4);

                dialog.AcceptButton = close;
                dialog.CancelButton = close;
                GlassWindowEffects.Attach(dialog, true);
                dialog.ShowDialog(this);
            }
        }
    }
}
