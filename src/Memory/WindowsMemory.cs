using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal interface IMemoryEnvironment
    {
        DateTime Now { get; }
        MemorySnapshot Read();
        int ForegroundId { get; }
        bool FullScreen { get; }
    }

    internal interface IWorkingSetAccess
    {
        IntPtr Open(int pid);
        bool Matches(IntPtr handle, long ticks);
        bool Trim(IntPtr handle);
        void Release(IntPtr handle);
    }

    internal sealed class WindowsMemory : IMemoryEnvironment, IWorkingSetAccess
    {
        public DateTime Now { get { return DateTime.Now; } }
        public int ForegroundId { get { return GetForegroundProcessId(); } }
        public bool FullScreen { get { return IsForegroundFullScreen(); } }
        public IntPtr Open(int pid) { return OpenProcess(0x0100 | 0x1000, false, pid); }
        public bool Matches(IntPtr handle, long ticks) { return MatchesCreationTime(handle, ticks); }
        public bool Trim(IntPtr handle) { return EmptyWorkingSet(handle); }
        public void Release(IntPtr handle) { CloseHandle(handle); }

        public MemorySnapshot Read()
        {
            MemoryStatusEx status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf(typeof(MemoryStatusEx)) };
            if (!GlobalMemoryStatusEx(ref status) || status.TotalPhys == 0) return null;
            return new MemorySnapshot { TotalBytes = status.TotalPhys, AvailableBytes = Math.Min(status.AvailPhys, status.TotalPhys), LoadPercent = status.MemoryLoad, Timestamp = Now };
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct MemoryStatusEx
        {
            internal uint Length;
            internal uint MemoryLoad;
            internal ulong TotalPhys;
            internal ulong AvailPhys;
            internal ulong TotalPageFile;
            internal ulong AvailPageFile;
            internal ulong TotalVirtual;
            internal ulong AvailVirtual;
            internal ulong AvailExtendedVirtual;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "K32EmptyWorkingSet")]
        private static extern bool EmptyWorkingSet(IntPtr process);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr handle);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetProcessTimes(IntPtr process, out long creation, out long exit, out long kernel, out long user);

        internal static bool MatchesCreationTime(IntPtr process, long expectedUtcTicks)
        {
            long creation, exit, kernel, user;
            return GetProcessTimes(process, out creation, out exit, out kernel, out user) &&
                DateTime.FromFileTimeUtc(creation).Ticks == expectedUtcTicks;
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        private static int GetForegroundProcessId()
        {
            uint processId = 0;
            IntPtr window = GetForegroundWindow();
            if (window != IntPtr.Zero) GetWindowThreadProcessId(window, out processId);
            return processId > Int32.MaxValue ? -1 : (int)processId;
        }

        private static bool IsForegroundFullScreen()
        {
            IntPtr foreground = GetForegroundWindow();
            if (foreground == IntPtr.Zero) return false;
            Rectangle bounds;
            if (!GetWindowRectangle(foreground, out bounds)) return false;
            Screen screen = Screen.FromRectangle(bounds);
            return screen != null && bounds.Width >= screen.Bounds.Width - 4 && bounds.Height >= screen.Bounds.Height - 4;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool GetWindowRect(IntPtr hWnd, out NativeRect rect);

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeRect { internal int Left; internal int Top; internal int Right; internal int Bottom; }

        private static bool GetWindowRectangle(IntPtr window, out Rectangle rectangle)
        {
            NativeRect native;
            if (!GetWindowRect(window, out native)) { rectangle = Rectangle.Empty; return false; }
            rectangle = Rectangle.FromLTRB(native.Left, native.Top, native.Right, native.Bottom);
            return true;
        }
    }
}
