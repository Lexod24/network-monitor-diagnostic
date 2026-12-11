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

        private void EvaluateAutomaticOptimization(MemorySnapshot snapshot, double availablePercent)
        {
            DateTime now = DateTime.Now;
            int threshold = Decimal.ToInt32(thresholdInput.Value);
            if (availablePercent < threshold)
            {
                if (!lowMemorySince.HasValue) lowMemorySince = now;
            }
            else lowMemorySince = null;

            bool fullScreen = IsForegroundFullScreen();
            if (!MemoryOptimizerPolicy.ShouldOptimize(autoOptimize.Checked, availablePercent, threshold, lowMemorySince,
                now, lastOptimization, Decimal.ToInt32(cooldownInput.Value), fullScreen)) return;
            OptimizeWorkingSets(true);
        }

        private void OptimizeWorkingSets(bool automatic)
        {
            if (optimizing || gameSessionActive) return;
            if (!workingSetsCheckbox.Checked)
            {
                stateLabel.Text = language == AppLanguage.Romanian ? "Optimizarea seturilor de lucru este dezactivată." : "Working set optimization is disabled.";
                return;
            }
            int currentPid = Process.GetCurrentProcess().Id;
            int foregroundPid = GetForegroundProcessId();
            bool foregroundFullScreen = IsForegroundFullScreen();
            AppLanguage operationLanguage = language;
            bool notify = showNotifications.Checked;
            List<MemoryProcessSnapshot> candidates = processSnapshots
                .Where(delegate(MemoryProcessSnapshot item) { return MemoryOptimizerPolicy.CanTrimProcess(item.ProcessId, currentPid, foregroundPid, item.Name); })
                .OrderByDescending(delegate(MemoryProcessSnapshot item) { return item.WorkingSetBytes; })
                .Take(MemoryOptimizerPolicy.MaximumProcessesPerPass).ToList();
            optimizing = true;
            stateLabel.Text = operationLanguage == AppLanguage.Romanian ? "Se optimizează memoria în fundal…" : "Optimizing memory in the background…";
            bool queued = ThreadPool.QueueUserWorkItem(delegate
            {
                long estimatedBytes = 0;
                int measured = 0;
                int success = 0;
                Exception failure = null;
                try
                {
                    List<MemoryProcessSnapshot> elevatedCandidates = new List<MemoryProcessSnapshot>();
                    foreach (MemoryProcessSnapshot candidate in candidates)
                    {
                        IntPtr handle = OpenProcess(0x0100 | 0x1000, false, candidate.ProcessId);
                        if (handle == IntPtr.Zero) { elevatedCandidates.Add(candidate); continue; }
                        try
                        {
                            if (!MatchesCreationTime(handle, candidate.StartTimeUtcTicks) || candidate.ProcessId == GetForegroundProcessId()) continue;
                            using (Process process = Process.GetProcessById(candidate.ProcessId))
                            {
                                long before = process.WorkingSet64;
                                if (!EmptyWorkingSet(handle)) { elevatedCandidates.Add(candidate); continue; }
                                success++;
                                process.Refresh();
                                estimatedBytes += Math.Max(0, before - process.WorkingSet64);
                                measured++;
                            }
                        }
                        catch (InvalidOperationException) { }
                        catch (ArgumentException) { }
                        catch (System.ComponentModel.Win32Exception) { }
                        finally { CloseHandle(handle); }
                    }
                    if (adminHelper.IsConnected && elevatedCandidates.Count > 0)
                    {
                        MemoryAdminTrimResult elevated = adminHelper.Trim(currentPid, foregroundPid, foregroundFullScreen, elevatedCandidates.ToArray());
                        success += elevated.ProcessCount;
                        measured += elevated.MeasuredCount;
                        estimatedBytes += elevated.EstimatedBytes;
                    }
                }
                catch (Exception ex) { failure = ex; }

                long resultBytes = estimatedBytes;
                int resultCount = success;
                Exception resultFailure = failure;
                PostToUi(delegate
                {
                    optimizing = false;
                    if (IsDisposed) return;
                    if (resultFailure != null)
                    {
                        stateLabel.Text = (operationLanguage == AppLanguage.Romanian ? "Optimizarea a eșuat: " : "Optimization failed: ") + resultFailure.Message;
                        return;
                    }
                    lastOptimization = DateTime.Now;
                    lowMemorySince = null;
                    string amount = MemoryOptimizerPolicy.FormatBytes(resultBytes, operationLanguage);
                    string message = resultCount == 0
                        ? (operationLanguage == AppLanguage.Romanian ? "Nu am putut elibera seturi de lucru: procesele eligibile sunt protejate sau nu permit accesul." : "No working sets were trimmed: eligible processes were protected or denied access.")
                        : (operationLanguage == AppLanguage.Romanian ? "RAM rezident eliberat estimativ: " : "Estimated resident RAM reclaimed: ") + amount + " · " + resultCount + (operationLanguage == AppLanguage.Romanian ? " procese de fundal" : " background processes");
                    if (measured < resultCount) message += " · " + Localization.Pair(operationLanguage, "Partial measurement", "Măsurare parțială");
                    stateLabel.Text = (automatic ? (operationLanguage == AppLanguage.Romanian ? "Optimizare automată · " : "Automatic optimization · ") : String.Empty) + message;
                    if (notify && resultCount > 0 && resultBytes >= 64L * 1024L * 1024L)
                    {
                        notificationIcon.BalloonTipTitle = operationLanguage == AppLanguage.Romanian ? "Network & System Monitor · Memorie" : "Network & System Monitor · Memory";
                        notificationIcon.BalloonTipText = message.Length > 240 ? message.Substring(0, 237) + "..." : message;
                        notificationIcon.ShowBalloonTip(4000);
                    }
                    RefreshProcessList();
                    lastProcessRefresh = DateTime.Now;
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
                    System.ComponentModel.Win32Exception win32 = startFailure as System.ComponentModel.Win32Exception;
                    stateLabel.Text = win32 != null && win32.NativeErrorCode == 1223
                        ? (operationLanguage == AppLanguage.Romanian ? "Solicitarea UAC a fost anulată; optimizarea normală rămâne disponibilă." : "UAC was cancelled; standard optimization remains available.")
                        : (operationLanguage == AppLanguage.Romanian ? "Helperul Admin nu a putut porni: " : "The Admin helper could not start: ") + startFailure.Message;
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
