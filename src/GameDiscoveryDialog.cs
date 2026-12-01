using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed class GameDiscoveryDialog : Form
    {
        private readonly AppLanguage language;
        private readonly GlassComboBox games = new GlassComboBox();
        private readonly Label summary = new Label(), selection = new Label(), message = new Label();
        private readonly GlassButton add = new GlassButton(), detect = new GlassButton(), browse = new GlassButton();
        private readonly Timer foregroundTimer = new Timer { Interval = 400 };
        private readonly Stopwatch captureClock = new Stopwatch();
        private readonly string ownExe = Application.ExecutablePath;
        private string candidate, previousForeground;
        private string candidateName;
        private InstalledGame captureScope;
        private int matchingSamples;
        private bool capturing;
        internal string SelectedExecutable { get; private set; }
        internal string SelectedName { get; private set; }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

        internal GameDiscoveryDialog(AppLanguage language)
        {
            this.language = language;
            Text = T("Add a game", "Adaugă un joc", "Ajouter un jeu", "Añadir un juego", "Aggiungi un gioco", "Spiel hinzufügen", "Adicionar um jogo");
            StartPosition = FormStartPosition.CenterParent;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            BackColor = LiquidGlassTheme.Window;
            ForeColor = LiquidGlassTheme.Text;
            Font = new Font("Segoe UI", 9F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(600, 375);

            var title = new Label
            {
                Text = Text, Font = new Font("Segoe UI Semibold", 14F),
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Margin = new Padding(0)
            };
            title.MouseDown += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(this);
            };
            GlassButton close = MakeButton("×");
            close.AccessibleName = T("Close", "Închide", "Fermer", "Cerrar", "Chiudi", "Schließen", "Fechar");
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;
            close.Font = new Font("Segoe UI", 13F);

            var header = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8) };
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            header.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40F));
            header.Controls.Add(title, 0, 0);
            header.Controls.Add(close, 1, 0);

            foreach (Label label in new[] { summary, selection, message })
            {
                label.Dock = DockStyle.Fill;
                label.TextAlign = ContentAlignment.MiddleLeft;
                label.ForeColor = LiquidGlassTheme.SecondaryText;
                label.AutoEllipsis = true;
                label.Margin = new Padding(0);
            }
            selection.ForeColor = LiquidGlassTheme.Text;
            summary.Text = T("Looking for installed games…", "Caut jocurile instalate…", "Recherche des jeux installés…", "Buscando juegos instalados…", "Ricerca dei giochi installati…", "Installierte Spiele werden gesucht…", "A procurar jogos instalados…");
            games.AccessibleName = T("Installed games", "Jocuri instalate", "Jeux installés", "Juegos instalados", "Giochi installati", "Installierte Spiele", "Jogos instalados");
            games.Dock = DockStyle.Fill;
            games.Margin = new Padding(0, 2, 0, 2);
            games.Items.Add(T("Game not listed", "Jocul nu apare în listă", "Jeu absent de la liste", "El juego no aparece", "Gioco non in elenco", "Spiel nicht in der Liste", "Jogo fora da lista"));
            games.SelectedIndex = 0;
            games.Enabled = false;
            games.SelectedIndexChanged += delegate { ChooseCatalogEntry(); };

            StyleButton(detect, T("Detect running game", "Detectează jocul deschis", "Détecter le jeu en cours", "Detectar juego abierto", "Rileva il gioco aperto", "Laufendes Spiel erkennen", "Detetar jogo em execução"));
            StyleButton(browse, T("Browse for .exe", "Alege fișierul .exe", "Parcourir les .exe", "Buscar .exe", "Scegli file .exe", ".exe auswählen", "Procurar .exe"));
            StyleButton(add, T("Save profile", "Salvează profilul", "Enregistrer le profil", "Guardar perfil", "Salva profilo", "Profil speichern", "Guardar perfil"));
            add.Enabled = false;
            AcceptButton = add;
            detect.Click += delegate { StartForegroundCapture(); };
            browse.Click += delegate { BrowseForExecutable(); };
            add.Click += delegate { ConfirmProfile(); };

            var actions = new TableLayoutPanel { ColumnCount = 3, Dock = DockStyle.Fill, Margin = new Padding(0) };
            for (int i = 0; i < 3; i++) actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F / 3F));
            actions.Controls.Add(detect, 0, 0);
            actions.Controls.Add(browse, 1, 0);
            actions.Controls.Add(add, 2, 0);

            var layout = new TableLayoutPanel { ColumnCount = 1, RowCount = 6, Dock = DockStyle.Fill, Padding = new Padding(24, 16, 24, 20) };
            foreach (int height in new[] { 48, 34, 40, 56, 38, 76 })
                layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            layout.Controls.Add(header, 0, 0);
            layout.Controls.Add(summary, 0, 1);
            layout.Controls.Add(games, 0, 2);
            layout.Controls.Add(selection, 0, 3);
            layout.Controls.Add(actions, 0, 4);
            layout.Controls.Add(message, 0, 5);
            Controls.Add(layout);

            foregroundTimer.Tick += delegate { CheckForeground(); };
            Shown += async delegate
            {
                InstalledGame[] found;
                try { found = await Task.Run((Func<InstalledGame[]>)InstalledGameCatalog.Discover); }
                catch (Exception)
                {
                    if (!IsDisposed) summary.Text = T("The game list could not be loaded.", "Lista de jocuri nu a putut fi încărcată.", "Impossible de charger la liste.", "No se pudo cargar la lista.", "Impossibile caricare l’elenco.", "Die Spieleliste konnte nicht geladen werden.", "Não foi possível carregar a lista.");
                    return;
                }
                if (IsDisposed || Disposing) return;
                foreach (InstalledGame game in found) games.Items.Add(game);
                games.Enabled = !capturing && GameCount > 0;
                summary.Text = GameCount > 0 ? games.AccessibleName + " (" + GameCount + ")" :
                    T("No games found in the supported libraries.", "Nu am găsit jocuri în bibliotecile acceptate.", "Aucun jeu dans les bibliothèques prises en charge.", "No hay juegos en las bibliotecas compatibles.", "Nessun gioco nelle librerie supportate.", "Keine Spiele in den unterstützten Bibliotheken gefunden.", "Sem jogos nas bibliotecas compatíveis.");
            };
            ChooseCatalogEntry();
        }

        private int GameCount { get { return games.Items.Count - 1; } }
        private string T(params string[] values) { return values[(int)language]; }

        private static void StyleButton(GlassButton button, string text)
        {
            button.Text = text;
            button.AccessibleName = text;
            button.Dock = DockStyle.Fill;
            button.Margin = new Padding(2);
            button.BackColor = LiquidGlassTheme.GlassInset;
            button.ForeColor = LiquidGlassTheme.Text;
        }

        private static GlassButton MakeButton(string text)
        {
            var button = new GlassButton();
            StyleButton(button, text);
            return button;
        }

        private void ChooseCatalogEntry()
        {
            if (capturing) return;
            var entry = games.SelectedItem as InstalledGame;
            candidate = entry == null ? null : entry.Executable;
            candidateName = entry == null ? null : entry.Name;
            ShowCandidate();
            message.Text = entry != null && candidate == null ? T(
                "Open this game, click Detect running game and return to it.",
                "Pornește jocul, apasă «Detectează jocul deschis» și revino în joc.",
                "Lancez ce jeu, cliquez sur Détecter le jeu en cours et revenez au jeu.",
                "Abre este juego, pulsa Detectar juego abierto y vuelve al juego.",
                "Apri il gioco, premi Rileva il gioco aperto e torna al gioco.",
                "Starte das Spiel, klicke auf Laufendes Spiel erkennen und kehre zurück.",
                "Abra o jogo, selecione Detetar jogo em execução e volte ao jogo.") : "";
        }

        private void ShowCandidate()
        {
            selection.Text = candidate == null
                ? T("Choose an installed game or detect a running game.", "Alege un joc instalat sau detectează jocul deschis.", "Choisissez un jeu installé ou détectez un jeu en cours.", "Elige un juego instalado o detecta uno abierto.", "Scegli un gioco installato o rileva un gioco aperto.", "Wähle ein installiertes oder erkenne ein laufendes Spiel.", "Escolha um jogo instalado ou detete um jogo em execução.")
                : candidateName + Environment.NewLine + candidate;
            add.Enabled = !capturing && candidate != null;
        }

        private void StartForegroundCapture()
        {
            if (capturing) return;
            captureScope = games.SelectedItem as InstalledGame;
            capturing = true;
            games.Enabled = browse.Enabled = detect.Enabled = add.Enabled = false;
            previousForeground = null;
            matchingSamples = 0;
            message.Text = T(
                "Switch to the game within 12 seconds. Then return here to confirm.",
                "Comută în joc în cel mult 12 secunde. Apoi revino aici ca să confirmi.",
                "Revenez au jeu dans les 12 secondes, puis revenez ici pour confirmer.",
                "Cambia al juego en 12 segundos y vuelve aquí para confirmar.",
                "Passa al gioco entro 12 secondi, poi torna qui per confermare.",
                "Wechsle innerhalb von 12 Sekunden ins Spiel und kehre zum Bestätigen zurück.",
                "Mude para o jogo em 12 segundos e volte aqui para confirmar.");
            captureClock.Restart();
            foregroundTimer.Start();
        }

        private void CheckForeground()
        {
            if (captureClock.Elapsed.TotalSeconds >= 12)
            {
                StopForegroundCapture();
                message.Text = T("No matching game window was found. Try again or browse for the file.",
                    "Nu am găsit o fereastră potrivită. Reîncearcă sau alege fișierul.",
                    "Aucune fenêtre correspondante. Réessayez ou choisissez le fichier.",
                    "No se encontró una ventana compatible. Reintenta o busca el archivo.",
                    "Nessuna finestra corrispondente. Riprova o scegli il file.",
                    "Kein passendes Fenster gefunden. Erneut versuchen oder Datei auswählen.",
                    "Nenhuma janela correspondente. Tente novamente ou escolha o ficheiro.");
                return;
            }
            int processId;
            GetWindowThreadProcessId(GetForegroundWindow(), out processId);
            string path = processId > 0 ? GameBoosterPage.ProcessPath.Read(processId) : null;
            if (!InstalledGameCatalog.IsGameExecutableCandidate(path, ownExe) ||
                (captureScope != null && InstalledGameCatalog.ExecutableInDirectory(captureScope.DirectoryPath, path) == null))
            {
                previousForeground = null;
                matchingSamples = 0;
                return;
            }
            if (GameBoosterPage.Matches(previousForeground, path)) matchingSamples++;
            else { previousForeground = path; matchingSamples = 1; }
            if (matchingSamples < 3) return;

            candidate = path;
            candidateName = captureScope != null ? captureScope.Name : Path.GetFileNameWithoutExtension(path);
            StopForegroundCapture();
            message.Text = T("Check the executable above before saving.", "Verifică executabilul de mai sus înainte de salvare.",
                "Vérifiez l’exécutable avant d’enregistrer.", "Revisa el ejecutable antes de guardar.",
                "Verifica l’eseguibile prima di salvare.", "Prüfe die Spieldatei vor dem Speichern.",
                "Confirme o executável antes de guardar.");
        }

        private void StopForegroundCapture()
        {
            foregroundTimer.Stop();
            captureClock.Stop();
            capturing = false;
            games.Enabled = GameCount > 0;
            browse.Enabled = detect.Enabled = true;
            ShowCandidate();
        }

        private void BrowseForExecutable()
        {
            using (var dialog = new OpenFileDialog { Filter = "Windows (*.exe)|*.exe", CheckFileExists = true })
            {
                var entry = games.SelectedItem as InstalledGame;
                if (entry != null) dialog.InitialDirectory = entry.DirectoryPath;
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                candidate = dialog.FileName;
                candidateName = entry != null && InstalledGameCatalog.ExecutableInDirectory(entry.DirectoryPath, candidate) != null
                    ? entry.Name : Path.GetFileNameWithoutExtension(candidate);
                message.Text = "";
                ShowCandidate();
            }
        }

        private void ConfirmProfile()
        {
            if (capturing || String.IsNullOrEmpty(candidate)) return;
            if (!File.Exists(candidate))
            {
                message.Text = T("This executable is no longer available.", "Executabilul nu mai este disponibil.", "Cet exécutable n’est plus disponible.", "El ejecutable ya no está disponible.", "L’eseguibile non è più disponibile.", "Die Datei ist nicht mehr verfügbar.", "O executável já não está disponível.");
                return;
            }
            SelectedExecutable = candidate;
            SelectedName = candidateName;
            DialogResult = DialogResult.OK;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) foregroundTimer.Dispose();
            base.Dispose(disposing);
        }
    }
}
