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
            MemorySnapshot snapshot = ReadMemorySnapshot();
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
            double availablePercent = snapshot.TotalBytes == 0 ? 0 : snapshot.AvailableBytes * 100.0 / snapshot.TotalBytes;
            if (Visible)
            {
                availableValue.Text = MemoryOptimizerPolicy.FormatBytes(snapshot.AvailableBytes, language) + " " + Localization.Pair(language, "available", "disponibili");
                totalValue.Text = MemoryOptimizerPolicy.FormatBytes(snapshot.TotalBytes, language) + " " + Localization.Pair(language, "total RAM", "memorie totală");
                usageValue.Text = Localization.Pair(language, "In use: ", "Utilizată: ") + MemoryOptimizerPolicy.FormatBytes((double)(snapshot.TotalBytes - Math.Min(snapshot.TotalBytes, snapshot.AvailableBytes)), language) + " · " + (100.0 - availablePercent).ToString("0", Localization.CultureFor(language)) + "%";
                detailsLabel.Text = Localization.Pair(language, "Available memory includes cached pages Windows can reuse without writing them to disk.", "Memoria disponibilă include pagini cache pe care Windows le poate reutiliza fără scriere pe disc.");
                usageBar.UsedPercent = Math.Max(0, Math.Min(100, 100 - availablePercent));
            }
            history.Add(100 - availablePercent);
            if (history.Count > 60) history.RemoveAt(0);
            if (Visible)
            {
                historyChart.Values = history.ToArray();
                UpdateStatusText();
            }

            if ((DateTime.Now - lastProcessRefresh).TotalSeconds >= 5)
            {
                RefreshProcessList();
            }
            EvaluateAutomaticOptimization(snapshot, availablePercent);
        }

        private static MemorySnapshot ReadMemorySnapshot()
        {
            MemoryStatusEx status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx)) };
            if (!GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0) return null;
            return new MemorySnapshot { TotalBytes = status.TotalPhys, AvailableBytes = Math.Min(status.AvailPhys, status.TotalPhys), LoadPercent = status.MemoryLoad, Timestamp = DateTime.Now };
        }
    }
}
