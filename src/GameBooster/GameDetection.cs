using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;

namespace NetworkMonitorApp
{
    internal static class GameDetection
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

        internal static GameScan ScanGames(IGameProcesses source, string[] orderedProfiles, Dictionary<string, string[]> expectedPaths, int activePid, string activePath)
        {
            GameScan result = new GameScan();
            if (orderedProfiles.Length == 0) return result;
            if (activePid > 0 && Matches(activePath, source.Read(activePid)) &&
                expectedPaths.ContainsKey(orderedProfiles[0]) && Matches(expectedPaths[orderedProfiles[0]][0], activePath))
                return new GameScan { Profile = orderedProfiles[0], Executable = activePath, ProcessId = activePid };

            var names = new HashSet<string>(orderedProfiles.Select(Path.GetFileNameWithoutExtension), StringComparer.OrdinalIgnoreCase);
            var running = new Dictionary<string, List<KeyValuePair<int, string>>>(StringComparer.OrdinalIgnoreCase);
            source.Visit(names, delegate(string name, int pid, string image)
            {
                if (image == null) { result.Inaccessible = true; return; }
                List<KeyValuePair<int, string>> matches;
                if (!running.TryGetValue(name, out matches)) running[name] = matches = new List<KeyValuePair<int, string>>();
                matches.Add(new KeyValuePair<int, string>(pid, image));
            });

            foreach (string profile in orderedProfiles)
            {
                List<KeyValuePair<int, string>> candidates;
                if (!running.TryGetValue(Path.GetFileNameWithoutExtension(profile), out candidates)) continue;
                string[] paths;
                if (!expectedPaths.TryGetValue(profile, out paths))
                    expectedPaths[profile] = paths = source.Paths(profile);
                foreach (string expected in paths)
                    foreach (var candidate in candidates)
                        if (Matches(expected, candidate.Value))
                            return new GameScan { Profile = profile, Executable = candidate.Value, ProcessId = candidate.Key };
                result.DifferentLocation = true;
            }
            return result;
        }
    }
}
