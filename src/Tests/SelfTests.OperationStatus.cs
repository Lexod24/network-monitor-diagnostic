using System;
using System.Collections.Generic;
using System.Threading;
using Gate = NetworkMonitorApp.UninstallOperationGate;
using State = NetworkMonitorApp.UninstallOutcome;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private static void TestOperationStatus(List<string> results)
        {
            Action<string, bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | status | " + name);
            var id = Guid.NewGuid();
            var op = Transferred(id);
            var start = Gate.Status(id);
            check("memory snapshot", start != null && start.State == State.LaunchAccepted &&
                Gate.Status(id) == start && Gate.Status(Guid.NewGuid()) == null);
            var first = Evidence(op, 10, State.Reconciling, 1);
            check("stale generation", !op.TryPublish(id, op.Generation - 1, first));
            check("foreign operation", !op.TryPublish(Guid.NewGuid(), op.Generation, first));
            check("invalid transition", !op.TryPublish(id, op.Generation, Evidence(op, 11, State.Confirmed, 2)));
            check("first observation", op.TryPublish(id, op.Generation, first));
            check("stale sequence", !op.TryPublish(id, op.Generation, first));
            check("missing proof", !op.TryPublish(id, op.Generation, Evidence(op, 12, State.Confirmed, 1)));
            check("release", Gate.ReleaseByUser(id) && Gate.Status(id) != null &&
                Gate.Status(id).State == State.ReleasedByUser && !Gate.Status(id).CanScanLeftovers);
            var late = Evidence(op, 13, State.Confirmed, 2);
            check("after release", !op.TryPublish(id, op.Generation, late));
            var next = Transferred(Guid.NewGuid());
            check("old owner new operation", !op.TryPublish(id, op.Generation, late) && next.IsCurrent);
            Gate.ResetForTests();

            bool races = true;
            for (int round = 0; round < 50; round++)
            using (var barrier = new Barrier(8))
            {
                var owner = Guid.NewGuid();
                var gate = Transferred(owner);
                gate.TryPublish(owner, gate.Generation, Evidence(gate, 10, State.Reconciling, 1));
                var final = Evidence(gate, 11, State.Confirmed, 2);
                int wins = 0;
                var threads = Array.ConvertAll(new int[8], _ => new Thread(() =>
                {
                    barrier.SignalAndWait();
                    if (gate.TryPublish(owner, gate.Generation, final)) Interlocked.Increment(ref wins);
                }));
                foreach (var thread in threads) thread.Start();
                foreach (var thread in threads) thread.Join();
                gate.Complete(owner, true);
                races &= wins == 1 && !gate.IsCurrent && Gate.Status(owner) == final && gate.DisposeCount == 1;
                Gate.ResetForTests();
            }
            check("concurrent finalization", races);
            for (int i = 0; i < 21; i++)
            {
                var old = Transferred(Guid.NewGuid());
                if (i == 0) id = old.Id;
                Gate.ReleaseByUser(old.Id);
                if (i == 19) check("history retained", Gate.Status(id) != null);
            }
            check("history eviction", Gate.Status(id) == null);
            id = Guid.NewGuid();
            op = Transferred(id);
            op.TryPublish(id, op.Generation, Evidence(op, 10, State.Reconciling, 1));
            var confirmed = Evidence(op, 11, State.Confirmed, 2);
            check("terminal state immutable", op.TryPublish(id, op.Generation, confirmed) &&
                !Gate.ReleaseByUser(id) && !op.TryPublish(id, op.Generation, Evidence(op, 12, State.Unconfirmed, 0)) &&
                Gate.Status(id) == confirmed && confirmed.CanScanLeftovers);
            check("confirmed CTS once", !op.Complete(id, true) && op.DisposeCount == 1);
            Gate.ResetForTests();
            TestOperationEvents(check);
            TestStatusBoundaries(check);
            TestReview((name, ok) => check("review " + name, ok));
        }

        private static OperationStatus Evidence(Gate op, long sequence, State state, int count)
        {
            return new OperationStatus(op, sequence, state, ProcessState.Exited, TargetedResult.Absent,
                null, count, TimeSpan.FromSeconds(count * 2));
        }

        private static void TestOperationEvents(Action<string, bool> check)
        {
            var id = Guid.NewGuid();
            var op = Transferred(id);
            var entered = new ManualResetEventSlim();
            var unblock = new ManualResetEventSlim();
            var done = new ManualResetEventSlim();
            int removed = 0, calls = 0;
            bool outside = true, read = true, order = true;
            long previous = 0;
            Action<OperationStatus> bad = s => { throw new InvalidOperationException(); };
            Action<OperationStatus> gone = s => Interlocked.Increment(ref removed);
            Action<OperationStatus> listener = s =>
            {
                if (s.OperationId != id) return;
                outside &= !Gate.InStatusLock && Thread.CurrentThread.IsBackground;
                read &= Gate.Status(id) != null;
                order &= previous < s.Sequence;
                previous = s.Sequence;
                calls++;
                entered.Set();
                unblock.Wait(5000);
                if (s.State == State.ReleasedByUser) done.Set();
            };
            Gate.StateChanged += bad;
            Gate.StateChanged += listener;
            Gate.StateChanged += gone;
            Gate.StateChanged -= gone;
            try
            {
                op.TryPublish(id, op.Generation, Evidence(op, 10, State.Reconciling, 1));
                bool waiting = entered.Wait(1500);
                check("blocked subscriber", waiting && Gate.ReleaseByUser(id) && !op.IsCurrent && !done.IsSet);
                unblock.Set();
                bool delivered = done.Wait(1500);
                check("outside lock", delivered && outside);
                check("subscriber throws", delivered && calls == 2);
                check("subscriber reads status", delivered && read);
                check("order", delivered && order);
                check("unsubscribe", delivered && removed == 0);
            }
            finally
            {
                unblock.Set();
                Gate.StateChanged -= listener;
                Gate.StateChanged -= bad;
                Gate.ResetForTests();
            }
        }

        private static object StatusField(string name)
        {
            return typeof(Gate).GetField(name, System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static).GetValue(null);
        }

        private static void TestStatusBoundaries(Action<string, bool> check)
        {
            var id = Guid.NewGuid();
            var op = Gate.TryEnter(id, CancellationToken.None);
            check("immediate validating", Gate.Status(id) != null && Gate.Status(id).State == State.Validating);
            op.Started();
            check("immediate handoff", op.HandOff() && Gate.Status(id).State == State.LaunchAccepted);
            foreach (string method in new[] { "Record", "Notify" })
            {
                bool refused = false;
                try
                {
                    typeof(Gate).GetMethod(method, System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance)
                        .Invoke(op, new object[] { Gate.Status(id) });
                }
                catch (System.Reflection.TargetInvocationException e)
                {
                    refused = e.InnerException is SynchronizationLockException;
                }
                check(method + " requires lock", !Gate.InStatusLock && refused);
            }
            Gate.ResetForTests();
            var missing = new MonitorCase { PresentReads = 2 };
            check("no handle late absence", missing.Run("missing", State.ProductAbsentProcessUnknown) &&
                missing.Reads == 3 && !missing.Last.CanScanLeftovers);

            bool coherent = true;
            for (int round = 0; round < 50; round++)
            using (var barrier = new Barrier(8))
            {
                var gate = Transferred(Guid.NewGuid());
                gate.TryPublish(gate.Id, gate.Generation, Evidence(gate, 10, State.Reconciling, 1));
                var last = Evidence(gate, 11, State.Confirmed, 2);
                int confirmed = 0, released = 0;
                var threads = Array.ConvertAll(new[] { true, false, true, false, true, false, true, false },
                    publish => new Thread(() =>
                    {
                        barrier.SignalAndWait();
                        if (publish)
                        {
                            if (gate.TryPublish(gate.Id, gate.Generation, last)) Interlocked.Increment(ref confirmed);
                        }
                        else if (Gate.ReleaseByUser(gate.Id)) Interlocked.Increment(ref released);
                    }));
                foreach (var thread in threads) thread.Start();
                foreach (var thread in threads) thread.Join();
                var result = Gate.Status(gate.Id);
                gate.Complete(gate.Id, true);
                coherent &= confirmed + released == 1 && !gate.IsCurrent && gate.DisposeCount == 1 &&
                    result.State == (confirmed == 1 ? State.Confirmed : State.ReleasedByUser) &&
                    result.CanScanLeftovers == (confirmed == 1) && Gate.TryEnter(Guid.NewGuid(), CancellationToken.None) != null;
                Gate.ResetForTests();
            }
            check("release versus confirmed", coherent);

            var pending = (Queue<Action>)StatusField("pending");
            var sync = StatusField("Sync");
            for (int run = 1; run <= 2; run++)
            {
                var entered = new ManualResetEventSlim();
                var unblock = new ManualResetEventSlim();
                var done = new ManualResetEventSlim();
                var gate = Transferred(Guid.NewGuid());
                Gate.StateChanged += item =>
                {
                    entered.Set();
                    unblock.Wait(10000);
                    if (item.OperationId == gate.Id && item.Terminal) done.Set();
                };
                try
                {
                    gate.TryPublish(gate.Id, gate.Generation, Evidence(gate, 10, State.Reconciling, 0));
                    bool bounded = entered.Wait(2000);
                    var worker = new Thread(() =>
                    {
                        for (int i = 0; i < 200; i++)
                        {
                            bounded &= gate.TryPublish(gate.Id, gate.Generation, Evidence(gate, 11 + i, State.Reconciling, 0));
                            lock (sync) bounded &= pending.Count <= 128;
                        }
                        bounded &= Gate.ReleaseByUser(gate.Id);
                    });
                    worker.Start();
                    bool ended = worker.Join(3000);
                    if (run == 1)
                    {
                        unblock.Set();
                        check("bounded queue terminal delivered", ended && bounded && done.Wait(2000));
                    }
                    else check("pending before reset", ended && bounded && pending.Count == 128);
                    Gate.ResetForTests();
                    lock (sync)
                        check("isolated reset " + run, pending.Count == 0 && StatusField("listeners") == null &&
                            Gate.Status(gate.Id) == null && (long)StatusField("counter") == 0);
                }
                finally
                {
                    unblock.Set();
                    Gate.ResetForTests();
                }
            }
        }
    }
}
