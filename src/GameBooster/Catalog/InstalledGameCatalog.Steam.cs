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
    }
}
