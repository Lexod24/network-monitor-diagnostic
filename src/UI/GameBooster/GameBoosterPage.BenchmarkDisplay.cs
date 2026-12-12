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
        private string BenchmarkOutcomeLabel(BenchmarkOutcome outcome)
        {
            switch (outcome)
            {
                case BenchmarkOutcome.Better:
                    return T("Improvement observed", "Îmbunătățire observată", "Amélioration observée", "Mejora observada", "Miglioramento osservato", "Verbesserung beobachtet", "Melhoria observada");
                case BenchmarkOutcome.Worse:
                    return T("Regression observed", "Înrăutățire observată", "Dégradation observée", "Empeoramiento observado", "Peggioramento osservato", "Verschlechterung beobachtet", "Piora observada");
                case BenchmarkOutcome.Mixed:
                    return T("Mixed results", "Rezultate mixte", "Résultats mitigés", "Resultados mixtos", "Risultati misti", "Gemischte Ergebnisse", "Resultados mistos");
                case BenchmarkOutcome.NoClearChange:
                    return T("No clear difference", "Fără diferență clară", "Pas de différence claire", "Sin diferencia clara", "Nessuna differenza chiara", "Kein klarer Unterschied", "Sem diferença clara");
                default:
                    return T("Need 3 runs in each mode", "Sunt necesare 3 probe pentru fiecare mod", "3 essais requis par mode", "Se necesitan 3 pruebas por modo", "Servono 3 prove per modalità", "3 Läufe pro Modus erforderlich", "São necessários 3 testes por modo");
            }
        }

        private string BenchmarkLabel(BenchmarkMode mode)
        {
            if (mode == BenchmarkMode.Priority)
                return T("Game priority", "Prioritate joc", "Priorité du jeu", "Prioridad del juego", "Priorità del gioco", "Spielpriorität", "Prioridade do jogo");
            if (mode == BenchmarkMode.PowerPlan)
                return T("Power plan", "Plan de energie", "Mode d’alimentation", "Plan de energía", "Piano energetico", "Energieplan", "Plano de energia");
            return T("Reference (no boosts)", "Referință (fără optimizări)", "Référence (sans optimisation)", "Referencia (sin mejoras)", "Riferimento (senza ottimizzazioni)", "Referenz (ohne Optimierung)", "Referência (sem otimizações)");
        }

        private void RenderBenchmark()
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
            benchmarkButton.Enabled = Active && PresentMonCapture.IsSupported;
            comparisonToggle.Enabled = !running && PresentMonCapture.IsSupported;
            comparisonBenchmark.Enabled = !running && benchmarkButton.Enabled;
            benchmarkModeSelector.Enabled = !running && PresentMonCapture.IsSupported;
            resetBenchmark.Enabled = !running && benchmarkRuns.Count > 0;
            boostPriority.Enabled = !running;
            boostPowerPlan.Enabled = !running;

            if (!PresentMonCapture.IsSupported)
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
            GameBenchmarkRun latest = benchmarkRuns.LastOrDefault(run => run.Mode == BenchmarkMode.Current);
            if (latest != null)
                lines.Add(T("Last test average", "Media la ultima probă", "Moyenne du dernier test", "Media de la última prueba", "Media dell’ultima prova", "Durchschnitt im letzten Test", "Média do último teste")
                    + "  ·  " + Metric(latest.Fps, " FPS"));
            if (comparisonExpanded) AddComparisonResults(lines);
            benchmarkSummary.Text = String.Join(Environment.NewLine, lines);
        }

        private void AddComparisonResults(List<string> lines)
        {
            GameBenchmarkRun lastComparison = benchmarkRuns.LastOrDefault(run => run.Mode != BenchmarkMode.Current);
            if (lastComparison == null)
            {
                lines.Add(T("Repeat the same scene in each mode to compare results.", "Repetă aceeași scenă în fiecare mod ca să compari rezultatele.", "Rejouez la même scène dans chaque mode pour comparer les résultats.", "Repite la misma escena en cada modo para comparar los resultados.", "Ripeti la stessa scena in ogni modalità per confrontare i risultati.", "Wiederhole dieselbe Szene in jedem Modus, um die Ergebnisse zu vergleichen.", "Repita a mesma cena em cada modo para comparar os resultados."));
                return;
            }
            string context = lastComparison.Context;
            var reference = BenchmarkSamples(context, BenchmarkMode.Reference);
            var priority = BenchmarkSamples(context, BenchmarkMode.Priority);
            var power = BenchmarkSamples(context, BenchmarkMode.PowerPlan);
            string referenceLabel = T("Reference", "Referință", "Référence", "Referencia", "Riferimento", "Referenz", "Referência");
            lines.Add(BenchmarkLine(referenceLabel, reference, null));
            lines.Add(BenchmarkLine(BenchmarkLabel(BenchmarkMode.Priority), priority, reference));
            lines.Add(BenchmarkLine(BenchmarkLabel(BenchmarkMode.PowerPlan), power, reference));
        }

        private GameBenchmarkRun[] BenchmarkSamples(string context, BenchmarkMode mode)
        {
            return benchmarkRuns.AsEnumerable().Reverse().Where(run => run.Context == context && run.Mode == mode).Take(5).ToArray();
        }

        private string BenchmarkLine(string label, GameBenchmarkRun[] samples, GameBenchmarkRun[] reference)
        {
            string line = label + " (" + samples.Length + ")";
            if (samples.Length > 0)
                line += "  ·  " + Metric(GameBenchmarkRun.Median(samples.Select(run => run.Fps)), " FPS") +
                    "  ·  p99 " + Metric(GameBenchmarkRun.Median(samples.Select(run => run.P99)), " ms");
            if (reference != null) line += "  ·  " + BenchmarkOutcomeLabel(GameBenchmarkRun.Compare(reference, samples));
            return line;
        }
    }
}
