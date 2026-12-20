namespace NetworkMonitorApp
{
    internal enum MsiExitInterpretation
    {
        Unknown, ReconcileRequired, RebootRequired, RebootInitiated, UserCancelled,
        FatalError, UnknownProduct, AnotherInstallActive
    }

    internal static class MsiExit
    {
        internal static MsiExitInterpretation Interpret(PlanKind kind, int? code)
        {
            if (kind != PlanKind.Msi) return MsiExitInterpretation.Unknown;
            switch (code)
            {
                case 0: return MsiExitInterpretation.ReconcileRequired;
                case 3010: return MsiExitInterpretation.RebootRequired;
                case 1641: return MsiExitInterpretation.RebootInitiated;
                case 1602: return MsiExitInterpretation.UserCancelled;
                case 1603: return MsiExitInterpretation.FatalError;
                case 1605: return MsiExitInterpretation.UnknownProduct;
                case 1618: return MsiExitInterpretation.AnotherInstallActive;
                default: return MsiExitInterpretation.Unknown;
            }
        }
    }
}
