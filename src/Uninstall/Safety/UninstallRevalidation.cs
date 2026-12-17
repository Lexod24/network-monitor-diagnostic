using System;

namespace NetworkMonitorApp
{
    internal enum RevalidationReason
    {
        None, InvalidPlan, KeyAbsent, Incomplete, AccessDenied, SystemError,
        Protected, FingerprintChanged, PlanChanged, SharedFolder, UnsafeFile,
        FileChanged, MsiNotInstalled
    }

    internal sealed class RevalidationResult
    {
        internal readonly RevalidationReason Reason;
        internal bool Approved { get { return Reason == RevalidationReason.None; } }
        internal RevalidationResult(RevalidationReason reason) { Reason = reason; }
    }

    internal static class UninstallRevalidation
    {
        internal static RevalidationResult Check(ApplicationIdentity target, UninstallPlan confirmed,
            ExecutableIdentity expected, IApplicationRegistry registry, string ownDirectory,
            ICommandFiles files, IExecutableIdentityReader reader, IMsiProductQuery msi)
        {
            if (confirmed == null || expected == null || confirmed.Reason != PlanReason.None ||
                (confirmed.Kind != PlanKind.Exe && confirmed.Kind != PlanKind.Msi) ||
                String.IsNullOrEmpty(confirmed.Fingerprint) || String.IsNullOrEmpty(confirmed.Executable))
                return new RevalidationResult(RevalidationReason.InvalidPlan);

            var snapshot = new RevalidationInventory(registry);
            var strict = StrictInventoryReader.Read(snapshot, target);
            switch (strict.State)
            {
                case InventoryReadState.Complete: break;
                case InventoryReadState.AccessDenied: return new RevalidationResult(RevalidationReason.AccessDenied);
                case InventoryReadState.KeyAbsent: return new RevalidationResult(RevalidationReason.KeyAbsent);
                case InventoryReadState.Incomplete: return new RevalidationResult(RevalidationReason.Incomplete);
                default: return new RevalidationResult(RevalidationReason.SystemError);
            }

            var inventory = snapshot.Replay(ownDirectory);
            var item = inventory.Entries.Find(x => SameKey(x.Application.Identity, target));
            if (item == null || !item.CanUninstall)
                return new RevalidationResult(RevalidationReason.Protected);

            var current = UninstallCommandPolicy.Build(item, inventory, files);
            if (current.Fingerprint != confirmed.Fingerprint)
                return new RevalidationResult(RevalidationReason.FingerprintChanged);
            if (current.Reason == PlanReason.SharedFolder)
                return new RevalidationResult(RevalidationReason.SharedFolder);
            if (current.Reason == PlanReason.UnsafeFile || current.Reason == PlanReason.InvalidLocation)
                return new RevalidationResult(RevalidationReason.UnsafeFile);
            if (current.Kind != confirmed.Kind || current.Reason != PlanReason.None ||
                current.Executable != confirmed.Executable || current.Arguments != confirmed.Arguments ||
                current.ProductCode != confirmed.ProductCode)
                return new RevalidationResult(RevalidationReason.PlanChanged);

            if (current.Kind == PlanKind.Msi &&
                (msi == null || msi.Query(item.Application.Identity) != MsiProductState.Installed))
                return new RevalidationResult(RevalidationReason.MsiNotInstalled);

            // Check the file last, after potentially slow MSI enumeration.
            var observed = reader.Read(current.Executable);
            if (observed == null) return new RevalidationResult(RevalidationReason.UnsafeFile);
            return new RevalidationResult(expected.Matches(observed) ?
                RevalidationReason.None : RevalidationReason.FileChanged);
        }

        private static bool SameKey(ApplicationIdentity left, ApplicationIdentity right)
        {
            return left.Hive == right.Hive && left.View == right.View && left.ProductCode == right.ProductCode &&
                String.Equals(left.SubKey, right.SubKey, StringComparison.OrdinalIgnoreCase);
        }
    }
}
