using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace NetworkMonitorApp
{
    internal sealed class CleanupCatalog
    {
        private readonly ICleanupStorage storage;
        private readonly ICleanupRuntime runtime;

        internal CleanupCatalog(ICleanupStorage storage, ICleanupRuntime runtime)
        {
            this.storage = storage;
            this.runtime = runtime;
        }

        private static bool IsAbsoluteDataPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return false;
            string root = Path.GetPathRoot(path);
            return !String.IsNullOrEmpty(root) && root.Length > 1 &&
                String.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase);
        }

        internal static IEnumerable<CleanupCategory> DiskCategories(string local)
        {
            yield return new CleanupCategory { Id = "browser-cache", NameEnglish = "Browser temporary cache", NameRomanian = "Cache temporar browser", DescriptionEnglish = "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex and Firefox · older than 7 days · close browsers first", DescriptionRomanian = "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex și Firefox · mai vechi de 7 zile · închide browserele", Roots = new string[0], MinimumAge = TimeSpan.FromDays(7), IsBrowserCategory = true };
            if (!IsAbsoluteDataPath(local)) yield break;
            yield return new CleanupCategory { Id = "stremio-cache", NameEnglish = "Stremio streaming cache", NameRomanian = "Cache de redare Stremio", DescriptionEnglish = "Cached streams · close Stremio first", DescriptionRomanian = "Fișiere de redare memorate temporar · închide Stremio înainte", Roots = new[] { Path.Combine(local, "Stremio", "stremio-cache") }, MinimumAge = TimeSpan.Zero };
            yield return new CleanupCategory { Id = "directx", NameEnglish = "DirectX shader cache", NameRomanian = "Cache de shadere DirectX", DescriptionEnglish = "Windows Direct3D cache · older than 7 days", DescriptionRomanian = "Cache Direct3D Windows · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "D3DSCache") }, MinimumAge = TimeSpan.FromDays(7) };
            yield return new CleanupCategory { Id = "nvidia-dx", NameEnglish = "NVIDIA DirectX shader cache", NameRomanian = "Cache DirectX NVIDIA", DescriptionEnglish = "NVIDIA DXCache · older than 7 days", DescriptionRomanian = "NVIDIA DXCache · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "NVIDIA", "DXCache") }, MinimumAge = TimeSpan.FromDays(7) };
            yield return new CleanupCategory { Id = "nvidia-gl", NameEnglish = "NVIDIA OpenGL shader cache", NameRomanian = "Cache OpenGL NVIDIA", DescriptionEnglish = "NVIDIA GLCache · older than 7 days", DescriptionRomanian = "NVIDIA GLCache · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "NVIDIA", "GLCache") }, MinimumAge = TimeSpan.FromDays(7) };
            yield return new CleanupCategory { Id = "amd-dx", NameEnglish = "AMD DirectX shader cache", NameRomanian = "Cache DirectX AMD", DescriptionEnglish = "AMD DxCache · older than 7 days", DescriptionRomanian = "AMD DxCache · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "AMD", "DxCache") }, MinimumAge = TimeSpan.FromDays(7) };
            yield return new CleanupCategory { Id = "amd-compiler", NameEnglish = "AMD compiler shader cache", NameRomanian = "Cache compiler AMD", DescriptionEnglish = "AMD DxcCache · older than 7 days", DescriptionRomanian = "AMD DxcCache · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "AMD", "DxcCache") }, MinimumAge = TimeSpan.FromDays(7) };
            yield return new CleanupCategory { Id = "amd-gl", NameEnglish = "AMD OpenGL shader cache", NameRomanian = "Cache OpenGL AMD", DescriptionEnglish = "AMD GLCache · older than 7 days", DescriptionRomanian = "AMD GLCache · mai vechi de 7 zile", Roots = new[] { Path.Combine(local, "AMD", "GLCache") }, MinimumAge = TimeSpan.FromDays(7) };
        }

        internal void CreateCategories(List<CleanupCategory> categories)
        {
            string local = runtime.Local;
            categories.AddRange(DiskCategories(local).OrderBy(category => category.IsBrowserCategory));
            categories.Add(new CleanupCategory { Id = "browser-cookies", NameEnglish = "Browser cookies", NameRomanian = "Cookie-uri browser", DescriptionEnglish = "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex and Firefox · signs you out · close browsers first", DescriptionRomanian = "Chrome, Edge, Brave, Vivaldi, Opera, Chromium, Yandex și Firefox · te deconectează din conturi · închide browserele", Roots = new string[0], MinimumAge = TimeSpan.Zero, IsBrowserCategory = true, ConfirmCookies = true });
            categories.Add(new CleanupCategory { Id = "browser-history", NameEnglish = "Chromium browser history", NameRomanian = "Istoric browsere Chromium", DescriptionEnglish = "Chrome, Edge, Brave, Vivaldi, Opera, Yandex and Chromium · history and download list · close browsers first", DescriptionRomanian = "Chrome, Edge, Brave, Vivaldi, Opera, Yandex și Chromium · istoric și lista de descărcări · închide browserele", Roots = new string[0], MinimumAge = TimeSpan.Zero, IsBrowserCategory = true, ConfirmHistory = true });
            RefreshBrowserLocations(categories);
        }

        internal void RefreshBrowserLocations(List<CleanupCategory> categories)
        {
            string local = runtime.Local;
            string roaming = runtime.Roaming;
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

        internal string[] BrowserCacheRoots(string local, List<string> browserProfiles)
        {
            List<string> cacheRoots = new List<string>();
            foreach (string profile in browserProfiles)
                foreach (string cacheName in new[] { "Cache", "Network\\Cache", "Code Cache", "GPUCache", "DawnCache", "GrShaderCache", "GraphiteDawnCache", "ShaderCache", "Media Cache" })
                    cacheRoots.Add(Path.Combine(profile, cacheName));
            if (IsAbsoluteDataPath(local))
                foreach (string profile in EnumerateChildDirectories(Path.Combine(local, "Mozilla", "Firefox", "Profiles"))) cacheRoots.Add(Path.Combine(profile, "cache2"));

            return cacheRoots.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }

        internal List<string> FindChromiumProfiles(string local)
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
                if (!storage.DirectoryExists(root)) continue;
                foreach (string profile in EnumerateChildDirectories(root))
                {
                    string name = Path.GetFileName(profile);
                    if (String.Equals(name, "Default", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Profile ", StringComparison.OrdinalIgnoreCase) || String.Equals(name, "Guest Profile", StringComparison.OrdinalIgnoreCase)) profiles.Add(profile);
                }
                if (root.EndsWith("Opera Stable", StringComparison.OrdinalIgnoreCase) || root.EndsWith("Opera GX Stable", StringComparison.OrdinalIgnoreCase)) profiles.Add(root);
            }
            return profiles.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        private IEnumerable<string> EnumerateChildDirectories(string path)
        {
            try { return storage.DirectoryExists(path) ? storage.Children(path) : new string[0]; }
            catch { return new string[0]; }
        }

        private static void AddExistingCandidate(CleanupCategory category, string databasePath)
        {
            category.ExactFiles.Add(databasePath);
            category.ExactFiles.Add(databasePath + "-wal");
            category.ExactFiles.Add(databasePath + "-shm");
            category.ExactFiles.Add(databasePath + "-journal");
        }
    }
}
