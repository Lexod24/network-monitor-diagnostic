using System;

namespace NetworkMonitorApp
{
    internal sealed class UninstallHandoff
    {
        internal readonly ApplicationIdentity Target;
        internal Guid? ProductCode { get { return Target.ProductCode; } }
        internal readonly Guid OperationId;
        internal readonly PlanKind Kind;
        internal readonly IStartedUninstaller Child;
        internal readonly TimeSpan ReturnedAt;
        internal readonly UninstallOperationGate Operation;
        internal readonly ExecutionReason StartReason;

        internal UninstallHandoff(Guid id, PlanKind kind, IStartedUninstaller child, TimeSpan returnedAt,
            UninstallOperationGate operation, ExecutionReason reason, ApplicationIdentity target)
        {
            Target = target;
            OperationId = id;
            Kind = kind;
            Child = child;
            ReturnedAt = returnedAt;
            Operation = operation;
            StartReason = reason;
        }
    }

    internal interface IUninstallMonitor
    {
        // Only true transfers ownership. Refuse or throw before taking Child, never afterwards.
        bool TryAccept(UninstallHandoff handoff);
    }

    internal sealed class RefusingMonitor : IUninstallMonitor
    {
        public bool TryAccept(UninstallHandoff handoff) { return false; }
    }
}
