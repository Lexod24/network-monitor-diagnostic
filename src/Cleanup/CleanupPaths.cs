using System;
using System.Collections.Generic;
using System.IO;

namespace NetworkMonitorApp
{
    internal sealed class CleanupPaths
    {
        private readonly ICleanupStorage storage;
        private readonly ICleanupRuntime runtime;

        internal CleanupPaths(ICleanupStorage storage, ICleanupRuntime runtime)
        {
            this.storage = storage;
            this.runtime = runtime;
        }

        private static bool IsWithinRoot(string path, string root)
        {
            try
            {
                string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string fullPath = Path.GetFullPath(path);
                return fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    fullPath.StartsWith(fullRoot + Path.AltDirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        internal static bool IsProtectedAppPath(string path)
        {
            foreach (string part in Path.GetFullPath(path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
            {
                if (part.Equals("xlog_logitech", StringComparison.OrdinalIgnoreCase) ||
                    part.Equals("applet_discord", StringComparison.OrdinalIgnoreCase) ||
                    part.StartsWith("lghub", StringComparison.OrdinalIgnoreCase) ||
                    part.StartsWith("logitech", StringComparison.OrdinalIgnoreCase) ||
                    part.StartsWith("discord", StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        internal bool ProtectedTempLocation(string candidate)
        {
            string path = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar);
            string downloads = runtime.DownloadsPath();
            if (String.IsNullOrEmpty(downloads) || String.Equals(path, downloads, StringComparison.OrdinalIgnoreCase) || IsWithinRoot(path, downloads) || IsWithinRoot(downloads, path)) return true;
            foreach (var id in new[] { Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.MyPictures,
                Environment.SpecialFolder.MyMusic, Environment.SpecialFolder.MyVideos, Environment.SpecialFolder.DesktopDirectory,
                Environment.SpecialFolder.Windows, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
                Environment.SpecialFolder.CommonApplicationData })
            {
                string known = runtime.Known(id);
                if (String.IsNullOrEmpty(known)) continue;
                if (String.Equals(path, known, StringComparison.OrdinalIgnoreCase) || IsWithinRoot(path, known) || IsWithinRoot(known, path)) return true;
            }
            return false;
        }

        internal bool SafeDirectoryTree(string path)
        {
            try
            {
                foreach (var attributes in storage.Ancestors(path))
                    if ((attributes & FileAttributes.ReparsePoint) != 0) return false;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (System.Security.SecurityException) { return false; }
        }

        internal bool DeleteReviewedFile(CleanupFileCandidate file)
        {
            // Keep IsWithinRoot first: it safely rejects invalid paths before IsProtectedAppPath calls Path.GetFullPath.
            if (!IsWithinRoot(file.Path, file.Root) || IsProtectedAppPath(file.Path) || !SafeDirectoryTree(Path.GetDirectoryName(file.Path))) return false;
            var current = storage.Inspect(file.Path);
            if (!current.Exists || (current.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)) != 0 ||
                current.Length != file.Length || current.LastWriteTimeUtc != file.LastWriteUtc || current.LastWriteTimeUtc >= file.CutoffUtc) return false;
            current.Delete();
            return true;
        }

        internal bool IsSafeNonReparsePath(string path, string root)
        {
            try
            {
                string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                FileAttributes rootAttributes = storage.Attributes(fullRoot);
                if ((rootAttributes & FileAttributes.ReparsePoint) != 0) return false;
                string directory = Path.GetDirectoryName(Path.GetFullPath(path));
                while (!String.IsNullOrEmpty(directory) && directory.Length >= fullRoot.Length)
                {
                    if ((storage.Attributes(directory) & FileAttributes.ReparsePoint) != 0) return false;
                    if (String.Equals(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), fullRoot, StringComparison.OrdinalIgnoreCase)) return true;
                    directory = Path.GetDirectoryName(directory);
                }
            }
            catch { }
            return false;
        }
    }
}
