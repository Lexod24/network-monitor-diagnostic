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
                bool exited = false;
                bool askForce = false;
                string failure = null;
                try
                {
                    using (Process process = Process.GetProcessById(selected.ProcessId))
                    {
                        if (!MatchesSnapshot(process, selected)) failure = ro ? "Aplicația s-a închis deja sau procesul s-a schimbat." : "The app has already exited or the process changed.";
                        else if (!process.CloseMainWindow()) failure = ro ? "Windows nu a putut trimite cererea de închidere normală." : "Windows could not send the normal close request.";
                        else
                        {
                            exited = process.WaitForExit(5000);
                            if (!exited)
                            {
                                bool stillHasWindow = false;
                                try { stillHasWindow = process.MainWindowHandle != IntPtr.Zero && !String.IsNullOrWhiteSpace(process.MainWindowTitle); } catch { }
                                askForce = stillHasWindow;
                                if (!stillHasWindow) failure = ro
                                    ? "Fereastra s-a închis, dar aplicația a rămas în fundal; nu am oprit-o forțat."
                                    : "The window closed, but the app stayed in the background; it was not force-stopped.";
                            }
                        }
                    }
                }
                catch (Exception ex) { failure = ro ? "Închiderea normală a eșuat: " + ex.Message : "The normal close failed: " + ex.Message; }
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
                bool exited = false;
                string failure = null;
                try
                {
                    using (Process process = Process.GetProcessById(selected.ProcessId))
                    {
                        if (!MatchesSnapshot(process, selected)) failure = ro ? "Aplicația s-a închis deja sau procesul s-a schimbat." : "The app has already exited or the process changed.";
                        else { process.Kill(); exited = process.WaitForExit(5000); }
                    }
                }
                catch (Exception ex) { failure = ro ? "Oprirea forțată a eșuat: " + ex.Message : "Force stop failed: " + ex.Message; }
                PostToUi(delegate { FinishApplicationClose(selected, exited, failure, ro); });
            });
        }

        private static bool MatchesSnapshot(Process process, MemoryProcessSnapshot snapshot)
        {
            try
            {
                return !process.HasExited && process.Id == snapshot.ProcessId &&
                    process.StartTime.ToUniversalTime().Ticks == snapshot.StartTimeUtcTicks &&
                    process.MainWindowHandle != IntPtr.Zero && !String.IsNullOrWhiteSpace(process.MainWindowTitle);
            }
            catch { return false; }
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
