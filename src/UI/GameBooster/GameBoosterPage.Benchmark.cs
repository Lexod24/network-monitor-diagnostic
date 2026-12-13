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
            if (!runtime.CaptureSupported)
            {
                frameCaptureStatus = "x64 capture unavailable";
                return;
            }
            frameCapture = runtime.CreateCapture(false);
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
        private bool WantsGamePriority { get { return BenchmarkConfiguration.IsBoostRequested(benchmarkBoost.Mode, BenchmarkMode.Priority, boostPriority.Checked); } }
        private bool WantsGamePowerPlan { get { return BenchmarkConfiguration.IsBoostRequested(benchmarkBoost.Mode, BenchmarkMode.PowerPlan, boostPowerPlan.Checked); } }

        private BenchmarkConfiguration ReadBenchmarkConfiguration()
        {
            return BenchmarkConfiguration.Read(Active, benchmarkBoost.Mode, supply, processes,
                trackedProcessId, sessionExecutable, powerPlan, priorityBoost, WantsGamePowerPlan, WantsGamePriority);
        }

        private void BeginBenchmark(BenchmarkMode mode)
        {
            if (!Active || !runtime.CaptureSupported || benchmarkCapture != null) return;
            benchmarkBoost.Begin(mode, trackedProcessId, sessionExecutable);

            benchmarkConfiguration = ReadBenchmarkConfiguration();
            if (benchmarkConfiguration == null)
            {
                string detail = mode == BenchmarkMode.Priority ? priorityBoost.Status : mode == BenchmarkMode.PowerPlan ? powerPlan.Status : null;
                benchmarkFeedback = T("Could not verify the selected benchmark mode.", "Modul de măsurare selectat nu a putut fi verificat.", "Impossible de vérifier le mode de mesure sélectionné.", "No se pudo verificar el modo de medición seleccionado.", "Impossibile verificare la modalità di misurazione selezionata.", "Der gewählte Messmodus konnte nicht geprüft werden.", "Não foi possível verificar o modo de medição selecionado.");
                if (!String.IsNullOrEmpty(detail) &&
                    (mode == BenchmarkMode.Priority ? !priorityBoost.Applied : !powerPlan.Original.HasValue || powerPlan.Pending))
                    benchmarkFeedback += " " + detail;
                RestoreGameplayAfterBenchmark(true);
                Render();
                return;
            }
            if (frameCapture != null) { frameCapture.Dispose(); frameCapture = null; }
            benchmarkCapture = runtime.CreateCapture(true);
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
            bool configurationUnchanged = BenchmarkConfiguration.SameBenchmarkConfiguration(benchmarkConfiguration, ReadBenchmarkConfiguration());
            if (metrics != null && configurationUnchanged)
            {
                LoadBenchmarkRuns();
                benchmarkFeedback = history.Record(benchmarkConfiguration, metrics) ? null : T("Result kept for this session only.", "Rezultat păstrat doar pentru această sesiune.", "Résultat conservé pour cette session seulement.", "Resultado disponible solo en esta sesión.", "Risultato disponibile solo in questa sessione.", "Ergebnis nur für diese Sitzung verfügbar.", "Resultado disponível apenas nesta sessão.");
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
            benchmarkBoost.End(Active, configurationUnchanged, trackedProcessId, sessionExecutable,
                boostPriority.Checked, boostPowerPlan.Checked);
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
