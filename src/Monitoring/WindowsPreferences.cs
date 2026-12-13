using System;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal interface IMonitorPreferences
    {
        void EnsureDefaultStartupSetting();
        AppLanguage LoadPreferredLanguage();
        bool IsRunAtWindowsStartupEnabled();
        bool IsAutomaticCleanupOnExitEnabled();
        bool IsConnectionAlertsEnabled();
        void Save(bool startup, bool cleanup, bool alerts, AppLanguage language);
    }

    internal sealed class WindowsPreferences : IMonitorPreferences
    {
        public void EnsureDefaultStartupSetting() { ApplicationPreferences.EnsureDefaultStartupSetting(); }
        public AppLanguage LoadPreferredLanguage() { return ApplicationPreferences.LoadPreferredLanguage(); }
        public bool IsRunAtWindowsStartupEnabled() { return ApplicationPreferences.IsRunAtWindowsStartupEnabled(); }
        public bool IsAutomaticCleanupOnExitEnabled() { return ApplicationPreferences.IsAutomaticCleanupOnExitEnabled(); }
        public bool IsConnectionAlertsEnabled() { return ApplicationPreferences.IsConnectionAlertsEnabled(); }

        public void Save(bool startup, bool cleanup, bool alerts, AppLanguage language)
        {
            ApplicationPreferences.SetRunAtWindowsStartup(startup);
            using (RegistryKey settings = Registry.CurrentUser.CreateSubKey(@"Software\NetworkSystemMonitor"))
            {
                if (settings != null)
                {
                    settings.SetValue("StartupConfigured", 1, RegistryValueKind.DWord);
                    settings.SetValue("AutoCleanupOnExit", cleanup ? 1 : 0, RegistryValueKind.DWord);
                    settings.SetValue("ConnectionAlertsEnabled", alerts ? 1 : 0, RegistryValueKind.DWord);
                }
            }
            ApplicationPreferences.SavePreferredLanguage(language);
        }
    }
}
