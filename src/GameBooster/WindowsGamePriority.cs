using System;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace NetworkMonitorApp
{
    internal sealed class WindowsGamePriority : IGamePriority
    {
        public SafeProcessHandle OpenForPriority(int pid) { return ProcessPath.OpenForPriority(pid); }
        public string Read(SafeProcessHandle game) { return ProcessPath.Read(game); }
        public ProcessPriorityClass GetPriorityClass(SafeProcessHandle game) { return ProcessPath.GetPriorityClass(game); }
        public bool SetPriorityClass(SafeProcessHandle game, ProcessPriorityClass value)
        {
            return ProcessPath.SetPriorityClass(game, value);
        }
        public bool HasExited(SafeProcessHandle game) { return ProcessPath.HasExited(game); }
        public ProcessPriorityClass ReadPriority(int pid, string path) { return ProcessPath.ReadPriority(pid, path); }
    }
}
