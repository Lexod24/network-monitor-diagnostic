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
    internal sealed partial class MainForm
    {
        private void AiButtonClicked(object sender, EventArgs e)
        {
            DialogResult consent = GlassMessageDialog.Show(this, Localization.Get(language, "AIConsentPrompt"),
                Localization.Get(language, "AIConsentTitle"), MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (consent != DialogResult.Yes) return;
            aiSignInInProgress = true;
            aiButton.Enabled = false;
            disconnectAiButton.Enabled = false;
            aiStatusLabel.Text = Localization.Get(language, "AISigningIn");
            ThreadPool.QueueUserWorkItem(delegate
            {
                string message = null;
                bool success = false;
                try { message = ChatGptPlanClient.Connect(); success = true; }
                catch (Exception exception) { message = exception.Message; }
                SafeBeginInvoke(delegate
                {
                    aiSignInInProgress = false;
                    aiButton.Enabled = true;
                    disconnectAiButton.Enabled = ChatGptPlanClient.IsConnected;
                    aiStatusLabel.Text = Localization.Get(language, CurrentAiStatusKey());
                    if (success) GlassMessageDialog.Show(this, Localization.Get(language, "AIConnectSuccess"), Localization.Get(language, "AIConnectedStatus"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                    else GlassMessageDialog.Show(this, Localization.Get(language, "AIConnectFailure"), Localization.Get(language, "AIUnavailable"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
                });
            });
        }

        private void AiSettingsClicked(object sender, EventArgs e)
        {
            using (AiProviderSettingsForm dialog = new AiProviderSettingsForm(language))
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    aiStatusLabel.Text = Localization.Get(language, CurrentAiStatusKey());
                }
            }
        }

        private string CurrentAiStatusKey()
        {
            if (AiProviderClient.IsConfigured) return "AIProviderReady";
            return ChatGptPlanClient.IsConnected ? "AIConnectedStatus" : "AINotConnectedStatus";
        }

        private void DisconnectAiClicked(object sender, EventArgs e)
        {
            aiDisconnectInProgress = true;
            aiButton.Enabled = false;
            disconnectAiButton.Enabled = false;
            aiStatusLabel.Text = Localization.Get(language, "AIDisconnecting");
            ThreadPool.QueueUserWorkItem(delegate
            {
                bool disconnected = true;
                try { ChatGptPlanClient.Disconnect(); }
                catch { disconnected = false; }
                SafeBeginInvoke(delegate
                {
                    aiDisconnectInProgress = false;
                    aiButton.Enabled = true;
                    aiStatusLabel.Text = Localization.Get(language, CurrentAiStatusKey());
                    GlassMessageDialog.Show(this, Localization.Get(language, disconnected ? "AIDisconnectSuccess" : "AIRevocationNote"), Localization.Get(language, "DisconnectChatGPT"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                });
            });
        }

        private static void EnsureDefaultStartupSetting()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\NetworkSystemMonitor"))
                {
                    if (settings == null || Convert.ToInt32(settings.GetValue("StartupConfigured", 0), CultureInfo.InvariantCulture) != 0) return;
                    SetRunAtWindowsStartup(true);
                    settings.SetValue("StartupConfigured", 1, RegistryValueKind.DWord);
                }
            }
            catch { }
        }

        private static AppLanguage LoadPreferredLanguage()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor", false))
                {
                    string saved = settings == null ? null : settings.GetValue("Language") as string;
                    AppLanguage parsed;
                    if (Enum.TryParse<AppLanguage>(saved, true, out parsed) && Enum.IsDefined(typeof(AppLanguage), parsed)) return parsed;
                }
            }
            catch { }
            return AppLanguage.English;
        }

        private static void SavePreferredLanguage(AppLanguage selectedLanguage)
        {
            using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\NetworkSystemMonitor"))
            {
                if (settings == null) throw new InvalidOperationException("Could not open the current user's application settings.");
                settings.SetValue("Language", selectedLanguage.ToString(), RegistryValueKind.String);
            }
        }

        private static bool IsRunAtWindowsStartupEnabled()
        {
            try
            {
                using (RegistryKey run = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false))
                {
                    string command = run == null ? null : run.GetValue("NetworkSystemMonitor") as string;
                    return !String.IsNullOrWhiteSpace(command) && command.IndexOf(Application.ExecutablePath, StringComparison.OrdinalIgnoreCase) >= 0;
                }
            }
            catch { return false; }
        }

        private static void SetRunAtWindowsStartup(bool enabled)
        {
            using (RegistryKey run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            {
                if (run == null) throw new InvalidOperationException("Could not open the current user's startup settings.");
                if (enabled) run.SetValue("NetworkSystemMonitor", "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
                else run.DeleteValue("NetworkSystemMonitor", false);
            }
        }

        private static bool IsAutomaticCleanupOnExitEnabled()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor", false))
                {
                    int value = settings == null ? 1 : Convert.ToInt32(settings.GetValue("AutoCleanupOnExit", 1), CultureInfo.InvariantCulture);
                    return AutomaticCleanupPolicy.ShouldRunOnExit(value);
                }
            }
            catch { return true; }
        }

        private static bool IsConnectionAlertsEnabled()
        {
            try
            {
                using (RegistryKey settings = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor", false))
                {
                    int value = settings == null ? 1 : Convert.ToInt32(settings.GetValue("ConnectionAlertsEnabled", 1), CultureInfo.InvariantCulture);
                    return value != 0;
                }
            }
            catch { return true; }
        }

        private void AppSettingsClicked(object sender, EventArgs e)
        {
            bool ro = language == AppLanguage.Romanian;
            using (Form dialog = new Form())
            {
                dialog.Name = "ApplicationSettingsDialog";
                dialog.Text = Localization.Get(language, "ApplicationSettings");
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.None;
                dialog.MaximizeBox = false;
                dialog.MinimizeBox = false;
                dialog.ShowInTaskbar = false;
                dialog.ClientSize = new Size(620, 535);
                dialog.Font = new Font("Segoe UI", 9F);
                dialog.BackColor = LiquidGlassTheme.Window;
                Panel titleBar = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = LiquidGlassTheme.WindowRaised };
                Panel accent = new Panel { Dock = DockStyle.Top, Height = 2, BackColor = LiquidGlassTheme.Good };
                Label title = new Label { Text = dialog.Text, Location = new Point(22, 1), Size = new Size(520, 50), ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI Semibold", 13F, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft };
                title.MouseDown += delegate(object titleSender, MouseEventArgs dragEvent) { if (dragEvent.Button == MouseButtons.Left) GlassWindowEffects.BeginWindowDrag(dialog); };
                GlassButton close = new GlassButton { Text = "×", Size = new Size(36, 34), Location = new Point(570, 9), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 14F), DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Top | AnchorStyles.Right };
                titleBar.Controls.Add(title); titleBar.Controls.Add(close); dialog.Controls.Add(titleBar); dialog.Controls.Add(accent);

                SoftSurfacePanel preferences = new SoftSurfacePanel
                {
                    Name = "AppSettingsSurface",
                    Location = new Point(18, 68),
                    Size = new Size(584, 390),
                    CornerRadius = 22,
                    Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                    Padding = new Padding(18)
                };
                dialog.Controls.Add(preferences);
                Label languageLabel = new Label
                {
                    Text = Localization.Get(language, "Language"),
                    Location = new Point(22, 15),
                    Size = new Size(520, 22),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(languageLabel);

                bool previousDeferred = deferLanguageChange;
                int previousLanguageIndex = languageSelector.SelectedIndex;
                deferLanguageChange = true;
                PopulateLanguageOptions(languageSelector, language);
                languageSelector.SelectedIndex = (int)language;
                languageSelector.Location = new Point(22, 42);
                languageSelector.Size = new Size(260, 36);
                languageSelector.BackColor = LiquidGlassTheme.Opaque(LiquidGlassTheme.GlassInset);
                languageSelector.ForeColor = LiquidGlassTheme.Text;
                languageSelector.Name = "ApplicationLanguageSelector";
                languageSelector.AccessibleName = Localization.Get(language, "Language");
                preferences.Controls.Add(languageSelector);

                Panel divider = new Panel { Location = new Point(22, 91), Size = new Size(540, 1), BackColor = LiquidGlassTheme.Stroke, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
                preferences.Controls.Add(divider);
                CheckBox startup = new CheckBox
                {
                    Text = Localization.Get(language, "StartWithWindows"),
                    Checked = IsRunAtWindowsStartupEnabled(),
                    AutoSize = false,
                    Location = new Point(22, 108),
                    Size = new Size(540, 30),
                    ForeColor = LiquidGlassTheme.Text,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(startup);
                CheckBox cleanupOnExit = new CheckBox
                {
                    Text = Localization.Get(language, "CleanTemporaryFilesOnExit"),
                    Checked = IsAutomaticCleanupOnExitEnabled(),
                    AutoSize = false,
                    Location = new Point(22, 150),
                    Size = new Size(540, 34),
                    ForeColor = LiquidGlassTheme.Text,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(cleanupOnExit);
                Label cleanupInfo = new Label
                {
                    Text = Localization.Get(language, "CleanTemporaryFilesOnExitDetails"),
                    Location = new Point(48, 184),
                    Size = new Size(506, 54),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = Color.Transparent,
                    AutoEllipsis = true
                };
                preferences.Controls.Add(cleanupInfo);
                CheckBox connectionAlerts = new CheckBox
                {
                    Text = Localization.Get(language, "ConnectionAlertsEnabled"),
                    Checked = IsConnectionAlertsEnabled(),
                    AutoSize = false,
                    Location = new Point(22, 245),
                    Size = new Size(540, 40),
                    ForeColor = LiquidGlassTheme.Text,
                    BackColor = Color.Transparent,
                    Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold)
                };
                preferences.Controls.Add(connectionAlerts);
                Label connectionAlertsInfo = new Label
                {
                    Text = Localization.Get(language, "ConnectionAlertsDetails"),
                    Location = new Point(48, 287),
                    Size = new Size(506, 70),
                    ForeColor = LiquidGlassTheme.SecondaryText,
                    BackColor = Color.Transparent,
                    AutoEllipsis = true
                };
                preferences.Controls.Add(connectionAlertsInfo);
                GlassButton save = new GlassButton { Text = Localization.Get(language, "Save"), Size = new Size(112, 38), Location = new Point(356, 477), BackColor = LiquidGlassTheme.Sapphire, ForeColor = Color.FromArgb(9, 15, 24), Font = new Font("Segoe UI Semibold", 9F, FontStyle.Bold), DialogResult = DialogResult.OK, Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
                GlassButton cancel = new GlassButton { Text = Localization.Get(language, "Cancel"), Size = new Size(112, 38), Location = new Point(480, 477), BackColor = LiquidGlassTheme.GlassInset, ForeColor = LiquidGlassTheme.Text, Font = new Font("Segoe UI", 9F), DialogResult = DialogResult.Cancel, Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
                dialog.Controls.Add(save);
                dialog.Controls.Add(cancel);
                dialog.AcceptButton = save;
                dialog.CancelButton = cancel;
                GlassWindowEffects.Attach(dialog, true);
                DialogResult result = DialogResult.Cancel;
                try { result = dialog.ShowDialog(this); }
                finally
                {
                    if (result != DialogResult.OK) languageSelector.SelectedIndex = previousLanguageIndex;
                    if (languageSelector.Parent == preferences) preferences.Controls.Remove(languageSelector);
                    deferLanguageChange = previousDeferred;
                }
                if (result == DialogResult.OK)
                {
                    try
                    {
                        SetRunAtWindowsStartup(startup.Checked);
                        using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\NetworkSystemMonitor"))
                        {
                            if (settings != null)
                            {
                                settings.SetValue("StartupConfigured", 1, RegistryValueKind.DWord);
                                settings.SetValue("AutoCleanupOnExit", cleanupOnExit.Checked ? 1 : 0, RegistryValueKind.DWord);
                                settings.SetValue("ConnectionAlertsEnabled", connectionAlerts.Checked ? 1 : 0, RegistryValueKind.DWord);
                            }
                        }
                        SavePreferredLanguage(LanguageFromIndex(languageSelector.SelectedIndex));
                        connectionAlertsEnabled = connectionAlerts.Checked;
                        connectionAlertTracker.ResetEpisode();
                        memoryPage.SetNetworkAlertsEnabled(connectionAlertsEnabled);
                        language = LanguageFromIndex(languageSelector.SelectedIndex);
                        GlassMessageDialog.SetLanguage(language);
                        ApplyLanguage();
                    }
                    catch (Exception ex)
                    {
                        GlassMessageDialog.Show(this, (ro ? "Nu am putut salva setările aplicației: " : "Could not save application settings: ") + ex.Message,
                            ro ? "Setări aplicație" : "Application settings", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                }
            }
        }
    }
}
