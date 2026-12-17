using System;
using System.Runtime.InteropServices;
using System.Text;

namespace NetworkMonitorApp
{
    internal sealed class WindowsMsiApi : IMsiApi
    {
        private const uint CurrentUserAndMachine = 1 | 2 | 4;

        public uint Enumerate(uint index, out string product, out uint context)
        {
            var buffer = new StringBuilder(39);
            uint error = MsiEnumProductsExW(null, null, CurrentUserAndMachine, index,
                buffer, out context, IntPtr.Zero, IntPtr.Zero);
            product = buffer.ToString();
            return error;
        }

        public int State(string product)
        {
            return MsiQueryProductStateW(product);
        }

        public uint Info(string product, uint context, out string state)
        {
            var buffer = new StringBuilder(8);
            uint length = (uint)buffer.Capacity;
            uint error = MsiGetProductInfoExW(product, null, context, "State", buffer, ref length);
            state = buffer.ToString();
            return error;
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint MsiEnumProductsExW(string product, string sid, uint contexts, uint index,
            StringBuilder installedProduct, out uint context, IntPtr userSid, IntPtr sidLength);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int MsiQueryProductStateW(string product);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("msi.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern uint MsiGetProductInfoExW(string product, string sid, uint context,
            string property, StringBuilder value, ref uint length);
    }
}
