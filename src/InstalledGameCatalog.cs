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
    internal sealed class InstalledGame
    {
        internal readonly string Name, Source, DirectoryPath, Executable;

        internal InstalledGame(string name, string source, string directoryPath, string executable)
        {
            Name = name;
            Source = source;
            DirectoryPath = directoryPath;
            Executable = executable;
        }

        public override string ToString()
        {
            return Name + "  ·  " + Source;
        }
    }

    internal static class InstalledGameCatalog
    {
        private const int FileLimit = 4096;
        private const int TextLimit = 2 * 1024 * 1024;
        private static readonly Regex VdfTokens = new Regex("//[^\\r\\n]*|\"((?:\\\\.|[^\"\\\\])*)\"|[{}]",
            RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

        internal static InstalledGame[] Discover()
        {
            var games = new List<InstalledGame>();
            TryLocal(() => ReadSteam(games));
            TryLocal(() => ReadEpic(games));
            TryLocal(() => ReadGog(games));
            TryLocal(() => ReadXbox(games));
            TryLocal(() => ReadBattleNet(games));
            TryLocal(() => ReadWargaming(games));
            return games.GroupBy(game => game.Source + "|" + game.DirectoryPath + "|" + game.Name, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.FirstOrDefault(game => game.Executable != null) ?? group.First())
                .OrderBy(game => game.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(game => game.Source, StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static void TryLocal(Action read)
        {
            try { read(); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            catch (ArgumentException) { }
            catch (NotSupportedException) { }
            catch (InvalidOperationException) { }
            catch (XmlException) { }
            catch (RegexMatchTimeoutException) { }
        }

        private static string CanonicalLocalPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path) || path.Length < 3 ||
                !Char.IsLetter(path[0]) || path[1] != ':' || (path[2] != '\\' && path[2] != '/')) return null;
            try
            {
                string full = Path.GetFullPath(path);
                return full.Length > 3 && full.IndexOf(':', 2) < 0 && full.IndexOfAny(Path.GetInvalidPathChars()) < 0 ? full : null;
            }
            catch (ArgumentException) { return null; }
            catch (NotSupportedException) { return null; }
            catch (PathTooLongException) { return null; }
        }

        // A manifest may only point to an executable within its own installation.
        internal static string ExecutableInDirectory(string directory, string executable)
        {
            directory = CanonicalLocalPath(directory);
            if (directory == null || String.IsNullOrWhiteSpace(executable)) return null;
            string path;
            try { path = CanonicalLocalPath(Path.Combine(directory, executable)); }
            catch (ArgumentException) { return null; }
            return path != null && path.StartsWith(directory.TrimEnd('\\', '/') + "\\", StringComparison.OrdinalIgnoreCase) &&
                String.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase) ? path : null;
        }

        internal static bool IsGameExecutableCandidate(string path, string ownExecutable)
        {
            path = CanonicalLocalPath(path);
            if (path == null || String.Equals(path, ownExecutable, StringComparison.OrdinalIgnoreCase) ||
                !String.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase)) return false;
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            if (!String.IsNullOrEmpty(windows) && path.StartsWith(windows.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return false;
            string name = Path.GetFileNameWithoutExtension(path);
            return !NonGameExecutables.Contains(name) && !name.StartsWith("unins", StringComparison.OrdinalIgnoreCase) &&
                !name.EndsWith("launcher", StringComparison.OrdinalIgnoreCase) &&
                !name.EndsWith("crashreporter", StringComparison.OrdinalIgnoreCase);
        }

        private static readonly HashSet<string> NonGameExecutables = new HashSet<string>(new[]
        {
            "steam", "steamwebhelper", "EpicGamesLauncher", "EpicWebHelper", "GalaxyClient", "GalaxyClientService",
            "GamingApp", "GamingServices", "MicrosoftStore", "GameLaunchHelper", "Battle.net", "upc", "EADesktop",
            "wgc", "explorer", "ApplicationFrameHost", "msedge", "chrome", "firefox", "brave", "opera", "vivaldi",
            "discord", "Taskmgr", "setup", "EasyAntiCheat", "EasyAntiCheat_EOS", "BEService", "CrashReportClient"
        }, StringComparer.OrdinalIgnoreCase);

        private static InstalledGame MakeGame(string name, string source, string location, string executable)
        {
            string root = CanonicalLocalPath(location);
            if (root == null || !Directory.Exists(root)) return null;
            string exe = ExecutableInDirectory(root, executable);
            if (!IsGameExecutableCandidate(exe, null) || !File.Exists(exe)) exe = null;
            if (String.IsNullOrWhiteSpace(name)) name = Path.GetFileName(root.TrimEnd('\\', '/'));
            if (String.IsNullOrWhiteSpace(name)) return null;
            name = Regex.Replace(name, @"[\x00-\x1f\x7f]", " ").Trim();
            if (name.Length == 0) return null;
            return new InstalledGame(name.Length > 160 ? name.Substring(0, 160) : name, source, root, exe);
        }

        private static void Add(List<InstalledGame> games, InstalledGame game)
        {
            if (game != null) games.Add(game);
        }

        private static byte[] ReadBounded(string path, int maximum)
        {
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (stream.Length > maximum) return null;
                using (var reader = new BinaryReader(stream))
                {
                    byte[] data = reader.ReadBytes(maximum + 1);
                    return data.Length <= maximum ? data : null;
                }
            }
        }

        private static string ReadText(string path)
        {
            byte[] data = ReadBounded(path, TextLimit);
            return data == null ? "" : Encoding.UTF8.GetString(data).TrimStart('\uFEFF');
        }

        private static void ReadSteam(List<InstalledGame> games)
        {
            var libraryRoots = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var steamRoots = new[] {
                Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string,
                Registry.GetValue(@"HKEY_LOCAL_MACHINE\Software\WOW6432Node\Valve\Steam", "InstallPath", null) as string,
                Registry.GetValue(@"HKEY_LOCAL_MACHINE\Software\Valve\Steam", "InstallPath", null) as string,
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam")
            };
            foreach (string value in steamRoots)
            {
                string steam = CanonicalLocalPath(value);
                if (steam == null || !Directory.Exists(steam)) continue;
                libraryRoots.Add(steam);
                TryLocal(() =>
                {
                    foreach (string library in SteamLibraryPaths(ReadText(Path.Combine(steam, "steamapps", "libraryfolders.vdf"))))
                        libraryRoots.Add(library);
                });
            }
            foreach (string library in libraryRoots)
            {
                string apps = Path.Combine(library, "steamapps");
                TryLocal(() =>
                {
                    foreach (string manifest in Directory.EnumerateFiles(apps, "appmanifest_*.acf").Take(FileLimit))
                        TryLocal(() => Add(games, ParseSteamGame(ReadText(manifest), apps)));
                });
            }
        }

        internal static IEnumerable<string> SteamLibraryPaths(string text)
        {
            var root = VdfChild(ParseVdf(text), "libraryfolders");
            if (root == null) yield break;
            foreach (var item in root)
            {
                if (!item.Key.All(Char.IsDigit)) continue;
                var modern = item.Value as Dictionary<string, object>;
                string path = CanonicalLocalPath(modern == null ? item.Value as string : GetString(modern, "path"));
                if (path != null) yield return path;
            }
        }

        internal static InstalledGame ParseSteamGame(string text, string steamApps)
        {
            var app = VdfChild(ParseVdf(text), "AppState");
            if (app == null) return null;
            string folder = GetString(app, "installdir");
            if (String.IsNullOrWhiteSpace(folder) || folder == "." || folder == ".." ||
                folder.IndexOfAny(new[] { '\\', '/', ':' }) >= 0) return null;
            return MakeGame(GetString(app, "name"), "Steam", Path.Combine(steamApps, "common", folder), null);
        }

        private static Dictionary<string, object> ParseVdf(string text)
        {
            var root = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            var stack = new Stack<Dictionary<string, object>>();
            stack.Push(root);
            string key = null;
            foreach (Match match in VdfTokens.Matches(text))
            {
                if (match.Groups[1].Success)
                {
                    string token = Regex.Replace(match.Groups[1].Value, "\\\\([\\\\\"])", "$1");
                    if (key == null) key = token;
                    else { stack.Peek()[key] = token; key = null; }
                }
                else if (match.Value == "{")
                {
                    if (key == null || stack.Count >= 12) return new Dictionary<string, object>();
                    var child = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    stack.Peek()[key] = child;
                    stack.Push(child);
                    key = null;
                }
                else if (match.Value == "}")
                {
                    if (stack.Count == 1 || key != null) return new Dictionary<string, object>();
                    stack.Pop();
                }
            }
            return stack.Count == 1 && key == null ? root : new Dictionary<string, object>();
        }

        private static Dictionary<string, object> VdfChild(Dictionary<string, object> root, string key)
        {
            object value;
            return root.TryGetValue(key, out value) ? value as Dictionary<string, object> : null;
        }

        private static string GetString(IDictionary<string, object> data, string key)
        {
            object value;
            return data.TryGetValue(key, out value) ? value as string : null;
        }

        private static void ReadEpic(List<InstalledGame> games)
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                @"Epic\EpicGamesLauncher\Data\Manifests");
            foreach (string file in Directory.EnumerateFiles(root, "*.item").Take(FileLimit))
                TryLocal(() => Add(games, ParseEpicGame(ReadText(file))));
        }

        internal static InstalledGame ParseEpicGame(string text)
        {
            var data = new JavaScriptSerializer { MaxJsonLength = TextLimit, RecursionLimit = 24 }
                .DeserializeObject(text) as IDictionary<string, object>;
            if (data == null) return null;
            object value;
            if (data.TryGetValue("bIsIncompleteInstall", out value) && Equals(value, true)) return null;
            if (data.TryGetValue("AppCategories", out value))
            {
                var categories = value as object[];
                if (categories != null && categories.OfType<string>().Any(category =>
                    category == "addons" || category == "plugins" || category == "plugins/engine")) return null;
            }
            string launch = GetString(data, "LaunchExecutable");
            if (String.IsNullOrWhiteSpace(launch)) return null;
            return MakeGame(GetString(data, "DisplayName"), "Epic", GetString(data, "InstallLocation"), launch);
        }

        private static void ReadGog(List<InstalledGame> games)
        {
            foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (RegistryView view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                    TryLocal(() =>
                    {
                        using (var baseKey = RegistryKey.OpenBaseKey(hive, view))
                        using (var key = baseKey.OpenSubKey(@"Software\GOG.com\Games"))
                        {
                            if (key == null) return;
                            foreach (string id in key.GetSubKeyNames().Take(FileLimit))
                                TryLocal(() =>
                                {
                                    using (var game = key.OpenSubKey(id))
                                    {
                                        if (game != null)
                                            Add(games, ParseGogGame(game.GetValue("gameName") as string, game.GetValue("path") as string, game.GetValue("exe") as string));
                                    }
                                });
                        }
                    });
        }

        internal static InstalledGame ParseGogGame(string name, string root, string exe)
        {
            return MakeGame(name, "GOG", root, exe);
        }

        private static void ReadBattleNet(List<InstalledGame> games)
        {
            foreach (RegistryHive hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                foreach (RegistryView view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
                    TryLocal(() =>
                    {
                        using (var baseKey = RegistryKey.OpenBaseKey(hive, view))
                        using (var key = baseKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall"))
                        {
                            if (key == null) return;
                            foreach (string id in key.GetSubKeyNames().Take(FileLimit))
                                TryLocal(() =>
                                {
                                    using (var game = key.OpenSubKey(id))
                                    {
                                        if (game != null)
                                            Add(games, ParseBattleNetGame(game.GetValue("DisplayName") as string,
                                                game.GetValue("InstallLocation") as string, game.GetValue("DisplayIcon") as string,
                                                game.GetValue("UninstallString") as string));
                                    }
                                });
                        }
                    });
        }

        private static readonly Regex BattleNetGameCommand = new Regex(
            @"(?:^|[\\/])Battle\.net(?: Launcher)?\.exe""?\s+[^\r\n]*?\-\-uid\s*=\s*""?[a-z0-9][a-z0-9_-]*(?:""|\s|$)",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));

        internal static InstalledGame ParseBattleNetGame(string name, string root, string icon, string uninstallCommand)
        {
            // Read only the installation record. Windows' uninstall command is never invoked.
            if (String.IsNullOrWhiteSpace(name) || String.IsNullOrWhiteSpace(uninstallCommand) ||
                uninstallCommand.Length > 4096 || name.StartsWith("Battle.net", StringComparison.OrdinalIgnoreCase) ||
                !BattleNetGameCommand.IsMatch(uninstallCommand)) return null;
            string executable = String.IsNullOrWhiteSpace(icon) ? null :
                Regex.Replace(icon.Trim(), @",\s*-?\d+$", "").Trim('"');
            return MakeGame(name, "Battle.net", root, executable);
        }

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

        private static void ReadXbox(List<InstalledGame> games)
        {
            foreach (DriveInfo drive in DriveInfo.GetDrives())
                TryLocal(() =>
                {
                    if (drive.DriveType != DriveType.Fixed || !drive.IsReady) return;
                    string driveRoot = drive.RootDirectory.FullName;
                    var roots = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(driveRoot, "XboxGames") };
                    TryLocal(() =>
                    {
                        foreach (string relative in XboxFolderNames(ReadBounded(Path.Combine(driveRoot, ".GamingRoot"), 32 * 1024)))
                        {
                            string full = CanonicalLocalPath(Path.Combine(driveRoot, relative));
                            if (full != null && full.StartsWith(driveRoot, StringComparison.OrdinalIgnoreCase)) roots.Add(full);
                        }
                    });
                    foreach (string root in roots)
                        TryLocal(() =>
                        {
                            foreach (string game in Directory.EnumerateDirectories(root).Take(FileLimit))
                                TryLocal(() =>
                                {
                                    string content = Path.Combine(game, "Content");
                                    string config = Path.Combine(content, "MicrosoftGame.config");
                                    if (!File.Exists(config)) { content = game; config = Path.Combine(content, "MicrosoftGame.config"); }
                                    Add(games, ParseXboxGame(ReadText(config), content, Path.GetFileName(game)));
                                });
                        });
                });
        }

        internal static IEnumerable<string> XboxFolderNames(byte[] data)
        {
            if (data == null || data.Length < 10 || data.Length % 2 != 0 || Encoding.ASCII.GetString(data, 0, 4) != "RGBX") yield break;
            uint count = BitConverter.ToUInt32(data, 4);
            if (count == 0 || count > 32) yield break;
            string[] entries = Encoding.Unicode.GetString(data, 8, data.Length - 8).Split('\0');
            if (entries.Length <= count) yield break;
            for (int i = 0; i < count; i++)
            {
                string name = entries[i];
                if (String.IsNullOrWhiteSpace(name) || Path.IsPathRooted(name) || name.IndexOf(':') >= 0 ||
                    name.Split('\\', '/').Any(part => part == "." || part == ".." || part.Length == 0)) continue;
                yield return name;
            }
        }

        internal static InstalledGame ParseXboxGame(string xml, string root, string fallbackName)
        {
            XmlDocument document = ParseLocalXml(xml);
            XmlElement game = document.DocumentElement;
            if (game == null || game.LocalName != "Game") return null;
            XmlElement visuals = game.SelectSingleNode("./*[local-name()='ShellVisuals']") as XmlElement;
            string name = visuals == null ? null : visuals.GetAttribute("DefaultDisplayName");
            if (String.IsNullOrWhiteSpace(name) || name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) name = fallbackName;
            foreach (XmlElement executable in game.SelectNodes("./*[local-name()='ExecutableList']/*[local-name()='Executable']").OfType<XmlElement>())
            {
                if (String.Equals(executable.GetAttribute("IsDevOnly"), "true", StringComparison.OrdinalIgnoreCase)) continue;
                string family = executable.GetAttribute("TargetDeviceFamily");
                if (family.Length > 0 && !family.Equals("PC", StringComparison.OrdinalIgnoreCase) &&
                    !family.Equals("Windows.Desktop", StringComparison.OrdinalIgnoreCase) &&
                    !family.Equals("Windows.Universal", StringComparison.OrdinalIgnoreCase) &&
                    !family.StartsWith("Gaming.Desktop.", StringComparison.OrdinalIgnoreCase)) continue;
                InstalledGame result = MakeGame(name, "Xbox", root, executable.GetAttribute("Name"));
                if (result != null && result.Executable != null) return result;
            }
            return MakeGame(name, "Xbox", root, null);
        }

        private static XmlDocument ParseLocalXml(string xml)
        {
            var document = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = TextLimit
            })) document.Load(reader);
            return document;
        }
    }
}
