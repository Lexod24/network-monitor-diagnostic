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
    internal static class ApplicationPreferences
    {
        internal static void EnsureDefaultStartupSetting()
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

        internal static AppLanguage LoadPreferredLanguage()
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

        internal static void SavePreferredLanguage(AppLanguage selectedLanguage)
        {
            using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\NetworkSystemMonitor"))
            {
                if (settings == null) throw new InvalidOperationException("Could not open the current user's application settings.");
                settings.SetValue("Language", selectedLanguage.ToString(), RegistryValueKind.String);
            }
        }

        internal static bool IsRunAtWindowsStartupEnabled()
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

        internal static void SetRunAtWindowsStartup(bool enabled)
        {
            using (RegistryKey run = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            {
                if (run == null) throw new InvalidOperationException("Could not open the current user's startup settings.");
                if (enabled) run.SetValue("NetworkSystemMonitor", "\"" + Application.ExecutablePath + "\"", RegistryValueKind.String);
                else run.DeleteValue("NetworkSystemMonitor", false);
            }
        }

        internal static bool IsAutomaticCleanupOnExitEnabled()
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

        internal static bool IsConnectionAlertsEnabled()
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
    }
}
