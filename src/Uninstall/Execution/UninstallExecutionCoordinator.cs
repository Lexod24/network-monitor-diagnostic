namespace NetworkMonitorApp
{
    internal enum ExecutionReason { None, NotInTestList, ConfirmationInvalid, AnotherOperationActive, RevalidationFailed }

    internal sealed class ExecutionResult
    {
        internal readonly ExecutionReason Reason;
        internal readonly RevalidationReason Detail;
        internal bool Launched { get { return Reason == ExecutionReason.None; } }
        internal ExecutionResult(ExecutionReason reason, RevalidationReason detail = RevalidationReason.None)
        {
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

        internal UninstallExecutionCoordinator(IApplicationRegistry registry, string ownDirectory,
            ICommandFiles files, IExecutableIdentityReader reader, IMsiProductQuery msi,
            IClock clock, IUninstallProcessRunner runner)
        {
            this.registry = registry;
            this.ownDirectory = ownDirectory;
            this.files = files;
            this.reader = reader;
            this.msi = msi;
            this.clock = clock;
            this.runner = runner;
        }

        internal UninstallConfirmation Confirm(InstalledApplication app, UninstallPlan plan)
        {
            return testGate.Allows(app, plan)
                ? UninstallConfirmation.Capture(this, app, plan, reader, clock) : null;
        }

        internal ExecutionResult Execute(InstalledApplication app, UninstallPlan plan, UninstallConfirmation token)
        {
            if (!testGate.Allows(app, plan))
            {
                if (token != null) token.Invalidate();
                return new ExecutionResult(ExecutionReason.NotInTestList);
            }
            if (!UninstallOperationGate.TryEnter())
                return new ExecutionResult(ExecutionReason.AnotherOperationActive);
            try
            {
                if (token == null || !token.Consume(this, app, plan, clock))
                    return new ExecutionResult(ExecutionReason.ConfirmationInvalid);

                var result = UninstallRevalidation.Check(token.Target, plan, token.File,
                    registry, ownDirectory, files, reader, msi);
                if (!result.Approved)
                    return new ExecutionResult(ExecutionReason.RevalidationFailed, result.Reason);
                runner.Run(plan);
                return new ExecutionResult(ExecutionReason.None);
            }
            finally { UninstallOperationGate.Exit(); }
        }
    }
}
