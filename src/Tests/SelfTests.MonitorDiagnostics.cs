using System;
using System.Threading;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class WatchProbe : IStartedUninstaller, ITargetedApplicationReader
        {
            internal IStartedUninstaller Child;
            internal UninstallOperationGate Gate;
            internal CancellationTokenSource Stop;
            internal OperationStatus Timeout;
            internal Action AtTimeout;

            public TargetedResult Read(ApplicationIdentity id) { return TargetedResult.Present; }
            public int ExitCode { get { return Child.ExitCode; } }
            public void Dispose() { Child.Dispose(); }
            public bool WaitForExit(int ms)
            {
                var status = UninstallOperationGate.Status(Gate.Id);
                if (status.State != UninstallOutcome.TimedOut) return Child.WaitForExit(ms);
                Timeout = status;
                if (AtTimeout != null) AtTimeout();
                Stop.Cancel();
                return false;
            }

            internal OperationStatus Observe(UninstallHandoff original, FakeUninstallProcessRunner clock)
            {
                Gate = original.Operation;
                Child = original.Child;
                var h = new UninstallHandoff(Gate.Id, original.Kind, this, original.ReturnedAt,
                    Gate, original.StartReason, original.Target);
                Thread worker = null;
                var monitor = new UninstallMonitor(clock, this, null, action => worker = new Thread(action),
                    delay: (token, ms) => clock.Now += TimeSpan.FromMilliseconds(ms));
                if (!monitor.TryAccept(h) || !worker.Join(5000)) throw new TimeoutException();
                return Timeout ?? UninstallOperationGate.Status(Gate.Id);
            }
        }
    }
}
