using System;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed partial class UninstallPage : UserControl
    {
        private readonly Label title = new Label { AutoSize = true, Font = new Font("Segoe UI", 21, FontStyle.Bold) };
        private readonly Label prompt = new Label { AutoSize = true };
        private readonly Label summary = new Label { AutoEllipsis = true, ForeColor = LiquidGlassTheme.SecondaryText };
        private readonly GlassButton refresh = new GlassButton();
        private readonly GlassComboBox filter = new GlassComboBox();
        private readonly TextBox search = new TextBox { BorderStyle = BorderStyle.FixedSingle };
        private readonly DataGridView grid = new DataGridView();
        private readonly SoftSurfacePanel card = new SoftSurfacePanel { Padding = new Padding(16, 10, 16, 10) };
        private readonly TextBox details = new TextBox { ReadOnly = true, Multiline = true, Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None };
        private readonly string[] columns = { "Name", "Publisher", "Date", "Size" };
        private AppLanguage language;
        private bool updating;
        private int sortColumn;
        private bool descending;

        internal UninstallPage(Func<Task<ApplicationInventoryResult>> source)
        {
            read = source;
            Dock = DockStyle.Fill;
            BackColor = LiquidGlassTheme.Window;
            ForeColor = LiquidGlassTheme.Text;
            Font = new Font("Segoe UI", 10);
            AutoScroll = true;
            AutoScrollMinSize = new Size(640, 490);
            search.BackColor = details.BackColor = grid.BackgroundColor = LiquidGlassTheme.GlassInset;
            search.ForeColor = details.ForeColor = ForeColor;
            grid.ReadOnly = grid.VirtualMode = true;
            grid.AllowUserToAddRows = grid.AllowUserToDeleteRows = grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = grid.MultiSelect = grid.EnableHeadersVisualStyles = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.GridColor = LiquidGlassTheme.WindowRaised;
            grid.ColumnHeadersHeight = 42;
            grid.RowTemplate.Height = 34;
            grid.ColumnHeadersDefaultCellStyle.BackColor = LiquidGlassTheme.WindowRaised;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = ForeColor;
            grid.DefaultCellStyle.BackColor = BackColor;
            grid.DefaultCellStyle.ForeColor = ForeColor;
            grid.DefaultCellStyle.SelectionBackColor = LiquidGlassTheme.NavigationActive;
            grid.DefaultCellStyle.SelectionForeColor = Color.White;
            foreach (var key in columns)
                grid.Columns.Add(new DataGridViewTextBoxColumn { SortMode = DataGridViewColumnSortMode.Programmatic,
                    FillWeight = key == "Name" ? 180 : 100, MinimumWidth = 100 });
            grid.CellValueNeeded += SupplyCell;
            grid.SelectionChanged += delegate { if (!updating) ShowDetails(); };
            grid.ColumnHeaderMouseClick += delegate(object sender, DataGridViewCellMouseEventArgs e)
            {
                descending = sortColumn == e.ColumnIndex && !descending;
                sortColumn = e.ColumnIndex;
                Render(false);
            };
            search.TextChanged += delegate { Render(false); };
            filter.SelectedIndexChanged += delegate { Render(false); };
            refresh.Click += delegate { Reload(); };
            card.Controls.Add(details);
            Controls.AddRange(new Control[] { title, prompt, search, filter, refresh, summary, grid, card });
            Resize += delegate { Arrange(); };
            Arrange();
            Localize(AppLanguage.English);
        }

        private void Arrange()
        {
            int width = Math.Max(640, ClientSize.Width) - 48;
            int height = Math.Max(490, ClientSize.Height);
            Point origin = AutoScrollPosition;
            int x = origin.X + 24, y = origin.Y;
            title.Location = new Point(x, y + 12);
            refresh.SetBounds(x + width - 178, y + 16, 178, 36);
            prompt.Location = new Point(x, y + 65);
            search.SetBounds(x, y + 90, width - 244, 30);
            filter.SetBounds(x + width - 230, y + 86, 230, 34);
            summary.SetBounds(x, y + 126, width, 26);
            grid.SetBounds(x, y + 156, width, height - 315);
            card.SetBounds(x, y + height - 145, width, 128);
        }

        private string LabelFor(string key) { return Localization.Get(language, "Uninstall" + key); }

        internal void Localize(AppLanguage value)
        {
            language = value;
            updating = true;
            title.Text = LabelFor("Tab");
            refresh.Text = LabelFor("Refresh");
            prompt.Text = search.AccessibleName = LabelFor("Search");
            int selected = filter.SelectedIndex;
            filter.Items.Clear();
            filter.Items.AddRange(new object[] { LabelFor("All"), LabelFor("Eligible"), LabelFor("Blocked") });
            filter.SelectedIndex = Math.Max(0, selected);
            for (int n = 0; n < columns.Length; n++) grid.Columns[n].HeaderText = LabelFor(columns[n]);
            updating = false;
            Render(true);
        }
    }
}
