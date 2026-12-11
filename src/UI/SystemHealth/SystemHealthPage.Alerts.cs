using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed partial class SystemHealthPage
    {
        private void CheckAlert(string key, int severity, string message)
        {
            int previous; alertLevels.TryGetValue(key, out previous);
            DateTime last; alertTimes.TryGetValue(key, out last);
            DateTime now = DateTime.UtcNow;
            if (HardwareAlertPolicy.ShouldNotify(previous, severity, last, now, TimeSpan.FromMinutes(30)))
            {
                notifications.BalloonTipTitle = language == AppLanguage.Romanian ? "Network & System Monitor · Alertă" : "Network & System Monitor · Alert";
                notifications.BalloonTipText = message.Length > 240 ? message.Substring(0, 237) + "..." : message;
                notifications.ShowBalloonTip(5000);
                alertTimes[key] = now;
            }
            alertLevels[key] = severity;
        }

        private sealed class HardwareAlert { internal string Key; internal int Severity; internal string Message; }
    }
}
