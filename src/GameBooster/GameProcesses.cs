using System;
using System.Diagnostics;
using System.Collections.Generic;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Text;

namespace NetworkMonitorApp
{
    internal interface IGameProcesses
    {
        string Read(int pid);
        string[] Paths(string profile);
        void Visit(HashSet<string> names, Action<string, int, string> visit);
    }

    internal sealed class GameProcesses : IGameProcesses
    {
        public string Read(int pid) { return ProcessPath.Read(pid); }
        public string[] Paths(string profile) { return InstalledGameCatalog.ProfileExecutablePaths(profile); }

        public void Visit(HashSet<string> names, Action<string, int, string> visit)
        {
            Process[] processes = Process.GetProcesses();
            try
            {
                foreach (Process process in processes)
                {
                    try
                    {
                        string name = process.ProcessName;
                        if (!names.Contains(name)) continue;
                        string image = ProcessPath.Read(process.Id);
                        visit(name, process.Id, image);
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
            finally { foreach (Process process in processes) process.Dispose(); }
        }
    }

    internal static class ProcessPath
    {
        private const uint QueryLimitedInformation = 0x1000;
        private const uint SetInformation = 0x0200;
        private const uint Synchronize = 0x00100000;
        [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, int processId);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, StringBuilder path, ref int size);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern ProcessPriorityClass GetPriorityClass(SafeProcessHandle process);
        [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool SetPriorityClass(SafeProcessHandle process, ProcessPriorityClass priority);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);

        internal static SafeProcessHandle OpenForPriority(int processId)
        {
            return OpenProcess(QueryLimitedInformation | SetInformation | Synchronize, false, processId);
        }

        internal static ProcessPriorityClass ReadPriority(int processId, string expectedPath)
        {
            using (SafeProcessHandle process = OpenProcess(QueryLimitedInformation, false, processId))
                return GameDetection.Matches(expectedPath, Read(process)) ? GetPriorityClass(process) : 0;
        }

        internal static bool HasExited(SafeProcessHandle handle)
        {
            return WaitForSingleObject(handle, 0) == 0;
        }

        internal static string Read(int processId)
        {
            using (SafeProcessHandle handle = OpenProcess(QueryLimitedInformation, false, processId))
                return Read(handle);
        }

        internal static string Read(SafeProcessHandle handle)
        {
            if (handle.IsInvalid) return null;
            var buffer = new StringBuilder(32768);
            int size = buffer.Capacity;
            return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
        }
    }
}
