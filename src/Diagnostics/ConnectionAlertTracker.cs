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
    internal sealed class ConnectionAlertTracker
    {
        private static readonly TimeSpan MaximumSampleGap = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan OutageNotificationCooldown = TimeSpan.FromMinutes(5);
        private DateTimeOffset? previousSample;
        private DateTimeOffset? lastOutageNotification;
        private int outageStreak;
        private int recoveryStreak;
        private bool outageActive;
        private bool outageNotificationSent;

        internal ConnectionAlertKind Observe(string state, DateTimeOffset timestamp, bool enabled)
        {
            if (!enabled) { ResetEpisode(); lastOutageNotification = null; return ConnectionAlertKind.None; }
            if (previousSample.HasValue && (timestamp <= previousSample.Value || timestamp - previousSample.Value > MaximumSampleGap))
            {
                outageStreak = 0;
                recoveryStreak = 0;
            }
            previousSample = timestamp;
            if (String.Equals(state, "OutageSuspected", StringComparison.OrdinalIgnoreCase))
            {
                outageStreak++;
                recoveryStreak = 0;
                if (!outageActive && outageStreak >= 2)
                {
                    outageActive = true;
                    TimeSpan sinceLastAlert = lastOutageNotification.HasValue ? timestamp - lastOutageNotification.Value : OutageNotificationCooldown;
                    outageNotificationSent = !lastOutageNotification.HasValue || sinceLastAlert < TimeSpan.Zero || sinceLastAlert >= OutageNotificationCooldown;
                    if (outageNotificationSent)
                    {
                        lastOutageNotification = timestamp;
                        return ConnectionAlertKind.OutageStarted;
                    }
                }
                return ConnectionAlertKind.None;
            }
            outageStreak = 0;
            bool normal = String.Equals(state, "Connected", StringComparison.OrdinalIgnoreCase) || String.Equals(state, "OK", StringComparison.OrdinalIgnoreCase);
            if (!normal)
            {
                recoveryStreak = 0;
                return ConnectionAlertKind.None;
            }
            if (!outageActive) { recoveryStreak = 0; return ConnectionAlertKind.None; }
            recoveryStreak++;
            if (recoveryStreak < 2) return ConnectionAlertKind.None;
            bool notifyRecovery = outageNotificationSent;
            outageActive = false;
            outageNotificationSent = false;
            recoveryStreak = 0;
            return notifyRecovery ? ConnectionAlertKind.Recovered : ConnectionAlertKind.None;
        }

        internal void ResetEpisode()
        {
            previousSample = null;
            outageStreak = 0;
            recoveryStreak = 0;
            outageActive = false;
            outageNotificationSent = false;
        }
    }
}
