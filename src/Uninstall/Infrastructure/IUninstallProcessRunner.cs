using System;

namespace NetworkMonitorApp
{
    internal interface IClock
    {
        // Monotonic elapsed time, independent of wall-clock changes.
        TimeSpan Now { get; }
    }

    internal interface IUninstallProcessRunner
    {
        // Synchronous contract: return only when the operation is no longer active.
        void Run(UninstallPlan plan);
    }
}
