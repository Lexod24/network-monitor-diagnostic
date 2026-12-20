using System;
using System.Collections.Generic;
using System.Threading;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private static void TestOperationId(List<string> results)
        {
            Action<string, bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | operation id | " + name);
            var ids = new HashSet<Guid>();
            for (int i = 0; i < 1000; i++)
            {
                var id = UninstallOperationId.Create();
                var operation = UninstallOperationGate.TryEnter(id, CancellationToken.None);
                if (operation == null) break;
                ids.Add(id);
                operation.Finish();
            }
            check("1000 unique nonempty operations", ids.Count == 1000 && !ids.Contains(Guid.Empty));

            var owner = Guid.NewGuid();
            var active = UninstallOperationGate.TryEnter(owner, CancellationToken.None);
            var c = new ExecutionCase();
            var rejected = c.Coordinator.Execute(Guid.Empty, c.App, c.Plan, c.Token);
            check("empty while occupied", rejected.Reason == ExecutionReason.InvalidOperationId &&
                !rejected.ProcessMayHaveStarted && c.Runner.Calls == 0 && active.IsCurrent);
            active.Finish();
            active.Finish();
            check("not started dispose once", active.DisposeCount == 1);

            var completed = c.Coordinator.Execute(owner, c.App, c.Plan, c.Token);
            var finished = c.Runner.Operation;
            check("completion after handoff", completed.Reason == ExecutionReason.LaunchAccepted &&
                finished != null && finished.DisposeCount == 0 && finished.Complete(owner, false));
            check("post start finish disposes", completed.OperationId == owner && finished != null &&
                finished.IsCurrent && finished.DisposeCount == 1);
            bool released = UninstallOperationGate.ReleaseByUser(owner);
            var next = UninstallOperationGate.TryEnter(Guid.NewGuid(), CancellationToken.None);
            check("release after execute", released && next != null && finished.DisposeCount == 1);
            UninstallOperationGate.ResetForTests();
            next.Finish();
            check("reset dispose once", next.DisposeCount == 1);

            foreach (string mode in new[] { "manual", "callback", "pending" })
            {
                var id = Guid.NewGuid();
                var op = UninstallOperationGate.TryEnter(id, CancellationToken.None);
                if (mode == "pending") op.Starting();
                else op.Started();
                bool detached = false;
                op.Token.Register(() =>
                {
                    detached = !op.IsCurrent;
                    if (mode == "callback") throw new InvalidOperationException();
                });
                bool ok = false;
                try
                {
                    if (mode == "pending")
                    {
                        op.Finish();
                        check("uncertain finish disposes", op.IsCurrent && op.DisposeCount == 1);
                    }
                    ok = UninstallOperationGate.ReleaseByUser(id);
                }
                catch (AggregateException) { ok = false; }
                op.Finish();
                check(mode + " dispose once", ok && !op.IsCurrent && op.DisposeCount == 1 &&
                    (mode == "pending" || detached));
                UninstallOperationGate.ResetForTests();
            }

            var fatalId = Guid.NewGuid();
            var fatal = UninstallOperationGate.TryEnter(fatalId, CancellationToken.None);
            fatal.Started();
            fatal.Token.Register(() => { throw new OutOfMemoryException(); });
            bool propagated = false;
            try { UninstallOperationGate.ReleaseByUser(fatalId); }
            catch (OutOfMemoryException) { propagated = true; }
            catch (AggregateException ex) { propagated = ex.InnerException is OutOfMemoryException; }
            check("fatal callback propagates", propagated && !fatal.IsCurrent && fatal.DisposeCount == 1);

            var old = new ExecutionCase();
            UninstallOperationGate replacement = null;
            old.Runner.DuringRun = () =>
            {
                UninstallOperationGate.ResetForTests();
                replacement = UninstallOperationGate.TryEnter(Guid.NewGuid(), CancellationToken.None);
            };
            var late = old.Execute();
            check("replacement superseded", late.Reason == ExecutionReason.Superseded &&
                late.ProcessMayHaveStarted && replacement != null && replacement.IsCurrent &&
                old.Runner.Operation.DisposeCount == 1);
            UninstallOperationGate.ResetForTests();
        }
    }
}
