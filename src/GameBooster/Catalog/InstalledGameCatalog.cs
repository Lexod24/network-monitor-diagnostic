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
    }
}
