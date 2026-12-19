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
        ExecutionReason Run(UninstallPlan plan, ExecutableLease lease, CancellationToken cancel);
    }

    internal interface IStartedUninstaller : IDisposable
    {
        bool WaitForExit(int milliseconds);
    }
}
