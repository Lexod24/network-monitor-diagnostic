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
    {        private void LoadBenchmarkRuns()
        {
            history.Load(path, ref benchmarkFeedback);
        }

        private void ResetBenchmarkRuns()
        {
            LoadBenchmarkRuns();
            if (String.IsNullOrEmpty(path)) return;
            try
            {
                history.Reset();
                benchmarkFeedback = null;
            }
            catch (Exception ex)
            {
                if (!GameSettings.IsRegistryError(ex)) throw;
                benchmarkFeedback = T("Stored results could not be reset.", "Rezultatele salvate nu au putut fi resetate.", "Impossible de réinitialiser les résultats.", "No se pudieron restablecer los resultados.", "Impossibile azzerare i risultati.", "Gespeicherte Ergebnisse konnten nicht zurückgesetzt werden.", "Não foi possível repor os resultados guardados.");
            }
            Render();
        }
    }
}
