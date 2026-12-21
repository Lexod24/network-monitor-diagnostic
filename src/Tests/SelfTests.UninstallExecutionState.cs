using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private static void TestExecutionState(List<string> results)
        {
            TestOperationId(results);
            TestHandoff(results);
            TestReconciliation(results);
            TestMonitorLoop(results);
            Action<string, bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | execution | " + name);
            foreach (int code in new[] { 1223, 2, 3, 5, 32, 740, 1260, 9999 })
            foreach (string stage in new[] { "start", "wrap", "wait" })
            {
                var s = new RunnerScenario { Mode = "exit" };
                var id = UninstallOperationId.Create();
                var runner = new WindowsUninstallProcessRunner(info =>
                {
                    if (stage == "start") throw new Win32Exception(code);
                    return s;
                }, raw =>
                {
                    if (stage == "wrap") throw new Win32Exception(code);
                    return new FailingWait(code);
                });
                var result = ExecuteWith(s, id, runner);
                check("stage " + stage + " " + code, result.Stage == (stage == "start" ? FailureStage.Starting :
                    stage == "wrap" ? FailureStage.Wrapping : FailureStage.Waiting));
                if (stage == "wait")
                {
                    var failure = UninstallOperationGate.Status(id);
                    check("snapshot wait " + code, failure.MonitorFailure == MonitorFailure.Wait &&
                        failure.FailureStage == FailureStage.Waiting && failure.NativeErrorCode == code &&
                        failure.State == UninstallOutcome.Unconfirmed && !failure.CanScanLeftovers);
                }
                bool uac = stage == "start" && code == 1223;
                var state = uac ? LaunchState.NotStarted : stage == "start" ? LaunchState.Unknown : LaunchState.Started;
                check(stage + " " + code, result.OperationId == id && result.State == state &&
                    result.Reason == (uac ? ExecutionReason.UacCancelled : ExecutionReason.RunnerFailed) &&
                    result.NativeErrorCode == code && result.ProcessMayHaveStarted == !uac &&
                    (uac ? UninstallOperationGate.TryEnter(Guid.NewGuid(), CancellationToken.None) != null :
                        UninstallOperationGate.ReleaseByUser(id)));
                UninstallOperationGate.ResetForTests();
                s.Cancel.Dispose();
            }

            foreach (string mode in new[] { "before", "after", "unknown", "timeout", "null", "exception", "fatal", "release" })
            {
                var s = new RunnerScenario { Mode = mode };
                var id = UninstallOperationId.Create();
                bool refused = false, released = false;
                UninstallOperationGate successor = null;
                var runner = new WindowsUninstallProcessRunner(info =>
                {
                    s.Calls++;
                    refused = !UninstallOperationGate.ReleaseByUser(id);
                    if (mode == "fatal") throw new OutOfMemoryException();
                    if (mode == "exception") throw new NullReferenceException();
                    if (mode == "unknown") throw new System.IO.IOException();
                    if (mode == "after") s.Cancel.Cancel();
                    return mode == "null" ? null : s;
                }, raw =>
                {
                    if (mode == "release")
                    {
                        released = UninstallOperationGate.ReleaseByUser(id);
                        successor = UninstallOperationGate.TryEnter(Guid.NewGuid(), CancellationToken.None);
                    }
                    return s;
                });
                if (mode == "before") s.Cancel.Cancel();
                try
                {
                    var r = ExecuteWith(s, id, runner);
                    if (mode == "exception" || mode == "fatal") check(mode, false);
                    else if (mode == "before")
                        check(mode, r.Reason == ExecutionReason.CancelledBeforeLaunch && !r.ProcessMayHaveStarted && s.Calls == 0);
                    else if (mode == "release")
                        check(mode, refused && released && r.Reason == ExecutionReason.ReleasedByUser && s.Waited == 0 &&
                            successor != null && successor.IsCurrent && !successor.Token.IsCancellationRequested);
                    else
                    {
                        var reason = mode == "after" ? ExecutionReason.WaitingCancelled :
                            mode == "unknown" ? ExecutionReason.RunnerFailed :
                            mode == "null" ? ExecutionReason.Unconfirmed : ExecutionReason.TimedOut;
                        check(mode, refused && s.Calls == 1 && r.Reason == reason && r.ProcessMayHaveStarted &&
                            r.State == (mode == "unknown" || mode == "null" ? LaunchState.Unknown : LaunchState.Started) &&
                            UninstallOperationGate.ReleaseByUser(id));
                    }
                }
                catch (OutOfMemoryException)
                {
                    check(mode, mode == "fatal" && UninstallOperationGate.ReleaseByUser(id));
                }
                catch (NullReferenceException e)
                {
                    check(mode, mode == "exception" && id.Equals(e.Data["OperationId"]) &&
                        LaunchState.Unknown.Equals(e.Data["LaunchState"]) && UninstallOperationGate.ReleaseByUser(id));
                }
                finally { UninstallOperationGate.ResetForTests(); s.Cancel.Dispose(); }
            }

            var owner = Guid.NewGuid();
            var op = UninstallOperationGate.TryEnter(owner, CancellationToken.None);
            check("validating", !UninstallOperationGate.ReleaseByUser(owner) && !op.Token.IsCancellationRequested);
            bool monitorStopped = false;
            op.Token.Register(() => monitorStopped = true);
            op.Started();
            check("release empty", !UninstallOperationGate.ReleaseByUser(Guid.Empty));
            check("foreign id", !UninstallOperationGate.ReleaseByUser(Guid.NewGuid()) && !op.Token.IsCancellationRequested);
            check("owner cancellation", UninstallOperationGate.ReleaseByUser(owner) && op.Token.IsCancellationRequested && monitorStopped);
            check("release twice", !UninstallOperationGate.ReleaseByUser(owner));
            var nextId = Guid.NewGuid();
            var next = UninstallOperationGate.TryEnter(nextId, CancellationToken.None);
            check("enter after release", next != null);
            check("stale id", next != null && !UninstallOperationGate.ReleaseByUser(owner) && !next.Token.IsCancellationRequested);
            next.Finish();
            check("release after finish", !UninstallOperationGate.ReleaseByUser(nextId));
            var empty = new RunnerScenario();
            var rejected = ExecuteWith(empty, Guid.Empty, new WindowsUninstallProcessRunner(empty.Start));
            check("empty operation id", empty.Calls == 0 && !rejected.ProcessMayHaveStarted &&
                rejected.Reason == ExecutionReason.InvalidOperationId);
            empty.Cancel.Dispose();

            foreach (int code in new[] { 0, 5, 3010, -1, -2, -3 })
            {
                var scenario = new RunnerScenario();
                var id = UninstallOperationId.Create();
                var runner = new WindowsUninstallProcessRunner(info => new ExitProbe { Code = code });
                var result = ExecuteWith(scenario, id, runner);
                var snapshot = UninstallOperationGate.Status(id);
                bool started = result.State == LaunchState.Started && snapshot.ProcessState == ProcessState.Exited;
                if (code < 0)
                    check("diagnostics " + code, snapshot.NativeErrorCode == (code == -2 ? (int?)null : 1223) &&
                        snapshot.DisposeFailed == (code == -3) && snapshot.ExitCodeReadFailed == (code != -3) &&
                        (code == -3 || snapshot.ExitCode == null));
                if (code >= 0)
                    check("exit " + code, started && result.Reason == ExecutionReason.None && result.ExitCode == code);
                else
                    check(code == -3 ? "dispose Win32" : code == -2 ? "exit invalid operation" : "exit Win32",
                        started && result.Reason == ExecutionReason.RunnerFailed &&
                        result.Stage == (code == -3 ? FailureStage.Disposing : FailureStage.ReadingExitCode) &&
                        UninstallOperationGate.ReleaseByUser(id));
                UninstallOperationGate.ResetForTests();
                scenario.Cancel.Dispose();
            }

            for (int round = 1; round <= 50; round++)
            using (var barrier = new Barrier(8))
            {
                var id = UninstallOperationId.Create();
                UninstallOperationGate.TryEnter(id, CancellationToken.None).Started();
                int wins = 0;
                var threads = Array.ConvertAll(new int[8], _ => new Thread(() =>
                {
                    barrier.SignalAndWait();
                    if (UninstallOperationGate.ReleaseByUser(id)) Interlocked.Increment(ref wins);
                }));
                foreach (var thread in threads) thread.Start();
                foreach (var thread in threads) thread.Join();
                check("release race " + round, wins == 1);
                UninstallOperationGate.ResetForTests();
            }

            foreach (string name in new[] { "other.exe", "TEST.exe", "bad.cmd", "bad.bat", "bad.dll",
                "bad.msi", "bad.exe.txt", "", null, "closed", "missing", "cancel", "ok.EXE" })
            {
                var source = new RecheckFake();
                int calls = 0;
                var runner = new WindowsUninstallProcessRunner(info => { calls++; return null; });
                string path = name == "other.exe" || name == "TEST.exe" ? "test.exe" :
                    name == "closed" || name == "missing" || name == "cancel" ? "test.exe" : name;
                var plan = new UninstallPlan(PlanKind.Exe, PlanReason.None, "stamp", path);
                var gate = UninstallOperationGate.TryEnter(Guid.NewGuid(), new CancellationToken(name == "cancel"));
                using (var lease = name == "missing" ? null : new ExecutableLease(
                    name == "other.exe" || name == "TEST.exe" ? name : path, source.Expected, () => { }))
                {
                    if (name == "closed") lease.Dispose();
                    ExecutionReason reason;
                    try { reason = runner.Start(plan, lease, gate).Reason; }
                    catch (ArgumentException) { reason = ExecutionReason.RunnerFailed; }
                    check("lease " + (name == "" ? "empty" : name ?? "null"), name == "ok.EXE" ?
                        calls == 1 && reason == ExecutionReason.Unconfirmed :
                        calls == 0 && reason == (name == "cancel" ? ExecutionReason.CancelledBeforeLaunch : ExecutionReason.NotLaunched));
                }
                UninstallOperationGate.ResetForTests();
            }
        }

        private static ExecutionResult ExecuteWith(RunnerScenario s, Guid id, IUninstallProcessRunner runner)
        {
            var f = s.Case.Source;
            var monitor = new TestMonitor();
            var coordinator = new UninstallExecutionCoordinator(f, RecheckFake.Own, f, f, f, s.Case.Runner, runner, monitor);
            var token = coordinator.Confirm(s.Case.App, s.Case.Plan);
            var immediate = coordinator.Execute(id, s.Case.App, s.Case.Plan, token, s.Cancel.Token);
            if (immediate.Reason != ExecutionReason.LaunchAccepted) return immediate;
            var h = monitor.Accepted;
            if (immediate.OperationId != id || h.OperationId != id || immediate.State != h.Operation.State ||
                immediate.NativeErrorCode != h.Operation.NativeErrorCode || immediate.Stage != h.Operation.Stage)
                throw new InvalidOperationException("Inconsistent handoff");
            if (h.Child == null)
            {
                monitor.Complete(id, false);
                return new ExecutionResult(id, h.StartReason, operation: h.Operation);
            }
            var status = new WatchProbe { Stop = s.Cancel }.Observe(h, s.Case.Runner);
            if (status.OperationId != id || status.Generation != h.Operation.Generation || !h.Operation.IsCurrent)
                throw new InvalidOperationException("Lost ownership");
            var reason = status.State == UninstallOutcome.TimedOut ? ExecutionReason.TimedOut :
                status.State == UninstallOutcome.WaitingCancelled ? ExecutionReason.WaitingCancelled :
                status.MonitorFailure != MonitorFailure.None ? ExecutionReason.RunnerFailed :
                status.ProcessState == ProcessState.Exited ? ExecutionReason.None : ExecutionReason.Unconfirmed;
            h.Operation.Stage = status.FailureStage ?? h.Operation.Stage;
            h.Operation.NativeErrorCode = status.NativeErrorCode;
            h.Operation.ExitCode = status.ExitCode;
            return new ExecutionResult(id, reason, operation: h.Operation);
        }

        private sealed class ExitProbe : IStartedUninstaller
        {
            internal int Code;
            public bool WaitForExit(int ms) { return true; }
            public int ExitCode
            {
                get
                {
                    if (Code == -1) throw new Win32Exception(1223);
                    if (Code == -2) throw new InvalidOperationException();
                    return Code;
                }
            }
            public void Dispose() { if (Code == -3) throw new Win32Exception(1223); }
        }

        private sealed class FailingWait : IStartedUninstaller
        {
            private readonly int code;
            internal FailingWait(int code) { this.code = code; }
            public int ExitCode { get { return 0; } }
            public bool WaitForExit(int ms) { throw new Win32Exception(code); }
            public void Dispose() { }
        }
    }
}
