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
        private async void Poll(bool allowPowerBoost = true)
        {
            if (IsDisposed || Disposing) return;
            timer.Enabled = profiles.Count > 0 || powerPlan.Original.HasValue;
            if (scanningGames) return;
            int revision = profileRevision;
            var expected = new Dictionary<string, string[]>(runtimePaths, StringComparer.OrdinalIgnoreCase);
            string[] ordered = profiles.OrderByDescending(p => Active && GameDetection.Matches(p, path)).ToArray();
            int pid = Active ? trackedProcessId : 0;
            string image = sessionExecutable;
            GameDetection.GameScan scan;
            scanningGames = true;
            try { scan = await Task.Run(() => GameDetection.ScanGames(discovery, ordered, expected, pid, image)); }
            catch (InvalidOperationException) { return; }
            catch (System.ComponentModel.Win32Exception) { return; }
            finally { scanningGames = false; }
            if (IsDisposed || Disposing || revision != profileRevision) return;
            foreach (var entry in expected) runtimePaths[entry.Key] = entry.Value;
            if (priorityBoost.Applied && (!Active || !WantsGamePriority))
                priorityBoost.Restore();
            bool recoveringPowerPlan = powerPlan.Pending;
            powerPlan.Reconcile(Active, WantsGamePowerPlan);
            if (frameCaptureStatus == null && !String.IsNullOrWhiteSpace(pendingFrameCaptureError)) frameCaptureStatus = pendingFrameCaptureError;
            int foundProcessId = scan.ProcessId;
            string foundProfile = scan.Profile;
            string foundExecutable = scan.Executable;
            bool inaccessibleMatch = scan.Inaccessible;
            bool differentLocation = scan.DifferentLocation;
            if (Active && (foundProcessId != trackedProcessId || !GameDetection.Matches(sessionExecutable, foundExecutable))) EndSession();
            if (foundProcessId != 0 && !Active)
            {
                RefreshSelector(foundProfile);
                sessionExecutable = foundExecutable;
                trackedProcessId = foundProcessId;
                lastName = catalog.ProfileDisplayName(path);
                peaks.Begin(runtime.Now);
                runtime.Restart();
                Active = true;
                priorityBoost.Status = null;
                if (!recoveringPowerPlan) powerPlan.Status = null;
                if (boostPowerPlan.Checked && allowPowerBoost && !recoveringPowerPlan) powerPlan.Apply(WantsGamePowerPlan);
                if (boostPriority.Checked) priorityBoost.Apply(foundProcessId, WantsGamePriority, sessionExecutable);
                StartFrameCapture(foundProcessId);
                Action<bool> changed = GameSessionChanged;
                if (changed != null) changed(true);
            }
            else if (foundProcessId == 0 && Active) EndSession();
            if (benchmarkCapture != null && !BenchmarkConfiguration.SameBenchmarkConfiguration(benchmarkConfiguration, ReadBenchmarkConfiguration()))
                FinishBenchmark(null);
            detectionWarning = !Active && inaccessibleMatch ? T("A matching game process is running but Windows did not expose its path", "Jocul pare pornit, dar Windows nu a permis citirea căii procesului", "Un processus de jeu correspondant est actif, mais Windows n'a pas exposé son chemin", "Hay un proceso de juego coincidente, pero Windows no expuso su ruta", "Un processo di gioco corrispondente è attivo, ma Windows non ne ha esposto il percorso", "Ein passender Spielprozess läuft, aber Windows hat seinen Pfad nicht bereitgestellt", "Um processo de jogo correspondente está ativo, mas o Windows não expôs o caminho") : null;
            if (!Active && detectionWarning == null && differentLocation)
                detectionWarning = T("A game with this name is running from a different location. Check the profile.",
                    "Un joc cu acest nume rulează din alt folder. Verifică profilul.",
                    "Un jeu de ce nom est lancé depuis un autre dossier. Vérifiez le profil.",
                    "Un juego con este nombre se ejecuta desde otra carpeta. Revisa el perfil.",
                    "Un gioco con questo nome è in esecuzione da un’altra cartella. Verifica il profilo.",
                    "Ein Spiel mit diesem Namen läuft aus einem anderen Ordner. Prüfe das Profil.",
                    "Um jogo com este nome está em execução a partir de outra pasta. Verifique o perfil.");
            timer.Enabled = profiles.Count > 0 || powerPlan.Original.HasValue;
            if (Visible) Render();
        }

        private void EndSession()
        {
            if (!Active) return;
            if (benchmarkCapture != null) SetBenchmarkIncomplete();
            DisposeBenchmark();
            benchmarkBoost.Cancel();
            // Only restoration outcomes should survive the session, never live boost messages.
            priorityBoost.Status = null;
            powerPlan.Status = null;
            powerPlan.Restore();
            priorityBoost.Restore();
            if (frameCapture != null) { frameCapture.Dispose(); frameCapture = null; }
            runtime.Stop();
            lastDuration = runtime.Elapsed;
            Active = false;
            trackedProcessId = 0;
            sessionExecutable = null;
            Action<bool> changed = GameSessionChanged;
            if (changed != null) changed(false);
        }
    }
}
