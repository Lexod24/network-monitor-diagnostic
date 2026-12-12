using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace NetworkMonitorApp
{
    internal sealed partial class GameBoosterPage
    {
        internal static bool Matches(string configured, string running)
        {
            return !String.IsNullOrEmpty(configured) && String.Equals(configured, running, StringComparison.OrdinalIgnoreCase);
        }

        internal sealed class GameScan
        {
            internal string Profile, Executable;
            internal int ProcessId;
            internal bool Inaccessible, DifferentLocation;
        }

        internal static GameScan ScanGames(string[] orderedProfiles, Dictionary<string, string[]> expectedPaths, int activePid, string activePath)
        {
            GameScan result = new GameScan();
            if (orderedProfiles.Length == 0) return result;
            if (activePid > 0 && Matches(activePath, ProcessPath.Read(activePid)) &&
                expectedPaths.ContainsKey(orderedProfiles[0]) && Matches(expectedPaths[orderedProfiles[0]][0], activePath))
                return new GameScan { Profile = orderedProfiles[0], Executable = activePath, ProcessId = activePid };

            var names = new HashSet<string>(orderedProfiles.Select(Path.GetFileNameWithoutExtension), StringComparer.OrdinalIgnoreCase);
            var running = new Dictionary<string, List<KeyValuePair<int, string>>>(StringComparer.OrdinalIgnoreCase);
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
                        if (image == null) { result.Inaccessible = true; continue; }
                        List<KeyValuePair<int, string>> matches;
                        if (!running.TryGetValue(name, out matches)) running[name] = matches = new List<KeyValuePair<int, string>>();
                        matches.Add(new KeyValuePair<int, string>(process.Id, image));
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
            finally { foreach (Process process in processes) process.Dispose(); }

            foreach (string profile in orderedProfiles)
            {
                List<KeyValuePair<int, string>> candidates;
                if (!running.TryGetValue(Path.GetFileNameWithoutExtension(profile), out candidates)) continue;
                string[] paths;
                if (!expectedPaths.TryGetValue(profile, out paths))
                    expectedPaths[profile] = paths = InstalledGameCatalog.ProfileExecutablePaths(profile);
                foreach (string expected in paths)
                    foreach (var candidate in candidates)
                        if (Matches(expected, candidate.Value))
                            return new GameScan { Profile = profile, Executable = candidate.Value, ProcessId = candidate.Key };
                result.DifferentLocation = true;
            }
            return result;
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
                    return Matches(expectedPath, Read(process)) ? GetPriorityClass(process) : 0;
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
}
