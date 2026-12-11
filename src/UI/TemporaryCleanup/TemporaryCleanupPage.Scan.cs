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
        private const int MaximumFilesPerCategory = 50000;

        internal static string LimitNotice(int count, AppLanguage language)
        {
            if (count < MaximumFilesPerCategory) return "";
            return " · " + new[] { "Scan limit reached", "Limită de scanare atinsă", "Limite d’analyse atteinte", "Límite de análisis alcanzado", "Limite di scansione raggiunto", "Scanlimit erreicht", "Limite de análise atingido" }[(int)language];
        }

        private void Scan()
        {
            if (busy) return;
            RefreshBrowserLocations();
            busy = true;
            selectAllCheckBox.Enabled = false;
            scanButton.Enabled = false;
            cleanButton.Enabled = false;
            foreach (CleanupCategory category in categories) category.PreviewButton.Enabled = false;
            status.Text = Localization.Pair(language, "Scanning temporary locations...", "Scanez locațiile temporare...");
            ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, List<CleanupFileCandidate>> results = new Dictionary<string, List<CleanupFileCandidate>>(StringComparer.Ordinal);
                bool browserMayBeRunning = BrowserMayBeRunning();
                foreach (CleanupCategory category in categories)
                {
                    List<CleanupFileCandidate> files = new List<CleanupFileCandidate>();
                    DateTime cutoff = DateTime.UtcNow.Subtract(category.MinimumAge);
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
                            if (IsProtectedAppPath(exactFile) || !File.Exists(exactFile) || !SafeDirectoryTree(Path.GetDirectoryName(exactFile))) continue;
                            FileAttributes attributes = File.GetAttributes(exactFile);
                            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) continue;
                            DateTime modified = File.GetLastWriteTimeUtc(exactFile);
                            if (modified >= cutoff) continue;
                            string parent = Path.GetDirectoryName(Path.GetFullPath(exactFile));
                            files.Add(new CleanupFileCandidate { Path = exactFile, Root = parent, Length = new FileInfo(exactFile).Length, LastWriteUtc = modified, CutoffUtc = cutoff });
                        }
                        catch { }
                    }
                    foreach (string root in category.Roots)
                    {
                        if (files.Count >= MaximumFilesPerCategory) break;
                        if (!Directory.Exists(root) || ProtectedTempLocation(root) || !SafeDirectoryTree(root)) continue;
                        ScanDirectory(root, root, cutoff, files);
                    }
                    results[category.Id] = files;
                }
                PostToUi(delegate
                {
                    hasScanned = true;
                    foreach (CleanupCategory category in categories)
                    {
                        category.Files.Clear();
                        category.Files.AddRange(results[category.Id]);
                        category.SizeLabel.Text = GetCategoryCountText(category);
                        category.PreviewButton.Enabled = category.Files.Count > 0;
                    }
                    busy = false;
                    scanButton.Enabled = true;
                    int filesFound = categories.Sum(delegate(CleanupCategory item) { return item.Files.Count; });
                    long bytesFound = categories.SelectMany(delegate(CleanupCategory item) { return item.Files; }).Sum(delegate(CleanupFileCandidate file) { return file.Length; });
                    status.Text = String.Format(Localization.CultureFor(language), Localization.Pair(language, "Scan complete: {0} files · {1}. Nothing was deleted.", "Scanare finalizată: {0} fișiere · {1}. Nu s-a șters nimic."), filesFound.ToString("N0", Localization.CultureFor(language)), MemoryOptimizerPolicy.FormatBytes(bytesFound, language));
                    if (categories.Any(c => c.Files.Count >= MaximumFilesPerCategory)) status.Text += LimitNotice(MaximumFilesPerCategory, language);
                    if (browserMayBeRunning)
                        status.Text += " " + Localization.Pair(language, "Close open browsers and rescan to include browser data.", "Închide browserele deschise și rescanează pentru datele browserului.");
                    UpdateSelectionSummary();
                });
            });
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
        private static void ScanDirectory(string root, string directory, DateTime cutoffUtc, List<CleanupFileCandidate> results, CancellationToken cancellationToken = default(CancellationToken))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (results.Count >= MaximumFilesPerCategory || IsProtectedAppPath(directory)) return;
            try
            {
                FileAttributes directoryAttributes = File.GetAttributes(directory);
                if ((directoryAttributes & FileAttributes.Directory) == 0 || (directoryAttributes & FileAttributes.ReparsePoint) != 0) return;
            }
            catch { return; }

            try
            {
                foreach (string file in Directory.EnumerateFiles(directory, "*", SearchOption.TopDirectoryOnly))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (results.Count >= MaximumFilesPerCategory) break;
                    try
                    {
                        if (IsProtectedAppPath(file)) continue;
                        FileAttributes attributes = File.GetAttributes(file);
                        if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0) continue;
                        DateTime modified = File.GetLastWriteTimeUtc(file);
                        if (modified >= cutoffUtc) continue;
                        long length = new FileInfo(file).Length;
                        results.Add(new CleanupFileCandidate { Path = file, Root = Path.GetFullPath(root), Length = length, LastWriteUtc = modified, CutoffUtc = cutoffUtc });
                    }
                    catch { }
                }
                foreach (string child in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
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
