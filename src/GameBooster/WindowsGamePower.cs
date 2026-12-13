using System;
using System.Windows.Forms;
using System.Runtime.InteropServices;

namespace NetworkMonitorApp
{
    internal interface IGamePower
    {
        PowerLineStatus Supply { get; }
        Guid? Current();
        uint Set(Guid plan);
    }

    internal sealed class WindowsGamePower : IGamePower
    {
        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);
        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid activePolicyGuid);
        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        public PowerLineStatus Supply { get { return SystemInformation.PowerStatus.PowerLineStatus; } }
        public uint Set(Guid plan) { return PowerSetActiveScheme(IntPtr.Zero, ref plan); }

        public Guid? Current()
        {
            IntPtr pointer = IntPtr.Zero;
            try
            {
                if (PowerGetActiveScheme(IntPtr.Zero, out pointer) != 0 || pointer == IntPtr.Zero) return null;
                return (Guid)Marshal.PtrToStructure(pointer, typeof(Guid));
            }
            finally { if (pointer != IntPtr.Zero) LocalFree(pointer); }
        }
    }
}
