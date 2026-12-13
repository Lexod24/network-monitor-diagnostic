using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NetworkMonitorApp
{
    internal interface ICleanupRuntime
    {
        string Local { get; }
        string Roaming { get; }
        string Known(Environment.SpecialFolder id);
        string DownloadsPath();
        bool BrowserMayBeRunning();
        bool StremioRunning();
        DateTime UtcNow { get; }
        ICleanupTimer Timer(bool start);
    }

    internal interface ICleanupTimer
    {
        bool IsRunning { get; }
        long ElapsedMilliseconds { get; }
        void Restart();
    }

    internal sealed class CleanupRuntime : ICleanupRuntime
    {
        private static readonly string[] SupportedBrowserProcesses = { "chrome", "msedge", "brave", "vivaldi", "opera", "opera_gx", "chromium", "firefox", "browser" };
        public string Local { get { return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); } }
        public string Roaming { get { return Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData); } }
        public string Known(Environment.SpecialFolder id) { return Environment.GetFolderPath(id, Environment.SpecialFolderOption.DoNotVerify); }
        public DateTime UtcNow { get { return DateTime.UtcNow; } }
        public ICleanupTimer Timer(bool start) { return new TimerAdapter(start); }

        private sealed class TimerAdapter : ICleanupTimer
        {
            private readonly Stopwatch timer;
            internal TimerAdapter(bool start) { timer = start ? Stopwatch.StartNew() : new Stopwatch(); }
            public bool IsRunning { get { return timer.IsRunning; } }
            public long ElapsedMilliseconds { get { return timer.ElapsedMilliseconds; } }
            public void Restart() { timer.Restart(); }
        }

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);

        public string DownloadsPath()
        {
            Guid downloads = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr path = IntPtr.Zero;
            try
            {
                return SHGetKnownFolderPath(ref downloads, 0x4000, IntPtr.Zero, out path) == 0
                    ? Marshal.PtrToStringUni(path) : null;
            }
            finally { if (path != IntPtr.Zero) Marshal.FreeCoTaskMem(path); }
        }

        internal static bool MayBeRunning(IEnumerable<string> names, Func<string, Process[]> find)
        {
            foreach (string name in names)
            {
                try
                {
                    Process[] processes = find(name);
                    foreach (Process process in processes) process.Dispose();
                    if (processes.Length > 0) return true;
                }
                catch (InvalidOperationException) { return true; }
                catch (System.ComponentModel.Win32Exception) { return true; }
                catch (NotSupportedException) { return true; }
                catch (System.Security.SecurityException) { return true; }
                catch (UnauthorizedAccessException) { return true; }
            }
            return false;
        }

        public bool BrowserMayBeRunning()
        {
            return MayBeRunning(SupportedBrowserProcesses, Process.GetProcessesByName);
        }

        public bool StremioRunning()
        {
            return MayBeRunning(new[] { "stremio", "stremio-runtime", "stremio-service", "stremio-server" }, Process.GetProcessesByName);
        }
    }
}
