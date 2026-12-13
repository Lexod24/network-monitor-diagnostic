using System;
using Microsoft.Win32;
using System.IO;

namespace NetworkMonitorApp
{
    internal interface IGameSettings
    {
        string MachineName { get; }
        object Read(string name, object fallback);
        void Write(string name, object value, RegistryValueKind kind);
        void Delete(string name);
    }

    internal sealed class GameSettings : IGameSettings
    {
        private const string Key = @"HKEY_CURRENT_USER\Software\NetworkSystemMonitor\GameBooster";
        public string MachineName { get { return Environment.MachineName; } }
        public object Read(string name, object fallback) { return Registry.GetValue(Key, name, fallback); }
        public void Write(string name, object value, RegistryValueKind kind)
        {
            Registry.SetValue(Key, name, value, kind);
        }

        public void Delete(string name)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\NetworkSystemMonitor\GameBooster", true))
                if (key != null) key.DeleteValue(name, false);
        }

        internal static bool IsRegistryError(Exception error)
        {
            return error is System.Security.SecurityException || error is UnauthorizedAccessException || error is IOException;
        }
    }
}
