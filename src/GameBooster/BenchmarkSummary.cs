using System;
using System.Collections.Generic;
using System.Linq;

namespace NetworkMonitorApp
{
    internal sealed class BenchmarkSummary
    {
        private readonly BenchmarkHistory history;
        private readonly GameTranslation T;

        internal BenchmarkSummary(BenchmarkHistory history, GameTranslation translate)
        {
            this.history = history;
            T = translate;
        }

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

        internal string BenchmarkLabel(BenchmarkMode mode)
        {
            if (mode == BenchmarkMode.Priority)
                return T("Game priority", "Prioritate joc", "Priorité du jeu", "Prioridad del juego", "Priorità del gioco", "Spielpriorität", "Prioridade do jogo");
            if (mode == BenchmarkMode.PowerPlan)
                return T("Power plan", "Plan de energie", "Mode d’alimentation", "Plan de energía", "Piano energetico", "Energieplan", "Plano de energia");
            return T("Reference (no boosts)", "Referință (fără optimizări)", "Référence (sans optimisation)", "Referencia (sin mejoras)", "Riferimento (senza ottimizzazioni)", "Referenz (ohne Optimierung)", "Referência (sem otimizações)");
        }
        internal void AddComparisonResults(List<string> lines)
        {
            GameBenchmarkRun lastComparison = history.Runs.LastOrDefault(run => run.Mode != BenchmarkMode.Current);
            if (lastComparison == null)
            {
                lines.Add(T("Repeat the same scene in each mode to compare results.", "Repetă aceeași scenă în fiecare mod ca să compari rezultatele.", "Rejouez la même scène dans chaque mode pour comparer les résultats.", "Repite la misma escena en cada modo para comparar los resultados.", "Ripeti la stessa scena in ogni modalità per confrontare i risultati.", "Wiederhole dieselbe Szene in jedem Modus, um die Ergebnisse zu vergleichen.", "Repita a mesma cena em cada modo para comparar os resultados."));
                return;
            }
            string context = lastComparison.Context;
            var reference = history.BenchmarkSamples(context, BenchmarkMode.Reference);
            var priority = history.BenchmarkSamples(context, BenchmarkMode.Priority);
            var power = history.BenchmarkSamples(context, BenchmarkMode.PowerPlan);
            string referenceLabel = T("Reference", "Referință", "Référence", "Referencia", "Riferimento", "Referenz", "Referência");
            lines.Add(BenchmarkLine(referenceLabel, reference, null));
            lines.Add(BenchmarkLine(BenchmarkLabel(BenchmarkMode.Priority), priority, reference));
            lines.Add(BenchmarkLine(BenchmarkLabel(BenchmarkMode.PowerPlan), power, reference));
        }

        private string BenchmarkLine(string label, GameBenchmarkRun[] samples, GameBenchmarkRun[] reference)
        {
            string line = label + " (" + samples.Length + ")";
            if (samples.Length > 0)
                line += "  ·  " + GamePeaks.Metric(GameBenchmarkRun.Median(samples.Select(run => run.Fps)), " FPS") +
                    "  ·  p99 " + GamePeaks.Metric(GameBenchmarkRun.Median(samples.Select(run => run.P99)), " ms");
            if (reference != null) line += "  ·  " + BenchmarkOutcomeLabel(GameBenchmarkRun.Compare(reference, samples));
            return line;
        }
    }
}
