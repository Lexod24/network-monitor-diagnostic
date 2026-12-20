using System;
using System.Threading;

namespace NetworkMonitorApp
{
    internal interface IClock
    {
        // Monotonic elapsed time, independent of wall-clock changes.
        TimeSpan Now { get; }
    }

    internal interface IUninstallProcessRunner
    {
        ExecutionReason Run(UninstallPlan plan, ExecutableLease lease, UninstallOperationGate operation);
    }

    internal interface IStartedUninstaller : IDisposable
    {
        int ExitCode { get; }
        bool WaitForExit(int milliseconds);
    }
}
