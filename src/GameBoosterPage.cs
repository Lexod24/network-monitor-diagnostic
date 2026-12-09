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
    internal sealed class GameBoosterPage : LiquidBackdropPanel
    {
        private const string Key = @"HKEY_CURRENT_USER\Software\NetworkSystemMonitor\GameBooster";
        private static readonly string PowerRecoveryValue = "PreviousPowerScheme." + Environment.MachineName;
        private static readonly Guid HighPerformanceScheme = new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c");
        private readonly Timer timer = new Timer { Interval = 3000 };
        private readonly GlassButton choose = new GlassButton();
        private readonly GlassButton launch = new GlassButton();
        private readonly GlassButton remove = new GlassButton();
        private readonly GlassButton benchmarkButton = new GlassButton { Name = "MeasureCurrentGame" };
        private readonly GlassButton comparisonToggle = new GlassButton { Name = "ShowGameComparison" };
        private readonly GlassButton comparisonBenchmark = new GlassButton { Name = "MeasureComparison", Visible = false };
        private readonly GlassButton resetBenchmark = new GlassButton { Visible = false };
        private readonly GlassComboBox gameSelector = new GlassComboBox();
        private readonly GlassComboBox benchmarkModeSelector = new GlassComboBox { Name = "BenchmarkMode", Visible = false };
        private readonly CheckBox boostPriority = new CheckBox();
        private readonly CheckBox boostPowerPlan = new CheckBox();
        private readonly ToolTip boostPriorityTip = new ToolTip();
        private readonly ToolTip boostPowerPlanTip = new ToolTip();
        private readonly Label title = new Label(), subtitle = new Label(), profile = new Label(), status = new Label(), report = new Label(), note = new Label();
        private readonly Label benchmarkTitle = new Label(), benchmarkHelp = new Label(), benchmarkSummary = new Label();
        private readonly Stopwatch duration = new Stopwatch();
        private readonly List<string> profiles = new List<string>();
        private readonly Dictionary<string, string> profileNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, string[]> runtimePaths = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        private string path, lastName, sessionExecutable;
        private int trackedProcessId;
        private bool updatingSelector;
        private bool scanningGames;
        private int profileRevision;
        private TimeSpan lastDuration;
        private DateTimeOffset sessionStarted;
        private double? cpuPeak, gpuPeak, ramPeak, gatewayPeak, internetPeak;
        private double? averageFps, p95FrameTimeMs;
        private long capturedFrames;
        private string frameCaptureStatus;
        private volatile string pendingFrameCaptureError;
        private string detectionWarning;
        private PresentMonCapture frameCapture;
        private PresentMonCapture benchmarkCapture;
        private BenchmarkConfiguration benchmarkConfiguration;
        private BenchmarkMode? benchmarkModeOverride;
        private bool resumePriorityBoost, resumePowerBoost, comparisonExpanded;
        private string benchmarkPath;
        private string benchmarkFeedback;
        private readonly List<GameBenchmarkRun> benchmarkRuns = new List<GameBenchmarkRun>();
        private SafeProcessHandle priorityBoostHandle;
        private ProcessPriorityClass originalPriority;
        private string priorityBoostStatus;
        private Guid? originalPowerScheme;
        private bool powerRestorePending;
        private string powerPlanBoostStatus;
        private AppLanguage language;
        internal bool Active { get; private set; }
        internal event Action<bool> GameSessionChanged;

        internal GameBoosterPage(bool enableSessionMonitoring)
        {
            Dock = DockStyle.Fill;
            AutoScroll = true;
            var content = new Panel { Name = "GameBoosterContent", Dock = DockStyle.Top, BackColor = LiquidGlassTheme.Window };
            title.Location = new Point(24, 20); title.Size = new Size(760, 40); title.ForeColor = LiquidGlassTheme.Text; title.Font = new Font("Segoe UI Semibold", 23F, FontStyle.Bold);
            subtitle.Location = new Point(26, 62); subtitle.Size = new Size(900, 28); subtitle.ForeColor = LiquidGlassTheme.SecondaryText; subtitle.Font = new Font("Segoe UI", 9.5F);
            content.Controls.Add(title); content.Controls.Add(subtitle);

            SoftSurfacePanel profileCard = new SoftSurfacePanel { Name = "GameBoosterProfiles", Location = new Point(20, 108), Size = new Size(900, 210), CornerRadius = 20, Padding = new Padding(16), BorderColor = Color.FromArgb(100, 117, 146, 184), FillTopColor = Color.FromArgb(255, 25, 38, 57), FillBottomColor = Color.FromArgb(255, 9, 15, 26), HighlightColor = Color.FromArgb(35, 122, 172, 255) };
            profile.Location = new Point(20, 14); profile.Size = new Size(600, 24); profile.AutoSize = false; profile.ForeColor = LiquidGlassTheme.Text; profile.Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold); profile.BackColor = Color.Transparent;
            gameSelector.Location = new Point(20, 46); gameSelector.Size = new Size(600, 38); gameSelector.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (GlassButton button in new[] { choose, launch, remove, benchmarkButton, comparisonToggle, comparisonBenchmark, resetBenchmark })
            {
                button.Size = new Size(160, 38); button.BackColor = LiquidGlassTheme.GlassInset; button.ForeColor = LiquidGlassTheme.Text; button.Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold); button.Cursor = Cursors.Hand;
            }
            benchmarkButton.BackColor = LiquidGlassTheme.Sapphire;
            benchmarkButton.ForeColor = Color.FromArgb(9, 15, 24);
            profileCard.Controls.Add(profile); profileCard.Controls.Add(gameSelector); profileCard.Controls.Add(choose); profileCard.Controls.Add(launch); profileCard.Controls.Add(remove);
            remove.Name = "RemoveGameProfile";
            boostPriority.Location = new Point(20, 143); boostPriority.Size = new Size(600, 24); boostPriority.AutoSize = false; boostPriority.Checked = ReadPriorityBoostSetting(); boostPriority.Font = new Font("Segoe UI", 8.5F); boostPriority.ForeColor = LiquidGlassTheme.Text; boostPriority.BackColor = Color.FromArgb(255, 25, 38, 57); boostPriority.Cursor = Cursors.Hand;
            profileCard.Controls.Add(boostPriority);
            boostPowerPlan.Location = new Point(20, 168); boostPowerPlan.Size = new Size(600, 24); boostPowerPlan.AutoSize = false; boostPowerPlan.Checked = ReadPowerPlanSetting(); boostPowerPlan.Font = new Font("Segoe UI", 8.5F); boostPowerPlan.ForeColor = LiquidGlassTheme.Text; boostPowerPlan.BackColor = Color.FromArgb(255, 25, 38, 57); boostPowerPlan.Cursor = Cursors.Hand;
            profileCard.Controls.Add(boostPowerPlan);
            boostPriorityTip.AutoPopDelay = 12000; boostPriorityTip.InitialDelay = 400; boostPriorityTip.ReshowDelay = 200;
            boostPriority.CheckedChanged += delegate
            {
                try { Registry.SetValue(Key, "TemporaryAboveNormalPriority", boostPriority.Checked ? 1 : 0, RegistryValueKind.DWord); }
                catch (Exception ex) { priorityBoostStatus = ex.Message; }
                if (Active)
                {
                    if (boostPriority.Checked) ApplyGamePriority(trackedProcessId);
                    else RestoreGamePriority();
                }
                if (Visible) Render();
            };
            boostPowerPlanTip.AutoPopDelay = 12000; boostPowerPlanTip.InitialDelay = 400; boostPowerPlanTip.ReshowDelay = 200;
            boostPowerPlan.CheckedChanged += delegate
            {
                try { Registry.SetValue(Key, "TemporaryHighPerformancePlan", boostPowerPlan.Checked ? 1 : 0, RegistryValueKind.DWord); }
                catch (Exception ex) { powerPlanBoostStatus = ex.Message; }
                if (Active)
                {
                    if (boostPowerPlan.Checked) ApplyGamePowerPlan();
                    else RestoreGamePowerPlan();
                }
                if (Visible) Render();
            };
            content.Controls.Add(profileCard);

            SoftSurfacePanel sessionCard = new SoftSurfacePanel { Name = "GameBoosterSession", Location = new Point(20, 338), Size = new Size(900, 280), CornerRadius = 20, Padding = new Padding(16), BorderColor = Color.FromArgb(100, 117, 146, 184), FillTopColor = Color.FromArgb(255, 25, 38, 57), FillBottomColor = Color.FromArgb(255, 9, 15, 26), HighlightColor = Color.FromArgb(35, 83, 220, 183) };
            status.Location = new Point(20, 22); status.Size = new Size(840, 40); status.AutoSize = false; status.ForeColor = LiquidGlassTheme.Text; status.Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold); status.BackColor = Color.Transparent;
            report.Location = new Point(20, 76); report.Size = new Size(840, 182); report.AutoSize = false; report.ForeColor = LiquidGlassTheme.SecondaryText; report.Font = new Font("Segoe UI", 9F); report.BackColor = Color.Transparent;
            sessionCard.Controls.Add(status); sessionCard.Controls.Add(report); content.Controls.Add(sessionCard);
            SoftSurfacePanel benchmarkCard = new SoftSurfacePanel
            {
                Name = "GameBoosterBenchmark", Location = new Point(20, 634), Size = new Size(900, 232), CornerRadius = 20,
                BorderColor = Color.FromArgb(100, 117, 146, 184), FillTopColor = Color.FromArgb(255, 25, 38, 57),
                FillBottomColor = Color.FromArgb(255, 9, 15, 26), HighlightColor = Color.FromArgb(35, 83, 220, 183)
            };
            benchmarkTitle.SetBounds(20, 14, 840, 28);
            benchmarkTitle.Font = new Font("Segoe UI Semibold", 13F);
            benchmarkTitle.ForeColor = LiquidGlassTheme.Text;
            benchmarkHelp.SetBounds(20, 47, 840, 56);
            benchmarkSummary.SetBounds(20, 153, 840, 68);
            foreach (Label label in new[] { benchmarkTitle, benchmarkHelp, benchmarkSummary })
            {
                label.BackColor = Color.Transparent;
                if (label != benchmarkTitle) label.ForeColor = LiquidGlassTheme.SecondaryText;
                benchmarkCard.Controls.Add(label);
            }
            benchmarkCard.Controls.AddRange(new Control[] { benchmarkButton, comparisonToggle, benchmarkModeSelector, comparisonBenchmark, resetBenchmark });
            content.Controls.Add(benchmarkCard);
            benchmarkButton.Click += delegate
            {
                if (benchmarkCapture != null) FinishBenchmark(null);
                else BeginBenchmark(BenchmarkMode.Current);
            };
            comparisonBenchmark.Click += delegate { BeginBenchmark((BenchmarkMode)Math.Max(0, benchmarkModeSelector.SelectedIndex)); };
            resetBenchmark.Click += delegate { ResetBenchmarkRuns(); };
            note.Location = new Point(26, 936); note.Size = new Size(888, 44); note.ForeColor = LiquidGlassTheme.MutedText; note.Font = new Font("Segoe UI", 8.5F); note.BackColor = Color.Transparent;
            content.Controls.Add(note);
            int layoutWidth = -1;
            Action fitContent = delegate
            {
                int width = content.ClientSize.Width;
                if (width == layoutWidth) return;
                layoutWidth = width;
                int cardWidth = Math.Max(0, width - 40);
                int innerWidth = Math.Max(0, cardWidth - 40);
                bool compact = innerWidth < 350;
                int extraHeight = compact ? 46 : 0;
                title.Width = subtitle.Width = note.Width = Math.Max(0, width - 52);
                profileCard.SetBounds(20, 108, cardWidth, 210 + extraHeight);
                sessionCard.SetBounds(20, 338 + extraHeight, cardWidth, 280);
                int summaryHeight = comparisonExpanded ? (compact ? 152 : 108) : 68;
                int summaryTop = comparisonExpanded ? 248 : 153;
                benchmarkCard.SetBounds(20, 634 + extraHeight, cardWidth, summaryTop + summaryHeight + 10);
                note.Top = benchmarkCard.Bottom + 16;

                gameSelector.Width = innerWidth; profile.Width = innerWidth; boostPriority.Width = innerWidth; boostPowerPlan.Width = innerWidth;
                boostPriority.Top = 143 + extraHeight;
                boostPowerPlan.Top = 168 + extraHeight;
                status.Width = report.Width = innerWidth;
                benchmarkTitle.Width = benchmarkHelp.Width = benchmarkSummary.Width = innerWidth;

                int gap = Math.Min(8, innerWidth / 3);
                int buttonWidth = Math.Max(0, (innerWidth - gap * (compact ? 1 : 2)) / (compact ? 2 : 3));
                choose.SetBounds(20, 98, buttonWidth, 38);
                launch.SetBounds(20 + buttonWidth + gap, 98, buttonWidth, 38);
                remove.SetBounds(compact ? 20 : 20 + (buttonWidth + gap) * 2, compact ? 144 : 98, buttonWidth, 38);
                int benchmarkWidth = Math.Min(176, Math.Max(0, (innerWidth - gap) / 2));
                int secondColumn = 20 + benchmarkWidth + gap;
                benchmarkButton.SetBounds(20, 106, benchmarkWidth, 38);
                comparisonToggle.SetBounds(secondColumn, 106, benchmarkWidth, 38);
                benchmarkModeSelector.SetBounds(20, 156, Math.Min(380, innerWidth), 36);
                comparisonBenchmark.SetBounds(20, 200, benchmarkWidth, 38);
                resetBenchmark.SetBounds(secondColumn, 200, benchmarkWidth, 38);
                benchmarkSummary.SetBounds(20, summaryTop, innerWidth, summaryHeight);
                content.Height = note.Bottom + 16;
            };
            comparisonToggle.Click += delegate
            {
                comparisonExpanded = !comparisonExpanded;
                benchmarkModeSelector.Visible = comparisonBenchmark.Visible = resetBenchmark.Visible = comparisonExpanded;
                layoutWidth = -1;
                fitContent();
                RenderBenchmark();
            };
            content.ClientSizeChanged += delegate { fitContent(); };
            Controls.Add(content);
            fitContent();
            gameSelector.DropDownStyle = ComboBoxStyle.DropDownList;
            choose.Click += delegate
            {
                using (var dialog = new GameDiscoveryDialog(language))
                    if (dialog.ShowDialog(FindForm()) == DialogResult.OK)
                        AddProfile(dialog.SelectedExecutable, dialog.SelectedName);
            };
            launch.Click += delegate
            {
                if (String.IsNullOrWhiteSpace(path) || !File.Exists(path)) { status.Text = T("Select an installed game executable first", "Alege mai întâi executabilul unui joc instalat", "Sélectionnez d'abord l'exécutable d'un jeu installé", "Selecciona primero el ejecutable de un juego instalado", "Seleziona prima l'eseguibile di un gioco installato", "Wähle zuerst die ausführbare Datei eines installierten Spiels", "Selecione primeiro o executável de um jogo instalado"); return; }
                try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) }); }
                catch (Exception ex) { status.Text = ex.Message; }
            };
            remove.Click += delegate { RemoveSelectedProfile(); };
            gameSelector.SelectedIndexChanged += delegate
            {
                if (updatingSelector || Active) return;
                var selected = gameSelector.SelectedItem as ProfileItem;
                path = selected == null ? null : selected.Path;
                if (Visible) Render();
            };
            try
            {
                string[] saved = Registry.GetValue(Key, "Executables", null) as string[];
                profiles.AddRange(NormalizeProfiles(saved));
                string[] names = Registry.GetValue(Key, "ProfileDisplayNames", null) as string[];
                foreach (string entry in names ?? new string[0])
                {
                    int separator = entry.IndexOf('\t');
                    if (separator <= 0 || separator == entry.Length - 1) continue;
                    string savedPath = entry.Substring(0, separator);
                    if (profiles.Exists(value => Matches(value, savedPath)))
                        profileNames[savedPath] = entry.Substring(separator + 1);
                }
                if (profiles.Count == 0)
                {
                    string legacy = Registry.GetValue(Key, "Executable", "") as string;
                    profiles.AddRange(NormalizeProfiles(new[] { legacy }));
                    if (profiles.Count > 0 && enableSessionMonitoring) SaveProfiles();
                }
            }
            catch (Exception ex) { if (!IsRegistryError(ex)) throw; }
            RefreshSelector(profiles.Count > 0 ? profiles[0] : null);
            timer.Tick += delegate { Poll(); };
            if (enableSessionMonitoring)
            {
                originalPowerScheme = ReadPowerRecovery();
                powerRestorePending = originalPowerScheme.HasValue;
                Poll(!powerRestorePending);
            }
        }

        private string T(params string[] values) { return values[(int)language]; }
        private static bool ReadPriorityBoostSetting()
        {
            return ReadBoostSetting("TemporaryAboveNormalPriority");
        }
        private static bool ReadPowerPlanSetting()
        {
            return ReadBoostSetting("TemporaryHighPerformancePlan");
        }

        private static bool ReadBoostSetting(string name)
        {
            try { return ResolveBoostSetting(Registry.GetValue(Key, name, null)); }
            catch (Exception ex) { if (!IsRegistryError(ex)) throw; return false; }
        }

        internal static bool ResolveBoostSetting(object saved)
        {
            if (saved == null) return true;
            int value;
            return Int32.TryParse(Convert.ToString(saved, CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value) && value == 1;
        }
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
        internal static List<string> NormalizeProfiles(IEnumerable<string> values)
        {
            var result = new List<string>();
            if (values == null) return result;
            foreach (string value in values)
            {
                if (String.IsNullOrWhiteSpace(value) || value.IndexOfAny(Path.GetInvalidPathChars()) >= 0 ||
                    !String.Equals(Path.GetExtension(value), ".exe", StringComparison.OrdinalIgnoreCase)) continue;
                if (!result.Exists(delegate(string existing) { return String.Equals(existing, value, StringComparison.OrdinalIgnoreCase); })) result.Add(value);
            }
            return result;
        }

        private void SaveProfiles()
        {
            Registry.SetValue(Key, "Executables", profiles.ToArray(), RegistryValueKind.MultiString);
            try
            {
                Registry.SetValue(Key, "Executable", "", RegistryValueKind.String);
                Registry.SetValue(Key, "ProfileDisplayNames", profiles.Where(profileNames.ContainsKey)
                    .Select(value => value + "\t" + profileNames[value]).ToArray(), RegistryValueKind.MultiString);
            }
            catch (Exception ex) { if (!IsRegistryError(ex)) throw; }
        }

        private sealed class ProfileItem
        {
            internal string Path;
            internal string Name;
            public override string ToString() { return Name; }
        }

        private string ProfileDisplayName(string executable)
        {
            string name;
            return profileNames.TryGetValue(executable, out name) ? name : Path.GetFileNameWithoutExtension(executable);
        }

        private void RefreshSelector(string selectedPath)
        {
            updatingSelector = true;
            try
            {
                gameSelector.Items.Clear();
                var nameCounts = profiles.GroupBy(ProfileDisplayName, StringComparer.CurrentCultureIgnoreCase)
                    .ToDictionary(group => group.Key, group => group.Count(), StringComparer.CurrentCultureIgnoreCase);
                foreach (string savedPath in profiles)
                {
                    string name = ProfileDisplayName(savedPath);
                    if (nameCounts[name] > 1)
                        name += "  ·  " + savedPath;
                    gameSelector.Items.Add(new ProfileItem { Path = savedPath, Name = name });
                }
                int selected = profiles.FindIndex(delegate(string item) { return Matches(item, selectedPath); });
                gameSelector.SelectedIndex = selected;
                path = selected >= 0 ? profiles[selected] : null;
            }
            finally { updatingSelector = false; }
        }

        private void AddProfile(string value, string displayName)
        {
            if (Active || String.IsNullOrWhiteSpace(value) || !File.Exists(value) ||
                !String.Equals(Path.GetExtension(value), ".exe", StringComparison.OrdinalIgnoreCase)) return;
            bool added = !profiles.Exists(existing => Matches(existing, value));
            string previousName;
            profileNames.TryGetValue(value, out previousName);
            if (added) profiles.Add(value);
            if (!String.IsNullOrWhiteSpace(displayName))
                profileNames[value] = displayName.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            try { SaveProfiles(); }
            catch (Exception ex)
            {
                if (added) profiles.Remove(value);
                if (previousName == null) profileNames.Remove(value);
                else profileNames[value] = previousName;
                status.Text = ex.Message;
                return;
            }
            RefreshSelector(value);
            profileRevision++;
            runtimePaths.Remove(value);
            if (Visible) Render();
            Poll();
        }

        private void RemoveSelectedProfile()
        {
            if (Active || String.IsNullOrWhiteSpace(path)) return;
            int index = profiles.FindIndex(existing => Matches(existing, path));
            if (index < 0) return;
            string removed = profiles[index];
            profiles.RemoveAt(index);
            try { SaveProfiles(); }
            catch (Exception ex) { profiles.Insert(index, removed); status.Text = ex.Message; return; }
            profileNames.Remove(removed);
            profileRevision++;
            runtimePaths.Remove(removed);
            RefreshSelector(profiles.Count > 0 ? profiles[0] : null);
            if (Visible) Render();
            timer.Enabled = profiles.Count > 0 || originalPowerScheme.HasValue;
        }

        internal static bool Matches(string configured, string running)
        {
            return !String.IsNullOrEmpty(configured) && String.Equals(configured, running, StringComparison.OrdinalIgnoreCase);
        }

        internal sealed class GameScan
        {
            internal string Profile, Executable;
            internal int ProcessId;
            internal bool Inaccessible, DifferentLocation;
        }

        internal static GameScan ScanGames(string[] orderedProfiles, Dictionary<string, string[]> expectedPaths, int activePid, string activePath)
        {
            GameScan result = new GameScan();
            if (orderedProfiles.Length == 0) return result;
            if (activePid > 0 && Matches(activePath, ProcessPath.Read(activePid)) &&
                expectedPaths.ContainsKey(orderedProfiles[0]) && Matches(expectedPaths[orderedProfiles[0]][0], activePath))
                return new GameScan { Profile = orderedProfiles[0], Executable = activePath, ProcessId = activePid };

            var names = new HashSet<string>(orderedProfiles.Select(Path.GetFileNameWithoutExtension), StringComparer.OrdinalIgnoreCase);
            var running = new Dictionary<string, List<KeyValuePair<int, string>>>(StringComparer.OrdinalIgnoreCase);
            Process[] processes = Process.GetProcesses();
            try
            {
                foreach (Process process in processes)
                {
                    try
                    {
                        string name = process.ProcessName;
                        if (!names.Contains(name)) continue;
                        string image = ProcessPath.Read(process.Id);
                        if (image == null) { result.Inaccessible = true; continue; }
                        List<KeyValuePair<int, string>> matches;
                        if (!running.TryGetValue(name, out matches)) running[name] = matches = new List<KeyValuePair<int, string>>();
                        matches.Add(new KeyValuePair<int, string>(process.Id, image));
                    }
                    catch (InvalidOperationException) { }
                    catch (System.ComponentModel.Win32Exception) { }
                }
            }
            finally { foreach (Process process in processes) process.Dispose(); }

            foreach (string profile in orderedProfiles)
            {
                List<KeyValuePair<int, string>> candidates;
                if (!running.TryGetValue(Path.GetFileNameWithoutExtension(profile), out candidates)) continue;
                string[] paths;
                if (!expectedPaths.TryGetValue(profile, out paths))
                    expectedPaths[profile] = paths = InstalledGameCatalog.ProfileExecutablePaths(profile);
                foreach (string expected in paths)
                    foreach (var candidate in candidates)
                        if (Matches(expected, candidate.Value))
                            return new GameScan { Profile = profile, Executable = candidate.Value, ProcessId = candidate.Key };
                result.DifferentLocation = true;
            }
            return result;
        }

        internal static class ProcessPath
        {
            private const uint QueryLimitedInformation = 0x1000;
            private const uint SetInformation = 0x0200;
            private const uint Synchronize = 0x00100000;
            [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, int processId);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, StringBuilder path, ref int size);
            [DllImport("kernel32.dll", SetLastError = true)] internal static extern ProcessPriorityClass GetPriorityClass(SafeProcessHandle process);
            [DllImport("kernel32.dll", SetLastError = true)] internal static extern bool SetPriorityClass(SafeProcessHandle process, ProcessPriorityClass priority);
            [DllImport("kernel32.dll", SetLastError = true)] private static extern uint WaitForSingleObject(SafeProcessHandle process, uint milliseconds);

            internal static SafeProcessHandle OpenForPriority(int processId)
            {
                return OpenProcess(QueryLimitedInformation | SetInformation | Synchronize, false, processId);
            }

            internal static ProcessPriorityClass ReadPriority(int processId, string expectedPath)
            {
                using (SafeProcessHandle process = OpenProcess(QueryLimitedInformation, false, processId))
                    return Matches(expectedPath, Read(process)) ? GetPriorityClass(process) : 0;
            }

            internal static bool HasExited(SafeProcessHandle handle)
            {
                return WaitForSingleObject(handle, 0) == 0;
            }

            internal static string Read(int processId)
            {
                using (SafeProcessHandle handle = OpenProcess(QueryLimitedInformation, false, processId))
                    return Read(handle);
            }

            internal static string Read(SafeProcessHandle handle)
            {
                if (handle.IsInvalid) return null;
                var buffer = new StringBuilder(32768);
                int size = buffer.Capacity;
                return QueryFullProcessImageName(handle, 0, buffer, ref size) ? buffer.ToString() : null;
            }
        }

        private async void Poll(bool allowPowerBoost = true)
        {
            if (IsDisposed || Disposing) return;
            timer.Enabled = profiles.Count > 0 || originalPowerScheme.HasValue;
            if (scanningGames) return;
            int revision = profileRevision;
            var expected = new Dictionary<string, string[]>(runtimePaths, StringComparer.OrdinalIgnoreCase);
            string[] ordered = profiles.OrderByDescending(p => Active && Matches(p, path)).ToArray();
            int pid = Active ? trackedProcessId : 0;
            string image = sessionExecutable;
            GameScan scan;
            scanningGames = true;
            try { scan = await Task.Run(() => ScanGames(ordered, expected, pid, image)); }
            catch (InvalidOperationException) { return; }
            catch (System.ComponentModel.Win32Exception) { return; }
            finally { scanningGames = false; }
            if (IsDisposed || Disposing || revision != profileRevision) return;
            foreach (var entry in expected) runtimePaths[entry.Key] = entry.Value;
            if (priorityBoostHandle != null && (!Active || !WantsGamePriority))
                RestoreGamePriority();
            bool recoveringPowerPlan = powerRestorePending;
            if (originalPowerScheme.HasValue)
            {
                if (!Active || !WantsGamePowerPlan || powerRestorePending || !HasExternalPower())
                    RestoreGamePowerPlan();
                else
                {
                    Guid? activeScheme = ReadActivePowerScheme();
                    if (activeScheme.HasValue && !ShouldRestorePowerPlan(activeScheme.Value, HighPerformanceScheme))
                        RestoreGamePowerPlan();
                }
            }
            if (frameCaptureStatus == null && !String.IsNullOrWhiteSpace(pendingFrameCaptureError)) frameCaptureStatus = pendingFrameCaptureError;
            int foundProcessId = scan.ProcessId;
            string foundProfile = scan.Profile;
            string foundExecutable = scan.Executable;
            bool inaccessibleMatch = scan.Inaccessible;
            bool differentLocation = scan.DifferentLocation;
            if (Active && (foundProcessId != trackedProcessId || !Matches(sessionExecutable, foundExecutable))) EndSession();
            if (foundProcessId != 0 && !Active)
            {
                RefreshSelector(foundProfile);
                sessionExecutable = foundExecutable;
                trackedProcessId = foundProcessId;
                lastName = ProfileDisplayName(path);
                cpuPeak = gpuPeak = ramPeak = gatewayPeak = internetPeak = null;
                sessionStarted = DateTimeOffset.Now;
                duration.Restart();
                Active = true;
                priorityBoostStatus = null;
                if (!recoveringPowerPlan) powerPlanBoostStatus = null;
                if (boostPowerPlan.Checked && allowPowerBoost && !recoveringPowerPlan) ApplyGamePowerPlan();
                if (boostPriority.Checked) ApplyGamePriority(foundProcessId);
                StartFrameCapture(foundProcessId);
                Action<bool> changed = GameSessionChanged;
                if (changed != null) changed(true);
            }
            else if (foundProcessId == 0 && Active) EndSession();
            if (benchmarkCapture != null && !SameBenchmarkConfiguration(benchmarkConfiguration, ReadBenchmarkConfiguration()))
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
            timer.Enabled = profiles.Count > 0 || originalPowerScheme.HasValue;
            if (Visible) Render();
        }

        private void EndSession()
        {
            if (!Active) return;
            if (benchmarkCapture != null) SetBenchmarkIncomplete();
            DisposeBenchmark();
            benchmarkModeOverride = null;
            RestoreGamePowerPlan();
            RestoreGamePriority();
            if (frameCapture != null) { frameCapture.Dispose(); frameCapture = null; }
            duration.Stop();
            lastDuration = duration.Elapsed;
            Active = false;
            trackedProcessId = 0;
            sessionExecutable = null;
            Action<bool> changed = GameSessionChanged;
            if (changed != null) changed(false);
        }

        [DllImport("powrprof.dll")]
        private static extern uint PowerGetActiveScheme(IntPtr userRootPowerKey, out IntPtr activePolicyGuid);
        [DllImport("powrprof.dll")]
        private static extern uint PowerSetActiveScheme(IntPtr userRootPowerKey, ref Guid activePolicyGuid);
        [DllImport("kernel32.dll")]
        private static extern IntPtr LocalFree(IntPtr memory);

        private static bool HasExternalPower()
        {
            return SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Online;
        }

        private static Guid? ReadActivePowerScheme()
        {
            IntPtr pointer = IntPtr.Zero;
            try
            {
                if (PowerGetActiveScheme(IntPtr.Zero, out pointer) != 0 || pointer == IntPtr.Zero) return null;
                return (Guid)Marshal.PtrToStructure(pointer, typeof(Guid));
            }
            finally { if (pointer != IntPtr.Zero) LocalFree(pointer); }
        }

        private static Guid? ReadPowerRecovery()
        {
            try
            {
                string saved = Registry.GetValue(Key, PowerRecoveryValue, null) as string;
                return ParsePowerRecovery(saved);
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            return null;
        }

        internal static Guid? ParsePowerRecovery(string saved)
        {
            Guid original;
            if (Guid.TryParseExact(saved, "D", out original) && original != Guid.Empty && original != HighPerformanceScheme)
                return original;
            return null;
        }

        private void FinishPowerRecovery()
        {
            originalPowerScheme = null;
            powerRestorePending = false;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor\GameBooster", true))
                    if (key != null) key.DeleteValue(PowerRecoveryValue, false);
            }
            catch (System.Security.SecurityException) { }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
        }

        private void ApplyGamePowerPlan()
        {
            if (!WantsGamePowerPlan || originalPowerScheme.HasValue) return;
            if (!HasExternalPower())
            {
                powerPlanBoostStatus = T("High performance requires AC power", "Planul Performanță ridicată necesită alimentare la priză", "Le mode Haute performance nécessite une alimentation secteur", "Alto rendimiento requiere alimentación de red", "Prestazioni elevate richiede l'alimentazione di rete", "Höchstleistung erfordert Netzbetrieb", "Alto desempenho requer alimentação da rede");
                return;
            }
            try
            {
                Guid? current = ReadActivePowerScheme();
                if (!current.HasValue)
                {
                    powerPlanBoostStatus = T("Windows could not read the active power plan", "Windows nu a putut citi planul de energie activ", "Windows n'a pas pu lire le mode d'alimentation actif", "Windows no pudo leer el plan de energía activo", "Impossibile leggere il piano energetico attivo", "Aktiver Windows-Energieplan konnte nicht gelesen werden", "O Windows não conseguiu ler o plano de energia ativo");
                    return;
                }
                if (current == HighPerformanceScheme)
                {
                    powerPlanBoostStatus = T("High performance power plan is already active", "Planul Performanță ridicată este deja activ", "Le mode Haute performance est déjà actif", "El plan Alto rendimiento ya está activo", "Il piano Prestazioni elevate è già attivo", "Der Energieplan Höchstleistung ist bereits aktiv", "O plano Alto desempenho já está ativo");
                    return;
                }
                Guid target = HighPerformanceScheme;
                // Save the previous plan before the system-wide write so a restart can recover it.
                Registry.SetValue(Key, PowerRecoveryValue, current.Value.ToString("D"), RegistryValueKind.String);
                originalPowerScheme = current;
                uint setResult = PowerSetActiveScheme(IntPtr.Zero, ref target);
                if (setResult != 0)
                {
                    FinishPowerRecovery();
                    powerPlanBoostStatus = T("High performance plan is unavailable; your power plan was not changed", "Planul Performanță ridicată nu este disponibil; planul de energie nu a fost schimbat", "Mode Haute performance indisponible ; aucun changement effectué", "El plan Alto rendimiento no está disponible; no se cambió el plan", "Piano Prestazioni elevate non disponibile; nessuna modifica applicata", "Energieplan Höchstleistung nicht verfügbar; keine Änderung vorgenommen", "Plano Alto desempenho indisponível; o plano não foi alterado");
                    return;
                }
                powerPlanBoostStatus = T("High performance power plan active for this game session", "Planul Performanță ridicată este activ pentru această sesiune", "Mode Haute performance actif pour cette session", "Plan Alto rendimiento activo durante esta sesión", "Piano Prestazioni elevate attivo per questa sessione", "Energieplan Höchstleistung für diese Sitzung aktiv", "Plano Alto desempenho ativo nesta sessão");
            }
            catch (Exception)
            {
                powerRestorePending = originalPowerScheme.HasValue;
                powerPlanBoostStatus = T("Windows did not allow a temporary power plan change", "Windows nu a permis schimbarea temporară a planului de energie", "Windows n'a pas autorisé le changement temporaire du mode d'alimentation", "Windows no permitió cambiar temporalmente el plan de energía", "Windows non ha consentito la modifica temporanea del piano energetico", "Windows hat die temporäre Änderung des Energieplans nicht zugelassen", "O Windows não permitiu a alteração temporária do plano de energia");
            }
        }

        private void RestoreGamePowerPlan()
        {
            if (!originalPowerScheme.HasValue) return;
            powerRestorePending = true;
            Guid restore = originalPowerScheme.Value;
            try
            {
                Guid? active = ReadActivePowerScheme();
                if (!active.HasValue)
                {
                    powerPlanBoostStatus = T("Windows could not read the active plan to restore it; retrying", "Windows nu a putut citi planul activ pentru restaurare; reîncearcă", "Impossible de lire le mode actif pour le restaurer ; nouvelle tentative", "No se pudo leer el plan activo para restaurarlo; se volverá a intentar", "Impossibile leggere il piano attivo da ripristinare; nuovo tentativo", "Aktiver Plan zum Wiederherstellen nicht lesbar; erneuter Versuch", "Não foi possível ler o plano ativo para restaurar; nova tentativa");
                    return;
                }
                if (!ShouldRestorePowerPlan(active.Value, HighPerformanceScheme))
                {
                    FinishPowerRecovery();
                    powerPlanBoostStatus = T("Your power plan changed during the game; it was left unchanged", "Planul de energie a fost schimbat în timpul jocului; a rămas neschimbat", "Le mode d'alimentation a changé pendant le jeu ; il reste inchangé", "El plan de energía cambió durante el juego; se dejó como está", "Il piano energetico è cambiato durante il gioco; è stato lasciato invariato", "Der Energieplan wurde während des Spiels geändert und bleibt unverändert", "O plano de energia mudou durante o jogo e foi mantido");
                    return;
                }
                uint setResult = PowerSetActiveScheme(IntPtr.Zero, ref restore);
                if (setResult == 0)
                {
                    FinishPowerRecovery();
                    powerPlanBoostStatus = T("Previous Windows power plan restored", "Planul de energie Windows anterior a fost restaurat", "Mode d'alimentation Windows précédent restauré", "Plan de energía de Windows anterior restaurado", "Piano energetico Windows precedente ripristinato", "Vorheriger Windows-Energieplan wiederhergestellt", "Plano de energia anterior do Windows restaurado");
                }
                else powerPlanBoostStatus = T("Could not restore the previous Windows power plan; retrying", "Nu s-a putut restaura planul de energie anterior; reîncearcă", "Impossible de restaurer le mode précédent ; nouvelle tentative", "No se pudo restaurar el plan anterior; se volverá a intentar", "Impossibile ripristinare il piano precedente; nuovo tentativo", "Vorheriger Energieplan nicht wiederhergestellt; erneuter Versuch", "Não foi possível restaurar o plano anterior; nova tentativa");
            }
            catch (Exception)
            {
                powerPlanBoostStatus = T("Could not restore the previous Windows power plan; retrying", "Nu s-a putut restaura planul de energie anterior; reîncearcă", "Impossible de restaurer le mode précédent ; nouvelle tentative", "No se pudo restaurar el plan anterior; se volverá a intentar", "Impossibile ripristinare il piano precedente; nuovo tentativo", "Vorheriger Energieplan nicht wiederhergestellt; erneuter Versuch", "Não foi possível restaurar o plano anterior; nova tentativa");
            }
        }

        internal static bool CanPromotePriority(ProcessPriorityClass priority)
        {
            return priority == ProcessPriorityClass.Normal || priority == ProcessPriorityClass.BelowNormal;
        }

        private void ApplyGamePriority(int processId)
        {
            if (processId <= 0 || !WantsGamePriority || priorityBoostHandle != null) return;
            SafeProcessHandle game = null;
            try
            {
                game = ProcessPath.OpenForPriority(processId);
                if (game.IsInvalid) throw new System.ComponentModel.Win32Exception();
                if (!Matches(sessionExecutable, ProcessPath.Read(game)))
                {
                    priorityBoostStatus = T("Game executable could not be verified", "Executabilul jocului nu a putut fi verificat", "Impossible de vérifier l’exécutable du jeu", "No se pudo verificar el ejecutable del juego", "Impossibile verificare l’eseguibile del gioco", "Spieldatei konnte nicht überprüft werden", "Não foi possível verificar o executável do jogo");
                    return;
                }
                ProcessPriorityClass current = ProcessPath.GetPriorityClass(game);
                if (current == 0) throw new System.ComponentModel.Win32Exception();
                if (!CanPromotePriority(current))
                {
                    priorityBoostStatus = T("The game's current priority was kept", "Prioritatea curentă a jocului a fost păstrată", "La priorité actuelle du jeu a été conservée", "Se mantuvo la prioridad actual del juego", "La priorità attuale del gioco è stata mantenuta", "Die aktuelle Spielpriorität wurde beibehalten", "A prioridade atual do jogo foi mantida");
                    return;
                }
                if (!ProcessPath.SetPriorityClass(game, ProcessPriorityClass.AboveNormal))
                    throw new System.ComponentModel.Win32Exception();
                originalPriority = current;
                priorityBoostHandle = game;
                game = null;
                priorityBoostStatus = T("Temporary Above normal priority is active", "Prioritatea temporară Peste normal este activă", "La priorité temporaire supérieure à la normale est active", "La prioridad temporal superior a lo normal está activa", "La priorità temporanea superiore al normale è attiva", "Temporäre Priorität Über normal ist aktiv", "A prioridade temporária Acima do normal está ativa");
            }
            catch (Exception)
            {
                priorityBoostStatus = T("Windows or the game denied the temporary priority change", "Windows sau jocul au refuzat schimbarea temporară a priorității", "Windows ou le jeu a refusé le changement temporaire de priorité", "Windows o el juego rechazaron el cambio temporal de prioridad", "Windows o il gioco hanno negato la modifica temporanea della priorità", "Windows oder das Spiel haben die temporäre Prioritätsänderung abgelehnt", "O Windows ou o jogo recusou a alteração temporária da prioridade");
            }
            finally { if (game != null) game.Dispose(); }
        }

        private void RestoreGamePriority()
        {
            SafeProcessHandle game = priorityBoostHandle;
            if (game == null) return;
            try
            {
                if (ProcessPath.HasExited(game))
                {
                    ClearPriorityRestoreState();
                    return;
                }
                ProcessPriorityClass current = ProcessPath.GetPriorityClass(game);
                if (current == 0) throw new System.ComponentModel.Win32Exception();
                if (current == ProcessPriorityClass.AboveNormal &&
                    !ProcessPath.SetPriorityClass(game, originalPriority))
                    throw new System.ComponentModel.Win32Exception();
                priorityBoostStatus = null;
                ClearPriorityRestoreState();
            }
            catch (Exception)
            {
                priorityBoostStatus = T("Could not restore the game's original priority; retrying", "Nu s-a putut restaura prioritatea inițială a jocului; reîncearcă", "Impossible de restaurer la priorité d'origine ; nouvelle tentative", "No se pudo restaurar la prioridad original; se volverá a intentar", "Impossibile ripristinare la priorità originale; nuovo tentativo", "Ursprüngliche Spielpriorität nicht wiederhergestellt; erneuter Versuch", "Não foi possível restaurar a prioridade original; nova tentativa");
            }
        }

        private void ClearPriorityRestoreState()
        {
            if (priorityBoostHandle != null) priorityBoostHandle.Dispose();
            priorityBoostHandle = null;
        }

        internal static bool ShouldRestorePowerPlan(Guid activeScheme, Guid temporaryScheme)
        {
            return activeScheme == temporaryScheme;
        }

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
        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                RestoreGamePowerPlan();
                RestoreGamePriority();
                ClearPriorityRestoreState();
                timer.Stop();
                timer.Dispose();
                boostPriorityTip.Dispose();
                boostPowerPlanTip.Dispose();
                DisposeBenchmark();
                if (frameCapture != null) { frameCapture.Dispose(); frameCapture = null; }
            }
            base.Dispose(disposing);
        }
    }

    internal enum BenchmarkMode { Reference, Priority, PowerPlan, Current }
    internal enum BenchmarkOutcome { NeedMoreRuns, NoClearChange, Better, Worse, Mixed }

    internal sealed class GameBenchmarkRun
    {
        internal BenchmarkMode Mode;
        internal string Context;
        internal double Fps;
        internal double P99;

        internal string Serialize()
        {
            return (int)Mode + "|" + Context + "|" + Fps.ToString("R", CultureInfo.InvariantCulture) + "|" +
                P99.ToString("R", CultureInfo.InvariantCulture);
        }

        internal static GameBenchmarkRun Parse(string value)
        {
            string[] parts = value.Split('|');
            int mode;
            double fps, p99;
            if (parts.Length != 4 || parts[1].Length > 70 || parts[1].Length == 0 ||
                !Int32.TryParse(parts[0], out mode) || mode < 0 || mode > (int)BenchmarkMode.Current ||
                !Double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out fps) ||
                !Double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out p99) ||
                !(fps > 0 && fps <= 10000 && p99 > 0 && p99 <= 60000))
                return null;
            return new GameBenchmarkRun { Mode = (BenchmarkMode)mode, Context = parts[1], Fps = fps, P99 = p99 };
        }

        internal static double Median(IEnumerable<double> values)
        {
            double[] ordered = values.OrderBy(value => value).ToArray();
            int middle = ordered.Length / 2;
            return ordered.Length % 2 == 0 ? (ordered[middle - 1] + ordered[middle]) / 2 : ordered[middle];
        }

        internal static BenchmarkOutcome Compare(GameBenchmarkRun[] reference, GameBenchmarkRun[] boosted)
        {
            if (reference.Length < 3 || boosted.Length < 3) return BenchmarkOutcome.NeedMoreRuns;
            int fps = CompareMetric(reference.Select(run => run.Fps), boosted.Select(run => run.Fps));
            int slowFrames = -CompareMetric(reference.Select(run => run.P99), boosted.Select(run => run.P99));
            if (fps * slowFrames < 0) return BenchmarkOutcome.Mixed;
            if (fps < 0 || slowFrames < 0) return BenchmarkOutcome.Worse;
            if (fps > 0 || slowFrames > 0) return BenchmarkOutcome.Better;
            return BenchmarkOutcome.NoClearChange;
        }

        private static int CompareMetric(IEnumerable<double> reference, IEnumerable<double> observed)
        {
            // Require separation between the runs plus a margin to ignore tiny differences.
            if (observed.Min() > reference.Max() * 1.02) return 1;
            if (observed.Max() < reference.Min() * .98) return -1;
            return 0;
        }
    }
}
