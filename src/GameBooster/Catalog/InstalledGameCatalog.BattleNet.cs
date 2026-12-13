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
    }
}
