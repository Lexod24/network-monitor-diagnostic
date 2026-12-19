using System;
using System.Threading;

namespace NetworkMonitorApp
{
    internal sealed class UninstallOperationGate
    {
        internal LaunchState State { get; private set; }
        internal FailureStage Stage { get; set; }
        internal int? NativeErrorCode { get; set; }
        internal int? ExitCode { get; set; }
        internal CancellationToken Token { get; private set; }
        private enum Phase { Validating, Starting, PostStart }
        private static readonly object Sync = new object();
        private static UninstallOperationGate current;
        private readonly Guid owner;
        private readonly CancellationTokenSource cancellation;
        private volatile Phase phase;

        private UninstallOperationGate(Guid id, CancellationToken token)
        {
            owner = id;
            cancellation = CancellationTokenSource.CreateLinkedTokenSource(token, CancellationToken.None);
            Token = cancellation.Token;
        }

        internal static UninstallOperationGate TryEnter(Guid id, CancellationToken token)
        {
            lock (Sync)
            {
                if (current != null || id == Guid.Empty) return null;
                current = new UninstallOperationGate(id, token);
                return current;
            }
        }

        internal void Starting()
        {
            phase = Phase.Starting;
            Stage = FailureStage.Starting;
            State = LaunchState.Unknown;
        }

        internal void NotStarted() { State = LaunchState.NotStarted; }

        internal void Started()
        {
            State = LaunchState.Started;
            phase = Phase.PostStart;
        }

        internal bool IsCurrent { get { lock (Sync) return current == this; } }

        internal void Finish()
        {
            lock (Sync)
            {
                if (current != this) return;
                if (State != LaunchState.NotStarted)
                {
                    phase = Phase.PostStart;
                    return;
                }
                current = null;
            }
            cancellation.Dispose();
        }

        internal static bool ReleaseByUser(Guid id)
        {
            UninstallOperationGate operation;
            lock (Sync)
            {
                operation = current;
                if (operation == null || operation.owner != id || operation.phase != Phase.PostStart)
                    return false;
                current = null;
            }
            try { operation.cancellation.Cancel(); }
            finally { operation.cancellation.Dispose(); }
            return true;
        }

        internal static void ResetForTests()
        {
            lock (Sync)
            {
                if (current != null) current.cancellation.Dispose();
                current = null;
            }
        }
    }
}
