using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

namespace NetworkMonitorApp
{
    internal interface IMemoryProcesses
    {
        int CurrentId { get; }
        IEnumerable<IMemoryProcess> All();
        IMemoryProcess Find(int id);
    }

    internal interface IMemoryProcess : IDisposable
    {
        int Id { get; }
        string ProcessName { get; }
        bool HasExited { get; }
        bool HasWindow { get; }
        DateTime StartTime { get; }
        long WorkingSet64 { get; }
        long PrivateMemorySize64 { get; }
        void Refresh();
        bool CloseMainWindow();
        bool WaitForExit(int timeout);
        void Kill();
    }

    internal sealed class WindowsMemoryProcesses : IMemoryProcesses
    {
        public int CurrentId
        {
            get { using (Process current = Process.GetCurrentProcess()) return current.Id; }
        }

        public IEnumerable<IMemoryProcess> All()
        {
            return Process.GetProcesses().Select(p => new RunningProcess(p));
        }

        public IMemoryProcess Find(int id) { return new RunningProcess(Process.GetProcessById(id)); }

        private sealed class RunningProcess : IMemoryProcess
        {
            private readonly Process process;
            internal RunningProcess(Process process) { this.process = process; }
            public int Id { get { return process.Id; } }
            public string ProcessName { get { return process.ProcessName; } }
            public bool HasExited { get { return process.HasExited; } }
            public bool HasWindow
            {
                get { return process.MainWindowHandle != IntPtr.Zero && !String.IsNullOrWhiteSpace(process.MainWindowTitle); }
            }
            public DateTime StartTime { get { return process.StartTime; } }
            public long WorkingSet64 { get { return process.WorkingSet64; } }
            public long PrivateMemorySize64 { get { return process.PrivateMemorySize64; } }
            public void Refresh() { process.Refresh(); }
            public bool CloseMainWindow() { return process.CloseMainWindow(); }
            public bool WaitForExit(int timeout) { return process.WaitForExit(timeout); }
            public void Kill() { process.Kill(); }
            public void Dispose() { process.Dispose(); }
        }
    }
}
