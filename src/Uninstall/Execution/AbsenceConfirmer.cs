using System;

namespace NetworkMonitorApp
{
    internal enum ProcessState { Running, Exited, UnknownNoHandle }
    internal enum AbsenceState { Counting, Confirmed, ProductAbsentProcessRunning, ProductAbsentProcessUnknown, Blocked }

    internal sealed class AbsenceConfirmer
    {
        internal int Count { get; private set; }
        internal TargetedResult? RegistryBlock { get; private set; }
        internal MsiProductState? MsiBlock { get; private set; }

        private readonly bool requiresMsi;
        private TimeSpan first;

        internal AbsenceConfirmer(bool isMsi) { requiresMsi = isMsi; }

        internal AbsenceState Observe(TimeSpan now, ProcessState process, TargetedResult registry, MsiProductState? msi)
        {
            RegistryBlock = null;
            MsiBlock = null;
            if (registry != TargetedResult.Absent)
                RegistryBlock = registry;
            if (requiresMsi && msi != MsiProductState.Absent)
                MsiBlock = msi ?? MsiProductState.Unknown;

            if (RegistryBlock.HasValue || MsiBlock.HasValue || process != ProcessState.Exited)
            {
                Count = 0;
                if (RegistryBlock.HasValue || MsiBlock.HasValue) return AbsenceState.Blocked;
                return process == ProcessState.Running ? AbsenceState.ProductAbsentProcessRunning :
                    AbsenceState.ProductAbsentProcessUnknown;
            }

            if (Count == 0 || now < first)
            {
                first = now;
                Count = 1;
            }
            if (now - first < TimeSpan.FromSeconds(2)) return AbsenceState.Counting;
            Count = 2;
            return AbsenceState.Confirmed;
        }
    }
}
