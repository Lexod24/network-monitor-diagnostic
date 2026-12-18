using System;
using System.Threading;

namespace NetworkMonitorApp
{
    internal sealed class UninstallConfirmation
    {
        internal readonly ApplicationIdentity Target;
        internal readonly ExecutableIdentity File;
        private readonly UninstallPlan confirmed;
        private readonly UninstallExecutionCoordinator owner;
        private readonly TimeSpan issued;
        private int consumed;

        private UninstallConfirmation(UninstallExecutionCoordinator owner, ApplicationIdentity target,
            UninstallPlan plan, ExecutableIdentity file, TimeSpan issued)
        {
            this.owner = owner;
            Target = target;
            confirmed = plan;
            File = file;
            this.issued = issued;
        }

        internal static UninstallConfirmation Capture(UninstallExecutionCoordinator owner,
            InstalledApplication app, UninstallPlan plan, IExecutableIdentityReader reader, IClock clock)
        {
            var target = app.Identity;
            if (String.IsNullOrEmpty(plan.Executable) ||
                plan.Fingerprint != UninstallCommandPolicy.Fingerprint(app)) return null;

            var now = clock.Now;
            var file = reader.Read(plan.Executable);
            return file == null ? null : new UninstallConfirmation(owner, target, plan, file, now);
        }

        internal void Invalidate() { Interlocked.Exchange(ref consumed, 1); }

        internal bool Consume(UninstallExecutionCoordinator caller, InstalledApplication app,
            UninstallPlan plan, IClock clock)
        {
            if (Interlocked.Exchange(ref consumed, 1) != 0 || caller != owner) return false;
            var now = clock.Now;
            var id = app.Identity;
            return now >= issued && now - issued < TimeSpan.FromSeconds(60) &&
                Target.Hive == id.Hive && Target.View == id.View && Target.SubKey == id.SubKey &&
                Target.ProductCode == id.ProductCode && confirmed.Fingerprint == plan.Fingerprint &&
                confirmed.Kind == plan.Kind && confirmed.Reason == plan.Reason &&
                confirmed.Executable == plan.Executable && confirmed.Arguments == plan.Arguments &&
                confirmed.ProductCode == plan.ProductCode && plan.Fingerprint == UninstallCommandPolicy.Fingerprint(app);
        }
    }
}
