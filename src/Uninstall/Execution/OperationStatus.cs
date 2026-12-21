using System;
using System.Collections.Generic;
using System.Threading;
using Outcome = NetworkMonitorApp.UninstallOutcome;

namespace NetworkMonitorApp
{
    internal enum MonitorFailure { None, Wait, ExitCode, Dispose, Observation }

    internal sealed class OperationStatus
    {
        internal readonly Guid OperationId;
        internal readonly long Generation, Sequence;
        internal readonly Outcome State;
        internal readonly PlanKind? Kind;
        internal readonly string Reason;
        internal readonly ProcessState ProcessState;
        internal readonly int? ExitCode;
        internal readonly FailureStage? FailureStage;
        internal readonly int? NativeErrorCode;
        internal readonly bool ExitCodeReadFailed, DisposeFailed;
        internal readonly MonitorFailure MonitorFailure;
        internal readonly MsiExitInterpretation MsiInterpretation;
        internal readonly TargetedResult? RegistryResult;
        internal readonly MsiProductState? MsiState;
        internal readonly int ValidObservations;
        internal readonly TimeSpan At;
        internal bool RebootRequired { get { return MsiInterpretation == MsiExitInterpretation.RebootRequired; } }
        private bool Proven { get { return State == Outcome.Confirmed || State == Outcome.AcknowledgedCompletion; } }
        // Scan actions must re-evaluate this dynamic permission at the point of use.
        internal bool CanScanLeftovers { get { return Proven && UninstallOperationGate.IsLatest(this); } }
        internal bool CanRecheck { get { return State == Outcome.Unconfirmed && UninstallOperationGate.Ready(this); } }
        internal bool CanAcknowledge { get { return State == Outcome.ProductAbsentProcessUnknown && UninstallOperationGate.Ready(this); } }
        internal bool CanRelease { get { return !UninstallOperationGate.IsClosing && !Terminal && State != Outcome.Starting && State != Outcome.Validating; } }
        internal bool Terminal { get { return Proven || State == Outcome.ReleasedByUser || State == Outcome.NotLaunched; } }

        internal OperationStatus(UninstallOperationGate gate, long sequence, Outcome state,
            ProcessState process = ProcessState.UnknownNoHandle, TargetedResult? registry = null,
            MsiProductState? msi = null, int count = 0, TimeSpan at = default(TimeSpan),
            int? code = null, string reason = null)
        {
            OperationId = gate.Id;
            Generation = gate.Generation;
            Sequence = sequence;
            State = state;
            if (gate.HasHandedOff) Kind = gate.Kind;
            ProcessState = process;
            RegistryResult = registry;
            MsiState = msi;
            ValidObservations = count;
            At = at;
            ExitCode = code;
            MsiInterpretation = MsiExit.Interpret(gate.Kind, code);
            Reason = reason;
            FailureStage = gate.DiagnosticStage;
            NativeErrorCode = gate.DiagnosticCode;
            ExitCodeReadFailed = gate.ExitReadError;
            DisposeFailed = gate.DisposeError;
            MonitorFailure = gate.Failure;
        }
    }

    internal sealed partial class UninstallOperationGate
    {
        private static readonly Queue<OperationStatus> history = new Queue<OperationStatus>();
        private static long counter;
        private OperationStatus latest;
        internal FailureStage? DiagnosticStage;
        internal int? DiagnosticCode;
        internal bool ExitReadError, DisposeError;
        internal MonitorFailure Failure;

        internal void Failed(MonitorFailure failure, FailureStage? stage, Exception error)
        {
            ExitReadError |= failure == MonitorFailure.ExitCode;
            DisposeError |= failure == MonitorFailure.Dispose;
            if (Failure != MonitorFailure.None) return;
            Failure = failure;
            DiagnosticStage = stage;
            var native = error as System.ComponentModel.Win32Exception;
            if (native != null) DiagnosticCode = native.NativeErrorCode;
        }
        internal readonly long Generation = Interlocked.Increment(ref counter);
        internal Guid Id { get { return owner; } }
        internal bool HasHandedOff { get { return handedOff; } }
        internal PlanKind Kind { get; private set; }
        internal static bool InStatusLock { get { return Monitor.IsEntered(Sync); } }

