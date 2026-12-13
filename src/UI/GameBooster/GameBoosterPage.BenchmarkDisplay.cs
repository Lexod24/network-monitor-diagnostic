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
    {        private void RenderBenchmark()
        {
            LoadBenchmarkRuns();
            bool running = benchmarkCapture != null;
            benchmarkTitle.Text = T("Measure game performance", "Măsoară performanța în joc", "Mesurer les performances", "Medir el rendimiento", "Misura le prestazioni", "Spieleleistung messen", "Medir o desempenho");
            benchmarkHelp.Text = Active
                ? T("See how smoothly the game runs with its current settings.", "Vezi cât de fluid rulează jocul cu setările actuale.", "Vérifiez la fluidité du jeu avec ses réglages actuels.", "Comprueba la fluidez del juego con sus ajustes actuales.", "Verifica la fluidità del gioco con le impostazioni attuali.", "Prüfe, wie flüssig das Spiel mit den aktuellen Einstellungen läuft.", "Veja a fluidez do jogo com as definições atuais.")
                : T("Open a saved game to measure its performance.", "Deschide un joc salvat ca să îi măsori performanța.", "Lancez un jeu enregistré pour mesurer ses performances.", "Abre un juego guardado para medir su rendimiento.", "Avvia un gioco salvato per misurarne le prestazioni.", "Starte ein gespeichertes Spiel, um seine Leistung zu messen.", "Abra um jogo guardado para medir o seu desempenho.");
            benchmarkButton.Text = running ? T("Cancel capture", "Anulează proba", "Annuler la capture", "Cancelar captura", "Annulla acquisizione", "Aufzeichnung abbrechen", "Cancelar captura")
                : T("Capture 60 s", "Măsoară 60 s", "Mesurer 60 s", "Medir 60 s", "Misura 60 s", "60 s messen", "Medir 60 s");
            comparisonToggle.Text = comparisonExpanded
                ? T("Hide comparison", "Ascunde comparația", "Masquer", "Ocultar", "Nascondi", "Vergleich schließen", "Ocultar comparação")
                : T("Compare modes", "Compară modurile", "Comparer", "Comparar modos", "Confronta", "Modi vergleichen", "Comparar modos");
            comparisonBenchmark.Text = T("Run comparison", "Testează modul", "Tester le mode", "Probar modo", "Prova modalità", "Modus testen", "Testar modo");
            resetBenchmark.Text = T("Reset results", "Șterge rezultatele", "Effacer résultats", "Borrar resultados", "Cancella risultati", "Ergebnisse löschen", "Limpar resultados");
            benchmarkButton.Enabled = Active && runtime.CaptureSupported;
            comparisonToggle.Enabled = !running && runtime.CaptureSupported;
            comparisonBenchmark.Enabled = !running && benchmarkButton.Enabled;
            benchmarkModeSelector.Enabled = !running && runtime.CaptureSupported;
            resetBenchmark.Enabled = !running && history.Runs.Count > 0;
            boostPriority.Enabled = !running;
            boostPowerPlan.Enabled = !running;

            if (!runtime.CaptureSupported)
            {
                benchmarkSummary.Text = CaptureArchitectureText();
                return;
            }

            if (running)
            {
                benchmarkSummary.Text = benchmarkCapture.IsBenchmarkSampling
                    ? T("Measuring performance. Keep playing until the test ends.", "Măsurarea este în curs. Continuă să joci până se termină proba.", "Mesure en cours. Continuez à jouer jusqu’à la fin du test.", "Medición en curso. Sigue jugando hasta que termine la prueba.", "Misurazione in corso. Continua a giocare fino alla fine della prova.", "Messung läuft. Spiele bis zum Ende des Tests weiter.", "Medição em curso. Continue a jogar até o teste terminar.")
                    : T(
                    "Return to the game. Sampling starts after a 5-second delay.",
                    "Revino în joc. Măsurarea începe după 5 secunde.",
                    "Revenez au jeu. La mesure commence après 5 secondes.",
                    "Vuelve al juego. La medición empieza tras 5 segundos.",
                    "Torna al gioco. La misurazione inizia dopo 5 secondi.",
                    "Kehre zum Spiel zurück. Die Messung beginnt nach 5 Sekunden.",
                    "Volte ao jogo. A medição começa após 5 segundos.");
                return;
            }
            var lines = new List<string>();
            if (!String.IsNullOrEmpty(benchmarkFeedback)) lines.Add(benchmarkFeedback);
            GameBenchmarkRun latest = history.Runs.LastOrDefault(run => run.Mode == BenchmarkMode.Current);
            if (latest != null)
                lines.Add(T("Last test average", "Media la ultima probă", "Moyenne du dernier test", "Media de la última prueba", "Media dell’ultima prova", "Durchschnitt im letzten Test", "Média do último teste")
                    + "  ·  " + GamePeaks.Metric(latest.Fps, " FPS"));
            if (comparisonExpanded) comparison.AddComparisonResults(lines);
            benchmarkSummary.Text = String.Join(Environment.NewLine, lines);
        }
    }
}
