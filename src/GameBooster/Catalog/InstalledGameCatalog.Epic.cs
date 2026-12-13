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
    }
}
