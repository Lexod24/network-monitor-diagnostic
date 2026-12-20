using System;
using System.Collections.Generic;
using System.Threading;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class SingleRunner : IUninstallProcessRunner
        {
            internal Guid ReleaseId;
            internal HandoffChild Child = new HandoffChild();
            public StartResult Start(UninstallPlan plan, ExecutableLease lease, UninstallOperationGate operation)
            {
                operation.Started();
                if (ReleaseId != Guid.Empty) UninstallOperationGate.ReleaseByUser(ReleaseId);
                operation.ReturnedAt = TimeSpan.Zero;
                return new StartResult(ExecutionReason.None, Child);
            }
        }

        private static void TestSingleHandoff(List<string> results)
        {
            Action<string, bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | single | " + name);
            foreach (string scenario in new[] { "child", "throw", "null" })
            {
                var s = new RunnerScenario();
                var f = s.Case.Source;
                var id = Guid.NewGuid();
                var runner = new SingleRunner { ReleaseId = id };
                if (scenario == "null") runner.Child = null;
                else runner.Child.FailDispose = scenario == "throw";
                var monitor = new TestMonitor();
                var coordinator = new UninstallExecutionCoordinator(f, RecheckFake.Own, f, f, f,
                    s.Case.Runner, runner, monitor);
                string name = "release during start " + scenario;
                try
                {
                    var token = coordinator.Confirm(s.Case.App, s.Case.Plan);
                    var result = coordinator.Execute(id, s.Case.App, s.Case.Plan, token);
                    var successor = UninstallOperationGate.TryEnter(Guid.NewGuid(), CancellationToken.None);
                    check(name, result.Reason == ExecutionReason.ReleasedByUser && result.ProcessMayHaveStarted &&
                        monitor.Offers == 0 && successor != null && (scenario == "null" || runner.Child.Disposals == 1) &&
                        (scenario != "throw" || result.Stage == FailureStage.Disposing));
                }
                catch (InvalidOperationException) { check(name, false); }
                finally { UninstallOperationGate.ResetForTests(); s.Cancel.Dispose(); }
            }
            foreach (string mode in new[] { "accept", "refuse", "throw", "worker" })
            {
                var s = new RunnerScenario();
                var f = s.Case.Source;
                var id = Guid.NewGuid();
                var runner = new SingleRunner();
                var child = runner.Child;
                var monitor = new TestMonitor { Mode = mode };
                var coordinator = new UninstallExecutionCoordinator(f, RecheckFake.Own, f, f, f,
                    s.Case.Runner, runner, monitor);
                var token = coordinator.Confirm(s.Case.App, s.Case.Plan);
                try
                {
                    if (mode == "accept") f.LeaseMode = "throw on dispose";
                    var r = coordinator.Execute(id, s.Case.App, s.Case.Plan, token);
                    string name = mode == "accept" ? "missing lease exception " + r.Reason :
                        mode == "throw" ? "monitor throws before acceptance" :
                        mode == "worker" ? "monitor worker creation fails" : "refused disposes once";
                    check(name, mode != "accept" && r.Reason == ExecutionReason.Unconfirmed &&
                        UninstallOperationGate.Status(id).State == UninstallOutcome.Unconfirmed &&
                        monitor.Offers == 1 && monitor.Accepted == null && child.Disposals == 1 &&
                        UninstallOperationGate.ReleaseByUser(id));
                }
                catch (InvalidOperationException e)
                {
                    var op = monitor.Accepted.Operation;
                    check("accepted + lease dispose throws", mode == "accept" &&
                        Equals(e.Data["OperationId"], id) && Equals(e.Data["LaunchState"], LaunchState.Started));
                    check("accepted retains CTS", op.IsCurrent && op.DisposeCount == 0);
                    check("accepted retains child", monitor.Accepted.Child == child && child.Disposals == 0);
                    check("second offer rejected", !op.HandOff() && monitor.Offers == 1 && op.DisposeCount == 0);
                    check("release cancels accepted monitor", UninstallOperationGate.ReleaseByUser(id) &&
                        op.Token.IsCancellationRequested && op.DisposeCount == 1);
                    child.Dispose();
                }
                finally { UninstallOperationGate.ResetForTests(); s.Cancel.Dispose(); }
            }

            var owner = Guid.NewGuid();
            var gate = Transferred(owner);
            check("foreign id", !gate.Complete(Guid.NewGuid(), true) && gate.IsCurrent && gate.DisposeCount == 0);
            check("CTS dispose once", gate.Complete(owner, false) && !gate.Complete(owner, false) &&
                gate.IsCurrent && gate.DisposeCount == 1);
            check("false then true without CTS", gate.Complete(owner, true) && !gate.IsCurrent && gate.DisposeCount == 1);
            check("repeated", !gate.Complete(owner, true) && gate.DisposeCount == 1);
            UninstallOperationGate.ResetForTests();
            owner = Guid.NewGuid();
            gate = Transferred(owner);
            check("after release", UninstallOperationGate.ReleaseByUser(owner) && !gate.Complete(owner, true));
            var next = Transferred(Guid.NewGuid());
            check("old operation", !gate.Complete(owner, true) && next.IsCurrent && next.DisposeCount == 0);
            UninstallOperationGate.ResetForTests();
            check("complete versus release", RaceCompletion(true));
            check("concurrent complete", RaceCompletion(false));
        }

        private static UninstallOperationGate Transferred(Guid id)
        {
            var op = UninstallOperationGate.TryEnter(id, CancellationToken.None);
            op.Started();
            if (!op.HandOff()) throw new InvalidOperationException();
            return op;
        }

        private static bool RaceCompletion(bool mixed)
        {
            for (int round = 0; round < 50; round++)
            using (var barrier = new Barrier(8))
            {
                var id = Guid.NewGuid();
                var op = Transferred(id);
                int wins = 0, errors = 0;
                var threads = new Thread[8];
                for (int i = 0; i < threads.Length; i++)
                {
                    bool release = mixed && i % 2 == 0;
                    threads[i] = new Thread(() =>
                    {
                        barrier.SignalAndWait();
                        try
                        {
                            if (release ? UninstallOperationGate.ReleaseByUser(id) : op.Complete(id, true))
                                Interlocked.Increment(ref wins);
                        }
                        catch (Exception) { Interlocked.Increment(ref errors); }
                    });
                    threads[i].Start();
                }
                foreach (var thread in threads) thread.Join();
                bool ok = wins == 1 && errors == 0 && !op.IsCurrent && op.DisposeCount == 1;
                UninstallOperationGate.ResetForTests();
                if (!ok) return false;
            }
            return true;
        }
    }
}
