using System;
using System.Threading;
using Outcome = NetworkMonitorApp.UninstallOutcome;

namespace NetworkMonitorApp
{
    internal enum ReviewRefusal { None, MonitorActive, Unavailable, Closing }

    internal sealed partial class UninstallOperationGate
    {
        private bool monitorEnded, reviewing;
        private ApplicationIdentity target;

        internal static bool IsLatest(OperationStatus item)
        {
            lock (Sync) return !closingGate && item.Generation == counter && Status(item.OperationId) == item;
        }

        internal static bool Ready(OperationStatus item)
        {
            lock (Sync) return !closingGate && current != null && current.latest == item && current.target != null &&
                current.monitorEnded && !current.reviewing;
        }

        internal sealed class Review
        {
            private readonly UninstallOperationGate gate;
            private readonly ITargetedApplicationReader registry;
            private readonly IMsiProductQuery msi;
            private readonly IClock clock;
            private readonly CancellationToken closing;
            private readonly Action<CancellationToken, int> delay;

            internal Review(UninstallOperationGate gate, ITargetedApplicationReader registry,
                IMsiProductQuery msi, IClock clock, CancellationToken closing,
                Action<CancellationToken, int> delay = null)
            {
                this.gate = gate;
                this.registry = registry;
                this.msi = msi;
                this.clock = clock;
                this.closing = closing;
                this.delay = delay ?? ((token, ms) => Thread.Sleep(Math.Min(ms, 100)));
            }

            internal bool RecheckNow(Guid id)
            {
                ReviewRefusal reason;
                return RecheckNow(id, out reason);
            }

            internal bool RecheckNow(Guid id, out ReviewRefusal reason)
            {
                return Begin(id, false, out reason);
            }

            internal bool AcknowledgeCompletion(Guid id)
            {
                ReviewRefusal reason;
                return Begin(id, true, out reason);
            }

            private bool Begin(Guid id, bool ack, out ReviewRefusal reason)
            {
                reason = ReviewRefusal.Unavailable;
                lock (Sync)
                {
                    if (closingGate)
                    {
                        reason = ReviewRefusal.Closing;
                        return false;
                    }
                    if (current != gate || gate.Id != id || gate.target == null ||
                        closing.IsCancellationRequested || gate.reviewing) return false;
                    if (!gate.monitorEnded)
                    {
                        reason = ReviewRefusal.MonitorActive;
                        return false;
                    }
                    var previous = gate.latest;
                    if (ack ? !previous.CanAcknowledge : !previous.CanRecheck) return false;
                    var source = CancellationTokenSource.CreateLinkedTokenSource(closing, CancellationToken.None);
                    var token = source.Token;
                    gate.cancellation = source;
                    gate.reviewing = true;
                    try
                    {
                        if (ack && !Publish(Outcome.Acknowledging, previous, 0, previous.RegistryResult, previous.MsiState))
                        {
                            End(previous, token, false, null, null);
                            return false;
                        }
                        var thread = new Thread(() => Run(previous, ack, token)) { IsBackground = true };
                        thread.Start();
                        reason = ReviewRefusal.None;
                        return true;
                    }
                    catch (Exception e)
                    {
                        if (Fatal(e)) throw;
                        End(previous, token, false, null, null);
                        return false;
                    }
                }
            }

            private static bool Fatal(Exception e)
            {
                return e is OutOfMemoryException || e is AccessViolationException ||
                    e is StackOverflowException || e is ThreadAbortException;
            }

            private void Run(OperationStatus previous, bool ack, CancellationToken token)
            {
                TargetedResult? key = null;
                MsiProductState? product = null;
                bool success = false;
                try
                {
                    for (int i = 1; i <= 2; i++)
                    {
                        token.ThrowIfCancellationRequested();
                        key = registry.Read(gate.target);
                        token.ThrowIfCancellationRequested();
                        if (gate.Kind == PlanKind.Msi)
                            product = gate.target.ProductCode.HasValue ? msi.Query(gate.target) : MsiProductState.Unknown;
                        if (key != TargetedResult.Absent ||
                            (gate.Kind == PlanKind.Msi && product != MsiProductState.Absent)) break;
                        if (i == 2)
                        {
                            success = true;
                            break;
                        }
                        var first = clock.Now;
                        lock (Sync)
                        {
                            if (current != gate || token.IsCancellationRequested) break;
                            var state = ack ? Outcome.Acknowledging :
                                previous.ProcessState == ProcessState.Exited ? Outcome.Reconciling : Outcome.Unconfirmed;
                            if (!Publish(state, previous, 1, key, product, first)) break;
                        }
                        var until = first + TimeSpan.FromSeconds(2);
                        TimeSpan remaining;
                        while ((remaining = until - clock.Now) > TimeSpan.Zero)
                        {
                            token.ThrowIfCancellationRequested();
                            delay(token, (int)Math.Ceiling(remaining.TotalMilliseconds));
                        }
                    }
                }
                catch (Exception e) { if (Fatal(e)) throw; }
                End(previous, token, success, key, product);
            }

            private void End(OperationStatus previous, CancellationToken token, bool success,
                TargetedResult? key, MsiProductState? product)
            {
                TimeSpan at = TimeSpan.Zero;
                try { at = clock.Now; }
                catch (Exception e) { if (Fatal(e)) throw; success = false; }
                lock (Sync)
                {
                    if (closingGate || current != gate) return;
                    var source = gate.cancellation;
                    gate.cancellation = null;
                    source.Dispose();
                    var state = previous.State == Outcome.ProductAbsentProcessUnknown ? Outcome.AcknowledgedCompletion :
                        previous.ProcessState == ProcessState.Exited ? Outcome.Confirmed : Outcome.ProductAbsentProcessUnknown;
                    if (!success || closing.IsCancellationRequested || token.IsCancellationRequested || !Publish(state, previous, 2, key, product, at))
                        Publish(Outcome.Unconfirmed, previous, 0, key, product, at);
                    gate.reviewing = false;
                }
            }

            private bool Publish(Outcome state, OperationStatus previous, int count,
                TargetedResult? key, MsiProductState? product, TimeSpan at = default(TimeSpan))
            {
                var snapshot = new OperationStatus(gate, gate.latest.Sequence + 1, state,
                    previous.ProcessState == ProcessState.Exited ? ProcessState.Exited : ProcessState.UnknownNoHandle,
                    key, product, count, at, previous.ExitCode,
                    state == Outcome.Unconfirmed ? (count == 0 ? "ReviewFailed" : "Checking") : null);
                return gate.TryPublish(gate.Id, previous.Generation, snapshot);
            }
        }
    }
}
