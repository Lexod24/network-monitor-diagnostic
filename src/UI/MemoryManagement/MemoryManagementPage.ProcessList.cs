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
        private void RefreshProcessList()
        {
            if (IsDisposed || Interlocked.Exchange(ref processRefreshInProgress, 1) != 0) return;
            lastProcessRefresh = DateTime.Now;
            try
            {
                int currentProcessId;
                using (Process currentProcess = Process.GetCurrentProcess()) currentProcessId = currentProcess.Id;
                bool queued = ThreadPool.QueueUserWorkItem(delegate
                {
                    try
                    {
                        List<MemoryProcessSnapshot> current = new List<MemoryProcessSnapshot>();
                        foreach (Process process in Process.GetProcesses())
                        {
                            try
                            {
                                bool hasUserWindow = false;
                                try { hasUserWindow = process.MainWindowHandle != IntPtr.Zero && !String.IsNullOrWhiteSpace(process.MainWindowTitle); } catch { }
                                string name = process.ProcessName;
                                int processId = process.Id;
                                current.Add(new MemoryProcessSnapshot
                                {
                                    ProcessId = processId,
                                    Name = name,
                                    WorkingSetBytes = process.WorkingSet64,
                                    PrivateBytes = process.PrivateMemorySize64,
                                    StartTimeUtcTicks = process.StartTime.ToUniversalTime().Ticks,
                                    HasUserWindow = hasUserWindow,
                                    CanClose = MemoryOptimizerPolicy.CanCloseApplication(processId, currentProcessId, name, hasUserWindow)
                                });
                            }
                            catch { }
                            finally { try { process.Dispose(); } catch { } }
                        }

                        List<MemoryProcessSnapshot> topProcesses = current
                            .OrderByDescending(delegate(MemoryProcessSnapshot item) { return item.WorkingSetBytes; })
                            .Take(10)
                            .ToList();
                        if (IsDisposed || !IsHandleCreated)
                        {
                            Interlocked.Exchange(ref processRefreshInProgress, 0);
                            return;
                        }

                        bool posted = false;
                        try
                        {
                            BeginInvoke(new MethodInvoker(delegate
                            {
                                try
                                {
                                    if (!IsDisposed && !processGrid.IsDisposed) ApplyProcessList(topProcesses);
                                }
                                finally { Interlocked.Exchange(ref processRefreshInProgress, 0); }
                            }));
                            posted = true;
                        }
                        catch (InvalidOperationException) { }
                        finally
                        {
                            if (!posted) Interlocked.Exchange(ref processRefreshInProgress, 0);
                        }
                    }
                    catch { Interlocked.Exchange(ref processRefreshInProgress, 0); }
                });
                if (!queued) Interlocked.Exchange(ref processRefreshInProgress, 0);
            }
            catch { Interlocked.Exchange(ref processRefreshInProgress, 0); }
        }

        private void ApplyProcessList(List<MemoryProcessSnapshot> snapshots)
        {
            processSnapshots.Clear();
            processSnapshots.AddRange(snapshots);
            if (!Visible)
            {
                processGridNeedsRefresh = true;
                return;
            }
            RenderProcessGrid(processSnapshots);
        }

        private void RenderProcessGrid(IList<MemoryProcessSnapshot> snapshots)
        {
            if (IsDisposed || processGrid.IsDisposed || !Visible)
            {
                processGridNeedsRefresh = true;
                return;
            }
            int selectedProcessId = GetSelectedProcessId();
            int firstVisibleRow = processGrid.Rows.Count == 0 ? 0 : Math.Max(0, processGrid.FirstDisplayedScrollingRowIndex);
            processGrid.SuspendLayout();
            try
            {
                processGrid.Rows.Clear();
                foreach (MemoryProcessSnapshot item in snapshots)
                {
                    int rowIndex = processGrid.Rows.Add(item.Name, MemoryOptimizerPolicy.FormatBytes(item.WorkingSetBytes, language), MemoryOptimizerPolicy.FormatBytes(item.PrivateBytes, language), item.ProcessId.ToString(CultureInfo.InvariantCulture));
                    processGrid.Rows[rowIndex].Tag = item;
                    if (!item.CanClose) processGrid.Rows[rowIndex].Cells[0].ToolTipText = Localization.Pair(language, "This process has no safely closable app window or is protected by Windows.", "Acest proces nu are o fereastră de aplicație închisă în siguranță sau este protejat de Windows.");
                }
                processGrid.ClearSelection();
                if (processGrid.Rows.Count > 0)
                {
                    processGrid.CurrentCell = null;
                    int lastFirstVisible = Math.Max(0, processGrid.Rows.Count - Math.Max(1, processGrid.DisplayedRowCount(false)));
                    int restoredRow = Math.Min(firstVisibleRow, lastFirstVisible);
                    try { processGrid.FirstDisplayedScrollingRowIndex = restoredRow; } catch (InvalidOperationException) { }
                    if (selectedProcessId > 0)
                    {
                        foreach (DataGridViewRow row in processGrid.Rows)
                        {
                            MemoryProcessSnapshot item = row.Tag as MemoryProcessSnapshot;
                            if (item != null && item.ProcessId == selectedProcessId)
                            {
                                row.Selected = true;
                                processGrid.CurrentCell = row.Cells[0];
                                break;
                            }
                        }
                    }
                }
            }
            finally { processGrid.ResumeLayout(false); }
            processGridNeedsRefresh = false;
            processGrid.Invalidate();
            UpdateCloseApplicationButton();
        }

        private int GetSelectedProcessId()
        {
            if (processGrid.SelectedRows.Count == 0) return 0;
            MemoryProcessSnapshot item = processGrid.SelectedRows[0].Tag as MemoryProcessSnapshot;
            return item == null ? 0 : item.ProcessId;
        }

        private void UpdateCloseApplicationButton()
        {
            if (closeApplicationButton == null || closeApplicationButton.IsDisposed) return;
            MemoryProcessSnapshot selected = processGrid.SelectedRows.Count == 0 ? null : processGrid.SelectedRows[0].Tag as MemoryProcessSnapshot;
            closeApplicationButton.Enabled = !closingApplication && selected != null && selected.CanClose;
            closeApplicationButton.ForeColor = closeApplicationButton.Enabled ? LiquidGlassTheme.Text : LiquidGlassTheme.MutedText;
        }
    }
}
