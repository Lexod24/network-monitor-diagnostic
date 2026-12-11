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
    }
}
