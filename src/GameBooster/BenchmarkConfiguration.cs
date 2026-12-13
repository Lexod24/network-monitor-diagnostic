using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed class BenchmarkConfiguration
    {
        internal BenchmarkMode Mode;
        internal string Context;

        internal static bool IsBoostRequested(BenchmarkMode? benchmarkMode, BenchmarkMode boost, bool savedPreference)
        {
            return benchmarkMode.HasValue ? benchmarkMode.Value == boost : savedPreference;
        }

        internal static BenchmarkConfiguration Read(bool active, BenchmarkMode? benchmarkModeOverride,
            IGamePower supply, IGamePriority processes, int trackedProcessId, string sessionExecutable,
            GamePowerPlan plan, GamePriority priority, bool wantsPower, bool wantsPriority)
        {
            if (!active) return null;
            if (!benchmarkModeOverride.HasValue)
                return new BenchmarkConfiguration { Mode = BenchmarkMode.Current, Context = "current" };
            Guid? currentScheme = supply.Current();
            ProcessPriorityClass currentPriority = processes.ReadPriority(trackedProcessId, sessionExecutable);
            PowerLineStatus power = supply.Supply;
            if (!currentScheme.HasValue || currentPriority == 0 || power == PowerLineStatus.Unknown) return null;
            if ((!wantsPower && plan.Original.HasValue) || (!wantsPriority && priority.Applied)) return null;

            BenchmarkMode mode = benchmarkModeOverride.Value;
            Guid referenceScheme = currentScheme.Value;
            ProcessPriorityClass referencePriority = currentPriority;
            if (mode == BenchmarkMode.Priority)
            {
                if (!priority.Applied || currentPriority != ProcessPriorityClass.AboveNormal) return null;
                referencePriority = priority.Original;
            }
            else if (mode == BenchmarkMode.PowerPlan)
            {
                if (!plan.Original.HasValue || plan.Pending ||
                    currentScheme.Value != GamePowerPlan.HighPerformanceScheme || power != PowerLineStatus.Online) return null;
                referenceScheme = plan.Original.Value;
            }

            string context = referenceScheme.ToString("D") + "/" + (int)referencePriority + "/" + (int)power;
            return new BenchmarkConfiguration { Mode = mode, Context = context };
        }

        internal static bool SameBenchmarkConfiguration(BenchmarkConfiguration expected, BenchmarkConfiguration current)
        {
            return expected != null && current != null && expected.Mode == current.Mode && expected.Context == current.Context;
        }
    }
}
