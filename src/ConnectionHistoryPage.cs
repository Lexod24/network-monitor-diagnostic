using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;

namespace NetworkMonitorApp
{
    internal sealed class ConnectionHistorySample
    {
        internal DateTimeOffset Timestamp;
        internal string State;
        internal string Events;
        internal double? GatewayMs;
        internal double? InternetMs;
        internal string DnsStatus;
        internal string WifiState;
    }

    internal sealed class ConnectionIncident
    {
        internal DateTimeOffset Start;
        internal DateTimeOffset LastAffected;
        internal DateTimeOffset? RecoveredAt;
        internal string State;
        internal int Samples;
        internal double? MaxGatewayMs;
        internal double? MaxInternetMs;
        internal string DnsStatus;
        internal string WifiState;
        internal readonly HashSet<string> Events = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        internal bool HasDataGap;
    }

    internal sealed class ConnectionHistoryData
    {
        internal readonly List<ConnectionIncident> Incidents = new List<ConnectionIncident>();
        internal int SamplesRead;
        internal int FilesRead;
        internal int FilesSkipped;
        internal bool FolderUnavailable;
    }

    internal static class ConnectionHistoryReader
    {
        private static readonly TimeSpan MaximumEpisodeGap = TimeSpan.FromSeconds(30);

        internal static ConnectionHistoryData Load(string directory)
        {
            ConnectionHistoryData data = new ConnectionHistoryData();
            if (String.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory)) return data;
            string[] paths;
            try
            {
                paths = Directory.GetFiles(directory, "connection-monitor-app*.csv")
                    .OrderBy(delegate(string path) { return Path.GetFileName(path).Equals("connection-monitor-app.csv", StringComparison.OrdinalIgnoreCase) ? "99999999" : Path.GetFileName(path); }, StringComparer.OrdinalIgnoreCase)
                    .ToArray();
            }
            catch { data.FolderUnavailable = true; return data; }
            ConnectionIncident active = null;
            DateTimeOffset? previousTimestamp = null;
            foreach (string path in paths)
            {
                try
                {
                    using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (StreamReader reader = new StreamReader(stream, Encoding.UTF8, true))
                    {
                        Dictionary<string, int> columns = null;
                        foreach (List<string> row in ReadCsvRows(reader))
                        {
                            if (columns == null)
                            {
                                columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                                for (int i = 0; i < row.Count; i++) columns[row[i].TrimStart('\uFEFF').Trim()] = i;
                                if (!columns.ContainsKey("TimestampLocal") || !columns.ContainsKey("Connectivity")) break;
                                continue;
                            }
                            ConnectionHistorySample sample;
                            if (!TryReadSample(row, columns, out sample)) continue;
                            data.SamplesRead++;
                            if (previousTimestamp.HasValue && sample.Timestamp < previousTimestamp.Value)
                            {
                                Close(active, data, null, true);
                                active = null;
                            }
                            else if (active != null && previousTimestamp.HasValue && sample.Timestamp - previousTimestamp.Value > MaximumEpisodeGap)
                            {
                                Close(active, data, null, true);
                                active = null;
                            }
                            previousTimestamp = sample.Timestamp;
                            if (IsNormal(sample.State))
                            {
                                if (active != null) Close(active, data, sample.Timestamp, false);
                                active = null;
                                continue;
                            }
                            if (!IsIssue(sample.State)) continue;
                            if (active == null)
                            {
                                active = new ConnectionIncident { Start = sample.Timestamp, State = NormalizeState(sample.State) };
                            }
                            AddSample(active, sample);
                        }
                    }
                    data.FilesRead++;
                }
                catch (IOException) { data.FilesSkipped++; }
                catch (UnauthorizedAccessException) { data.FilesSkipped++; }
                catch (ArgumentException) { data.FilesSkipped++; }
                catch (System.Security.SecurityException) { data.FilesSkipped++; }
            }
            if (active != null) Close(active, data, null, false);
            data.Incidents.Sort(delegate(ConnectionIncident a, ConnectionIncident b) { return b.Start.CompareTo(a.Start); });
            return data;
        }

