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
    }
}
