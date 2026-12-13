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
        private void CloseSelectedApplication(object sender, EventArgs e)
        {
            MemoryProcessSnapshot selected = processGrid.SelectedRows.Count == 0 ? null : processGrid.SelectedRows[0].Tag as MemoryProcessSnapshot;
            if (selected == null || !selected.CanClose || closingApplication) return;
            bool ro = language == AppLanguage.Romanian;
            string prompt = ro
                ? "Se va cere aplicației „" + selected.Name + "” să se închidă normal. Dacă are date nesalvate, poate afișa propria întrebare de salvare. Continui?"
                : "“" + selected.Name + "” will receive a normal close request. If it has unsaved work, it may show its own save prompt. Continue?";
            if (GlassMessageDialog.Show(this, prompt, ro ? "Închide aplicația" : "Close application", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes) return;

            closingApplication = true;
            UpdateCloseApplicationButton();
            stateLabel.Text = ro ? "Se solicită închiderea normală a aplicației..." : "Requesting a normal application close...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool exited, askForce;
                string failure;
                applications.RequestClose(selected, ro, out exited, out askForce, out failure);
                PostToUi(delegate
                {
                    if (askForce) ConfirmForceTermination(selected, ro);
                    else FinishApplicationClose(selected, exited, failure, ro);
                });
            });
        }

        private void ConfirmForceTermination(MemoryProcessSnapshot selected, bool ro)
        {
            string prompt = String.Format(Localization.CultureFor(language), Localization.Pair(language,
                "“{0}” is still running. Force stopping it may lose unsaved work. Do you want to force stop it?", "Aplicația „{0}” încă rulează. Oprirea forțată poate duce la pierderea datelor nesalvate. Vrei să forțezi oprirea?"), selected.Name);
            if (GlassMessageDialog.Show(this, prompt, Localization.Pair(language, "Confirm force stop", "Confirmă oprirea forțată"), MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                FinishApplicationClose(selected, false, ro ? "Aplicația a rămas deschisă la cererea ta." : "The app was left running as requested.", ro);
                return;
            }

            stateLabel.Text = ro ? "Se încearcă oprirea forțată..." : "Attempting force stop...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool exited;
                string failure;
                applications.ForceClose(selected, ro, out exited, out failure);
                PostToUi(delegate { FinishApplicationClose(selected, exited, failure, ro); });
            });
        }

        private void FinishApplicationClose(MemoryProcessSnapshot selected, bool exited, string failure, bool ro)
        {
            closingApplication = false;
            RefreshProcessList();
            stateLabel.Text = failure ?? (exited
                ? (ro ? "Aplicația „" + selected.Name + "” s-a închis." : "“" + selected.Name + "” closed.")
                : (ro ? "Procesul încă rulează; nu a fost oprit." : "The process is still running; it was not stopped."));
            UpdateCloseApplicationButton();
        }

        private void PostToUi(MethodInvoker callback)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try { BeginInvoke(callback); }
            catch (InvalidOperationException) { }
        }
    }
}
