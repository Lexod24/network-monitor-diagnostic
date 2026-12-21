using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using Gate = NetworkMonitorApp.UninstallOperationGate;
using State = NetworkMonitorApp.UninstallOutcome;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class ClosingChild : IStartedUninstaller
        {
            internal Barrier Exit;
            internal int Disposals;
            public int ExitCode { get { return 0; } }
            public bool WaitForExit(int ms) { Exit.SignalAndWait(); return true; }
            public void Dispose() { Interlocked.Increment(ref Disposals); }
        }

        private static void TestClosing(List<string> results)
        {
            Action<string, bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | close | " + name);
            Gate.ResetForTests();
            Gate.Close();
            Gate.Close();
            var c = new ExecutionCase();
            var blocked = c.Coordinator.Execute(Guid.NewGuid(), c.App, c.Plan, c.Token);
            check("idempotent admission", blocked.Reason == ExecutionReason.Closing && c.Runner.Calls == 0 &&
                Gate.TryEnter(Guid.NewGuid(), CancellationToken.None) == null);
            Gate.ResetForTests();

            var id = Guid.NewGuid();
            var gate = Gate.TryEnter(id, CancellationToken.None);
            if (gate == null) { check("reset", false); return; }
            check("reset", true);
            Gate.Close();
            int starts = 0;
            var runner = new WindowsUninstallProcessRunner(info => { starts++; return new HandoffChild(); });
            using (var lease = c.Source.Acquire(c.Plan.Executable))
            {
                var result = runner.Start(c.Plan, lease, gate);
                if (result.Child != null) result.Child.Dispose();
                gate.Finish();
                check("validating", starts == 0 && result.Reason == ExecutionReason.CancelledBeforeLaunch &&
                    gate.Token.IsCancellationRequested && gate.DisposeCount == 1 && gate.IsCurrent);
            }
            Gate.ResetForTests();

            var handle = new HandoffChild();
            var clock = new MonitorCase();
            var monitor = new UninstallMonitor(clock, clock, clock, action => clock.Worker = new Thread(action));
            runner = new WindowsUninstallProcessRunner(info => { Gate.Close(); return handle; });
            var f = c.Source;
            var coordinator = new UninstallExecutionCoordinator(f, RecheckFake.Own, f, f, f, clock, runner, monitor);
            var outcome = coordinator.Execute(id, c.App, c.Plan, coordinator.Confirm(c.App, c.Plan));
            check("starting", outcome.Reason == ExecutionReason.LaunchAccepted && clock.Worker != null &&
                clock.Worker.Join(3000) && handle.Disposals == 1 && Gate.Status(id).State == State.WaitingCancelled);
            Gate.ResetForTests();

            foreach (var phase in new[] { State.LaunchAccepted, State.Running, State.TimedOut,
                State.Reconciling, State.Unconfirmed })
            {
                var op = Gate.TryEnter(id, CancellationToken.None);
                op.Started();
                op.HandOff();
                if (phase == State.TimedOut)
                    op.TryPublish(id, op.Generation, new OperationStatus(op, 3, State.Running, ProcessState.Running));
                if (phase != State.LaunchAccepted)
                    op.TryPublish(id, op.Generation, new OperationStatus(op, 4, phase,
                        phase == State.Reconciling ? ProcessState.Exited : ProcessState.Running, reason: "test"));
                if (phase == State.Unconfirmed) op.Complete(id, false);
                bool reached = Gate.Status(id).State == phase;
                Gate.Close();
                bool late = op.TryPublish(id, op.Generation, new OperationStatus(op, 10, State.Unconfirmed, reason: "late"));
                op.Complete(id, false);
                if (phase == State.Running)
                    check("late cancellation", !op.TryPublish(id, op.Generation,
                        new OperationStatus(op, 11, State.WaitingCancelled)));
                check(phase.ToString(), reached && !late && op.IsCurrent && op.DisposeCount == 1 &&
                    Gate.Status(id).State == State.WaitingCancelled && !Gate.ReleaseByUser(id) &&
                    !Gate.Status(id).CanScanLeftovers);
                Gate.ResetForTests();
            }

            foreach (bool ack in new[] { false, true })
            {
                var op = Gate.TryEnter(id, CancellationToken.None);
                op.Started();
                op.HandOff(PlanKind.Exe, f.Target);
                op.TryPublish(id, op.Generation, new OperationStatus(op, 3,
                    ack ? State.ProductAbsentProcessUnknown : State.Unconfirmed,
                    ProcessState.UnknownNoHandle, TargetedResult.Absent, reason: "test"));
                op.Complete(id, false);
                var paused = new ManualResetEventSlim();
                var resume = new ManualResetEventSlim();
                Thread thread = null;
                var review = new Gate.Review(op, clock, clock, c.Runner, CancellationToken.None,
                    (token, ms) => {
                        thread = Thread.CurrentThread;
                        paused.Set();
                        resume.Wait(3000);
                        c.Runner.Now += TimeSpan.FromSeconds(2);
                    });
                ReviewRefusal why;
                bool active = ack ? review.AcknowledgeCompletion(id) : review.RecheckNow(id);
                bool entered = paused.Wait(2000);
                Gate.Close();
                resume.Set();
                bool ended = thread != null && thread.Join(3000);
                bool refused = !review.RecheckNow(id, out why) && why == ReviewRefusal.Closing;
                check(ack ? "ack" : "recheck", active && entered && ended && refused && op.IsCurrent &&
                    Gate.Status(id).State == State.WaitingCancelled && !Gate.Status(id).CanScanLeftovers);
                Gate.ResetForTests();
            }

            var terminal = Gate.TryEnter(id, CancellationToken.None);
            terminal.Finish();
            var before = Gate.Status(id);
            Gate.Close();
            check("terminal", before.Terminal && Gate.Status(id) == before && terminal.DisposeCount == 1);
            Gate.ResetForTests();

            int callbacks = 0;
            var started = new ManualResetEventSlim();
            var go = new ManualResetEventSlim();
            Thread dispatcher = null;
            Gate.StateChanged += item => { dispatcher = Thread.CurrentThread; started.Set(); go.Wait(3000); };
            Gate.StateChanged += item => Interlocked.Increment(ref callbacks);
            Gate.TryEnter(id, CancellationToken.None);
            bool dispatch = started.Wait(2000);
            Gate.Close();
            go.Set();
            check("dispatcher", dispatch && dispatcher.Join(1500) && callbacks == 0);
            Gate.ResetForTests();

            bool safe = true;
            for (int round = 0; round < 50; round++)
            {
                var op = Gate.TryEnter(id, CancellationToken.None);
                op.Started();
                op.HandOff();
                var child = new ClosingChild();
                var sample = new MonitorCase();
                int errors = 0;
                using (var barrier = new Barrier(8))
                {
                    child.Exit = barrier;
                    var jobs = new Thread[7];
                    var watcher = new UninstallMonitor(c.Runner, sample, sample,
                        work => sample.Worker = new Thread(work),
                        delay: (token, ms) => c.Runner.Now += TimeSpan.FromMilliseconds(ms));
                    watcher.TryAccept(new UninstallHandoff(id, PlanKind.Exe, child, TimeSpan.Zero, op,
                        ExecutionReason.None, f.Target));
                    for (int i = 0; i < jobs.Length; i++)
                    {
                        bool release = i % 2 == 0;
                        jobs[i] = new Thread(() => {
                            try
                            {
                                barrier.SignalAndWait();
                                if (release) Gate.ReleaseByUser(id);
                                else Gate.Close();
                            }
                            catch (Exception) { Interlocked.Increment(ref errors); }
                        });
                        jobs[i].Start();
                    }
                    foreach (var job in jobs) job.Join();
                    sample.Worker.Join();
                }
                safe &= errors == 0 && child.Disposals == 1 && op.DisposeCount == 1 &&
                    Gate.TryEnter(Guid.NewGuid(), CancellationToken.None) == null;
                Gate.ResetForTests();
            }
            check("8 threads x 50", safe);

            var writing = new ManualResetEventSlim();
            var unblock = new ManualResetEventSlim();
            var journal = new UninstallJournal((bytes, time) => { writing.Set(); unblock.Wait(4000); });
            journal.Failed(id);
            bool busy = writing.Wait(2000);
            var timer = Stopwatch.StartNew();
            journal.Dispose();
            timer.Stop();
            unblock.Set();
            check("journal deadline", busy && timer.ElapsedMilliseconds <= 1000);
            Gate.ResetForTests();
        }
    }
}
