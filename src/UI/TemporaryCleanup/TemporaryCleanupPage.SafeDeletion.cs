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

        internal static bool DeleteReviewedFile(CleanupFileCandidate file)
        {
            if (IsProtectedAppPath(file.Path) || !IsWithinRoot(file.Path, file.Root) || !SafeDirectoryTree(Path.GetDirectoryName(file.Path))) return false;
            var current = new FileInfo(file.Path);
            if (!current.Exists || (current.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                current.Length != file.Length || current.LastWriteTimeUtc != file.LastWriteUtc || current.LastWriteTimeUtc >= file.CutoffUtc) return false;
            current.Delete();
            return true;
        }

        private static bool IsSafeNonReparsePath(string path, string root)
        {
            try
            {
                string fullRoot = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                FileAttributes rootAttributes = File.GetAttributes(fullRoot);
                if ((rootAttributes & FileAttributes.ReparsePoint) != 0) return false;
                string directory = Path.GetDirectoryName(Path.GetFullPath(path));
                while (!String.IsNullOrEmpty(directory) && directory.Length >= fullRoot.Length)
                {
                    if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0) return false;
                    if (String.Equals(directory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), fullRoot, StringComparison.OrdinalIgnoreCase)) return true;
                    directory = Path.GetDirectoryName(directory);
                }
            }
            catch { }
            return false;
        }
    }
}