        internal static OperationStatus Status(Guid id)
        {
            lock (Sync)
            {
                if (current != null && current.owner == id) return current.latest;
                foreach (var item in history)
                    if (item.OperationId == id) return item;
                return null;
            }
        }

        private void Record(OperationStatus snapshot)
        {
            if (!Monitor.IsEntered(Sync)) throw new SynchronizationLockException();
            latest = snapshot;
            if (snapshot.Terminal)
            {
                if (snapshot.State == Outcome.Confirmed && cancellation != null)
                {
                    DisposeSource(cancellation);
                    cancellation = null;
                }
                current = null;
                history.Enqueue(snapshot);
                if (history.Count > 20) history.Dequeue();
            }
            Notify(snapshot);
        }

        private void Move(Outcome state)
        {
            if (current == this && (!closingGate || state == Outcome.WaitingCancelled))
                Record(new OperationStatus(this, latest == null ? 1 : latest.Sequence + 1, state));
        }

        internal bool TryPublish(Guid id, long generation, OperationStatus snapshot)
        {
            lock (Sync)
            {
                if (current != this || !handedOff || id != owner || generation != Generation ||
                    snapshot == null || snapshot.OperationId != id || snapshot.Generation != generation ||
                    latest.Terminal || snapshot.Sequence <= latest.Sequence || !Allowed(snapshot)) return false;
                if (closingGate && (snapshot.State != Outcome.WaitingCancelled ||
                    latest.State == Outcome.WaitingCancelled)) return false;
                Record(snapshot);
                return true;
            }
        }

        private bool Allowed(OperationStatus next)
        {
            var before = latest.State;
            bool absent = next.RegistryResult == TargetedResult.Absent &&
                (Kind == PlanKind.Exe || next.MsiState == MsiProductState.Absent);
            bool active = before == Outcome.Running || before == Outcome.ProductAbsentProcessRunning;
            switch (next.State)
            {
                case Outcome.Running:
                    return (before == Outcome.LaunchAccepted || before == Outcome.ProductAbsentProcessRunning) &&
                        next.ProcessState == ProcessState.Running;
                case Outcome.ProductAbsentProcessRunning:
                    return before == Outcome.Running && absent && next.ProcessState == ProcessState.Running;
                case Outcome.TimedOut:
                    return active && next.ProcessState == ProcessState.Running;
                case Outcome.Reconciling:
                    return (active || before == Outcome.LaunchAccepted || before == Outcome.TimedOut ||
                        before == Outcome.Reconciling || before == Outcome.Unconfirmed) &&
                        next.ProcessState == ProcessState.Exited &&
                        (next.ValidObservations == 0 || (absent && next.ValidObservations == 1));
                case Outcome.Confirmed:
                    return before == Outcome.Reconciling && latest.ValidObservations == 1 &&
                        next.ProcessState == ProcessState.Exited && absent && next.ValidObservations == 2 &&
                        next.At - latest.At >= TimeSpan.FromSeconds(2) && !Token.IsCancellationRequested;
                case Outcome.ProductAbsentProcessUnknown:
                    return (before == Outcome.LaunchAccepted || before == Outcome.Unconfirmed ||
                        before == Outcome.TimedOut) && absent && next.ProcessState == ProcessState.UnknownNoHandle;
                case Outcome.Acknowledging:
                    return reviewing && (before == Outcome.ProductAbsentProcessUnknown ||
                        (before == Outcome.Acknowledging && absent && next.ValidObservations == 1));
                case Outcome.AcknowledgedCompletion:
                    return reviewing && before == Outcome.Acknowledging && latest.ValidObservations == 1 &&
                        next.ValidObservations == 2 && absent && next.At - latest.At >= TimeSpan.FromSeconds(2);
                case Outcome.WaitingCancelled:
                    return Token.IsCancellationRequested;
                case Outcome.Unconfirmed:
                    return next.Reason != null && before != Outcome.WaitingCancelled;
                default:
                    return false;
            }
        }
    }
}
