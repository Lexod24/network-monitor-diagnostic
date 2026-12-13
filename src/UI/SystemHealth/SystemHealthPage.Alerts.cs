using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed partial class SystemHealthPage
    {
        private void CheckAlert(string key, int severity, string message)
        {
            alerts.Check(key, severity, delegate
            {
                notifications.BalloonTipTitle = language == AppLanguage.Romanian ? "Network & System Monitor · Alertă" : "Network & System Monitor · Alert";
                notifications.BalloonTipText = HardwareText.Balloon(message);
                notifications.ShowBalloonTip(5000);
            });
        }
    }
}
