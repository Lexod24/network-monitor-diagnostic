using System;

namespace NetworkMonitorApp
{
    internal static class ProcessWatcher
    {
        internal static ExecutionReason Wait(IStartedUninstaller child, UninstallOperationGate operation,
            IClock clock, TimeSpan returnedAt)
        {
            try { return WaitCore(child, operation, clock, returnedAt); }
            catch (System.ComponentModel.Win32Exception error)
            {
                operation.NativeErrorCode = error.NativeErrorCode;
                return ExecutionReason.RunnerFailed;
            }
            catch (InvalidOperationException) { return ExecutionReason.RunnerFailed; }
            catch (System.IO.IOException) { return ExecutionReason.RunnerFailed; }
            catch (UnauthorizedAccessException) { return ExecutionReason.RunnerFailed; }
            catch (System.Security.SecurityException) { return ExecutionReason.RunnerFailed; }
        }

        private static ExecutionReason WaitCore(IStartedUninstaller child, UninstallOperationGate operation,
            IClock clock, TimeSpan returnedAt)
        {
            try
            {
                operation.Stage = FailureStage.Waiting;
                var deadline = returnedAt + TimeSpan.FromMinutes(15);
                while (true)
                {
                    if (operation.Token.IsCancellationRequested) return ExecutionReason.WaitingCancelled;
                    var remaining = deadline - clock.Now;
                    if (remaining <= TimeSpan.Zero) return ExecutionReason.TimedOut;
                    bool exited = child.WaitForExit((int)Math.Min(500, Math.Ceiling(remaining.TotalMilliseconds)));
                    if (operation.Token.IsCancellationRequested) return ExecutionReason.WaitingCancelled;
                    if (!exited) continue;
                    operation.Stage = FailureStage.ReadingExitCode;
                    operation.ExitCode = child.ExitCode;
                    return ExecutionReason.None;
                }
            }
            finally
            {
                var stage = operation.Stage;
                operation.Stage = FailureStage.Disposing;
                child.Dispose();
                operation.Stage = stage;
            }
        }
    }
}
