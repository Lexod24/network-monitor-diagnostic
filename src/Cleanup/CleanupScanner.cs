using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace NetworkMonitorApp
{
    internal sealed class CleanupScanner
    {
        internal const int MaximumFilesPerCategory = 50000;
        private readonly ICleanupStorage storage;
        private readonly ICleanupRuntime runtime;
        private readonly CleanupPaths paths;
        internal readonly CleanupCatalog Catalog;

        internal CleanupScanner(ICleanupStorage storage, ICleanupRuntime runtime)
        {
            this.storage = storage;
            this.runtime = runtime;
            paths = new CleanupPaths(storage, runtime);
            Catalog = new CleanupCatalog(storage, runtime);
        }

        internal Dictionary<string, List<CleanupFileCandidate>> Scan(IEnumerable<CleanupCategory> categories,
            out bool browserMayBeRunning)
        {
            Dictionary<string, List<CleanupFileCandidate>> results = new Dictionary<string, List<CleanupFileCandidate>>(StringComparer.Ordinal);
            browserMayBeRunning = runtime.BrowserMayBeRunning();
            foreach (CleanupCategory category in categories)
            {
                List<CleanupFileCandidate> files = new List<CleanupFileCandidate>();
                DateTime cutoff = runtime.UtcNow.Subtract(category.MinimumAge);
                if (category.IsBrowserCategory && browserMayBeRunning)
                {
                    results[category.Id] = files;
                    continue;
                }
                foreach (string exactFile in category.ExactFiles)
                {
                    if (files.Count >= MaximumFilesPerCategory) break;
                    try
                    {
                        if (CleanupPaths.IsProtectedAppPath(exactFile) || !storage.FileExists(exactFile) || !paths.SafeDirectoryTree(Path.GetDirectoryName(exactFile))) continue;
                        FileAttributes attributes = storage.Attributes(exactFile);
                        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)) != 0) continue;
                        DateTime modified = storage.Modified(exactFile);
                        if (modified >= cutoff) continue;
                        string parent = Path.GetDirectoryName(Path.GetFullPath(exactFile));
                        files.Add(new CleanupFileCandidate { Path = exactFile, Root = parent, Length = storage.Length(exactFile), LastWriteUtc = modified, CutoffUtc = cutoff });
                    }
                    catch { }
                }
                foreach (string root in category.Roots)
                {
                    if (files.Count >= MaximumFilesPerCategory) break;
                    if (!storage.DirectoryExists(root) || paths.ProtectedTempLocation(root) || !paths.SafeDirectoryTree(root)) continue;
                    ScanDirectory(root, root, cutoff, files);
                }
                results[category.Id] = files;
            }
            return results;
        }

        internal List<CleanupCategory> FindDiskCandidates(string drive, string local,
            bool browserOpen, bool stremioOpen, CancellationToken token, IProgress<string> progress)
        {
            var found = new List<CleanupCategory>();
            if (String.IsNullOrEmpty(local) || !Path.IsPathRooted(local)) return found;
            foreach (var category in CleanupCatalog.DiskCategories(local))
            {
                token.ThrowIfCancellationRequested();
                if ((category.IsBrowserCategory && browserOpen) || (category.Id == "stremio-cache" && stremioOpen)) continue;
                if (category.IsBrowserCategory) category.Roots = Catalog.BrowserCacheRoots(local, Catalog.FindChromiumProfiles(local));
                var matchedRoots = new List<string>();
                DateTime cutoff = runtime.UtcNow.Subtract(category.MinimumAge);
                foreach (string root in category.Roots)
                {
                    if (!String.Equals(Path.GetPathRoot(root), drive, StringComparison.OrdinalIgnoreCase) ||
                        !storage.DirectoryExists(root) || paths.ProtectedTempLocation(root) || !paths.SafeDirectoryTree(root)) continue;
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

        internal void ScanDirectory(string root, string directory, DateTime cutoffUtc, List<CleanupFileCandidate> results, CancellationToken cancellationToken = default(CancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (results.Count >= MaximumFilesPerCategory || CleanupPaths.IsProtectedAppPath(directory)) return;
            try
            {
                FileAttributes directoryAttributes = storage.Attributes(directory);
                if ((directoryAttributes & FileAttributes.Directory) == 0 || (directoryAttributes & (FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)) != 0) return;
            }
            catch { return; }

            try
            {
                foreach (string file in storage.Files(directory))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (results.Count >= MaximumFilesPerCategory) break;
                    try
                    {
                        if (CleanupPaths.IsProtectedAppPath(file)) continue;
                        FileAttributes attributes = storage.Attributes(file);
                        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden)) != 0) continue;
                        DateTime modified = storage.Modified(file);
                        if (modified >= cutoffUtc) continue;
                        long length = storage.Length(file);
                        results.Add(new CleanupFileCandidate { Path = file, Root = Path.GetFullPath(root), Length = length, LastWriteUtc = modified, CutoffUtc = cutoffUtc });
                    }
                    catch { }
                }
                foreach (string child in storage.Directories(directory))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (results.Count >= MaximumFilesPerCategory) break;
                    ScanDirectory(root, child, cutoffUtc, results, cancellationToken);
                }
            }
            catch (OperationCanceledException) { throw; }
            catch { }
        }
    }
}
