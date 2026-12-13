using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class InstalledGameCatalog
    {
        private static void ReadWargaming(List<InstalledGame> games)
        {
            string preferences = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                @"Wargaming.net\GameCenter\preferences.xml");
            foreach (string root in WargamingLocations(ReadText(preferences)))
                TryLocal(() => Add(games, ParseWargamingGame(ReadText(Path.Combine(root, "game_info.xml")), root)));
        }

        internal static IEnumerable<string> WargamingLocations(string xml)
        {
            XmlDocument document = ParseLocalXml(xml);
            foreach (XmlElement entry in document.SelectNodes(
                "/protocol/application/games_manager/games/game/working_dir | /application/games_manager/games/game/working_dir")
                .OfType<XmlElement>().Take(FileLimit))
            {
                string path = CanonicalLocalPath(entry.InnerText.Trim());
                if (path != null) yield return path;
            }
        }

        internal static InstalledGame ParseWargamingGame(string xml, string root)
        {
            string name;
            string executable;
            if (!TryReadWargamingIdentity(xml, out name, out executable))
                return MakeGame(null, "Wargaming", root, null);
            string[] installed = WargamingExecutables(root, executable).Where(File.Exists).ToArray();
            string selected = installed.Length == 1 ? installed[0] : null;
            if (installed.Length > 1)
            {
                Process[] processes = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(executable));
                try
                {
                    string[] running = processes.Select(process => GameBoosterPage.ProcessPath.Read(process.Id))
                        .Where(value => installed.Contains(value, StringComparer.OrdinalIgnoreCase))
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    if (running.Length == 1) selected = running[0];
                }
                finally { foreach (Process process in processes) process.Dispose(); }
            }
            return MakeGame(name, "Wargaming", root, selected);
        }

        private static bool TryReadWargamingIdentity(string xml, out string name, out string executable)
        {
            name = executable = null;
            XmlNode id = ParseLocalXml(xml).SelectSingleNode("/protocol/game/id");
            if (id == null) return false;
            switch (id.InnerText.Trim().Split('.', '-', '_')[0].ToUpperInvariant())
            {
                case "WOT": name = "World of Tanks"; executable = "WorldOfTanks.exe"; return true;
                case "WOWS": name = "World of Warships"; executable = "WorldOfWarships.exe"; return true;
                case "WOWP": name = "World of Warplanes"; executable = "WorldOfWarplanes.exe"; return true;
                case "WOTB": name = "World of Tanks Blitz"; executable = "wotblitz.exe"; return true;
                default: return false;
            }
        }

        private static string[] WargamingExecutables(string root, string executable)
        {
            return new[] { Path.Combine("win64", executable), Path.Combine("win32", executable), executable }
                .Select(file => ExecutableInDirectory(root, file)).Where(file => file != null).ToArray();
        }

        internal static string[] ProfileExecutablePaths(string configured)
        {
            var fallback = new[] { configured };
            string canonical = CanonicalLocalPath(configured);
            if (canonical == null) return fallback;
            string filename = Path.GetFileName(canonical);
            if (!new[] { "WorldOfTanks.exe", "WorldOfWarships.exe", "WorldOfWarplanes.exe", "wotblitz.exe" }
                .Contains(filename, StringComparer.OrdinalIgnoreCase)) return fallback;

            string folder = Path.GetDirectoryName(canonical);
            string leaf = Path.GetFileName(folder);
            bool architectureDirectory = String.Equals(leaf, "win64", StringComparison.OrdinalIgnoreCase) ||
                String.Equals(leaf, "win32", StringComparison.OrdinalIgnoreCase);
            string root = architectureDirectory ? Path.GetDirectoryName(folder) : folder;
            string[] result = fallback;
            TryLocal(() =>
            {
                string name, expected;
                if (!TryReadWargamingIdentity(ReadText(Path.Combine(root, "game_info.xml")), out name, out expected) ||
                    !String.Equals(filename, expected, StringComparison.OrdinalIgnoreCase)) return;
                string[] paths = WargamingExecutables(root, expected);
                if (!paths.Contains(canonical, StringComparer.OrdinalIgnoreCase)) return;
                // Prefer the active game binaries over the root bootstrap executable.
                result = architectureDirectory
                    ? new[] { canonical }.Concat(paths.Where(file => !String.Equals(file, canonical, StringComparison.OrdinalIgnoreCase))).ToArray()
                    : paths;
            });
            return result;
        }
    }
}
