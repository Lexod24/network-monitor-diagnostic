using System;
using System.Collections.Generic;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal sealed partial class UninstallPage
    {
        private List<ApplicationDecision> rows = new List<ApplicationDecision>();

        private ApplicationDecision Current
        {
            get
            {
                int index = grid.CurrentCell == null ? -1 : grid.CurrentCell.RowIndex;
                return index < 0 || index >= rows.Count ? null : rows[index];
            }
        }

        private void Render(bool preserveScroll)
        {
            if (updating) return;
            if (loading || failed || data == null)
            {
                summary.Text = loading ? LabelFor("Loading") : failed ? LabelFor("Error") : "";
                grid.Enabled = card.Visible = false;
                if (failed) grid.Visible = false;
                return;
            }
            updating = true;
            var selected = Current == null ? null : Current.Application.Identity;
            int top = preserveScroll && grid.RowCount > 0 ? grid.FirstDisplayedScrollingRowIndex : 0;
            rows = ApplicationListQuery.Select(data, search.Text, filter.SelectedIndex, sortColumn, descending);
            grid.Visible = grid.Enabled = true;
            grid.RowCount = rows.Count;
            foreach (DataGridViewColumn col in grid.Columns)
                col.HeaderCell.SortGlyphDirection = col.Index != sortColumn ? SortOrder.None :
                    descending ? SortOrder.Descending : SortOrder.Ascending;
            if (rows.Count > 0)
            {
                int index = rows.FindIndex(item => Same(item.Application.Identity, selected));
                grid.CurrentCell = grid[0, Math.Max(0, index)];
                if (top >= 0) grid.FirstDisplayedScrollingRowIndex = Math.Min(top, rows.Count - 1);
            }
            grid.Invalidate();
            summary.Text = rows.Count == 0 ? LabelFor("Empty") : Localization.Format(language, "UninstallCount", rows.Count);
            updating = false;
            ShowDetails();
        }

        private static bool Same(ApplicationIdentity a, ApplicationIdentity b)
        {
            return b != null && a.Hive == b.Hive && a.View == b.View &&
                String.Equals(a.SubKey, b.SubKey, StringComparison.OrdinalIgnoreCase);
        }

        private void SupplyCell(object sender, DataGridViewCellValueEventArgs e)
        {
            if (e.RowIndex < 0 || e.RowIndex >= rows.Count) return;
            var app = rows[e.RowIndex].Application;
            switch (e.ColumnIndex)
            {
                case 0: e.Value = "◈  " + app.DisplayName; break;
                case 1: e.Value = app.Publisher ?? "—"; break;
                case 2: e.Value = ApplicationListQuery.Date(app.InstallDate, language); break;
                case 3: e.Value = ApplicationListQuery.Size(app.EstimatedSizeBytes, language); break;
            }
        }

        private void ShowDetails()
        {
            var item = Current;
            card.Visible = item != null && !loading && !failed;
            if (item == null) { details.Clear(); return; }
            var app = item.Application;
            var id = app.Identity;
            string source = (id.Hive == RegistryHive.CurrentUser ? "HKCU" : "HKLM") +
                (id.View == RegistryView.Registry64 ? " · 64" : " · 32");
            string status = (item.CanUninstall ? "" : LabelFor("Blocked") + " · ") + LabelFor(item.Reason.ToString());
            details.Lines = new[] {
                app.DisplayName + "   ·   " + status,
                LabelFor("Publisher") + ": " + (app.Publisher ?? "—") + "    ·    " + LabelFor("Version") + ": " + (app.DisplayVersion ?? "—"),
                LabelFor("Date") + ": " + ApplicationListQuery.Date(app.InstallDate, language) +
                    "    ·    " + LabelFor("Size") + ": " + ApplicationListQuery.Size(app.EstimatedSizeBytes, language),
                LabelFor("Source") + ": " + source,
                LabelFor("Location") + ": " + ApplicationListQuery.Location(app.InstallLocation)
            };
        }
    }
}
