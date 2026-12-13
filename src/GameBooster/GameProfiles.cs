using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal sealed class GameProfiles
    {
        private readonly IGameSettings settings;
        private readonly Dictionary<string, string> profileNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> profiles = new List<string>();
        internal List<string> Items { get { return profiles; } }

        internal GameProfiles(IGameSettings settings) { this.settings = settings; }

        internal void Load(bool enableSessionMonitoring)
        {
            try
            {
                string[] saved = settings.Read("Executables", null) as string[];
                profiles.AddRange(NormalizeProfiles(saved));
                string[] names = settings.Read("ProfileDisplayNames", null) as string[];
                foreach (string entry in names ?? new string[0])
                {
                    int separator = entry.IndexOf('\t');
                    if (separator <= 0 || separator == entry.Length - 1) continue;
                    string savedPath = entry.Substring(0, separator);
                    if (profiles.Exists(value => GameDetection.Matches(value, savedPath)))
                        profileNames[savedPath] = entry.Substring(separator + 1);
                }
                if (profiles.Count == 0)
                {
                    string legacy = settings.Read("Executable", "") as string;
                    profiles.AddRange(NormalizeProfiles(new[] { legacy }));
                    if (profiles.Count > 0 && enableSessionMonitoring) SaveProfiles();
                }
            }
            catch (Exception ex) { if (!GameSettings.IsRegistryError(ex)) throw; }
        }

        internal bool ReadPriorityBoostSetting()
        {
            return ReadBoostSetting("TemporaryAboveNormalPriority");
        }
        internal bool ReadPowerPlanSetting()
        {
            return ReadBoostSetting("TemporaryHighPerformancePlan");
        }

        internal bool ReadBoostSetting(string name)
        {
            try { return ResolveBoostSetting(settings.Read(name, null)); }
            catch (Exception ex) { if (!GameSettings.IsRegistryError(ex)) throw; return false; }
        }

        internal static bool ResolveBoostSetting(object saved)
        {
            if (saved == null) return true;
            int value;
            return Int32.TryParse(Convert.ToString(saved, CultureInfo.InvariantCulture), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value) && value == 1;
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
            settings.Write("Executables", profiles.ToArray(), RegistryValueKind.MultiString);
            try
            {
                settings.Write("Executable", "", RegistryValueKind.String);
                settings.Write("ProfileDisplayNames", profiles.Where(profileNames.ContainsKey)
                    .Select(value => value + "\t" + profileNames[value]).ToArray(), RegistryValueKind.MultiString);
            }
            catch (Exception ex) { if (!GameSettings.IsRegistryError(ex)) throw; }
        }

        internal string ProfileDisplayName(string executable)
        {
            string name;
            return profileNames.TryGetValue(executable, out name) ? name : Path.GetFileNameWithoutExtension(executable);
        }

        internal void Add(string value, string displayName)
        {
            bool added = !profiles.Exists(existing => GameDetection.Matches(existing, value));
            string previousName;
            profileNames.TryGetValue(value, out previousName);
            if (added) profiles.Add(value);
            if (!String.IsNullOrWhiteSpace(displayName))
                profileNames[value] = displayName.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ').Trim();
            try { SaveProfiles(); }
            catch (Exception)
            {
                if (added) profiles.Remove(value);
                if (previousName == null) profileNames.Remove(value);
                else profileNames[value] = previousName;
                throw;
            }
        }

        internal bool Remove(string path)
        {
            int index = profiles.FindIndex(existing => GameDetection.Matches(existing, path));
            if (index < 0) return false;
            string removed = profiles[index];
            profiles.RemoveAt(index);
            try { SaveProfiles(); }
            catch { profiles.Insert(index, removed); throw; }
            profileNames.Remove(removed);
            return true;
        }
    }
}
