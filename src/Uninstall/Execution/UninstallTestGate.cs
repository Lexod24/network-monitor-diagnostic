using System;

namespace NetworkMonitorApp
{
    // Remove this gate only in a dedicated PR explicitly approved by the user.
    internal sealed class UninstallTestGate
    {
        private readonly Guid[] codes;
        internal UninstallTestGate() : this(new Guid[0]) { }
        private UninstallTestGate(Guid[] codes) { this.codes = codes; }

        internal bool Allows(InstalledApplication app, UninstallPlan plan)
        {
            if (app == null || app.Identity == null || app.Publisher != "NSM Test" ||
                plan == null || plan.Reason != PlanReason.None) return false;

            var id = app.Identity;
            if (plan.Kind == PlanKind.Exe)
                return !id.ProductCode.HasValue && !plan.ProductCode.HasValue && id.SubKey != null &&
                    id.SubKey.StartsWith("NSM-Test-", StringComparison.Ordinal);

            return plan.Kind == PlanKind.Msi && id.ProductCode.HasValue &&
                plan.ProductCode == id.ProductCode && Array.IndexOf(codes, id.ProductCode.Value) >= 0;
        }
    }
}
