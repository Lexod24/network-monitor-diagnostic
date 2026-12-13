using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed partial class MemoryManagementPage
    {
        internal int? CurrentUsagePercent { get { return latestSnapshot == null ? (int?)null : (int?)latestSnapshot.LoadPercent; } }

        private void RefreshSnapshot()
        {
            MemorySnapshot snapshot = environment.Read();
            if (snapshot == null)
            {
                latestSnapshot = null;
                if (Visible)
                {
                    availableValue.Text = "—";
                    totalValue.Text = Localization.Pair(language, "Windows could not read memory status.", "Windows nu a putut citi starea memoriei.");
                }
                return;
            }
            latestSnapshot = snapshot;
            if (Visible && !adminHelper.IsConnected && !adminHelperButton.Enabled)
            {
                adminHelperButton.Enabled = true;
                adminHelperButton.Text = Localization.Pair(language, "Start Admin helper", "Pornește helperul Admin");
            }
            double availablePercent = MemoryText.AvailablePercent(snapshot);
            if (Visible)
            {
                availableValue.Text = MemoryText.Available(snapshot, language);
                totalValue.Text = MemoryText.Total(snapshot, language);
                usageValue.Text = MemoryText.Used(snapshot, availablePercent, language);
                detailsLabel.Text = MemoryText.Details(language);
                usageBar.UsedPercent = MemoryText.Bar(availablePercent);
            }
            schedule.Record(availablePercent);
            if (Visible)
            {
                historyChart.Values = schedule.History;
                UpdateStatusText();
            }

            if (schedule.RefreshDue)
            {
                RefreshProcessList();
            }
            if (schedule.ShouldRun(availablePercent, thresholdInput.Value, cooldownInput.Value, autoOptimize.Checked))
                OptimizeWorkingSets(true);
        }

    }
}
