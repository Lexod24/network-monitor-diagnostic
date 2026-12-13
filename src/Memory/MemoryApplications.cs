using System;
using System.Collections.Generic;
using System.Linq;

namespace NetworkMonitorApp
{
    internal sealed class MemoryApplications
    {
        private readonly IMemoryProcesses processes;
        internal MemoryApplications(IMemoryProcesses processes) { this.processes = processes; }

        internal List<MemoryProcessSnapshot> Largest(int currentProcessId)
        {
            List<MemoryProcessSnapshot> current = new List<MemoryProcessSnapshot>();
            foreach (IMemoryProcess process in processes.All())
            {
                try
                {
                    bool hasUserWindow = false;
                    try { hasUserWindow = process.HasWindow; } catch { }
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

            return current
                .OrderByDescending(delegate(MemoryProcessSnapshot item) { return item.WorkingSetBytes; })
                .Take(10)
                .ToList();
        }

        internal void RequestClose(MemoryProcessSnapshot selected, bool ro,
            out bool exited, out bool askForce, out string failure)
        {
            exited = false;
            askForce = false;
            failure = null;
            try
            {
                using (IMemoryProcess process = processes.Find(selected.ProcessId))
                {
                    if (!MatchesSnapshot(process, selected)) failure = ro ? "Aplicația s-a închis deja sau procesul s-a schimbat." : "The app has already exited or the process changed.";
                    else if (!process.CloseMainWindow()) failure = ro ? "Windows nu a putut trimite cererea de închidere normală." : "Windows could not send the normal close request.";
                    else
                    {
                        exited = process.WaitForExit(5000);
                        if (!exited)
                        {
                            bool stillHasWindow = false;
                            try { stillHasWindow = process.HasWindow; } catch { }
                            askForce = stillHasWindow;
                            if (!stillHasWindow) failure = ro
                                ? "Fereastra s-a închis, dar aplicația a rămas în fundal; nu am oprit-o forțat."
                                : "The window closed, but the app stayed in the background; it was not force-stopped.";
                        }
                    }
                }
            }
            catch (Exception ex) { failure = ro ? "Închiderea normală a eșuat: " + ex.Message : "The normal close failed: " + ex.Message; }
        }

        internal void ForceClose(MemoryProcessSnapshot selected, bool ro, out bool exited, out string failure)
        {
            exited = false;
            failure = null;
            try
            {
                using (IMemoryProcess process = processes.Find(selected.ProcessId))
                {
                    if (!MatchesSnapshot(process, selected)) failure = ro ? "Aplicația s-a închis deja sau procesul s-a schimbat." : "The app has already exited or the process changed.";
                    else { process.Kill(); exited = process.WaitForExit(5000); }
                }
            }
            catch (Exception ex) { failure = ro ? "Oprirea forțată a eșuat: " + ex.Message : "Force stop failed: " + ex.Message; }
        }

        private bool MatchesSnapshot(IMemoryProcess process, MemoryProcessSnapshot snapshot)
        {
            try
            {
                int id = process.Id;
                return snapshot.CanClose && !process.HasExited && id == snapshot.ProcessId &&
                    process.StartTime.ToUniversalTime().Ticks == snapshot.StartTimeUtcTicks &&
                    MemoryOptimizerPolicy.CanCloseApplication(id, processes.CurrentId, process.ProcessName, process.HasWindow);
            }
            catch { return false; }
        }
    }
}
