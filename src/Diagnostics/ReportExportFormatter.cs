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
    internal static class ReportExportFormatter
    {
        internal static string BuildPreview(string report, IList<Sample> samples, bool discloseWifiIdentifiers, AppLanguage language)
        {
            string value = report ?? String.Empty;
            if (!discloseWifiIdentifiers) return value;
            Sample latest = (samples ?? new List<Sample>()).LastOrDefault(delegate(Sample item)
            {
                return item != null && (!String.IsNullOrWhiteSpace(item.WifiSsid) || !String.IsNullOrWhiteSpace(item.WifiBssid));
            });
            if (latest == null) return value;
            bool ro = language == AppLanguage.Romanian;
            return value + Environment.NewLine + Environment.NewLine +
                (ro ? "Identificatori Wi-Fi dezvăluiți la cererea utilizatorului:" : "Wi-Fi identifiers disclosed at the user's request:") + Environment.NewLine +
                "SSID: " + (latest.WifiSsid ?? String.Empty) + Environment.NewLine + "BSSID: " + (latest.WifiBssid ?? String.Empty);
        }
    }
}
