using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace NetworkMonitorApp
{
    internal static class CleanupText
    {
        internal static string LimitNotice(int count, AppLanguage language)
        {
            if (count < CleanupScanner.MaximumFilesPerCategory) return "";
            return " · " + new[] { "Scan limit reached", "Limită de scanare atinsă", "Limite d’analyse atteinte", "Límite de análisis alcanzado", "Limite di scansione raggiunto", "Scanlimit erreicht", "Limite de análise atingido" }[(int)language];
        }

        internal static string Count(CleanupCategory category, bool hasScanned, AppLanguage language)
        {
            if (category.Files.Count == 0) return hasScanned ? "0" : "—";
            return category.Files.Count.ToString("N0", CultureInfo.CurrentCulture) + " · " + MemoryOptimizerPolicy.FormatBytes(category.Files.Sum(delegate(CleanupFileCandidate file) { return (double)file.Length; }), language) + LimitNotice(category.Files.Count, language);
        }

        internal static string Selection(List<CleanupCategory> selected, int total, bool hasScanned,
            AppLanguage language, out int count, out string amount)
        {
            count = selected.Sum(delegate(CleanupCategory item) { return item.Files.Count; });
            long bytes = selected.SelectMany(delegate(CleanupCategory item) { return item.Files; }).Sum(delegate(CleanupFileCandidate file) { return file.Length; });
            amount = MemoryOptimizerPolicy.FormatBytes(bytes, language);
            return String.Format(Localization.CultureFor(language), Localization.Pair(language, "{0} of {1} categories · {2} files · {3}", "{0} din {1} categorii · {2} fișiere · {3}"), selected.Count.ToString(Localization.CultureFor(language)), total.ToString(Localization.CultureFor(language)), count.ToString("N0", Localization.CultureFor(language)), (hasScanned ? Localization.Pair(language, "selected to clean", "selectate pentru curățare") : Localization.Pair(language, "not scanned", "nescanate")));
        }

        internal static string ScanSummary(List<CleanupCategory> categories, AppLanguage language, bool browserMayBeRunning)
        {
            int filesFound = categories.Sum(delegate(CleanupCategory item) { return item.Files.Count; });
            long bytesFound = categories.SelectMany(delegate(CleanupCategory item) { return item.Files; }).Sum(delegate(CleanupFileCandidate file) { return file.Length; });
            string text = String.Format(Localization.CultureFor(language), Localization.Pair(language, "Scan complete: {0} files · {1}. Nothing was deleted.", "Scanare finalizată: {0} fișiere · {1}. Nu s-a șters nimic."), filesFound.ToString("N0", Localization.CultureFor(language)), MemoryOptimizerPolicy.FormatBytes(bytesFound, language));
            if (categories.Any(c => c.Files.Count >= CleanupScanner.MaximumFilesPerCategory)) text += LimitNotice(CleanupScanner.MaximumFilesPerCategory, language);
            if (browserMayBeRunning)
                text += " " + Localization.Pair(language, "Close open browsers and rescan to include browser data.", "Închide browserele deschise și rescanează pentru datele browserului.");
            return text;
        }

        internal static string Confirm(int fileCount, int categoryCount, long bytes, AppLanguage language)
        {
            return String.Format(Localization.CultureFor(language), Localization.Pair(language, "Delete {0} temporary files from {1} categories (about {2})? Locked, recent, or out-of-scope files will be kept.", "Ștergi {0} fișiere temporare din {1} categorii (aproximativ {2})? Fișierele blocate, recente sau din afara categoriilor selectate vor fi păstrate."), fileCount.ToString("N0", Localization.CultureFor(language)), categoryCount.ToString(Localization.CultureFor(language)), MemoryOptimizerPolicy.FormatBytes(bytes, language));
        }

        internal static string PreviewFiles(CleanupCategory category, AppLanguage language)
        {
            IEnumerable<CleanupFileCandidate> files = category.Files.OrderByDescending(delegate(CleanupFileCandidate file) { return file.Length; });
            StringBuilder builder = new StringBuilder();
            int shown = 0;
            foreach (CleanupFileCandidate file in files)
            {
                if (shown >= 250) break;
                shown++;
                builder.Append(MemoryOptimizerPolicy.FormatBytes(file.Length, language).PadRight(12));
                builder.Append(file.LastWriteUtc.ToLocalTime().ToString("g", CultureInfo.CurrentCulture).PadRight(22));
                builder.AppendLine(file.Path);
            }
            if (category.Files.Count > shown) builder.AppendLine(String.Format(Localization.CultureFor(language), Localization.Pair(language, "… {0} more files", "… încă {0} fișiere"), (category.Files.Count - shown).ToString(Localization.CultureFor(language))));
            return builder.ToString();
        }
    }
}
