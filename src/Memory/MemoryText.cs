using System;
using System.Globalization;

namespace NetworkMonitorApp
{
    internal static class MemoryText
    {
        internal static string Balloon(string text)
        {
            return text.Length > 240 ? text.Substring(0, 237) + "..." : text;
        }

        internal static double AvailablePercent(MemorySnapshot snapshot)
        {
            return snapshot.TotalBytes == 0 ? 0 : snapshot.AvailableBytes * 100.0 / snapshot.TotalBytes;
        }

        internal static string Available(MemorySnapshot snapshot, AppLanguage language)
        {
            return MemoryOptimizerPolicy.FormatBytes(snapshot.AvailableBytes, language) + " " + Localization.Pair(language, "available", "disponibili");
        }

        internal static string Total(MemorySnapshot snapshot, AppLanguage language)
        {
            return MemoryOptimizerPolicy.FormatBytes(snapshot.TotalBytes, language) + " " + Localization.Pair(language, "total RAM", "memorie totală");
        }

        internal static string Used(MemorySnapshot snapshot, double availablePercent, AppLanguage language)
        {
            return Localization.Pair(language, "In use: ", "Utilizată: ") + MemoryOptimizerPolicy.FormatBytes((double)(snapshot.TotalBytes - Math.Min(snapshot.TotalBytes, snapshot.AvailableBytes)), language) + " · " + (100.0 - availablePercent).ToString("0", Localization.CultureFor(language)) + "%";
        }

        internal static string Details(AppLanguage language)
        {
            return Localization.Pair(language, "Available memory includes cached pages Windows can reuse without writing them to disk.", "Memoria disponibilă include pagini cache pe care Windows le poate reutiliza fără scriere pe disc.");
        }

        internal static double Bar(double availablePercent)
        {
            return Math.Max(0, Math.Min(100, 100 - availablePercent));
        }

        internal static string Status(AppLanguage language, bool gameSessionActive, bool enabled,
            bool workingSets, bool hasSnapshot, decimal threshold, decimal cooldown)
        {
            bool ro = language == AppLanguage.Romanian;
            if (gameSessionActive)
            {
                return ro ? "Optimizarea RAM este suspendată cât timp rulează jocul." : "RAM optimization is paused while the game is running.";
            }
            if (!enabled)
            {
                return ro ? "Optimizarea automată este oprită. Optimizează manual sau activeaz-o pentru curățare la prag." : "Automatic optimization is off. Optimize manually or enable it to trim at the threshold.";
            }
            if (!workingSets)
            {
                return ro ? "Seturile de lucru sunt dezactivate; nu se va elibera automat memoria aplicațiilor." : "Working sets are disabled; app memory will not be trimmed automatically.";
            }
            if (!hasSnapshot) return null;
            return String.Format(CultureInfo.CurrentCulture,
                ro ? "Activă: declanșează sub {0}% RAM disponibil timp de {1} secunde; interval minim {2} minute. Nu închide aplicații și ocolește fereastra din prim-plan." : "Armed: triggers below {0}% available RAM for {1} seconds; minimum interval {2} minutes. Apps stay open; the foreground window is skipped.",
                threshold, MemoryOptimizerPolicy.LowMemoryDurationSeconds, cooldown);
        }

        internal static string Result(long resultBytes, int resultCount, int measured, AppLanguage operationLanguage)
        {
            string amount = MemoryOptimizerPolicy.FormatBytes(resultBytes, operationLanguage);
            string message = resultCount == 0
                ? (operationLanguage == AppLanguage.Romanian ? "Nu am putut elibera seturi de lucru: procesele eligibile sunt protejate sau nu permit accesul." : "No working sets were trimmed: eligible processes were protected or denied access.")
                : (operationLanguage == AppLanguage.Romanian ? "RAM rezident eliberat estimativ: " : "Estimated resident RAM reclaimed: ") + amount + " · " + resultCount + (operationLanguage == AppLanguage.Romanian ? " procese de fundal" : " background processes");
            if (measured < resultCount) message += " · " + Localization.Pair(operationLanguage, "Partial measurement", "Măsurare parțială");
            return message;
        }

        internal static string HelperFailure(Exception startFailure, AppLanguage operationLanguage)
        {
            System.ComponentModel.Win32Exception win32 = startFailure as System.ComponentModel.Win32Exception;
            return win32 != null && win32.NativeErrorCode == 1223
                ? (operationLanguage == AppLanguage.Romanian ? "Solicitarea UAC a fost anulată; optimizarea normală rămâne disponibilă." : "UAC was cancelled; standard optimization remains available.")
                : (operationLanguage == AppLanguage.Romanian ? "Helperul Admin nu a putut porni: " : "The Admin helper could not start: ") + startFailure.Message;
        }
    }
}
