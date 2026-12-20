using System;
using System.Diagnostics;
using System.Threading;
using System.ComponentModel;
using System.IO;

namespace NetworkMonitorApp
{
    internal sealed class WindowsUninstallProcessRunner : IUninstallProcessRunner
    {
        private readonly Func<ProcessStartInfo, IDisposable> start;
        private readonly Func<IDisposable, IStartedUninstaller> wrap;

        internal WindowsUninstallProcessRunner(Func<ProcessStartInfo, IDisposable> start,
            Func<IDisposable, IStartedUninstaller> wrap = null)
        {
            this.start = start;
            this.wrap = wrap ?? (raw => (IStartedUninstaller)raw);
        }

        internal WindowsUninstallProcessRunner() : this(Process.Start, raw => new StartedUninstaller((Process)raw)) { }

        private sealed class StartedUninstaller : IStartedUninstaller
        {
            private readonly Process process;
            internal StartedUninstaller(Process process) { this.process = process; }
            public int ExitCode { get { return process.ExitCode; } }
            public bool WaitForExit(int milliseconds) { return process.WaitForExit(milliseconds); }
            public void Dispose() { process.Dispose(); }
        }

        public ExecutionReason Run(UninstallPlan plan, ExecutableLease lease, UninstallOperationGate operation)
        {
            if (lease == null || !lease.IsOpen || plan == null ||
                (plan.Kind != PlanKind.Exe && plan.Kind != PlanKind.Msi) ||
                !String.Equals(lease.Path, plan.Executable, StringComparison.Ordinal) ||
                !String.Equals(Path.GetExtension(plan.Executable), ".exe", StringComparison.OrdinalIgnoreCase))
                return ExecutionReason.NotLaunched;
            var info = new ProcessStartInfo
            {
                FileName = plan.Executable,
                Arguments = plan.Arguments,
                WorkingDirectory = Path.GetDirectoryName(plan.Executable),
                UseShellExecute = true,
                ErrorDialog = false
            };

            IDisposable raw = null;
            IStartedUninstaller child = null;
            try
            {
                operation.Starting();
                try
                {
                    if (operation.Token.IsCancellationRequested)
                    {
                        operation.NotStarted();
                        return ExecutionReason.CancelledBeforeLaunch;
                    }
                    raw = start(info);
                }
                catch (Win32Exception error)
                {
                    if (error.NativeErrorCode != 1223) throw;
                    operation.NativeErrorCode = 1223;
                    operation.NotStarted();
                    return ExecutionReason.UacCancelled;
                }
                finally
                {
                    if (raw != null) operation.Started();
                    lease.Dispose();
                }

                if (raw == null) return operation.Token.IsCancellationRequested ?
                    ExecutionReason.WaitingCancelled : ExecutionReason.Unconfirmed;
                operation.Stage = FailureStage.Wrapping;
                child = wrap(raw);
                if (child == null) return ExecutionReason.Unconfirmed;
                operation.Stage = FailureStage.Waiting;
                const int interval = 500;
                for (int remaining = 15 * 60 * 1000; remaining > 0; remaining -= interval)
                {
                    if (operation.Token.IsCancellationRequested) return ExecutionReason.WaitingCancelled;
                    bool exited = child.WaitForExit(interval);
                    if (operation.Token.IsCancellationRequested) return ExecutionReason.WaitingCancelled;
                    if (!exited) continue;
                    operation.Stage = FailureStage.ReadingExitCode;
                    operation.ExitCode = child.ExitCode;
                    return ExecutionReason.None;
                }
                return ExecutionReason.TimedOut;
            }
            finally
            {
                var stage = operation.Stage;
                operation.Stage = FailureStage.Disposing;
                if (child != null) child.Dispose();
                else if (raw != null) raw.Dispose();
                operation.Stage = stage;
            }
        }
    }
}
