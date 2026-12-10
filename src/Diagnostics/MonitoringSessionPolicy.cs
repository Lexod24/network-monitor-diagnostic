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
    internal static class MonitoringSessionPolicy
    {
        internal static bool CanStop(bool isMonitoring, bool initialSampleCaptured)
        {
            return isMonitoring && initialSampleCaptured;
        }

        internal static bool ShouldAcceptToggle(long previousActionTicks, long currentActionTicks, long frequency, int doubleClickMilliseconds)
        {
            if (previousActionTicks <= 0 || currentActionTicks < previousActionTicks || frequency <= 0) return true;
            double minimumInterval = frequency * Math.Max(0, doubleClickMilliseconds) / 1000.0;
            return currentActionTicks - previousActionTicks >= minimumInterval;
        }
    }
}
