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
        internal AppLanguage Language
        {
            get { return language; }
            set { language = value; historyChart.Language = value; RefreshLanguage(); }
        }

        private void RefreshLanguage()
        {
            heading.Text = Localization.Pair(language, "Memory", "Memoria RAM");
            subtitle.Text = Localization.Pair(language, "Monitor RAM and trim inactive apps only when memory pressure is sustained.", "Monitorizează RAM-ul și eliberează memoria aplicațiilor inactive numai când este nevoie.");
            optimizeButton.Text = Localization.Pair(language, "Optimize now", "Optimizează acum");
            totalValue.Text = Localization.Pair(language, "of total physical memory", "din memoria fizică totală");
            areasHeading.Text = Localization.Pair(language, "Areas", "Zone");
            workingSetsCheckbox.Text = Localization.Pair(language, "Working sets", "Seturi de lucru");
            workingSetsHelp.Text = Localization.Pair(language, "Trim resident pages from background apps. Apps stay open; some data may reload more slowly.", "Eliberează pagini rezidente din aplicațiile de fundal. Nu închide programe; unele date pot fi reîncărcate mai lent.");
            adminAreaHeading.Text = Localization.Pair(language, "The Admin helper can trim background apps denied to normal access. Windows manages its own caches; they are not forcibly purged.", "Helperul Admin poate optimiza aplicații de fundal la care accesul normal este refuzat. Cache-urile Windows sunt gestionate de sistem și nu sunt golite forțat.");
            adminHelperButton.Text = adminHelper.IsConnected ? Localization.Pair(language, "Admin helper active", "Helper Admin activ") : Localization.Pair(language, "Start Admin helper", "Pornește helperul Admin");
            adminHelperButton.Enabled = !adminHelper.IsConnected;
            closeApplicationButton.Text = Localization.Pair(language, "Close selected app", "Închide aplicația selectată");
            closeApplicationTip.SetToolTip(closeApplicationButton, Localization.Pair(language, "Only apps with a user window can be closed. A normal close is attempted first; force stop needs separate confirmation.", "Închide numai aplicațiile cu fereastră. Mai întâi încearcă salvarea normală; oprirea forțată cere o confirmare separată."));
            autoHeading.Text = Localization.Pair(language, "Auto optimize", "Optimizare automată");
            autoOptimize.Text = Localization.Pair(language, "When available RAM stays below threshold", "Când RAM-ul disponibil scade sub prag");
            thresholdCaption.Text = Localization.Pair(language, "Available RAM threshold (%)", "Prag RAM disponibil (%)");
            cooldownCaption.Text = Localization.Pair(language, "Minimum interval between optimizations (minutes)", "Interval minim între optimizări (minute)");
            showNotifications.Text = Localization.Pair(language, "Notify when memory is reclaimed", "Notifică atunci când se eliberează memorie");
            processHeading.Text = Localization.Pair(language, "Largest processes", "Procese cu cel mai mare consum RAM");
            processGrid.Columns[0].HeaderText = Localization.Pair(language, "Process", "Proces");
            processGrid.Columns[1].HeaderText = Localization.Pair(language, "Working set", "Memorie rezidentă");
            processGrid.Columns[2].HeaderText = Localization.Pair(language, "Private memory", "Memorie privată");
            processGrid.Columns[3].HeaderText = "PID";
            UpdateStatusText();
        }

        private void UpdateStatusText()
        {
            if (optimizing) return;
            bool ro = language == AppLanguage.Romanian;
            if (gameSessionActive)
            {
                stateLabel.Text = ro ? "Optimizarea RAM este suspendată cât timp rulează jocul." : "RAM optimization is paused while the game is running.";
                return;
            }
            if (!autoOptimize.Checked)
            {
                stateLabel.Text = ro ? "Optimizarea automată este oprită. Optimizează manual sau activeaz-o pentru curățare la prag." : "Automatic optimization is off. Optimize manually or enable it to trim at the threshold.";
                return;
            }
            if (!workingSetsCheckbox.Checked)
            {
                stateLabel.Text = ro ? "Seturile de lucru sunt dezactivate; nu se va elibera automat memoria aplicațiilor." : "Working sets are disabled; app memory will not be trimmed automatically.";
                return;
            }
            if (latestSnapshot == null) return;
            stateLabel.Text = String.Format(CultureInfo.CurrentCulture,
                ro ? "Activă: declanșează sub {0}% RAM disponibil timp de {1} secunde; interval minim {2} minute. Nu închide aplicații și ocolește fereastra din prim-plan." : "Armed: triggers below {0}% available RAM for {1} seconds; minimum interval {2} minutes. Apps stay open; the foreground window is skipped.",
                thresholdInput.Value, MemoryOptimizerPolicy.LowMemoryDurationSeconds, cooldownInput.Value);
        }
    }
}
