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
    internal sealed partial class GameBoosterPage : LiquidBackdropPanel
    {        private readonly IGameSettings settings;
        private readonly IGameRuntime runtime;
        private readonly IGameProcesses discovery;
        private readonly IGamePriority processes;
        private readonly IGamePower supply;
        private readonly GamePowerPlan powerPlan;
        private readonly GamePriority priorityBoost;
        private readonly GameProfiles catalog;
        private readonly GamePeaks peaks = new GamePeaks();
        private readonly BenchmarkHistory history;
        private readonly BenchmarkSummary comparison;
        private List<string> profiles { get { return catalog.Items; } }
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
        private readonly Dictionary<string, string[]> runtimePaths = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        private string path, lastName, sessionExecutable;
        private int trackedProcessId;
        private bool updatingSelector;
        private bool scanningGames;
        private int profileRevision;
        private TimeSpan lastDuration;
        private double? averageFps, p95FrameTimeMs;
        private long capturedFrames;
        private string frameCaptureStatus;
        private volatile string pendingFrameCaptureError;
        private string detectionWarning;
        private PresentMonCapture frameCapture;
        private PresentMonCapture benchmarkCapture;
        private BenchmarkConfiguration benchmarkConfiguration;
        private readonly BenchmarkBoost benchmarkBoost;
        private bool comparisonExpanded;
        private string benchmarkFeedback;
        private AppLanguage language;
        internal bool Active { get; private set; }
        internal event Action<bool> GameSessionChanged;

        internal GameBoosterPage(bool enableSessionMonitoring)
            : this(enableSessionMonitoring, new GameSettings(), new GameRuntime(), new GameProcesses(),
                new WindowsGamePriority(), new WindowsGamePower())
        {
        }

        internal GameBoosterPage(bool enableSessionMonitoring, IGameSettings settings, IGameRuntime runtime,
            IGameProcesses discovery, IGamePriority processes, IGamePower supply)
        {
            this.settings = settings;
            this.runtime = runtime;
            this.discovery = discovery;
            this.processes = processes;
            this.supply = supply;
            powerPlan = new GamePowerPlan(supply, settings, T);
            priorityBoost = new GamePriority(processes, T);
            benchmarkBoost = new BenchmarkBoost(priorityBoost, powerPlan);
            catalog = new GameProfiles(settings);
            history = new BenchmarkHistory(settings);
            comparison = new BenchmarkSummary(history, T);
            Dock = DockStyle.Fill;
            AutoScroll = true;
            var content = new Panel { Name = "GameBoosterContent", Dock = DockStyle.Top, BackColor = LiquidGlassTheme.Window };
            title.Location = new Point(24, 20); title.Size = new Size(760, 40); title.ForeColor = LiquidGlassTheme.Text; title.Font = new Font("Segoe UI Semibold", 23F, FontStyle.Bold);
            subtitle.Location = new Point(26, 62); subtitle.Size = new Size(900, 28); subtitle.ForeColor = LiquidGlassTheme.SecondaryText; subtitle.Font = new Font("Segoe UI", 9.5F);
            content.Controls.Add(title); content.Controls.Add(subtitle);

            SoftSurfacePanel profileCard = new SoftSurfacePanel { Name = "GameBoosterProfiles", Location = new Point(20, 108), Size = new Size(900, 210), CornerRadius = 20, Padding = new Padding(16), BorderColor = Color.FromArgb(100, 117, 146, 184), FillTopColor = Color.FromArgb(255, 25, 38, 57), FillBottomColor = Color.FromArgb(255, 9, 15, 26), HighlightColor = Color.FromArgb(35, 122, 172, 255) };
            profile.Location = new Point(20, 14); profile.Size = new Size(600, 24); profile.AutoSize = false; profile.ForeColor = LiquidGlassTheme.Text; profile.Font = new Font("Segoe UI Semibold", 10F, FontStyle.Bold); profile.BackColor = Color.Transparent;
            gameSelector.Location = new Point(20, 46); gameSelector.Size = new Size(600, 38); gameSelector.DropDownStyle = ComboBoxStyle.DropDownList;
            foreach (GlassButton button in new[] { choose, launch, remove, closeSessionReport, benchmarkButton, comparisonToggle, comparisonBenchmark, resetBenchmark })
            {
                button.Size = new Size(160, 38); button.BackColor = LiquidGlassTheme.GlassInset; button.ForeColor = LiquidGlassTheme.Text; button.Font = new Font("Segoe UI Semibold", 8.5F, FontStyle.Bold); button.Cursor = Cursors.Hand;
            }
            benchmarkButton.BackColor = LiquidGlassTheme.Sapphire;
            benchmarkButton.ForeColor = Color.FromArgb(9, 15, 24);
            profileCard.Controls.Add(profile); profileCard.Controls.Add(gameSelector); profileCard.Controls.Add(choose); profileCard.Controls.Add(launch); profileCard.Controls.Add(remove);
            remove.Name = "RemoveGameProfile";
            boostPriority.Location = new Point(20, 143); boostPriority.Size = new Size(600, 24); boostPriority.AutoSize = false; boostPriority.Checked = catalog.ReadPriorityBoostSetting(); boostPriority.Font = new Font("Segoe UI", 8.5F); boostPriority.ForeColor = LiquidGlassTheme.Text; boostPriority.BackColor = Color.FromArgb(255, 25, 38, 57); boostPriority.Cursor = Cursors.Hand;
            profileCard.Controls.Add(boostPriority);
            boostPowerPlan.Location = new Point(20, 168); boostPowerPlan.Size = new Size(600, 24); boostPowerPlan.AutoSize = false; boostPowerPlan.Checked = catalog.ReadPowerPlanSetting(); boostPowerPlan.Font = new Font("Segoe UI", 8.5F); boostPowerPlan.ForeColor = LiquidGlassTheme.Text; boostPowerPlan.BackColor = Color.FromArgb(255, 25, 38, 57); boostPowerPlan.Cursor = Cursors.Hand;
            profileCard.Controls.Add(boostPowerPlan);
            boostPriorityTip.AutoPopDelay = 12000; boostPriorityTip.InitialDelay = 400; boostPriorityTip.ReshowDelay = 200;
            boostPriority.CheckedChanged += delegate
            {
                try { settings.Write("TemporaryAboveNormalPriority", boostPriority.Checked ? 1 : 0, RegistryValueKind.DWord); }
                catch (Exception ex) { priorityBoost.Status = ex.Message; }
                if (Active)
                {
                    if (boostPriority.Checked) priorityBoost.Apply(trackedProcessId, WantsGamePriority, sessionExecutable);
                    else priorityBoost.Restore();
                }
                if (Visible) Render();
            };
            boostPowerPlanTip.AutoPopDelay = 12000; boostPowerPlanTip.InitialDelay = 400; boostPowerPlanTip.ReshowDelay = 200;
            boostPowerPlan.CheckedChanged += delegate
            {
                try { settings.Write("TemporaryHighPerformancePlan", boostPowerPlan.Checked ? 1 : 0, RegistryValueKind.DWord); }
                catch (Exception ex) { powerPlan.Status = ex.Message; }
                if (Active)
                {
                    if (boostPowerPlan.Checked) powerPlan.Apply(WantsGamePowerPlan);
                    else powerPlan.Restore();
                }
                if (Visible) Render();
            };
            content.Controls.Add(profileCard);

            SoftSurfacePanel sessionCard = new SoftSurfacePanel { Name = "GameBoosterSession", Location = new Point(20, 338), Size = new Size(900, 280), CornerRadius = 20, Padding = new Padding(16), BorderColor = Color.FromArgb(100, 117, 146, 184), FillTopColor = Color.FromArgb(255, 25, 38, 57), FillBottomColor = Color.FromArgb(255, 9, 15, 26), HighlightColor = Color.FromArgb(35, 83, 220, 183) };
            status.Location = new Point(20, 22); status.Size = new Size(840, 40); status.AutoSize = false; status.ForeColor = LiquidGlassTheme.Text; status.Font = new Font("Segoe UI Semibold", 15F, FontStyle.Bold); status.BackColor = Color.Transparent;
            report.Location = new Point(20, 76); report.Size = new Size(840, 182); report.AutoSize = false; report.ForeColor = LiquidGlassTheme.SecondaryText; report.Font = new Font("Segoe UI", 9F); report.BackColor = Color.Transparent;
            InitializeSessionReport(sessionCard);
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
                sessionCard.SetBounds(20, 338 + extraHeight, cardWidth, FitSessionReport(innerWidth));
                int summaryHeight = comparisonExpanded ? (compact ? 152 : 108) : 68;
                int summaryTop = comparisonExpanded ? 248 : 153;
                benchmarkCard.SetBounds(20, sessionCard.Bottom + 16, cardWidth, summaryTop + summaryHeight + 10);
                note.Top = benchmarkCard.Bottom + 16;

                gameSelector.Width = innerWidth; profile.Width = innerWidth; boostPriority.Width = innerWidth; boostPowerPlan.Width = innerWidth;
                boostPriority.Top = 143 + extraHeight;
                boostPowerPlan.Top = 168 + extraHeight;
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
            resizeSession = delegate { layoutWidth = -1; fitContent(); };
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
                if (String.IsNullOrWhiteSpace(path) || !runtime.Exists(path)) { status.Text = T("Select an installed game executable first", "Alege mai întâi executabilul unui joc instalat", "Sélectionnez d'abord l'exécutable d'un jeu installé", "Selecciona primero el ejecutable de un juego instalado", "Seleziona prima l'eseguibile di un gioco installato", "Wähle zuerst die ausführbare Datei eines installierten Spiels", "Selecione primeiro o executável de um jogo instalado"); return; }
                try { runtime.Launch(path); }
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
            catalog.Load(enableSessionMonitoring);
            RefreshSelector(profiles.Count > 0 ? profiles[0] : null);
            timer.Tick += delegate { Poll(); };
            if (enableSessionMonitoring)
            {
                powerPlan.Recover();
                Poll(!powerPlan.Pending);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                powerPlan.Restore();
                priorityBoost.Restore();
                priorityBoost.ClearPriorityRestoreState();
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
}