        internal static List<ConnectionIncident> BuildIncidents(IEnumerable<ConnectionHistorySample> source)
        {
            List<ConnectionHistorySample> samples = (source ?? Enumerable.Empty<ConnectionHistorySample>()).OrderBy(delegate(ConnectionHistorySample item) { return item.Timestamp; }).ToList();
            List<ConnectionIncident> incidents = new List<ConnectionIncident>();
            ConnectionIncident active = null;
            DateTimeOffset? previous = null;
            foreach (ConnectionHistorySample sample in samples)
            {
                if (active != null && previous.HasValue && sample.Timestamp - previous.Value > MaximumEpisodeGap)
                {
                    active.HasDataGap = true;
                    incidents.Add(active);
                    active = null;
                }
                previous = sample.Timestamp;
                if (IsNormal(sample.State))
                {
                    if (active != null) { active.RecoveredAt = sample.Timestamp; incidents.Add(active); active = null; }
                    continue;
                }
                if (!IsIssue(sample.State)) continue;
                if (active == null) active = new ConnectionIncident { Start = sample.Timestamp, State = NormalizeState(sample.State) };
                AddSample(active, sample);
            }
            if (active != null) incidents.Add(active);
            return incidents.OrderByDescending(delegate(ConnectionIncident item) { return item.Start; }).ToList();
        }

        private static void AddSample(ConnectionIncident incident, ConnectionHistorySample sample)
        {
            incident.LastAffected = sample.Timestamp;
            incident.Samples++;
            if (Severity(sample.State) > Severity(incident.State)) incident.State = NormalizeState(sample.State);
            incident.MaxGatewayMs = Max(incident.MaxGatewayMs, sample.GatewayMs);
            incident.MaxInternetMs = Max(incident.MaxInternetMs, sample.InternetMs);
            if (!String.IsNullOrWhiteSpace(sample.DnsStatus) && sample.DnsStatus != "NotChecked") incident.DnsStatus = sample.DnsStatus;
            if (!String.IsNullOrWhiteSpace(sample.WifiState)) incident.WifiState = sample.WifiState;
            foreach (string code in (sample.Events ?? String.Empty).Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
                incident.Events.Add(code.Trim());
        }

        private static void Close(ConnectionIncident active, ConnectionHistoryData data, DateTimeOffset? recovery, bool gap)
        {
            if (active == null) return;
            active.RecoveredAt = recovery;
            active.HasDataGap = gap;
            data.Incidents.Add(active);
        }

        private static double? Max(double? first, double? second)
        {
            if (!first.HasValue) return second;
            if (!second.HasValue) return first;
            return Math.Max(first.Value, second.Value);
        }

        private static bool IsNormal(string state) { return String.Equals(state, "OK", StringComparison.OrdinalIgnoreCase) || String.Equals(state, "Connected", StringComparison.OrdinalIgnoreCase); }
        private static bool IsIssue(string state) { return Severity(state) > 0; }
        private static int Severity(string state)
        {
            if (String.Equals(state, "OutageSuspected", StringComparison.OrdinalIgnoreCase)) return 3;
            if (String.Equals(state, "Degraded", StringComparison.OrdinalIgnoreCase)) return 2;
            if (String.Equals(state, "Partial", StringComparison.OrdinalIgnoreCase)) return 1;
            return 0;
        }
        private static string NormalizeState(string state)
        {
            if (String.Equals(state, "OutageSuspected", StringComparison.OrdinalIgnoreCase)) return "OutageSuspected";
            if (String.Equals(state, "Degraded", StringComparison.OrdinalIgnoreCase)) return "Degraded";
            return "Partial";
        }

        private static bool TryReadSample(IList<string> row, IDictionary<string, int> columns, out ConnectionHistorySample sample)
        {
            sample = null;
            DateTimeOffset timestamp;
            string stamp = Field(row, columns, "TimestampLocal");
            string state = Field(row, columns, "Connectivity");
            if (!DateTimeOffset.TryParse(stamp, CultureInfo.InvariantCulture, DateTimeStyles.AllowWhiteSpaces, out timestamp) || String.IsNullOrWhiteSpace(state)) return false;
            sample = new ConnectionHistorySample
            {
                Timestamp = timestamp,
                State = state,
                Events = Field(row, columns, "Events"),
                GatewayMs = ParseNumber(Field(row, columns, "GatewayLatencyMs")),
                InternetMs = Max(ParseNumber(Field(row, columns, "InternetIpv4LatencyMs")), ParseNumber(Field(row, columns, "InternetIpv6LatencyMs"))),
                DnsStatus = Field(row, columns, "DnsStatus"),
                WifiState = Field(row, columns, "WifiState")
            };
            return true;
        }

        private static string Field(IList<string> row, IDictionary<string, int> columns, string name)
        {
            int index;
            return columns.TryGetValue(name, out index) && index >= 0 && index < row.Count ? row[index] : String.Empty;
        }

        private static double? ParseNumber(string value)
        {
            double result;
            return Double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out result) && !Double.IsNaN(result) && !Double.IsInfinity(result) ? (double?)result : null;
        }

