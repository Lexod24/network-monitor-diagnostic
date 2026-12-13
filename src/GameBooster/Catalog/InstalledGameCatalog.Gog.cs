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
    }
}
