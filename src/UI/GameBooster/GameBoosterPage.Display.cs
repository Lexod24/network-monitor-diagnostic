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
        private string T(params string[] values) { return values[(int)language]; }

        internal void Localize(AppLanguage value)
        {
            language = value;
            int previousMode = Math.Max(0, benchmarkModeSelector.SelectedIndex);
            benchmarkModeSelector.AccessibleName = T("Benchmark mode", "Mod de măsurare", "Mode de mesure", "Modo de medición", "Modalità di misurazione", "Messmodus", "Modo de medição");
            benchmarkModeSelector.Items.Clear();
            benchmarkModeSelector.Items.AddRange(new[] { BenchmarkLabel(BenchmarkMode.Reference), BenchmarkLabel(BenchmarkMode.Priority), BenchmarkLabel(BenchmarkMode.PowerPlan) });
            benchmarkModeSelector.SelectedIndex = previousMode;
            title.Text = T("Game Booster", "Amplificator jocuri", "Optimisation des jeux", "Optimizador de juegos", "Ottimizzazione giochi", "Spieleoptimierung", "Otimização de jogos");
            subtitle.Text = T("Open a saved game as usual. Game Booster starts automatically.", "Deschide un joc salvat ca de obicei. Game Booster pornește automat.", "Lancez un jeu enregistré comme d’habitude. L’optimisation démarre automatiquement.", "Abre un juego guardado como de costumbre. La optimización se activa automáticamente.", "Avvia un gioco salvato come al solito. L’ottimizzazione si attiva automaticamente.", "Starte ein gespeichertes Spiel wie gewohnt. Die Optimierung startet automatisch.", "Abra um jogo guardado como de costume. A otimização inicia automaticamente.");
            boostPriority.Text = T("Temporary game priority: Above normal", "Prioritate temporară joc: Peste normal", "Priorité temporaire du jeu : supérieure", "Prioridad temporal del juego: superior", "Priorità temporanea gioco: superiore", "Spielpriorität temporär: Über normal", "Prioridade temporária do jogo: acima do normal");
            boostPowerPlan.Text = T("High performance on AC power", "Performanță ridicată la priză", "Haute performance sur secteur", "Alto rendimiento conectado a la red", "Prestazioni elevate con alimentazione di rete", "Höchstleistung im Netzbetrieb", "Alto desempenho ligado à rede");
            boostPriorityTip.SetToolTip(boostPriority, T("Optional CPU scheduling preference. The original priority is restored when the game session ends. It does not guarantee higher FPS and may be denied by Windows or anti-cheat software.", "Preferință opțională de planificare CPU. Prioritatea inițială este restaurată la sfârșitul sesiunii. Nu garantează mai mult FPS și poate fi refuzată de Windows sau anti-cheat.", "Préférence facultative d'ordonnancement CPU. La priorité d'origine est restaurée à la fin de la session. Aucun gain FPS n'est garanti ; Windows ou l'anti-triche peuvent refuser.", "Preferencia opcional de planificación de CPU. Se restaura la prioridad original al terminar la sesión. No garantiza más FPS y Windows o el anti-trampas pueden denegarla.", "Preferenza facoltativa di pianificazione CPU. La priorità originale viene ripristinata al termine della sessione. Nessun aumento FPS garantito; Windows o l'anti-cheat possono negarla.", "Optionale CPU-Planungseinstellung. Die ursprüngliche Priorität wird nach der Spielsitzung wiederhergestellt. Kein FPS-Zuwachs garantiert; Windows oder Anti-Cheat können dies ablehnen.", "Preferência opcional de agendamento da CPU. A prioridade original é restaurada no fim da sessão. Não garante mais FPS e pode ser recusada pelo Windows ou anti-cheat."));
            boostPowerPlanTip.SetToolTip(boostPowerPlan, T("Optional: switches to Windows' built-in High performance plan only while a saved game is running, then restores your previous plan. May increase power use, heat, and fan noise; unavailable plans are left unchanged.", "Opțional: schimbă temporar la planul Windows Performanță ridicată cât timp rulează un joc salvat, apoi restaurează planul anterior. Poate crește consumul, temperatura și zgomotul ventilatoarelor; dacă planul lipsește, nu schimbă nimic.", "Optionnel : active le mode Haute performance de Windows pendant le jeu, puis restaure le mode précédent. Peut augmenter consommation, chaleur et bruit ; aucun changement si le mode n'est pas disponible.", "Opcional: usa Alto rendimiento de Windows mientras se ejecuta un juego guardado y luego restaura el plan anterior. Puede aumentar consumo, temperatura y ruido; si no está disponible, no cambia nada.", "Opzionale: usa il piano Prestazioni elevate di Windows solo durante il gioco, poi ripristina quello precedente. Può aumentare consumi, calore e rumore; se non disponibile, non cambia nulla.", "Optional: verwendet während des Spiels den Windows-Plan Höchstleistung und stellt danach den vorherigen Plan wieder her. Kann Stromverbrauch, Wärme und Lüftergeräusch erhöhen; ohne verfügbaren Plan keine Änderung.", "Opcional: ativa o plano Alto desempenho do Windows durante o jogo e restaura o anterior depois. Pode aumentar consumo, calor e ruído; se não estiver disponível, não altera nada."));
            note.Text = T("Game mode pauses this app's RAM optimizer. Optional priority and power-plan changes are temporary; Windows/game support varies, and FPS gains are not guaranteed.", "Modulul suspendă optimizarea RAM a aplicației. Prioritatea și planul de energie sunt opționale și temporare; compatibilitatea variază, iar creșterea FPS nu este garantată.", "Le module suspend l'optimiseur RAM de l'application. Priorité et mode d'alimentation sont facultatifs et temporaires ; compatibilité variable, sans gain FPS garanti.", "El módulo pausa el optimizador de RAM de la aplicación. Prioridad y plan de energía son opcionales y temporales; compatibilidad variable, sin FPS garantizados.", "Il modulo sospende l'ottimizzatore RAM dell'app. Priorità e piano energetico sono facoltativi e temporanei; compatibilità variabile, FPS non garantiti.", "Der Modus pausiert den RAM-Optimizer der App. Priorität und Energieplan sind optional und temporär; Unterstützung variiert, FPS-Zuwächse sind nicht garantiert.", "O modo pausa o otimizador de RAM da aplicação. Prioridade e plano de energia são opcionais e temporários; o suporte varia e não há garantia de mais FPS.");
            Render();
        }

        private static double? Peak(double? old, double? sample)
        {
            return sample.HasValue && (!old.HasValue || sample > old) ? sample : old;
        }

        internal void ObserveHardware(double? cpu, double? gpu, int? ram)
        {
            if (!Active) return;
            cpuPeak = Peak(cpuPeak, cpu);
            gpuPeak = Peak(gpuPeak, gpu);
            ramPeak = Peak(ramPeak, ram);
        }
        internal void ObserveNetwork(Sample sample)
        {
            if (!Active || sample.Timestamp < sessionStarted) return;
            gatewayPeak = Peak(gatewayPeak, sample.GatewayLatencyMs);
            internetPeak = Peak(internetPeak, sample.InternetLatencyMs);
        }
        private static string Metric(double? value, string unit) { return value.HasValue ? value.Value.ToString("0.#") + unit : "—"; }
        private string CaptureArchitectureText()
        {
            return T("Frame measurement requires Windows support for x64 applications.",
                "Măsurarea cadrelor necesită suport Windows pentru aplicații x64.",
                "La mesure des images nécessite la prise en charge des applications x64 par Windows.",
                "La medición de fotogramas requiere compatibilidad de Windows con aplicaciones x64.",
                "La misurazione dei fotogrammi richiede il supporto di Windows per le app x64.",
                "Die Frame-Messung benötigt Windows-Unterstützung für x64-Anwendungen.",
                "A medição de fotogramas requer suporte do Windows para aplicações x64.");
        }

        private string LocalizeFrameCaptureError(string error)
        {
            if (error == null) return "";
            if (error == "x64 capture unavailable") return CaptureArchitectureText();
            if (error.IndexOf("64 MiB", StringComparison.OrdinalIgnoreCase) >= 0)
                return T("Frame capture reached its 64 MiB limit; metrics cover captured data", "Captura a atins limita de 64 MiB; valorile acoperă datele capturate", "La capture a atteint 64 Mio ; les mesures couvrent les données capturées", "La captura alcanzó el límite de 64 MiB; las métricas cubren los datos capturados", "La cattura ha raggiunto il limite di 64 MiB; le metriche coprono i dati acquisiti", "Die Erfassung erreichte 64 MiB; die Messwerte beziehen sich auf die erfassten Daten", "A captura atingiu o limite de 64 MiB; as métricas abrangem os dados capturados");
            if (error.IndexOf("30 seconds", StringComparison.OrdinalIgnoreCase) >= 0)
                return T("No frame data arrived within 30 seconds; the game session continues without FPS metrics", "Nu au sosit cadre în 30 de secunde; sesiunea jocului continuă fără valori FPS", "Aucune image reçue en 30 secondes ; la session continue sans mesures FPS", "No llegaron fotogramas en 30 segundos; la sesión continúa sin métricas FPS", "Nessun fotogramma ricevuto in 30 secondi; la sessione continua senza metriche FPS", "30 Sekunden lang keine Frames; die Spielsitzung läuft ohne FPS-Messwerte weiter", "Não chegaram fotogramas em 30 segundos; a sessão continua sem métricas de FPS");
            if (error.IndexOf("exited before producing", StringComparison.OrdinalIgnoreCase) >= 0)
                return T("Windows or the game did not allow frame capture; the session continues without FPS metrics", "Windows sau jocul nu au permis captura cadrelor; sesiunea continuă fără valori FPS", "Windows ou le jeu a bloqué la capture ; la session continue sans mesures FPS", "Windows o el juego no permitieron capturar fotogramas; la sesión continúa sin métricas FPS", "Windows o il gioco non hanno consentito la cattura; la sessione continua senza metriche FPS", "Windows oder das Spiel haben die Frame-Erfassung verhindert; die Sitzung läuft ohne FPS-Messwerte weiter", "O Windows ou o jogo não permitiram a captura; a sessão continua sem métricas de FPS");
            return T("Frame capture is unavailable; the game session continues normally", "Captura cadrelor nu este disponibilă; sesiunea jocului continuă normal", "La capture d'images est indisponible ; la session continue normalement", "La captura de fotogramas no está disponible; la sesión continúa con normalidad", "La cattura dei fotogrammi non è disponibile; la sessione continua normalmente", "Die Frame-Erfassung ist nicht verfügbar; die Spielsitzung läuft normal weiter", "A captura de fotogramas não está disponível; a sessão continua normalmente");
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible && choose != null) Render();
        }
        private void Render()
        {
            choose.Text = T("Add game", "Adaugă joc", "Ajouter un jeu", "Añadir juego", "Aggiungi gioco", "Spiel hinzufügen", "Adicionar jogo");
            launch.Text = T("Launch game", "Pornește jocul", "Lancer le jeu", "Iniciar juego", "Avvia gioco", "Spiel starten", "Iniciar jogo");
            remove.Text = T("Remove profile", "Elimină profilul", "Supprimer le profil", "Eliminar perfil", "Rimuovi profilo", "Profil entfernen", "Remover perfil");
            profile.Text = profiles.Count == 0 ? T("Saved game profiles", "Profiluri de joc salvate", "Profils de jeu enregistrés", "Perfiles de juego guardados", "Profili di gioco salvati", "Gespeicherte Spielprofile", "Perfis de jogo guardados") :
                T("Saved game profiles", "Profiluri de joc salvate", "Profils de jeu enregistrés", "Perfiles de juego guardados", "Profili di gioco salvati", "Gespeicherte Spielprofile", "Perfis de jogo guardados") + " · " + profiles.Count;
            choose.Enabled = !Active;
            RenderBenchmark();
            gameSelector.Enabled = !Active;
            remove.Enabled = !Active && !String.IsNullOrEmpty(path);
            launch.Enabled = !Active && !String.IsNullOrEmpty(path);
            status.Text = Active ? T("Playing · the app pauses its RAM optimizer", "Joc activ · optimizarea RAM a aplicației este suspendată", "Jeu actif · l'optimiseur RAM de l'application est suspendu", "Juego activo · el optimizador de RAM de la aplicación está en pausa", "Gioco attivo · l'ottimizzatore RAM dell'app è in pausa", "Spiel aktiv · die RAM-Optimierung der App ist pausiert", "Jogo ativo · a otimização de RAM da aplicação está em pausa") :
                detectionWarning ?? (String.IsNullOrEmpty(path) ? T("Choose a game executable to create a profile", "Alege executabilul jocului pentru a crea un profil", "Choisissez l'exécutable du jeu pour créer un profil", "Elige el ejecutable del juego para crear un perfil", "Scegli l'eseguibile del gioco per creare un profilo", "Wähle die Spieldatei, um ein Profil anzulegen", "Escolha o executável do jogo para criar um perfil") : T("Waiting for game", "În așteptarea jocului", "En attente du jeu", "Esperando el juego", "In attesa del gioco", "Warte auf das Spiel", "A aguardar o jogo"));
            string boostState = String.Join(Environment.NewLine, new[] { priorityBoostStatus, powerPlanBoostStatus }.Where(delegate(string item) { return !String.IsNullOrWhiteSpace(item); }).ToArray());
            string gameLabel = lastName;
            if (Active && !Matches(path, sessionExecutable))
                gameLabel += "  ·  " + Path.GetFileName(Path.GetDirectoryName(sessionExecutable)) + "\\" + Path.GetFileName(sessionExecutable);
            report.Text = lastName == null ? boostState : (String.IsNullOrWhiteSpace(boostState) ? "" : boostState + Environment.NewLine) + gameLabel + "   ·   " + (Active ? duration.Elapsed : lastDuration).ToString(@"hh\:mm\:ss") +
                Environment.NewLine + T("System peaks while the game was running", "Maximele sistemului cât timp jocul a rulat", "Pics du système pendant le jeu", "Máximos del sistema durante el juego", "Picchi del sistema durante il gioco", "Systemspitzen während des Spiels", "Máximos do sistema enquanto o jogo esteve em execução") +
                Environment.NewLine + "CPU   " + Metric(cpuPeak, "%") + "      GPU   " + Metric(gpuPeak, "%") + "      RAM   " + Metric(ramPeak, "%") +
                Environment.NewLine + "Gateway   " + Metric(gatewayPeak, " ms") + "      Internet IPv4   " + Metric(internetPeak, " ms") +
                Environment.NewLine + T("Average present rate", "Rată medie de prezentare", "Fréquence moyenne de présentation", "Tasa media de presentación", "Frequenza media di presentazione", "Durchschnittliche Present-Rate", "Taxa média de apresentação") + "   " + Metric(averageFps, " FPS") +
                "      " + T("95th percentile frame time", "Timp cadru percentila 95", "Temps d'image au 95e centile", "Tiempo de fotograma percentil 95", "Tempo fotogramma percentile 95", "95. Perzentil Framezeit", "Tempo de fotograma percentil 95") + "   " + Metric(p95FrameTimeMs, " ms") +
                "      " + T("Frames captured", "Cadre capturate", "Images capturées", "Fotogramas capturados", "Fotogrammi acquisiti", "Erfasste Frames", "Fotogramas capturados") + "   " + capturedFrames.ToString("N0", System.Globalization.CultureInfo.InvariantCulture) +
                (frameCaptureStatus == null ? "" : Environment.NewLine + LocalizeFrameCaptureError(frameCaptureStatus));
        }
    }
}
