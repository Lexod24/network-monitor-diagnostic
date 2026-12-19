using System;
using System.Diagnostics;
using System.Threading;
using System.ComponentModel;
using System.IO;

namespace NetworkMonitorApp
{
    internal sealed class WindowsUninstallProcessRunner : IUninstallProcessRunner
    {
        internal WindowsUninstallProcessRunner(Func<ProcessStartInfo, IStartedUninstaller> start)
        {
            this.start = start;
        }

        private readonly Func<ProcessStartInfo, IStartedUninstaller> start;
        internal WindowsUninstallProcessRunner() : this(StartWindows) { }

        private static IStartedUninstaller StartWindows(ProcessStartInfo info)
        {
            var process = Process.Start(info);
            return process == null ? null : new StartedUninstaller(process);
        }

        private sealed class StartedUninstaller : IStartedUninstaller
        {
            private readonly Process process;
            internal StartedUninstaller(Process process) { this.process = process; }
            public bool WaitForExit(int milliseconds) { return process.WaitForExit(milliseconds); }
            public void Dispose() { process.Dispose(); }
        }

        public ExecutionReason Run(UninstallPlan plan, ExecutableLease lease, CancellationToken cancel)
        {
            if (lease == null || !lease.IsOpen) return ExecutionReason.RunnerFailed;
            var info = new ProcessStartInfo
            {
                FileName = plan.Executable,
                Arguments = plan.Arguments,
                WorkingDirectory = Path.GetDirectoryName(plan.Executable),
                UseShellExecute = true,
                ErrorDialog = false
            };

            IStartedUninstaller child;
            try { child = start(info); }
            catch (Win32Exception error)
            {
                if (error.NativeErrorCode == 1223) return ExecutionReason.UacCancelled;
                throw;
            }
            finally { lease.Dispose(); }

            if (child == null) return ExecutionReason.Unconfirmed;
            using (child)
            {
                // A synchronous UAC prompt can delay Start itself. Bound only the subsequent wait.
                const int interval = 500;
                for (int remaining = 15 * 60 * 1000; remaining > 0; remaining -= interval)
                {
                    if (cancel.IsCancellationRequested) return ExecutionReason.WaitingCancelled;
                    if (child.WaitForExit(interval)) return ExecutionReason.None;
                }
                return ExecutionReason.TimedOut;
            }
        }
    }
}
