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
            Action<string, bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | execution | " + name);
            foreach (int code in new[] { 1223, 2, 3, 5, 32, 740, 1260, 9999 })
            foreach (string stage in new[] { "start", "wrap", "wait" })
            {
                var s = new RunnerScenario { Mode = "exit" };
                var id = Guid.NewGuid();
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
                var id = Guid.NewGuid();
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
                        check(mode, refused && released && r.Reason == ExecutionReason.Superseded && s.Waited == 0 &&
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
            check("foreign id", !UninstallOperationGate.ReleaseByUser(Guid.NewGuid()) && !op.Token.IsCancellationRequested);
            check("owner cancellation", UninstallOperationGate.ReleaseByUser(owner) && op.Token.IsCancellationRequested && monitorStopped);
            var next = UninstallOperationGate.TryEnter(Guid.NewGuid(), CancellationToken.None);
            check("stale id", next != null && !UninstallOperationGate.ReleaseByUser(owner) && !next.Token.IsCancellationRequested);
            UninstallOperationGate.ResetForTests();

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
                    try { reason = runner.Run(plan, lease, gate); }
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
            var coordinator = new UninstallExecutionCoordinator(f, RecheckFake.Own, f, f, f, s.Case.Runner, runner);
            var token = coordinator.Confirm(s.Case.App, s.Case.Plan);
            return coordinator.Execute(id, s.Case.App, s.Case.Plan, token, s.Cancel.Token);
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
