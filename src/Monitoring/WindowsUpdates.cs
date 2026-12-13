using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal interface IMonitorUpdates
    {
        UpdateManifest Check();
        string Stage(UpdateManifest update, Action<UpdateProgressStage> progress);
        void Apply(string staged);
    }

    internal sealed class WindowsUpdates : IMonitorUpdates
    {
        public UpdateManifest Check() { return AutoUpdater.CheckForUpdate(); }
        public string Stage(UpdateManifest update, Action<UpdateProgressStage> progress)
        {
            return AutoUpdater.DownloadAndExtract(update, progress);
        }
        public void Apply(string staged)
        {
            AutoUpdater.StartApplyAndExit(staged, Process.GetCurrentProcess().Id, Application.ExecutablePath);
        }
    }
}
