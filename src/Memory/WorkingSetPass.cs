using System;
using System.Collections.Generic;
using System.Linq;

namespace NetworkMonitorApp
{
    internal sealed class WorkingSetPass
    {
        private readonly int currentPid, foregroundPid;
        private readonly bool foregroundFullScreen;
        private readonly List<MemoryProcessSnapshot> candidates;
        private readonly IMemoryProcesses processes;
        private readonly IMemoryEnvironment environment;
        private readonly IMemoryHelper adminHelper;
        private readonly IWorkingSetAccess access;

        internal WorkingSetPass(IMemoryProcesses processes, IMemoryEnvironment environment,
            IWorkingSetAccess access, IMemoryHelper adminHelper, IEnumerable<MemoryProcessSnapshot> processSnapshots)
        {
            this.processes = processes;
            this.environment = environment;
            this.access = access;
            this.adminHelper = adminHelper;
            currentPid = processes.CurrentId;
            foregroundPid = environment.ForegroundId;
            foregroundFullScreen = environment.FullScreen;
            candidates = processSnapshots
                .Where(delegate(MemoryProcessSnapshot item) { return MemoryOptimizerPolicy.CanTrimProcess(item.ProcessId, currentPid, foregroundPid, item.Name); })
                .OrderByDescending(delegate(MemoryProcessSnapshot item) { return item.WorkingSetBytes; })
                .Take(MemoryOptimizerPolicy.MaximumProcessesPerPass).ToList();
        }

        internal static bool CanStart(bool optimizing, bool gameSessionActive)
        {
            return !optimizing && !gameSessionActive;
        }

        internal static bool ShouldNotify(bool notify, int resultCount, long resultBytes)
        {
            return notify && resultCount > 0 && resultBytes >= 64L * 1024L * 1024L;
        }

        internal void Run(out long resultBytes, out int resultCount, out int measured, out Exception resultFailure)
        {
            long estimatedBytes = 0;
            measured = 0;
            int success = 0;
            Exception failure = null;
            try
            {
                List<MemoryProcessSnapshot> elevatedCandidates = new List<MemoryProcessSnapshot>();
                foreach (MemoryProcessSnapshot candidate in candidates)
                {
                    IntPtr handle = access.Open(candidate.ProcessId);
                    if (handle == IntPtr.Zero) { elevatedCandidates.Add(candidate); continue; }
                    try
                    {
                        if (!access.Matches(handle, candidate.StartTimeUtcTicks) || candidate.ProcessId == environment.ForegroundId) continue;
                        using (IMemoryProcess process = processes.Find(candidate.ProcessId))
                        {
                            long before = process.WorkingSet64;
                            if (!access.Trim(handle)) { elevatedCandidates.Add(candidate); continue; }
                            success++;
                            process.Refresh();
                            estimatedBytes += Math.Max(0, before - process.WorkingSet64);
                            measured++;
                        }
                    }
                    catch (InvalidOperationException) { }
                    catch (ArgumentException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                    finally { access.Release(handle); }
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

            resultBytes = estimatedBytes;
            resultCount = success;
            resultFailure = failure;
        }
    }
}
