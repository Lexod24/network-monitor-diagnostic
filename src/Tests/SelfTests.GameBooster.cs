using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private static void VerifyInstalledGameDiscovery(List<string> results)
        {
            string root = Path.Combine(Path.GetTempPath(), "NSM-GameCatalog-Test-" + Guid.NewGuid().ToString("N"));
            string apps = Path.Combine(root, "steamapps");
            string game = Path.Combine(apps, "common", "Fixture Game");
            string executable = Path.Combine(game, "FixtureGame.exe");
            string gameInfo = Path.Combine(game, "game_info.xml");
            try
            {
                Directory.CreateDirectory(game);
                File.WriteAllBytes(executable, new byte[0]);
                string escapedRoot = root.Replace("\\", "\\\\");
                string library = "\"libraryfolders\" { \"0\" { \"path\" \"" + escapedRoot +
                    "\" \"apps\" { \"123\" \"456\" } } // comment\n \"1\" \"D:\\\\Games\" }";
                string[] paths = InstalledGameCatalog.SteamLibraryPaths(library).ToArray();
                InstalledGame steam = InstalledGameCatalog.ParseSteamGame(
                    "\"AppState\" { \"appid\" \"123\" \"name\" \"Fixture Game\" \"installdir\" \"Fixture Game\" }", apps);
                bool steamPass = paths.Length == 2 && paths.Contains(root, StringComparer.OrdinalIgnoreCase) &&
                    paths.Contains(@"D:\Games", StringComparer.OrdinalIgnoreCase) &&
                    steam != null && steam.Source == "Steam" && steam.Name == "Fixture Game" &&
                    steam.DirectoryPath == game && steam.Executable == null &&
                    InstalledGameCatalog.ParseSteamGame("\"AppState\" { \"installdir\" \"..\" }", apps) == null &&
                    !InstalledGameCatalog.SteamLibraryPaths("\"libraryfolders\" { \"0\" {").Any();
                results.Add((steamPass ? "PASS" : "FAIL") + " | Steam discovery | current and legacy library layouts, metadata, traversal and malformed input");

                var serializer = new JavaScriptSerializer();
                var epicData = new Dictionary<string, object>
                {
                    { "DisplayName", "Fixture Game" }, { "InstallLocation", game },
                    { "LaunchExecutable", "FixtureGame.exe" }, { "AppCategories", new[] { "games" } }
                };
                InstalledGame epic = InstalledGameCatalog.ParseEpicGame(serializer.Serialize(epicData));
                epicData["AppCategories"] = new[] { "addons" };
                bool epicPass = epic != null && epic.Source == "Epic" && epic.Executable == executable &&
                    InstalledGameCatalog.ParseEpicGame(serializer.Serialize(epicData)) == null;
                epicData["AppCategories"] = new[] { "games" };
                epicData["bIsIncompleteInstall"] = true;
                epicPass = epicPass && InstalledGameCatalog.ParseEpicGame(serializer.Serialize(epicData)) == null;
                results.Add((epicPass ? "PASS" : "FAIL") + " | Epic discovery | executable metadata, add-ons and incomplete installs");

                InstalledGame gog = InstalledGameCatalog.ParseGogGame("Fixture Game", game, executable);
                bool gogPass = gog != null && gog.Source == "GOG" && gog.Executable == executable &&
                    InstalledGameCatalog.ExecutableInDirectory(game, @"..\outside.exe") == null &&
                    InstalledGameCatalog.ExecutableInDirectory(game, game + " Other\\outside.exe") == null &&
                    InstalledGameCatalog.ExecutableInDirectory(game, @"\\host\share\other.exe") == null &&
                    !InstalledGameCatalog.IsGameExecutableCandidate(Path.Combine(game, "GameLaunchHelper.exe"), null);
                results.Add((gogPass ? "PASS" : "FAIL") + " | GOG discovery and executable boundaries | local game binaries stay in their installation and launch helpers are excluded");

                byte[] marker = new byte[] { 82, 71, 66, 88, 2, 0, 0, 0 }
                    .Concat(Encoding.Unicode.GetBytes("Custom\\XboxGames\0..\\Outside\0")).ToArray();
                string config = "<Game><ShellVisuals DefaultDisplayName=\"ms-resource:Name\"/><ExecutableList>" +
                    "<Executable Name=\"ignored.exe\" IsDevOnly=\"true\"/><Executable Name=\"FixtureGame.exe\" TargetDeviceFamily=\"PC\"/>" +
                    "</ExecutableList></Game>";
                InstalledGame xbox = InstalledGameCatalog.ParseXboxGame(config, game, "Fixture Xbox Game");
                bool xboxPass = InstalledGameCatalog.XboxFolderNames(marker).SequenceEqual(new[] { @"Custom\XboxGames" }) &&
                    xbox != null && xbox.Source == "Xbox" && xbox.Name == "Fixture Xbox Game" && xbox.Executable == executable;
                bool dtdRejected = false;
                try { InstalledGameCatalog.ParseXboxGame("<!DOCTYPE Game [<!ENTITY x SYSTEM 'file:///C:/test'>]><Game>&x;</Game>", game, "Fixture"); }
                catch (System.Xml.XmlException) { dtdRejected = true; }
                results.Add((xboxPass && dtdRejected ? "PASS" : "FAIL") + " | Xbox discovery | custom content roots, desktop executables and safe XML parsing");

                InstalledGame battle = InstalledGameCatalog.ParseBattleNetGame("Fixture Blizzard Game", game, "\"" + executable + "\",0",
                    "\"C:\\Battle.net\\Battle.net.exe\" --uid=fixture --uninstall");
                bool battlePass = battle != null && battle.Source == "Battle.net" && battle.Executable == executable &&
                    InstalledGameCatalog.ParseBattleNetGame("Battle.net", game, executable, @"C:\Battle.net\Battle.net.exe --uid=client") == null &&
                    InstalledGameCatalog.ParseBattleNetGame("Fixture", game, executable, @"C:\Other\Uninstall.exe --uid=fixture") == null;
                results.Add((battlePass ? "PASS" : "FAIL") + " | Battle.net discovery | reads only game installation records and rejects the launcher and unrelated uninstall commands");

                string wgc = "<protocol><application><games_manager><games><game><working_dir>" +
                    System.Security.SecurityElement.Escape(game) + "</working_dir></game></games></games_manager></application></protocol>";
                InstalledGame wargaming = InstalledGameCatalog.ParseWargamingGame("<protocol><game><id>WOT.EU</id></game></protocol>", game);
                bool wargamingPass = InstalledGameCatalog.WargamingLocations(wgc).SequenceEqual(new[] { game }) &&
                    wargaming != null && wargaming.Source == "Wargaming" && wargaming.Name == "World of Tanks";
                results.Add((wargamingPass ? "PASS" : "FAIL") + " | Wargaming discovery | reads registered game folders and product identity");

                File.WriteAllText(gameInfo, "<protocol><game><id>WOT.EU</id></game></protocol>");
                string legacyGame = Path.Combine(game, "WorldOfTanks.exe");
                string architectureGame = Path.Combine(game, @"win64\WorldOfTanks.exe");
                string anotherInstall = Path.Combine(apps, @"Another Game\win64\WorldOfTanks.exe");
                string[] variants = InstalledGameCatalog.ProfileExecutablePaths(legacyGame);
                bool profileMigration = variants.Length == 3 && GameDetection.Matches(variants[0], architectureGame) &&
                    variants.Any(variant => GameDetection.Matches(variant, legacyGame)) &&
                    !variants.Any(variant => GameDetection.Matches(variant, anotherInstall)) &&
                    InstalledGameCatalog.ProfileExecutablePaths(anotherInstall).SequenceEqual(new[] { anotherInstall });
                File.WriteAllText(gameInfo, "<protocol><game><id>WOWS.EU</id></game></protocol>");
                profileMigration = profileMigration && InstalledGameCatalog.ProfileExecutablePaths(legacyGame).SequenceEqual(new[] { legacyGame });
                results.Add((profileMigration ? "PASS" : "FAIL") + " | legacy Wargaming profile resolution | accepts verified architecture variants from the same installation only");
            }
            catch (Exception ex)
            {
                results.Add("FAIL | installed game discovery fixtures | " + ex.GetType().Name + ": " + ex.Message);
            }
            finally
            {
                if (File.Exists(executable)) File.Delete(executable);
                if (File.Exists(gameInfo)) File.Delete(gameInfo);
                foreach (string directory in new[] { game, Path.GetDirectoryName(game), apps, root })
                    if (Directory.Exists(directory)) Directory.Delete(directory);
            }
        }

        private static bool VerifyGameSessionReport()
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(GameBoosterPage);
            var active = type.GetProperty("Active", flags).GetSetMethod(true);
            var hints = new HashSet<string>();
            using (var page = new GameBoosterPage(false))
            {
                var card = page.Controls["GameBoosterContent"].Controls["GameBoosterSession"];
                var close = card.Controls["CloseSessionReport"] as GlassButton;
                var hint = card.Controls["SessionHint"];
                var summary = card.Controls["SessionHeading"];
                var report = (Label)type.GetField("report", flags).GetValue(page);
                if (close == null || hint == null || summary == null) return false;
                type.GetField("path", flags).SetValue(page, @"C:\Games\Example.exe");
                foreach (AppLanguage language in Enum.GetValues(typeof(AppLanguage)))
                {
                    page.Localize(language);
                    if (close.Visible || report.Visible || !hints.Add(hint.Text)) return false;
                    type.GetField("sessionExecutable", flags).SetValue(page, @"C:\Games\Example.exe");
                    type.GetField("lastName", flags).SetValue(page, "Example");
                    active.Invoke(page, new object[] { true });
                    var priority = (GamePriority)type.GetField("priorityBoost", flags).GetValue(page);
                    var plan = (GamePowerPlan)type.GetField("powerPlan", flags).GetValue(page);
                    priority.Status = "Priority active";
                    plan.Status = "Power active";
                    page.ObserveHardware(89, 72, 81);
                    page.ObserveHardware(10, 12, 21);
                    page.Localize(language);
                    if (!report.Visible || close.Visible || !hints.Add(hint.Text) || !report.Text.Contains("89%")) return false;
                    type.GetMethod("EndSession", flags).Invoke(page, null);
                    page.ObserveHardware(100, 100, 100);
                    page.Localize(language);
                    if (!close.Visible || !hints.Add(hint.Text) || !summary.Text.Contains("Example") ||
                        report.Text.Contains("active") || !report.Text.Contains("89%") || report.Text.Contains("100%")) return false;
                    foreach (int width in new[] { 1175, 325, 720 })
                    {
                        page.Size = new Size(width, 700);
                        if (summary.Right > close.Left || hint.Top < summary.Bottom ||
                            report.Top < hint.Bottom || report.Bottom > card.Height) return false;
                    }
                    close.PerformClick();
                    page.Localize(language);
                    if (report.Visible || summary.Visible || close.Visible) return false;
                }
                return true;
            }
        }

        private static bool VerifyGameBoosterLayout()
        {
            using (var page = new GameBoosterPage(false))
            {
                page.Localize(AppLanguage.Romanian);
                foreach (int width in new[] { 1175, 420, 325, 1175 })
                {
                    page.Size = new Size(width, 700);
                    page.PerformLayout();
                    var content = page.Controls["GameBoosterContent"];
                    content.PerformLayout();
                    if (content.Right > page.ClientSize.Width) return false;
                    foreach (string name in new[] { "GameBoosterProfiles", "GameBoosterSession", "GameBoosterBenchmark" })
                    {
                        Control card = content.Controls[name];
                        card.PerformLayout();
                        if (card.Right > content.ClientSize.Width - 19 || card.Width < 200) return false;
                        if (card.Controls.Cast<Control>().Any(child => child.Visible && (child.Right > card.ClientSize.Width || child.Bottom > card.ClientSize.Height)))
                            return false;
                    }
                    Control remove = content.Controls["GameBoosterProfiles"].Controls["RemoveGameProfile"];
                    if (remove.Width < 80 || remove.Top != (width < 430 ? 144 : 98)) return false;
                }
                return true;
            }
        }

        private static bool VerifyBenchmarkModeSelection()
        {
            using (var page = new GameBoosterPage(false))
            {
                var card = page.Controls["GameBoosterContent"].Controls["GameBoosterBenchmark"];
                var selector = (GlassComboBox)card.Controls["BenchmarkMode"];
                var comparison = (GlassButton)card.Controls["ShowGameComparison"];
                var measure = (GlassButton)card.Controls["MeasureCurrentGame"];
                page.Localize(AppLanguage.Romanian);
                if (selector.Visible || !measure.Visible || selector.SelectedIndex != (int)BenchmarkMode.Reference) return false;
                var active = typeof(GameBoosterPage).GetProperty("Active", BindingFlags.Instance | BindingFlags.NonPublic);
                active.GetSetMethod(true).Invoke(page, new object[] { true });
                var readConfiguration = typeof(GameBoosterPage).GetMethod("ReadBenchmarkConfiguration", BindingFlags.Instance | BindingFlags.NonPublic);
                object current = readConfiguration.Invoke(page, null);
                if (current == null || (BenchmarkMode)current.GetType().GetField("Mode", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(current) != BenchmarkMode.Current)
                    return false;
                active.GetSetMethod(true).Invoke(page, new object[] { false });
                if (PresentMonCapture.IsSupported) comparison.PerformClick();
                if (PresentMonCapture.IsSupported && !selector.Visible) return false;
                selector.SelectedIndex = (int)BenchmarkMode.PowerPlan;
                foreach (AppLanguage language in Enum.GetValues(typeof(AppLanguage)))
                {
                    page.Localize(language);
                    if (selector.Items.Count != 3 || selector.SelectedIndex != (int)BenchmarkMode.PowerPlan ||
                        selector.Items.Cast<string>().Distinct().Count() != 3 || String.IsNullOrWhiteSpace(selector.AccessibleName)) return false;
                }
                foreach (int width in new[] { 1175, 420, 325 })
                {
                    page.Size = new Size(width, 700);
                    page.PerformLayout();
                    if (card.Controls.Cast<Control>().Any(child => child.Visible && !card.ClientRectangle.Contains(child.Bounds))) return false;
                }
                if (PresentMonCapture.IsSupported)
                {
                    comparison.PerformClick();
                    if (selector.Visible || !measure.Visible) return false;
                }
            }

            foreach (BenchmarkMode mode in Enum.GetValues(typeof(BenchmarkMode)))
                foreach (BenchmarkMode boost in new[] { BenchmarkMode.Priority, BenchmarkMode.PowerPlan })
                    foreach (bool saved in new[] { false, true })
                        if (BenchmarkConfiguration.IsBoostRequested(null, boost, saved) != saved ||
                            BenchmarkConfiguration.IsBoostRequested(mode, boost, saved) != (mode == boost)) return false;
            return true;
        }

        private static bool VerifyWidgetGameBoosterIndicator()
        {
            foreach (bool batteryAvailable in new[] { false, true })
            {
                int width = batteryAvailable ? PerformanceWidgetForm.CompactWidth : PerformanceWidgetForm.CompactWidthWithoutBattery;
                using (var widget = new CompactPerformanceWidgetSurface { Size = new Size(width, 58) })
                using (var idle = new Bitmap(width, 58))
                using (var active = new Bitmap(width, 58))
                {
                    if (batteryAvailable) widget.SetBattery(100);
                    Rectangle indicator = widget.GameBoosterIndicatorBounds();
                    Point indicatorPoint = new Point(indicator.Right - 1, indicator.Height / 2);
                    if (indicator.Width != CompactPerformanceWidgetSurface.GameBoosterIndicatorWidth ||
                        widget.IsOptimizeButton(indicatorPoint) || widget.IsCloseButton(indicatorPoint) ||
                        !widget.IsOptimizeButton(new Point(indicator.Right, indicator.Height / 2))) return false;
                    widget.DrawToBitmap(idle, widget.ClientRectangle);
                    widget.SetGameBoosterActive(true);
                    widget.DrawToBitmap(active, widget.ClientRectangle);
                    int newGreenPixels = 0;
                    for (int x = indicator.Left; x < indicator.Right; x++)
                    {
                        for (int y = indicator.Top; y < indicator.Bottom; y++)
                        {
                            Color on = active.GetPixel(x, y), off = idle.GetPixel(x, y);
                            if (on.G > 150 && on.G - Math.Max(on.R, on.B) > 30 && off.G < on.G) newGreenPixels++;
                        }
                    }
                    if (!widget.GameBoosterActive || newGreenPixels < 10) return false;
                    widget.SetGameBoosterActive(false);
                    if (widget.GameBoosterActive) return false;
                }
            }
            foreach (AppLanguage language in Enum.GetValues(typeof(AppLanguage)))
            {
                string activeLabel = Localization.Get(language, "WidgetGameBoosterActive");
                string inactiveLabel = Localization.Get(language, "WidgetGameBoosterInactive");
                if (String.IsNullOrWhiteSpace(activeLabel) || activeLabel == inactiveLabel ||
                    activeLabel == "WidgetGameBoosterActive" || inactiveLabel == "WidgetGameBoosterInactive") return false;
            }
            return true;
        }

        private static GameBenchmarkRun[] MakeBenchmarkRuns(BenchmarkMode mode, params double[] metrics)
        {
            var runs = new GameBenchmarkRun[metrics.Length / 2];
            for (int i = 0; i < runs.Length; i++)
                runs[i] = new GameBenchmarkRun { Mode = mode, Context = "sample", Fps = metrics[i * 2], P99 = metrics[i * 2 + 1] };
            return runs;
        }

        private static string VerifyGamePriorityRoundTrip()
        {
            using (Process self = Process.GetCurrentProcess())
            using (var handle = ProcessPath.OpenForPriority(self.Id))
            {
                if (handle.IsInvalid || !GameDetection.Matches(self.MainModule.FileName, ProcessPath.Read(handle)))
                    return "FAIL";
                ProcessPriorityClass original = ProcessPath.GetPriorityClass(handle);
                if (original == 0) return "FAIL";
                if (!GamePriority.CanPromotePriority(original)) return "SKIP";
                if (!ProcessPath.SetPriorityClass(handle, ProcessPriorityClass.AboveNormal)) return "FAIL";
                bool raised;
                bool restored;
                try
                {
                    raised = ProcessPath.GetPriorityClass(handle) == ProcessPriorityClass.AboveNormal;
                }
                finally
                {
                    restored = ProcessPath.SetPriorityClass(handle, original);
                }
                return raised && restored && ProcessPath.GetPriorityClass(handle) == original ? "PASS" : "FAIL";
            }
        }
    }
}
