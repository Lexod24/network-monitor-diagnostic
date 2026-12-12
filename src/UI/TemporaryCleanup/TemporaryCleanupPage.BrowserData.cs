using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using System.Drawing;

namespace NetworkMonitorApp
{
    internal sealed partial class TemporaryCleanupPage
    {
        private void CreateCategories()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            categories.AddRange(DiskCategories(local).OrderBy(category => category.IsBrowserCategory));
            categories.Add(new CleanupCategory { Id = "browser-cookies", NameEnglish = "Browser cookies", NameRomanian = "Cookie-uri browser", DescriptionEnglish = "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex and Firefox · signs you out · close browsers first", DescriptionRomanian = "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex și Firefox · te deconectează din conturi · închide browserele", Roots = new string[0], MinimumAge = TimeSpan.Zero, IsBrowserCategory = true, ConfirmCookies = true });
            categories.Add(new CleanupCategory { Id = "browser-history", NameEnglish = "Chromium browser history", NameRomanian = "Istoric browsere Chromium", DescriptionEnglish = "Chrome, Edge, Brave, Vivaldi, Opera, Yandex and Chromium · history and download list · close browsers first", DescriptionRomanian = "Chrome, Edge, Brave, Vivaldi, Opera, Yandex și Chromium · istoric și lista de descărcări · închide browserele", Roots = new string[0], MinimumAge = TimeSpan.Zero, IsBrowserCategory = true, ConfirmHistory = true });
            RefreshBrowserLocations();
        }

        private void RefreshBrowserLocations()
        {
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            List<string> browserProfiles = FindChromiumProfiles(local);
            CleanupCategory cache = categories.First(delegate(CleanupCategory item) { return item.Id == "browser-cache"; });
            cache.Roots = BrowserCacheRoots(local, browserProfiles);
            CleanupCategory cookies = categories.First(delegate(CleanupCategory item) { return item.Id == "browser-cookies"; });
            cookies.ExactFiles.Clear();
            foreach (string profile in browserProfiles)
            {
                AddExistingCandidate(cookies, Path.Combine(profile, "Network", "Cookies"));
                AddExistingCandidate(cookies, Path.Combine(profile, "Cookies"));
            }
            if (IsAbsoluteDataPath(roaming))
                foreach (string profile in EnumerateChildDirectories(Path.Combine(roaming, "Mozilla", "Firefox", "Profiles"))) AddExistingCandidate(cookies, Path.Combine(profile, "cookies.sqlite"));
            CleanupCategory history = categories.First(delegate(CleanupCategory item) { return item.Id == "browser-history"; });
            history.ExactFiles.Clear();
            foreach (string profile in browserProfiles) AddExistingCandidate(history, Path.Combine(profile, "History"));
        }

        private static string[] BrowserCacheRoots(string local, List<string> browserProfiles)
        {
            List<string> cacheRoots = new List<string>();
            foreach (string profile in browserProfiles)
                foreach (string cacheName in new[] { "Cache", "Network\\Cache", "Code Cache", "GPUCache", "DawnCache", "GrShaderCache", "GraphiteDawnCache", "ShaderCache", "Media Cache" })
                    cacheRoots.Add(Path.Combine(profile, cacheName));
            if (IsAbsoluteDataPath(local))
                foreach (string profile in EnumerateChildDirectories(Path.Combine(local, "Mozilla", "Firefox", "Profiles"))) cacheRoots.Add(Path.Combine(profile, "cache2"));

            return cacheRoots.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        private static List<string> FindChromiumProfiles(string local)
        {
            List<string> profiles = new List<string>();
            if (!IsAbsoluteDataPath(local)) return profiles;
            string[] userDataRoots = {
                Path.Combine(local, "Google", "Chrome", "User Data"),
                Path.Combine(local, "Microsoft", "Edge", "User Data"),
                Path.Combine(local, "BraveSoftware", "Brave-Browser", "User Data"),
                Path.Combine(local, "Vivaldi", "User Data"),
                Path.Combine(local, "Chromium", "User Data"),
                Path.Combine(local, "Yandex", "YandexBrowser", "User Data"),
                Path.Combine(local, "Opera Software", "Opera Stable"),
                Path.Combine(local, "Opera Software", "Opera GX Stable")
            };
            foreach (string root in userDataRoots)
            {
                if (!Directory.Exists(root)) continue;
                foreach (string profile in EnumerateChildDirectories(root))
                {
                    string name = Path.GetFileName(profile);
                    if (String.Equals(name, "Default", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) || String.Equals(name, "Guest Profile", StringComparison.OrdinalIgnoreCase)) profiles.Add(profile);
                }
                if (root.EndsWith("Opera Stable", StringComparison.OrdinalIgnoreCase) || root.EndsWith("Opera GX Stable", StringComparison.OrdinalIgnoreCase)) profiles.Add(root);
            }
            return profiles.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static IEnumerable<string> EnumerateChildDirectories(string path)
        {
            try { return Directory.Exists(path) ? Directory.GetDirectories(path, "*", SearchOption.TopDirectoryOnly) : new string[0]; }
            catch { return new string[0]; }
        }

        private static void AddExistingCandidate(CleanupCategory category, string databasePath)
        {
            category.ExactFiles.Add(databasePath);
            category.ExactFiles.Add(databasePath + "-wal");
            category.ExactFiles.Add(databasePath + "-shm");
            category.ExactFiles.Add(databasePath + "-journal");
        }

        internal static bool MayBeRunning(IEnumerable<string> names, Func<string, Process[]> find)
        {
            foreach (string name in names)
            {
                try
                {
                    Process[] processes = find(name);
                    foreach (Process process in processes) process.Dispose();
                    if (processes.Length > 0) return true;
                }
                catch (InvalidOperationException) { return true; }
                catch (System.ComponentModel.Win32Exception) { return true; }
                catch (NotSupportedException) { return true; }
                catch (System.Security.SecurityException) { return true; }
                catch (UnauthorizedAccessException) { return true; }
            }
            return false;
        }

        private static bool BrowserMayBeRunning()
        {
            return MayBeRunning(SupportedBrowserProcesses, Process.GetProcessesByName);
        }

        private static bool StremioRunning()
        {
            return MayBeRunning(new[] { "stremio", "stremio-runtime", "stremio-service", "stremio-server" }, Process.GetProcessesByName);
        }
    }
}
