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
        private void StartFrameCapture(int processId)
        {
            averageFps = p95FrameTimeMs = null;
            capturedFrames = 0;
            frameCaptureStatus = null;
            pendingFrameCaptureError = null;
            if (!PresentMonCapture.IsSupported)
            {
                frameCaptureStatus = "x64 capture unavailable";
                return;
            }
            frameCapture = new PresentMonCapture();
            frameCapture.Updated += delegate(FrameMetrics metrics)
            {
                averageFps = metrics.AverageFps;
                p95FrameTimeMs = metrics.P95FrameTimeMs;
                capturedFrames = metrics.Frames;
                if (Visible) Render();
            };
            frameCapture.Failed += delegate(string error) { if (!String.IsNullOrWhiteSpace(error)) pendingFrameCaptureError = error; };
            if (!frameCapture.Start(processId) && frameCaptureStatus == null) frameCaptureStatus = T("Frame capture unavailable", "Captura cadrelor indisponibilă", "Capture des images indisponible", "Captura de fotogramas no disponible", "Cattura fotogrammi non disponibile", "Frame-Erfassung nicht verfügbar", "Captura de fotogramas indisponível");
        }

        private sealed class BenchmarkConfiguration
        {
            internal BenchmarkMode Mode;
            internal string Context;
        }

        internal static bool IsBoostRequested(BenchmarkMode? benchmarkMode, BenchmarkMode boost, bool savedPreference)
        {
            return benchmarkMode.HasValue ? benchmarkMode.Value == boost : savedPreference;
        }

        private bool WantsGamePriority { get { return IsBoostRequested(benchmarkModeOverride, BenchmarkMode.Priority, boostPriority.Checked); } }
        private bool WantsGamePowerPlan { get { return IsBoostRequested(benchmarkModeOverride, BenchmarkMode.PowerPlan, boostPowerPlan.Checked); } }

        private BenchmarkConfiguration ReadBenchmarkConfiguration()
        {
            if (!Active) return null;
            if (!benchmarkModeOverride.HasValue)
                return new BenchmarkConfiguration { Mode = BenchmarkMode.Current, Context = "current" };
            Guid? currentScheme = ReadActivePowerScheme();
            ProcessPriorityClass currentPriority = ProcessPath.ReadPriority(trackedProcessId, sessionExecutable);
            PowerLineStatus power = SystemInformation.PowerStatus.PowerLineStatus;
            if (!currentScheme.HasValue || currentPriority == 0 || power == PowerLineStatus.Unknown) return null;
            if ((!WantsGamePowerPlan && originalPowerScheme.HasValue) || (!WantsGamePriority && priorityBoostHandle != null)) return null;

            BenchmarkMode mode = benchmarkModeOverride.Value;
            Guid referenceScheme = currentScheme.Value;
            ProcessPriorityClass referencePriority = currentPriority;
            if (mode == BenchmarkMode.Priority)
            {
                if (priorityBoostHandle == null || currentPriority != ProcessPriorityClass.AboveNormal) return null;
                referencePriority = originalPriority;
            }
            else if (mode == BenchmarkMode.PowerPlan)
            {
                if (!originalPowerScheme.HasValue || powerRestorePending ||
                    currentScheme.Value != HighPerformanceScheme || power != PowerLineStatus.Online) return null;
                referenceScheme = originalPowerScheme.Value;
            }

            string context = referenceScheme.ToString("D") + "/" + (int)referencePriority + "/" + (int)power;
            return new BenchmarkConfiguration { Mode = mode, Context = context };
        }

        private static bool SameBenchmarkConfiguration(BenchmarkConfiguration expected, BenchmarkConfiguration current)
        {
            return expected != null && current != null && expected.Mode == current.Mode && expected.Context == current.Context;
        }

        private void BeginBenchmark(BenchmarkMode mode)
        {
            if (!Active || !PresentMonCapture.IsSupported || benchmarkCapture != null) return;
            if (mode != BenchmarkMode.Current)
            {
                resumePriorityBoost = priorityBoostHandle != null;
                resumePowerBoost = originalPowerScheme.HasValue && !powerRestorePending;
                benchmarkModeOverride = mode;
                if (!WantsGamePriority) RestoreGamePriority();
                if (!WantsGamePowerPlan) RestoreGamePowerPlan();
                if (WantsGamePriority) ApplyGamePriority(trackedProcessId);
                if (WantsGamePowerPlan) ApplyGamePowerPlan();
            }

            benchmarkConfiguration = ReadBenchmarkConfiguration();
            if (benchmarkConfiguration == null)
            {
                string detail = mode == BenchmarkMode.Priority ? priorityBoostStatus : mode == BenchmarkMode.PowerPlan ? powerPlanBoostStatus : null;
                benchmarkFeedback = T("Could not verify the selected benchmark mode.", "Modul de măsurare selectat nu a putut fi verificat.", "Impossible de vérifier le mode de mesure sélectionné.", "No se pudo verificar el modo de medición seleccionado.", "Impossibile verificare la modalità di misurazione selezionata.", "Der gewählte Messmodus konnte nicht geprüft werden.", "Não foi possível verificar o modo de medição selecionado.");
                if (!String.IsNullOrEmpty(detail) &&
                    (mode == BenchmarkMode.Priority ? priorityBoostHandle == null : !originalPowerScheme.HasValue || powerRestorePending))
                    benchmarkFeedback += " " + detail;
                RestoreGameplayAfterBenchmark(true);
                Render();
                return;
            }
            if (frameCapture != null) { frameCapture.Dispose(); frameCapture = null; }
            benchmarkCapture = new PresentMonCapture(true);
            benchmarkCapture.BenchmarkFinished += FinishBenchmark;
            benchmarkFeedback = null;
            if (!benchmarkCapture.Start(trackedProcessId)) FinishBenchmark(null, true);
            else Render();
        }

        private void SetBenchmarkIncomplete()
        {
            benchmarkFeedback = T("Capture incomplete. No result was saved.", "Captură incompletă. Proba nu a fost salvată.", "Capture incomplète. Aucun résultat enregistré.", "Captura incompleta. No se guardó ningún resultado.", "Cattura incompleta. Nessun risultato salvato.", "Aufzeichnung unvollständig. Kein Ergebnis gespeichert.", "Captura incompleta. Nenhum resultado guardado.");
        }

        private void FinishBenchmark(FrameMetrics metrics)
        {
            FinishBenchmark(metrics, false);
        }

        private void FinishBenchmark(FrameMetrics metrics, bool failedToStart)
        {
            bool configurationUnchanged = SameBenchmarkConfiguration(benchmarkConfiguration, ReadBenchmarkConfiguration());
            if (metrics != null && configurationUnchanged)
            {
                LoadBenchmarkRuns();
                if (benchmarkConfiguration.Mode == BenchmarkMode.Current)
                    benchmarkRuns.RemoveAll(run => run.Mode == BenchmarkMode.Current);
                benchmarkRuns.Add(new GameBenchmarkRun
                {
                    Context = benchmarkConfiguration.Context,
                    Mode = benchmarkConfiguration.Mode,
                    Fps = metrics.AverageFps,
                    P99 = metrics.P99FrameTimeMs
                });
                if (benchmarkRuns.Count > 45) benchmarkRuns.RemoveAt(0);
                benchmarkFeedback = SaveBenchmarkRuns() ? null : T("Result kept for this session only.", "Rezultat păstrat doar pentru această sesiune.", "Résultat conservé pour cette session seulement.", "Resultado disponible solo en esta sesión.", "Risultato disponibile solo in questa sessione.", "Ergebnis nur für diese Sitzung verfügbar.", "Resultado disponível apenas nesta sessão.");
            }
            else if (failedToStart)
                benchmarkFeedback = T("The frame capture process could not start.", "Procesul de captură a cadrelor nu a putut porni.", "Le processus de capture des images n’a pas pu démarrer.", "No se pudo iniciar el proceso de captura de fotogramas.", "Impossibile avviare il processo di acquisizione dei fotogrammi.", "Die Frame-Erfassung konnte nicht gestartet werden.", "Não foi possível iniciar o processo de captura de fotogramas.");
            else SetBenchmarkIncomplete();
            DisposeBenchmark();
            RestoreGameplayAfterBenchmark(configurationUnchanged);
            if (Active) StartFrameCapture(trackedProcessId);
            if (Visible) Render();
        }

        private void RestoreGameplayAfterBenchmark(bool configurationUnchanged)
        {
            if (!benchmarkModeOverride.HasValue) return;
            benchmarkModeOverride = null;
            if (!resumePriorityBoost) RestoreGamePriority();
            if (!resumePowerBoost) RestoreGamePowerPlan();
            if (Active && configurationUnchanged)
            {
                if (resumePriorityBoost) ApplyGamePriority(trackedProcessId);
                if (resumePowerBoost) ApplyGamePowerPlan();
            }
        }

        private void DisposeBenchmark()
        {
            benchmarkConfiguration = null;
            if (benchmarkCapture == null) return;
            benchmarkCapture.Dispose();
            benchmarkCapture = null;
        }
    }
}
