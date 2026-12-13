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
        internal string OptimizeFromWidget()
        {
            OptimizeWorkingSets(false);
            return stateLabel == null ? String.Empty : stateLabel.Text;
        }

        private void OptimizeWorkingSets(bool automatic)
        {
            if (!WorkingSetPass.CanStart(optimizing, gameSessionActive)) return;
            if (!workingSetsCheckbox.Checked)
            {
                stateLabel.Text = language == AppLanguage.Romanian ? "Optimizarea seturilor de lucru este dezactivată." : "Working set optimization is disabled.";
                return;
            }
            WorkingSetPass pass = new WorkingSetPass(processes, environment, access, adminHelper, processSnapshots);
            AppLanguage operationLanguage = language;
            bool notify = showNotifications.Checked;
            optimizing = true;
            stateLabel.Text = operationLanguage == AppLanguage.Romanian ? "Se optimizează memoria în fundal…" : "Optimizing memory in the background…";
            bool queued = ThreadPool.QueueUserWorkItem(delegate
            {
                long resultBytes;
                int resultCount, measured;
                Exception resultFailure;
                pass.Run(out resultBytes, out resultCount, out measured, out resultFailure);
                PostToUi(delegate
                {
                    optimizing = false;
                    if (IsDisposed) return;
                    if (resultFailure != null)
                    {
                        stateLabel.Text = (operationLanguage == AppLanguage.Romanian ? "Optimizarea a eșuat: " : "Optimization failed: ") + resultFailure.Message;
                        return;
                    }
                    schedule.Completed();
                    string message = MemoryText.Result(resultBytes, resultCount, measured, operationLanguage);
                    stateLabel.Text = (automatic ? (operationLanguage == AppLanguage.Romanian ? "Optimizare automată · " : "Automatic optimization · ") : String.Empty) + message;
                    if (WorkingSetPass.ShouldNotify(notify, resultCount, resultBytes))
                    {
                        notificationIcon.BalloonTipTitle = operationLanguage == AppLanguage.Romanian ? "Network & System Monitor · Memorie" : "Network & System Monitor · Memory";
                        notificationIcon.BalloonTipText = MemoryText.Balloon(message);
                        notificationIcon.ShowBalloonTip(4000);
                    }
                    RefreshProcessList();
                    schedule.Refreshed();
                });
            });
            if (!queued)
            {
                optimizing = false;
                stateLabel.Text = operationLanguage == AppLanguage.Romanian ? "Optimizarea nu a putut porni în fundal." : "Memory optimization could not start in the background.";
            }
        }

        private void StartAdminHelper(object sender, EventArgs e)
        {
            adminHelperButton.Enabled = false;
            stateLabel.Text = language == AppLanguage.Romanian ? "Solicit aprobarea UAC pentru helperul de memorie..." : "Requesting UAC approval for the memory helper...";
            AppLanguage operationLanguage = language;
            bool queued = ThreadPool.QueueUserWorkItem(delegate
            {
                Exception failure = null;
                try
                {
                    if (IsDisposed) return;
                    adminHelper.Start();
                    if (IsDisposed) { adminHelper.Dispose(); return; }
                }
                catch (Exception ex) { failure = ex; try { adminHelper.Dispose(); } catch { } }
                Exception startFailure = failure;
                PostToUi(delegate
                {
                    if (IsDisposed) return;
                    if (startFailure == null)
                    {
                        adminHelperButton.Text = operationLanguage == AppLanguage.Romanian ? "Helper Admin activ" : "Admin helper active";
                        stateLabel.Text = operationLanguage == AppLanguage.Romanian
                            ? "Helperul rulează cu drepturi Administrator pentru această sesiune. Îl poți opri închizând aplicația."
                            : "The helper is elevated for this app session. Close the app to stop it.";
                        return;
                    }
                    adminHelperButton.Enabled = true;
                    stateLabel.Text = MemoryText.HelperFailure(startFailure, operationLanguage);
                });
            });
            if (!queued)
            {
                adminHelperButton.Enabled = true;
                stateLabel.Text = operationLanguage == AppLanguage.Romanian ? "Helperul Admin nu a putut porni în fundal." : "The Admin helper could not start in the background.";
            }
        }
    }
}