        private static IEnumerable<List<string>> ReadCsvRows(TextReader reader)
        {
            List<string> row = new List<string>();
            StringBuilder field = new StringBuilder();
            bool quoted = false;
            int value;
            while ((value = reader.Read()) >= 0)
            {
                char ch = (char)value;
                if (quoted)
                {
                    if (ch == '"')
                    {
                        if (reader.Peek() == '"') { reader.Read(); field.Append('"'); }
                        else quoted = false;
                    }
                    else field.Append(ch);
                    continue;
                }
                if (ch == '"' && field.Length == 0) { quoted = true; continue; }
                if (ch == ',') { row.Add(field.ToString()); field.Length = 0; continue; }
                if (ch == '\r' || ch == '\n')
                {
                    if (ch == '\r' && reader.Peek() == '\n') reader.Read();
                    row.Add(field.ToString()); field.Length = 0;
                    if (row.Count > 1 || row[0].Length > 0) yield return row;
                    row = new List<string>();
                    continue;
                }
                field.Append(ch);
            }
            if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); yield return row; }
        }
    }

    internal sealed class ConnectionHistoryPage : LiquidBackdropPanel
    {
        private readonly GlassButton backButton, refreshButton;
        private readonly GlassComboBox periodSelector;
        private readonly DataGridView grid;
        private readonly Label titleLabel, subtitleLabel, summaryLabel, detailLabel, coverageLabel;
        private readonly TextBox detailsBox;
        private readonly SoftSurfacePanel detailsSurface;
        private readonly Action backAction;
        private AppLanguage language;

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            LiquidBackdropPainter.Paint(e.Graphics, ClientRectangle);
        }
        private List<ConnectionIncident> incidents = new List<ConnectionIncident>();
        private int loadGeneration;
        private int loadInProgress;
        private ConnectionHistoryData lastData;

        internal ConnectionHistoryPage(Action backAction, AppLanguage language)
        {
            this.backAction = backAction;
            this.language = language;
            Dock = DockStyle.Fill;
            AutoScroll = true;
            BackColor = LiquidGlassTheme.Window;
            titleLabel = new Label { Location = new Point(28, 22), Size = new Size(620, 38), Font = new Font("Segoe UI Semibold", 24F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text };
            subtitleLabel = new Label { Location = new Point(30, 63), Size = new Size(850, 32), Font = new Font("Segoe UI", 10F), ForeColor = LiquidGlassTheme.SecondaryText };
            Controls.Add(titleLabel); Controls.Add(subtitleLabel);
            backButton = new GlassButton { Size = new Size(150, 36), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 8.5F), Cursor = Cursors.Hand, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            backButton.Click += delegate { if (backAction != null) backAction(); };
            Controls.Add(backButton);
            refreshButton = new GlassButton { Size = new Size(120, 36), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 8.5F), Cursor = Cursors.Hand, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            refreshButton.Click += delegate { Reload(); };
            Controls.Add(refreshButton);
            periodSelector = new GlassComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Size = new Size(190, 32), BackColor = LiquidGlassTheme.WindowRaised, ForeColor = LiquidGlassTheme.Text, Anchor = AnchorStyles.Top | AnchorStyles.Left };
            periodSelector.SelectedIndexChanged += delegate { RenderRows(); };
            Controls.Add(periodSelector);
            summaryLabel = new Label { Location = new Point(30, 135), Size = new Size(760, 24), Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text, AutoEllipsis = true };
            coverageLabel = new Label { Location = new Point(30, 162), Size = new Size(950, 42), Font = new Font("Segoe UI", 8.5F), ForeColor = LiquidGlassTheme.MutedText, AutoEllipsis = true };
            Controls.Add(summaryLabel); Controls.Add(coverageLabel);
            SoftSurfacePanel tableSurface = new SoftSurfacePanel { Name = "ConnectionHistoryTable", Location = new Point(24, 208), Size = new Size(900, 360), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, Padding = new Padding(12), CornerRadius = 18 };
            grid = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, AllowUserToResizeRows = false, RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = LiquidGlassTheme.WindowRaised, BorderStyle = BorderStyle.None, CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal, ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None, GridColor = Color.FromArgb(36, 57, 78), EnableHeadersVisualStyles = false };
            grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(255, 18, 30, 48);
            grid.ColumnHeadersDefaultCellStyle.ForeColor = LiquidGlassTheme.MutedText;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI Semibold", 8F, FontStyle.Bold);
            grid.DefaultCellStyle.BackColor = LiquidGlassTheme.WindowRaised;
            grid.DefaultCellStyle.ForeColor = LiquidGlassTheme.Text;
            grid.DefaultCellStyle.SelectionBackColor = LiquidGlassTheme.NavigationActive;
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            grid.RowTemplate.Height = 30;
            grid.Columns.Add("start", "Start"); grid.Columns.Add("duration", "Duration"); grid.Columns.Add("state", "Type"); grid.Columns.Add("status", "Status"); grid.Columns.Add("samples", "Samples");
            grid.Columns[0].FillWeight = 130; grid.Columns[1].FillWeight = 70; grid.Columns[2].FillWeight = 100; grid.Columns[3].FillWeight = 100; grid.Columns[4].FillWeight = 55;
            grid.SelectionChanged += delegate { ShowSelectedDetails(); };
            tableSurface.Controls.Add(grid); Controls.Add(tableSurface);
            detailLabel = new Label { Location = new Point(30, 584), Size = new Size(600, 23), Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold), ForeColor = LiquidGlassTheme.Text };
            detailsSurface = new SoftSurfacePanel { Name = "ConnectionHistoryDetails", Location = new Point(24, 612), Size = new Size(900, 148), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right, CornerRadius = 16, Padding = new Padding(10), HighlightColor = Color.FromArgb(34, LiquidGlassTheme.ChartViolet.R, LiquidGlassTheme.ChartViolet.G, LiquidGlassTheme.ChartViolet.B) };
            detailsBox = new TextBox { Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, WordWrap = true, BorderStyle = BorderStyle.None, BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.SecondaryText, Font = new Font("Segoe UI", 9F) };
            detailsSurface.Controls.Add(detailsBox);
            Controls.Add(detailLabel); Controls.Add(detailsSurface);
            Resize += delegate { ArrangeLayout(); };
            Language = language;
            ArrangeLayout();
        }

        internal AppLanguage Language
        {
            get { return language; }
            set { language = value; RefreshLabels(); RenderRows(); }
        }

        internal void Reload()
        {
            if (IsDisposed || Interlocked.Exchange(ref loadInProgress, 1) != 0) return;
            int generation = Interlocked.Increment(ref loadGeneration);
            summaryLabel.Text = Localization.Get(language, "HistoryLoading");
            refreshButton.Enabled = false;
            ThreadPool.QueueUserWorkItem(delegate
            {
                ConnectionHistoryData loaded;
                try { loaded = ConnectionHistoryReader.Load(CsvLogger.LogDirectory); }
                catch { loaded = new ConnectionHistoryData { FolderUnavailable = true }; }
                if (IsDisposed || !IsHandleCreated) { Interlocked.Exchange(ref loadInProgress, 0); return; }
                try { BeginInvoke(new MethodInvoker(delegate
                {
                    Interlocked.Exchange(ref loadInProgress, 0);
                    refreshButton.Enabled = true;
                    if (IsDisposed || generation != loadGeneration) return;
                    lastData = loaded;
                    incidents = loaded.Incidents;
                    summaryLabel.Text = Localization.Format(language, "HistorySummary", incidents.Count, loaded.SamplesRead);
                    coverageLabel.Text = loaded.FolderUnavailable ? Localization.Get(language, "HistoryFolderUnavailable") : loaded.FilesSkipped > 0
                        ? Localization.Format(language, "HistorySkippedFiles", loaded.FilesSkipped)
                        : (loaded.SamplesRead == 0 ? Localization.Get(language, "HistoryEmpty") : Localization.Get(language, "HistoryCoverage"));
                    RenderRows();
                })); }
                catch (InvalidOperationException) { Interlocked.Exchange(ref loadInProgress, 0); }
            });
        }

        private void RefreshLabels()
        {
            titleLabel.Text = Localization.Get(language, "HistoryTitle");
            subtitleLabel.Text = Localization.Get(language, "HistorySubtitle");
            backButton.Text = Localization.Get(language, "HistoryBack");
            refreshButton.Text = Localization.Get(language, "HistoryRefresh");
            detailLabel.Text = Localization.Get(language, "HistoryDetails");
            periodSelector.Items.Clear();
            periodSelector.Items.Add(Localization.Get(language, "HistoryAll"));
            periodSelector.Items.Add(Localization.Get(language, "History24Hours"));
            periodSelector.Items.Add(Localization.Get(language, "History7Days"));
            periodSelector.Items.Add(Localization.Get(language, "History30Days"));
            periodSelector.SelectedIndex = 0;
            grid.Columns[0].HeaderText = Localization.Get(language, "HistoryStart");
            grid.Columns[1].HeaderText = Localization.Get(language, "HistoryDuration");
            grid.Columns[2].HeaderText = Localization.Get(language, "HistoryType");
            grid.Columns[3].HeaderText = Localization.Get(language, "HistoryStatus");
            grid.Columns[4].HeaderText = Localization.Get(language, "HistorySamples");
            if (lastData != null)
            {
                summaryLabel.Text = Localization.Format(language, "HistorySummary", incidents.Count, lastData.SamplesRead);
                coverageLabel.Text = lastData.FolderUnavailable ? Localization.Get(language, "HistoryFolderUnavailable") : lastData.FilesSkipped > 0
                    ? Localization.Format(language, "HistorySkippedFiles", lastData.FilesSkipped)
                    : (lastData.SamplesRead == 0 ? Localization.Get(language, "HistoryEmpty") : Localization.Get(language, "HistoryCoverage"));
            }
        }

        private void ArrangeLayout()
        {
            int width = Math.Max(360, ClientSize.Width - 48 - (VerticalScroll.Visible ? SystemInformation.VerticalScrollBarWidth : 0));
            backButton.Location = new Point(Math.Max(24, ClientSize.Width - backButton.Width - refreshButton.Width - 42), 26);
            refreshButton.Location = new Point(Math.Max(24, ClientSize.Width - refreshButton.Width - 24), 26);
            titleLabel.Width = Math.Max(260, ClientSize.Width - backButton.Width - refreshButton.Width - 100);
            subtitleLabel.Width = Math.Max(260, ClientSize.Width - 60);
            summaryLabel.Width = width;
            coverageLabel.Width = width;
            periodSelector.Location = new Point(30, 108);
            foreach (Control control in Controls)
            {
                if (control.Name == "ConnectionHistoryTable") control.Width = width;
            }
            detailsSurface.Width = width;
            AutoScrollMinSize = new Size(0, Math.Max(770, detailsSurface.Bottom + 24));
        }

        private void RenderRows()
        {
            if (grid == null || periodSelector == null) return;
            DateTimeOffset? cutoff = null;
            if (periodSelector.SelectedIndex == 1) cutoff = DateTimeOffset.Now.AddHours(-24);
            else if (periodSelector.SelectedIndex == 2) cutoff = DateTimeOffset.Now.AddDays(-7);
            else if (periodSelector.SelectedIndex == 3) cutoff = DateTimeOffset.Now.AddDays(-30);
            grid.Rows.Clear();
            foreach (ConnectionIncident incident in incidents.Where(delegate(ConnectionIncident item) { return !cutoff.HasValue || item.Start >= cutoff.Value; }))
            {
                int row = grid.Rows.Add(incident.Start.ToLocalTime().ToString("g", CultureInfo.CurrentCulture), Duration(incident), StateLabel(incident.State), StatusLabel(incident), incident.Samples.ToString(CultureInfo.CurrentCulture));
                grid.Rows[row].Tag = incident;
            }
            ShowSelectedDetails();
        }

        private void ShowSelectedDetails()
        {
            ConnectionIncident item = grid == null || grid.SelectedRows.Count == 0 ? null : grid.SelectedRows[0].Tag as ConnectionIncident;
            if (item == null) { detailsBox.Text = Localization.Get(language, incidents.Count == 0 ? "HistoryNoSelection" : "HistorySelect" ); return; }
            List<string> lines = new List<string>();
            lines.Add(Localization.Format(language, "HistoryObservedAt", item.Start.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)));
            lines.Add(Localization.Format(language, "HistoryDuration", Duration(item)));
            if (item.MaxGatewayMs.HasValue) lines.Add(Localization.Format(language, "HistoryGateway", item.MaxGatewayMs.Value.ToString("0.0", CultureInfo.CurrentCulture)));
            if (item.MaxInternetMs.HasValue) lines.Add(Localization.Format(language, "HistoryInternet", item.MaxInternetMs.Value.ToString("0.0", CultureInfo.CurrentCulture)));
            if (!String.IsNullOrWhiteSpace(item.DnsStatus)) lines.Add(Localization.Format(language, "HistoryDns", item.DnsStatus));
            if (!String.IsNullOrWhiteSpace(item.WifiState)) lines.Add(Localization.Format(language, "HistoryWifi", item.WifiState));
            if (item.Events.Count > 0) lines.Add(Localization.Format(language, "HistoryEvents", String.Join(", ", item.Events.Select(delegate(string code) { return Localization.Event(language, code); }).ToArray())));
            lines.Add(Localization.Get(language, item.HasDataGap ? "HistoryGapNote" : item.RecoveredAt.HasValue ? "HistoryRecoveredNote" : "HistoryUnconfirmedNote"));
            detailsBox.Text = String.Join(Environment.NewLine, lines.ToArray());
        }

        private string StateLabel(string state)
        {
            string key = state == "OutageSuspected" ? "HistoryOutage" : state == "Degraded" ? "HistoryDegraded" : "HistoryPartial";
            return Localization.Get(language, key);
        }
        private string StatusLabel(ConnectionIncident item)
        {
            return Localization.Get(language, item.HasDataGap ? "HistoryGap" : item.RecoveredAt.HasValue ? "HistoryRecovered" : "HistoryUnconfirmed");
        }
        private string Duration(ConnectionIncident item)
        {
            TimeSpan span = (item.RecoveredAt.HasValue ? item.RecoveredAt.Value : item.LastAffected) - item.Start;
            if (span < TimeSpan.Zero) span = TimeSpan.Zero;
            if (item.RecoveredAt.HasValue && span < TimeSpan.FromSeconds(1)) span = TimeSpan.FromSeconds(5);
            return span.TotalMinutes >= 1 ? Localization.Format(language, "HistoryMinutes", Math.Round(span.TotalMinutes, 1)) : Localization.Format(language, "HistorySeconds", Math.Max(5, (int)Math.Round(span.TotalSeconds)));
        }
    }
}
