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
    {        // Existing catalog and discovery callers use these internal entry points.
        internal static class ProcessPath
        {
            internal static string Read(int pid) { return NetworkMonitorApp.ProcessPath.Read(pid); }
        }

        internal static bool Matches(string configured, string running)
        {
            return GameDetection.Matches(configured, running);
        }

        private sealed class ProfileItem
        {
            internal string Path;
            internal string Name;
            public override string ToString() { return Name; }
        }

        private void RefreshSelector(string selectedPath)
        {
            updatingSelector = true;
            try
            {
                gameSelector.Items.Clear();
                var nameCounts = profiles.GroupBy(catalog.ProfileDisplayName, StringComparer.CurrentCultureIgnoreCase)
                    .ToDictionary(group => group.Key, group => group.Count(), StringComparer.CurrentCultureIgnoreCase);
                foreach (string savedPath in profiles)
                {
                    string name = catalog.ProfileDisplayName(savedPath);
                    if (nameCounts[name] > 1)
                        name += "  ·  " + savedPath;
                    gameSelector.Items.Add(new ProfileItem { Path = savedPath, Name = name });
                }
                int selected = profiles.FindIndex(delegate(string item) { return GameDetection.Matches(item, selectedPath); });
                gameSelector.SelectedIndex = selected;
                path = selected >= 0 ? profiles[selected] : null;
            }
            finally { updatingSelector = false; }
        }

        private void AddProfile(string value, string displayName)
        {
            if (Active || String.IsNullOrWhiteSpace(value) || !runtime.Exists(value) ||
                !String.Equals(Path.GetExtension(value), ".exe", StringComparison.OrdinalIgnoreCase)) return;
            try { catalog.Add(value, displayName); }
            catch (Exception ex) { status.Text = ex.Message; return; }
            RefreshSelector(value);
            profileRevision++;
            runtimePaths.Remove(value);
            if (Visible) Render();
            Poll();
        }

        private void RemoveSelectedProfile()
        {
            if (Active || String.IsNullOrWhiteSpace(path)) return;
            try { if (!catalog.Remove(path)) return; }
            catch (Exception ex) { status.Text = ex.Message; return; }
            profileRevision++;
            runtimePaths.Remove(path);
            RefreshSelector(profiles.Count > 0 ? profiles[0] : null);
            if (Visible) Render();
            timer.Enabled = profiles.Count > 0 || powerPlan.Original.HasValue;
        }
    }
}
