using System;
using System.Threading;

namespace NetworkMonitorApp
{
    internal static class UninstallOperationId
    {
        internal static Guid Create() { return Guid.NewGuid(); }
    }

    internal sealed partial class UninstallOperationGate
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
        internal static bool IsClosing { get { lock (Sync) return closingGate; } }
        private static bool closingGate;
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
            ExecutionReason reason;
            return TryEnter(id, token, out reason);
        }

        internal static UninstallOperationGate TryEnter(Guid id, CancellationToken token, out ExecutionReason reason)
        {
            lock (Sync)
            {
                reason = closingGate ? ExecutionReason.Closing : id == Guid.Empty ?
                    ExecutionReason.InvalidOperationId : current != null ?
                    ExecutionReason.AnotherOperationActive : ExecutionReason.None;
                if (reason != ExecutionReason.None) return null;
                current = new UninstallOperationGate(id, token);
                current.Move(UninstallOutcome.Validating);
                return current;
            }
        }

        internal void Starting()
        {
            lock (Sync)
            {
                phase = Phase.Starting;
                Stage = FailureStage.Starting;
                State = LaunchState.Unknown;
                Move(UninstallOutcome.Starting);
            }
        }

        internal void NotStarted() { lock (Sync) State = LaunchState.NotStarted; }

        internal void Started()
        {
            lock (Sync)
            {
                State = LaunchState.Started;
                phase = Phase.PostStart;
            }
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
                if (State == LaunchState.NotStarted) Move(UninstallOutcome.NotLaunched);
                else phase = Phase.PostStart;
                source = cancellation;
                cancellation = null;
            }
            if (source != null) DisposeSource(source);
            return reason;
        }

        internal bool HandOff(PlanKind kind = PlanKind.Exe, ApplicationIdentity target = null)
        {
            lock (Sync)
            {
                if (current != this || handedOff || (!closingGate && cancellation == null) || State == LaunchState.NotStarted)
                    return false;
                phase = Phase.PostStart;
                handedOff = true;
                Kind = kind;
                this.target = target;
                Move(UninstallOutcome.LaunchAccepted);
                return true;
            }
        }

        internal bool Complete(Guid id, bool releaseGate)
        {
            CancellationTokenSource source;
            lock (Sync)
            {
                if (closingGate && current == this && owner == id && handedOff)
                {
                    if (latest.State != UninstallOutcome.WaitingCancelled)
                        Move(UninstallOutcome.WaitingCancelled);
                    return false;
                }
                if (current != this || owner != id || !handedOff || reviewing ||
                    (!releaseGate && cancellation == null)) return false;
                if (!releaseGate) monitorEnded = true;
                if (!releaseGate && latest.State == UninstallOutcome.LaunchAccepted)
                    Record(new OperationStatus(this, latest.Sequence + 1, UninstallOutcome.Unconfirmed, reason: "MonitorRefused"));
                if (releaseGate) Move(UninstallOutcome.ReleasedByUser);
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
                if (closingGate || operation == null || operation.owner != id || operation.phase != Phase.PostStart)
                    return false;
                operation.releasedByUser = true;
                operation.Move(UninstallOutcome.ReleasedByUser);
                source = operation.cancellation;
                operation.cancellation = null;
            }
            operation.CancelSource(source);
            return true;
        }

        private void CancelSource(CancellationTokenSource source)
        {
            if (source == null) return;
            try { source.Cancel(); }
            catch (AggregateException errors)
            {
                errors.Flatten().Handle(error => !(error is OutOfMemoryException ||
                    error is StackOverflowException || error is AccessViolationException ||
                    error is ThreadAbortException));
            }
            finally { DisposeSource(source); }
        }

        internal static void Close()
        {
            UninstallOperationGate operation;
            CancellationTokenSource source;
            lock (Sync)
            {
                if (closingGate) return;
                closingGate = true;
                listeners = null;
                pending.Clear();
                dispatcher = null;
                Monitor.PulseAll(Sync);
                operation = current;
                if (operation == null) return;
                // Claim the source under the lock. Never run cancellation callbacks under it.
                source = operation.cancellation;
                operation.cancellation = null;
                if (!operation.handedOff || operation.monitorEnded)
                    operation.Move(UninstallOutcome.WaitingCancelled);
            }
            operation.CancelSource(source);
        }

        internal static void ResetForTests()
        {
            lock (Sync)
            {
                if (current != null && current.cancellation != null)
                    current.DisposeSource(current.cancellation);
                closingGate = false;
                current = null;
                listeners = null;
                pending.Clear();
                history.Clear();
                counter = 0;
            }
        }
    }
}
