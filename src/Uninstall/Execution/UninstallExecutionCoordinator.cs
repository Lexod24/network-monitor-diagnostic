using System;
namespace NetworkMonitorApp
{
    internal enum LaunchState { NotStarted, Started, Unknown }
    internal enum FailureStage { Validation, Preparing, Starting, Wrapping, Waiting, ReadingExitCode, Disposing }
    internal enum ExecutionReason { None, NotInTestList, ConfirmationInvalid, AnotherOperationActive, RevalidationFailed,
        RunnerFailed, UacCancelled, TimedOut, WaitingCancelled, Unconfirmed, CancelledBeforeLaunch, NotLaunched, Superseded,
        InvalidOperationId, ReleasedByUser, LaunchAccepted, Closing }

    internal sealed class ExecutionResult
    {
        internal readonly ExecutionReason Reason;
        internal readonly RevalidationReason Detail;
        internal readonly Guid OperationId;
        internal readonly LaunchState State;
        internal readonly FailureStage Stage;
        internal readonly int? NativeErrorCode, ExitCode;
        internal bool ProcessMayHaveStarted { get { return State != LaunchState.NotStarted; } }

        internal ExecutionResult(Guid id, ExecutionReason reason, RevalidationReason detail = RevalidationReason.None,
            UninstallOperationGate operation = null)
        {
            OperationId = id;
            if (operation != null)
            {
                State = operation.State;
                Stage = operation.Stage;
                NativeErrorCode = operation.NativeErrorCode;
                ExitCode = operation.ExitCode;
            }
            Reason = reason;
            Detail = detail;
        }
    }

    internal sealed class UninstallExecutionCoordinator
    {
        private readonly UninstallTestGate testGate = new UninstallTestGate();
        private readonly IApplicationRegistry registry;
        private readonly string ownDirectory;
        private readonly ICommandFiles files;
        private readonly IExecutableIdentityReader reader;
        private readonly IMsiProductQuery msi;
        private readonly IClock clock;
        private readonly IUninstallProcessRunner runner;
        private readonly IUninstallMonitor monitor;

        internal UninstallExecutionCoordinator(IApplicationRegistry registry, string ownDirectory,
            ICommandFiles files, IExecutableIdentityReader reader, IMsiProductQuery msi,
            IClock clock, IUninstallProcessRunner runner, IUninstallMonitor monitor = null)
        {
            this.registry = registry;
            this.ownDirectory = ownDirectory;
            this.files = files;
            this.reader = reader;
            this.msi = msi;
            this.clock = clock;
            this.runner = runner;
            this.monitor = monitor ?? new RefusingMonitor();
        }

        internal UninstallConfirmation Confirm(InstalledApplication app, UninstallPlan plan)
        {
            return testGate.Allows(app, plan)
                ? UninstallConfirmation.Capture(this, app, plan, reader, clock) : null;
        }

        // None is internal to Start and Wait. Execute returns LaunchAccepted only after transfer.
        internal ExecutionResult Execute(Guid id, InstalledApplication app, UninstallPlan plan, UninstallConfirmation token,
            System.Threading.CancellationToken cancel = default(System.Threading.CancellationToken))
        {
            if (id == Guid.Empty)
                return new ExecutionResult(id, ExecutionReason.InvalidOperationId);
            if (!testGate.Allows(app, plan))
            {
                if (token != null) token.Invalidate();
                return new ExecutionResult(id, ExecutionReason.NotInTestList);
            }
            ExecutionReason refusal;
            var operation = UninstallOperationGate.TryEnter(id, cancel, out refusal);
            if (operation == null)
                return new ExecutionResult(id, refusal);
            bool attempted = false;
            try
            {
                if (token == null || !token.Consume(this, app, plan, clock))
                    return new ExecutionResult(id, ExecutionReason.ConfirmationInvalid);

                var result = UninstallRevalidation.Check(token.Target, plan, token.File,
                    registry, ownDirectory, files, reader, msi);
                if (!result.Approved)
                    return new ExecutionResult(id, ExecutionReason.RevalidationFailed, result.Reason);
                // Obtain a fresh identity under locks that survive until Start returns.
                using (var lease = reader.Acquire(plan.Executable))
                {
                    if (lease == null || !token.File.Matches(lease.Identity))
                        return new ExecutionResult(id, ExecutionReason.RevalidationFailed,
                            lease == null ? RevalidationReason.UnsafeFile : RevalidationReason.FileChanged);
                    if (operation.Token.IsCancellationRequested)
                        return new ExecutionResult(id, ExecutionReason.CancelledBeforeLaunch);

                    operation.Stage = FailureStage.Preparing;
                    operation.Clock = clock;
                    IStartedUninstaller child = null;
                    ExecutionReason reason;
                    try
                    {
                        var start = runner.Start(plan, lease, operation);
                        child = start.Child;
                        reason = start.Reason;
                    }
                    catch (System.ComponentModel.Win32Exception e)
                    {
                        operation.NativeErrorCode = e.NativeErrorCode;
                        reason = ExecutionReason.RunnerFailed;
                    }
                    catch (System.IO.IOException) { reason = ExecutionReason.RunnerFailed; }
                    catch (UnauthorizedAccessException) { reason = ExecutionReason.RunnerFailed; }
                    catch (System.Security.SecurityException) { reason = ExecutionReason.RunnerFailed; }
                    catch (InvalidOperationException) { reason = ExecutionReason.RunnerFailed; }
                    if (operation.State != LaunchState.NotStarted)
                    {
                        attempted = true;
                        reason = Offer(id, plan.Kind, token.Target, operation, child, reason);
                    }
                    else reason = operation.Finish(reason);
                    return new ExecutionResult(id, reason, operation: operation);
                }
            }
            catch (Exception e)
            {
                if (IsFatal(e)) throw;
                if (!attempted && operation.State != LaunchState.NotStarted && operation.ReturnedAt.HasValue)
                    Offer(id, plan.Kind, token.Target, operation, null, ExecutionReason.RunnerFailed);
                e.Data["OperationId"] = id;
                e.Data["LaunchState"] = operation.State;
                throw;
            }
            finally { operation.Finish(); }
        }

        private static bool IsFatal(Exception error)
        {
            return error is OutOfMemoryException || error is StackOverflowException ||
                error is AccessViolationException || error is System.Threading.ThreadAbortException;
        }

        private ExecutionReason Offer(Guid id, PlanKind kind, ApplicationIdentity target, UninstallOperationGate operation,
            IStartedUninstaller child, ExecutionReason reason)
        {
            if (!operation.HandOff(kind, target))
            {
                try { if (child != null) child.Dispose(); }
                catch (Exception error)
                {
                    if (IsFatal(error)) throw;
                    operation.Stage = FailureStage.Disposing;
                }
                return operation.Finish(reason);
            }
            bool accepted = false;
            try
            {
                var handoff = new UninstallHandoff(id, kind, child, operation.ReturnedAt ?? clock.Now, operation, reason, target);
                accepted = monitor.TryAccept(handoff);
            }
            catch (Exception error)
            {
                if (IsFatal(error)) throw;
            }
            finally
            {
                if (!accepted)
                {
                    operation.Complete(id, false);
                    if (child != null)
                    {
                        try { child.Dispose(); }
                        catch (Exception error)
                        {
                            if (IsFatal(error)) throw;
                            operation.Stage = FailureStage.Disposing;
                        }
                    }
                }
            }
            return accepted ? ExecutionReason.LaunchAccepted : ExecutionReason.Unconfirmed;
        }
    }
}
