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
        private void CheckForUpdatesOnStartup()
        {
            if (updateCheckStarted) return;
            updateCheckStarted = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateManifest update = null;
                try { update = updates.Check(); }
                catch { }
                SafeBeginInvoke(delegate
                {
                    updateCheckStarted = false;
                    if (IsDisposed || update == null || updateInstallStarted) return;
                    bool notify = offers.Receive(update, monitoring);
                    if (monitoring)
                    {
                        if (notify)
                            GlassMessageDialog.Show(this, Localization.Get(language, "UpdateDuringMonitoring"), Localization.Get(language, "UpdateAvailableTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                        return;
                    }
                    OfferPendingUpdate();
                });
            });
        }

        private void OfferPendingUpdate()
        {
            UpdateManifest update = offers.Take(monitoring, updateInstallStarted);
            if (update == null) return;
            OfferUpdate(update);
        }

        private void OfferUpdate(UpdateManifest update)
        {
            if (IsDisposed || update == null) return;
            if (monitoring)
            {
                offers.Defer(update);
                GlassMessageDialog.Show(this, Localization.Get(language, "UpdateDuringMonitoring"), Localization.Get(language, "UpdateAvailableTitle"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            using (var offer = new UpdateOfferForm(language, update.Version))
                if (offer.ShowDialog(this) != DialogResult.Yes) return;
            if (updateInstallStarted) return;
            updateInstallStarted = true;
            startStopButton.Enabled = loadLatencyButton.Enabled = false;
            updateProgressVersion = update.Version;
            SetUpdateProgress(UpdateProgressStage.Downloading);

            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string staged = updates.Stage(update, stage => SafeBeginInvoke(delegate
                    {
                        if (!IsDisposed && updateInstallStarted && updateProgressStage == UpdateProgressStage.Downloading)
                            SetUpdateProgress(stage);
                    }));
                    SafeBeginInvoke(delegate
                    {
                        if (IsDisposed) return;
                        try
                        {
                            updates.Apply(staged);
                            SetUpdateProgress(UpdateProgressStage.Restarting);
                            Close();
                        }
                        catch (Exception ex)
                        {
                            ShowUpdateFailure(update, ex);
                        }
                    });
                }
                catch (Exception ex)
                {
                    SafeBeginInvoke(delegate
                    {
                        if (IsDisposed) return;
                        ShowUpdateFailure(update, ex);
                    });
                }
            });
        }

        private void SetUpdateProgress(UpdateProgressStage stage)
        {
            updateProgressStage = stage;
            updateProgress.Render(language, updateProgressStage, updateProgressVersion);
        }

        private void ShowUpdateFailure(UpdateManifest update, Exception error)
        {
            updateInstallStarted = false;
            offers.Retry(update);
            SetUpdateProgress(UpdateProgressStage.Hidden);
            startStopButton.Enabled = !awaitingInitialSample && !reportPreparing;
            loadLatencyButton.Enabled = !loadLatencyInProgress && !reportPreparing;
            GlassMessageDialog.Show(this, Localization.Format(language, "UpdateFailed", error.Message),
                Localization.Get(language, "UpdateFailureTitle"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
