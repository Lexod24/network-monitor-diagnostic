using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed partial class MemoryManagementPage
    {
        internal NotifyIcon NotificationIcon { get { return notificationIcon; } }

        internal void SetNetworkAlertsEnabled(bool enabled)
        {
            networkAlertsEnabled = enabled;
            UpdateNotificationIconVisibility();
        }

        internal void ShowConnectionAlert(string title, string message)
        {
            if (!networkAlertsEnabled || notificationIcon == null) return;
            notificationIcon.BalloonTipTitle = title ?? String.Empty;
            string text = message ?? String.Empty;
            notificationIcon.BalloonTipText = text.Length > 240 ? text.Substring(0, 237) + "..." : text;
            notificationIcon.ShowBalloonTip(5000);
        }

        private void UpdateNotificationIconVisibility()
        {
            if (notificationIcon != null) notificationIcon.Visible = showNotifications.Checked || networkAlertsEnabled;
        }

        private static Icon CreateNotificationIcon()
        {
            try
            {
                Icon applicationIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (applicationIcon != null) return applicationIcon;
            }
            catch { }
            return (Icon)SystemIcons.Application.Clone();
        }
    }
}
