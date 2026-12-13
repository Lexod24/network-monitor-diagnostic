namespace NetworkMonitorApp
{
    internal sealed class BenchmarkBoost
    {
        private readonly GamePriority priorityBoost;
        private readonly GamePowerPlan powerPlan;
        private bool resumePriorityBoost, resumePowerBoost;
        internal BenchmarkMode? Mode { get; private set; }

        internal BenchmarkBoost(GamePriority priority, GamePowerPlan power)
        {
            priorityBoost = priority;
            powerPlan = power;
        }

        internal void Cancel() { Mode = null; }

        internal void Begin(BenchmarkMode mode, int trackedProcessId, string sessionExecutable)
        {
            if (mode != BenchmarkMode.Current)
            {
                resumePriorityBoost = priorityBoost.Applied;
                resumePowerBoost = powerPlan.Original.HasValue && !powerPlan.Pending;
                Mode = mode;
                bool wantsPriority = mode == BenchmarkMode.Priority;
                bool wantsPower = mode == BenchmarkMode.PowerPlan;
                if (!wantsPriority) priorityBoost.Restore();
                if (!wantsPower) powerPlan.Restore();
                if (wantsPriority) priorityBoost.Apply(trackedProcessId, wantsPriority, sessionExecutable);
                if (wantsPower) powerPlan.Apply(wantsPower);
            }
        }

        internal void End(bool active, bool configurationUnchanged, int trackedProcessId,
            string sessionExecutable, bool wantsPriority, bool wantsPower)
        {
            if (!Mode.HasValue) return;
            Mode = null;
            if (!resumePriorityBoost) priorityBoost.Restore();
            if (!resumePowerBoost) powerPlan.Restore();
            if (active && configurationUnchanged)
            {
                if (resumePriorityBoost) priorityBoost.Apply(trackedProcessId, wantsPriority, sessionExecutable);
                if (resumePowerBoost) powerPlan.Apply(wantsPower);
            }
        }
    }
}
