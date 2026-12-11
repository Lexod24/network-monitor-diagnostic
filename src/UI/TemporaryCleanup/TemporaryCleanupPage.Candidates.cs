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
        private static bool IsAbsoluteDataPath(string path)
        {
            if (String.IsNullOrWhiteSpace(path)) return false;
            string root = Path.GetPathRoot(path);
            return !String.IsNullOrEmpty(root) && root.Length > 1 &&
                String.Equals(Path.GetFullPath(path), path, StringComparison.OrdinalIgnoreCase);
        }

        private static IEnumerable<CleanupCategory> DiskCategories(string local)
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

        internal static List<CleanupCategory> FindDiskCandidates(string drive, CancellationToken token, IProgress<string> progress)
        {
            return FindDiskCandidates(drive, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                BrowserMayBeRunning(), StremioRunning(), token, progress);
        }

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderPath(ref Guid folder, uint flags, IntPtr token, out IntPtr path);

        internal static string DownloadsPath()
        {
            Guid downloads = new Guid("374DE290-123F-4565-9164-39C4925E467B");
            IntPtr path = IntPtr.Zero;
            try
            {
                return SHGetKnownFolderPath(ref downloads, 0x4000, IntPtr.Zero, out path) == 0
                    ? Marshal.PtrToStringUni(path) : null;
            }
            finally { if (path != IntPtr.Zero) Marshal.FreeCoTaskMem(path); }
        }

        internal static bool ProtectedTempLocation(string candidate)
        {
            string path = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar);
            string downloads = DownloadsPath();
            if (String.IsNullOrEmpty(downloads) || String.Equals(path, downloads, StringComparison.OrdinalIgnoreCase) || IsWithinRoot(path, downloads) || IsWithinRoot(downloads, path)) return true;
            foreach (var id in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData })
            {
                string known = Environment.GetFolderPath(id, Environment.SpecialFolderOption.DoNotVerify);
                if (String.IsNullOrEmpty(known)) continue;
                if (String.Equals(path, known, StringComparison.OrdinalIgnoreCase) || IsWithinRoot(path, known) || IsWithinRoot(known, path)) return true;
            }
            return false;
        }
        internal static List<CleanupCategory> FindDiskCandidates(string drive, string local,
            bool browserOpen, bool stremioOpen, CancellationToken token, IProgress<string> progress)
        {
            var found = new List<CleanupCategory>();
            if (String.IsNullOrEmpty(local) || !Path.IsPathRooted(local)) return found;
            foreach (var category in DiskCategories(local))
            {
                token.ThrowIfCancellationRequested();
                if ((category.IsBrowserCategory && browserOpen) || (category.Id == "stremio-cache" && stremioOpen)) continue;
                if (category.IsBrowserCategory) category.Roots = BrowserCacheRoots(local, FindChromiumProfiles(local));
                var matchedRoots = new List<string>();
                DateTime cutoff = DateTime.UtcNow.Subtract(category.MinimumAge);
                foreach (string root in category.Roots)
                {
                    if (!String.Equals(Path.GetPathRoot(root), drive, StringComparison.OrdinalIgnoreCase) ||
                        !Directory.Exists(root) || ProtectedTempLocation(root) || !SafeDirectoryTree(root)) continue;
                    if (progress != null) progress.Report(root);
                    int before = category.Files.Count;
                    ScanDirectory(root, root, cutoff, category.Files, token);
                    if (category.Files.Count > before) matchedRoots.Add(root);
                    if (category.Files.Count >= MaximumFilesPerCategory) break;
                }
                if (matchedRoots.Count == 0) continue;
                category.Roots = matchedRoots.ToArray();
                found.Add(category);
            }
            return found;
        }

        private static bool SafeDirectoryTree(string path)
        {
            try
            {
                for (var dir = new DirectoryInfo(path); dir != null; dir = dir.Parent)
                    if ((dir.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Security.SecurityException) { return false; }
        }
        internal bool IsBusy { get { return busy; } }
    }
}
