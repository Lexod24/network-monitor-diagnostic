using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace NetworkMonitorApp
{
    internal sealed partial class GameBoosterPage
    {
        private static string BenchmarkStorageName(string gamePath)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return "Benchmark." + Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(Environment.MachineName + "|" + gamePath.ToUpperInvariant())));
        }

        private void LoadBenchmarkRuns()
        {
            if (String.Equals(benchmarkPath, path, StringComparison.OrdinalIgnoreCase)) return;
            benchmarkPath = path;
            benchmarkFeedback = null;
            benchmarkRuns.Clear();
            if (String.IsNullOrEmpty(benchmarkPath)) return;
            try
            {
                string[] saved = Registry.GetValue(Key, BenchmarkStorageName(benchmarkPath), null) as string[];
                if (saved == null) return;
                foreach (string value in saved.Skip(Math.Max(0, saved.Length - 45)))
                {
                    GameBenchmarkRun run = GameBenchmarkRun.Parse(value);
                    if (run != null) benchmarkRuns.Add(run);
                }
            }
            catch (Exception ex) { if (!IsRegistryError(ex)) throw; }
        }

        private static bool IsRegistryError(Exception error)
        {
            return error is System.Security.SecurityException || error is UnauthorizedAccessException || error is IOException;
        }

        private bool SaveBenchmarkRuns()
        {
            try
            {
                Registry.SetValue(Key, BenchmarkStorageName(benchmarkPath), benchmarkRuns.Select(run => run.Serialize()).ToArray(), RegistryValueKind.MultiString);
                return true;
            }
            catch (Exception ex) { if (!IsRegistryError(ex)) throw; return false; }
        }

        private void ResetBenchmarkRuns()
        {
            LoadBenchmarkRuns();
            if (String.IsNullOrEmpty(benchmarkPath)) return;
            try
            {
                Registry.SetValue(Key, BenchmarkStorageName(benchmarkPath), new string[0], RegistryValueKind.MultiString);
                benchmarkRuns.Clear();
                benchmarkFeedback = null;
            }
            catch (Exception ex)
            {
                if (!IsRegistryError(ex)) throw;
                benchmarkFeedback = T("Stored results could not be reset.", "Rezultatele salvate nu au putut fi resetate.", "Impossible de réinitialiser les résultats.", "No se pudieron restablecer los resultados.", "Impossibile azzerare i risultati.", "Gespeicherte Ergebnisse konnten nicht zurückgesetzt werden.", "Não foi possível repor os resultados guardados.");
            }
            Render();
        }
    }
}
