using System;
using System.Collections.Generic;
using System.Threading;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class TestMonitor : IUninstallMonitor
        {
            internal string Mode;
            internal UninstallHandoff Accepted;
            internal int Offers;

            public bool TryAccept(UninstallHandoff handoff)
            {
                Offers++;
                if (Mode == "worker") return false;
                if (Mode == "throw") throw new InvalidOperationException();
                if (Mode == "refuse" || Mode == "dispose error") return false;
                Accepted = handoff;
                return true;
            }

            internal bool Complete(Guid id, bool release)
            {
                return Accepted.Operation.Complete(id, release);
            }
        }

        private sealed class HandoffChild : IStartedUninstaller
        {
            internal bool FailDispose;
            internal int Disposals, Waits;
            public int ExitCode { get { return 0; } }
            public bool WaitForExit(int ms) { Waits++; return true; }
            public void Dispose()
            {
                Disposals++;
                if (FailDispose) throw new InvalidOperationException();
            }
        }

        private sealed class DelayedChild : IStartedUninstaller
        {
            private readonly FakeUninstallProcessRunner clock;
            internal int Waits, Disposals;
            internal DelayedChild(FakeUninstallProcessRunner clock) { this.clock = clock; }
            public int ExitCode { get { return 0; } }
            public bool WaitForExit(int ms)
            {
                Waits++;
                clock.Now += TimeSpan.FromMinutes(16);
                return false;
            }
            public void Dispose() { Disposals++; }
        }

        private static void TestHandoff(List<string> results)
        {
            TestSingleHandoff(results);
            Action<string, bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | handoff | " + name);
            foreach (bool free in new[] { true, false })
            {
                var owner = UninstallOperationId.Create();
                var gate = UninstallOperationGate.TryEnter(owner, CancellationToken.None);
                gate.Started();
                bool transferred = gate.HandOff();
                gate.Finish();
                check("finish preserves " + free, transferred && gate.IsCurrent && gate.DisposeCount == 0);
                check("complete " + free, gate.Complete(owner, free) && gate.IsCurrent != free && gate.DisposeCount == 1);
                UninstallOperationGate.ResetForTests();
            }

            var clock = new FakeUninstallProcessRunner();
            var stop = new CancellationTokenSource();
            var timer = UninstallOperationGate.TryEnter(Guid.NewGuid(), stop.Token);
            timer.Started();
            var slow = new DelayedChild(clock);
            timer.HandOff();
            bool retained = false;
            var probe = new WatchProbe { Stop = stop, AtTimeout = () => retained = slow.Waits == 1 && slow.Disposals == 0 };
            var timed = probe.Observe(new UninstallHandoff(timer.Id, PlanKind.Exe, slow, TimeSpan.Zero,
                timer, ExecutionReason.None, null), clock);
            check("monotonic deadline", timed.State == UninstallOutcome.TimedOut && retained && slow.Waits == 1);
            stop.Dispose();
            check("owner disposes", slow.Disposals == 1);
            UninstallOperationGate.ResetForTests();

            foreach (string mode in new[] { "default", "dispose error", "throw", "refuse", "release", "reserve", "late", "null", "unknown" })
            {
                var s = new RunnerScenario();
                var f = s.Case.Source;
                var id = UninstallOperationId.Create();
                var monitor = new TestMonitor { Mode = mode };
                var child = new HandoffChild { FailDispose = mode == "dispose error" };
                var runner = new WindowsUninstallProcessRunner(info =>
                {
                    s.Case.Runner.Now = TimeSpan.FromSeconds(7);
                    if (mode == "unknown") throw new System.IO.IOException();
                    return mode == "null" ? null : child;
                });
                var coordinator = new UninstallExecutionCoordinator(f, RecheckFake.Own, f, f, f,
                    s.Case.Runner, runner, mode == "default" ? null : monitor);
                var token = coordinator.Confirm(s.Case.App, s.Case.Plan);
                try
                {
                    var r = coordinator.Execute(id, s.Case.App, s.Case.Plan, token);
                    var h = monitor.Accepted;
                    if (mode == "default" || mode == "dispose error" || mode == "throw" || mode == "refuse")
                    {
                        check(mode, r.Reason == ExecutionReason.Unconfirmed && r.State == LaunchState.Started &&
                            h == null && monitor.Offers == (mode == "default" ? 0 : 1) && child.Waits == 0 &&
                            child.Disposals == 1 && UninstallOperationGate.ReleaseByUser(id));
                        continue;
                    }
                    bool missing = mode == "unknown" || mode == "null";
                    check(mode, r.Reason == ExecutionReason.LaunchAccepted && monitor.Offers == 1 &&
                        h != null && h.OperationId == id && h.Kind == PlanKind.Exe && h.Target == token.Target && !f.LeaseOpen &&
                        h.Child == (missing ? null : child) && h.ReturnedAt == TimeSpan.FromSeconds(7) &&
                        r.State == (missing ? LaunchState.Unknown : LaunchState.Started) &&
                        h.Operation.DisposeCount == 0 && child.Waits == 0 && child.Disposals == 0);
                    if (h == null) continue;
                    if (h.Child != null) h.Child.Dispose();
                    check(mode + " foreign", !monitor.Complete(Guid.NewGuid(), true) && h.Operation.IsCurrent &&
                        h.Operation.DisposeCount == 0);
                    if (mode == "late")
                    {
                        bool released = UninstallOperationGate.ReleaseByUser(id);
                        var next = UninstallOperationGate.TryEnter(Guid.NewGuid(), CancellationToken.None);
                        check("late complete", released && !monitor.Complete(id, true) && next != null &&
                            next.IsCurrent && h.Operation.Token.IsCancellationRequested);
                    }
                    else
                    {
                        bool free = mode != "reserve";
                        check(mode + " complete", monitor.Complete(id, free) && h.Operation.IsCurrent != free &&
                            monitor.Complete(id, true) == !free && !h.Operation.IsCurrent && !monitor.Complete(id, true));
                    }
                    check(mode + " ownership", h.Operation.DisposeCount == 1 && child.Disposals == (missing ? 0 : 1));
                }
                catch (InvalidOperationException) { check(mode, false); }
                finally { UninstallOperationGate.ResetForTests(); s.Cancel.Dispose(); }
            }
        }
    }
}
