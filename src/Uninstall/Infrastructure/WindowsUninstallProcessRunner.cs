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

        public StartResult Start(UninstallPlan plan, ExecutableLease lease, UninstallOperationGate operation)
        {
            if (lease == null || !lease.IsOpen || plan == null ||
                (plan.Kind != PlanKind.Exe && plan.Kind != PlanKind.Msi) ||
                !String.Equals(lease.Path, plan.Executable, StringComparison.Ordinal) ||
                !String.Equals(Path.GetExtension(plan.Executable), ".exe", StringComparison.OrdinalIgnoreCase))
                return new StartResult(ExecutionReason.NotLaunched);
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
                    if (UninstallOperationGate.IsClosing || operation.Token.IsCancellationRequested)
                    {
                        operation.NotStarted();
                        return new StartResult(ExecutionReason.CancelledBeforeLaunch);
                    }
                    raw = start(info);
                }
                catch (Win32Exception error)
                {
                    if (error.NativeErrorCode != 1223) throw;
                    operation.NativeErrorCode = 1223;
                    operation.NotStarted();
                    return new StartResult(ExecutionReason.UacCancelled);
                }
                finally
                {
                    if (raw != null) operation.Started();
                    try { if (operation.Clock != null) operation.ReturnedAt = operation.Clock.Now; }
                    finally { lease.Dispose(); }
                }

                if (raw == null) return new StartResult(operation.Token.IsCancellationRequested ?
                    ExecutionReason.WaitingCancelled : ExecutionReason.Unconfirmed);
                operation.Stage = FailureStage.Wrapping;
                child = wrap(raw);
                if (child == null) return new StartResult(ExecutionReason.Unconfirmed);
                return new StartResult(ExecutionReason.None, child);
            }
            finally
            {
                if (child == null && raw != null)
                {
                    var stage = operation.Stage;
                    operation.Stage = FailureStage.Disposing;
                    raw.Dispose();
                    operation.Stage = stage;
                }
            }
        }
    }
}
