using System;
using System.Threading;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static class UninstallRegistryRoots
    {
        internal static string Path(RegistryView view)
        {
            return @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        }
    }

    internal enum UninstallOutcome
    {
        Validating, Starting, LaunchAccepted, Running, Reconciling, NotLaunched, Confirmed, Unconfirmed, TimedOut, ProductAbsentProcessRunning,
        ProductAbsentProcessUnknown, WaitingCancelled, ReleasedByUser, Acknowledging, AcknowledgedCompletion
    }

    internal interface IMonitorLog { void Failed(Guid id); }

    internal sealed class UninstallMonitor : IUninstallMonitor
    {
        private readonly IClock clock;
        private readonly ITargetedApplicationReader registry;
        private readonly IMsiProductQuery msi;
        private readonly Func<ThreadStart, Thread> factory;
        private readonly IMonitorLog log;
        private readonly Action<CancellationToken, int> delay;

        internal UninstallMonitor(IClock clock, ITargetedApplicationReader registry, IMsiProductQuery msi,
            Func<ThreadStart, Thread> factory = null, IMonitorLog log = null,
            Action<CancellationToken, int> delay = null)
        {
            this.clock = clock;
            this.registry = registry;
            this.msi = msi;
            this.factory = factory ?? (action => new Thread(action));
            this.log = log;
            this.delay = delay ?? ((token, ms) => Thread.Sleep(ms));
        }

        public bool TryAccept(UninstallHandoff h)
        {
            try
            {
                var thread = factory(() => Run(h));
                thread.IsBackground = true;
                thread.Start();
                return true;
            }
            catch (Exception e)
            {
                if (Fatal(e)) throw;
                return false;
            }
        }

        private static bool Fatal(Exception e)
        {
            return e is OutOfMemoryException || e is StackOverflowException ||
                e is AccessViolationException || e is ThreadAbortException;
        }

        private void Run(UninstallHandoff h)
        {
            bool confirmed = false;
            try
            {
                var child = h.Child;
                OperationStatus result;
                try { result = Observe(h, ref child); }
                finally { if (child != null) CloseChild(h, child); }
                if (h.Operation.Token.IsCancellationRequested || !h.Operation.IsCurrent) result = Cancelled(h);
                confirmed = h.Operation.TryPublish(h.OperationId, h.Operation.Generation, result) &&
                    result.State == UninstallOutcome.Confirmed;
            }
            catch (Exception e)
            {
                if (Fatal(e)) throw;
                h.Operation.Failed(MonitorFailure.Observation, null, e);
                var error = Snapshot(h, UninstallOutcome.Unconfirmed, reason: "MonitorError");
                h.Operation.TryPublish(h.OperationId, h.Operation.Generation, error);
                Log(h);
            }
            finally { h.Operation.Complete(h.OperationId, confirmed); }
        }

        private void CloseChild(UninstallHandoff h, IStartedUninstaller child)
        {
            try { child.Dispose(); }
            catch (Exception e)
            {
                if (Fatal(e)) throw;
                h.Operation.Failed(MonitorFailure.Dispose, FailureStage.Disposing, e);
                Log(h);
            }
        }

        private void Log(UninstallHandoff h)
        {
            try { if (log != null) log.Failed(h.OperationId); }
            catch (Exception failure) { if (Fatal(failure)) throw; }
        }

        private static OperationStatus Snapshot(UninstallHandoff h, UninstallOutcome state,
            ProcessState process = ProcessState.UnknownNoHandle, string reason = null)
        {
            var previous = UninstallOperationGate.Status(h.OperationId);
            return new OperationStatus(h.Operation, previous == null ? 1 : previous.Sequence + 1,
                state, process, previous == null ? null : previous.RegistryResult,
                previous == null ? null : previous.MsiState, code: previous == null ? null : previous.ExitCode,
                reason: reason);
        }

        private static OperationStatus Cancelled(UninstallHandoff h)
        {
            var outcome = h.Operation.IsCurrent ? UninstallOutcome.WaitingCancelled : UninstallOutcome.ReleasedByUser;
            return Snapshot(h, outcome);
        }

        private OperationStatus Observe(UninstallHandoff h, ref IStartedUninstaller child)
        {
            var token = h.Operation.Token;
            var deadline = h.ReturnedAt + TimeSpan.FromMinutes(15);
            var next = h.ReturnedAt;
            var gate = h.Operation;
            if (child != null)
                gate.TryPublish(h.OperationId, gate.Generation, Snapshot(h, UninstallOutcome.Running, ProcessState.Running));
            bool installer = h.Kind == PlanKind.Msi;
            var confirmer = new AbsenceConfirmer(installer);
            var process = child == null ? ProcessState.UnknownNoHandle : ProcessState.Running;
            int? code = null;
            bool passive = false, reported = false;
            var reason = "NotConfirmed";
            while (!token.IsCancellationRequested)
            {
                bool ended;
                try { ended = child != null && child.WaitForExit(500); }
                catch (Exception e)
                {
                    if (Fatal(e)) throw;
                    gate.Failed(MonitorFailure.Wait, FailureStage.Waiting, e);
                    throw;
                }
                if (ended)
                {
                    if (token.IsCancellationRequested) break;
                    process = ProcessState.Exited;
                    next = clock.Now;
                    var grace = next + TimeSpan.FromSeconds(30);
                    if (deadline < grace) deadline = grace;
                    var exited = child;
                    child = null;
                    try { code = exited.ExitCode; }
                    catch (Exception e)
                    {
                        if (Fatal(e)) throw;
                        gate.Failed(MonitorFailure.ExitCode, FailureStage.ReadingExitCode, e);
                    }
                    finally { CloseChild(h, exited); }
                }
                if (token.IsCancellationRequested || !h.Operation.IsCurrent) break;
                var now = clock.Now;
                if (process == ProcessState.Running && now >= deadline && !passive)
                {
                    passive = true;
                    next = now + TimeSpan.FromSeconds(30);
                    gate.TryPublish(h.OperationId, gate.Generation, Snapshot(h, UninstallOutcome.TimedOut, process));
                }
                if (token.IsCancellationRequested) break;
                if (now >= next)
                {
                    var key = registry.Read(h.Target);
                    MsiProductState? product = installer && h.ProductCode.HasValue ?
                        msi.Query(h.Target) : (MsiProductState?)null;
                    var observed = clock.Now;
                    if (token.IsCancellationRequested || !h.Operation.IsCurrent) break;
                    var state = confirmer.Observe(observed, process, key, product);
                    next = observed + TimeSpan.FromSeconds(passive && child != null ? 30 : 2);
                    Func<UninstallOutcome, OperationStatus> sample = outcome =>
                        new OperationStatus(gate, Snapshot(h, outcome).Sequence, outcome, process, key,
                            product, confirmer.Count, observed, code);
                    if (state == AbsenceState.Confirmed) return sample(UninstallOutcome.Confirmed);
                    if (state == AbsenceState.ProductAbsentProcessUnknown)
                        return sample(UninstallOutcome.ProductAbsentProcessUnknown);
                    if (process == ProcessState.Exited)
                        gate.TryPublish(h.OperationId, gate.Generation, sample(UninstallOutcome.Reconciling));
                    if (!passive && !reported && state == AbsenceState.ProductAbsentProcessRunning)
                    {
                        reported = true;
                        gate.TryPublish(h.OperationId, gate.Generation, sample(UninstallOutcome.ProductAbsentProcessRunning));
                    }
                    reason = confirmer.RegistryBlock.HasValue ? key.ToString() :
                        confirmer.MsiBlock.HasValue ? confirmer.MsiBlock.ToString() : state.ToString();
                }
                if (child == null)
                {
                    if (clock.Now >= deadline)
                        return Snapshot(h, UninstallOutcome.Unconfirmed, process, reason);
                    delay(token, 500);
                }
            }
            return Cancelled(h);
        }
    }
}
