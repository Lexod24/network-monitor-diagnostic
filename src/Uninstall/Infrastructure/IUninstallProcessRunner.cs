using System;
using System.Threading;

namespace NetworkMonitorApp
{
    internal interface IClock
    {
        // Monotonic elapsed time, independent of wall-clock changes.
        TimeSpan Now { get; }
    }

    internal sealed class StartResult
    {
        internal readonly ExecutionReason Reason;
        internal readonly IStartedUninstaller Child;

        internal StartResult(ExecutionReason reason, IStartedUninstaller child = null)
        {
            Reason = reason;
            Child = child;
        }
    }

    internal interface IUninstallProcessRunner
    {
        StartResult Start(UninstallPlan plan, ExecutableLease lease, UninstallOperationGate operation);
    }

    internal interface IStartedUninstaller : IDisposable
    {
        int ExitCode { get; }
        bool WaitForExit(int milliseconds);
    }
}
