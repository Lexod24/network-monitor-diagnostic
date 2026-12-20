using System;
using System.Threading;

namespace NetworkMonitorApp
{
    internal static class UninstallOperationId
    {
        internal static Guid Create() { return Guid.NewGuid(); }
    }

    internal sealed class UninstallOperationGate
    {
        internal LaunchState State { get; private set; }
        internal FailureStage Stage { get; set; }
        internal int? NativeErrorCode { get; set; }
        internal int? ExitCode { get; set; }
        internal CancellationToken Token { get; private set; }
        internal int DisposeCount { get; private set; }

        private void DisposeSource(CancellationTokenSource source)
        {
            source.Dispose();
            DisposeCount++;
        }

        private enum Phase { Validating, Starting, PostStart }
        private static readonly object Sync = new object();
        private static UninstallOperationGate current;
        private readonly Guid owner;
        private CancellationTokenSource cancellation;
        private bool releasedByUser, handedOff;
        internal IClock Clock { get; set; }
        internal TimeSpan? ReturnedAt { get; set; }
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

        internal ExecutionReason Finish(ExecutionReason reason = ExecutionReason.None)
        {
            CancellationTokenSource source;
            lock (Sync)
            {
                if (current != this)
                    return releasedByUser ? ExecutionReason.ReleasedByUser : ExecutionReason.Superseded;
                if (handedOff) return reason;
                if (State == LaunchState.NotStarted) current = null;
                else phase = Phase.PostStart;
                source = cancellation;
                cancellation = null;
            }
            if (source != null) DisposeSource(source);
            return reason;
        }

        internal bool HandOff()
        {
            lock (Sync)
            {
                if (current != this || handedOff || cancellation == null || State == LaunchState.NotStarted)
                    return false;
                phase = Phase.PostStart;
                handedOff = true;
                return true;
            }
        }

        internal bool Complete(Guid id, bool releaseGate)
        {
            CancellationTokenSource source;
            lock (Sync)
            {
                if (current != this || owner != id || !handedOff || (!releaseGate && cancellation == null)) return false;
                if (releaseGate) current = null;
                source = cancellation;
                cancellation = null;
            }
            if (source != null) DisposeSource(source);
            return true;
        }

        internal static bool ReleaseByUser(Guid id)
        {
            UninstallOperationGate operation;
            CancellationTokenSource source;
            lock (Sync)
            {
                operation = current;
                if (operation == null || operation.owner != id || operation.phase != Phase.PostStart)
                    return false;
                operation.releasedByUser = true;
                current = null;
                source = operation.cancellation;
                operation.cancellation = null;
            }
            if (source == null) return true;
            try { source.Cancel(); }
            catch (AggregateException errors)
            {
                errors.Flatten().Handle(error => !(error is OutOfMemoryException ||
                    error is StackOverflowException || error is AccessViolationException ||
                    error is ThreadAbortException));
            }
            finally { operation.DisposeSource(source); }
            return true;
        }

        internal static void ResetForTests()
        {
            lock (Sync)
            {
                if (current != null && current.cancellation != null)
                    current.DisposeSource(current.cancellation);
                current = null;
            }
        }
    }
}
