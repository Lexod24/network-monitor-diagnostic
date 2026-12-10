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
    internal sealed class WifiTelemetry
    {
        public int? SignalPercent;
        public int? Channel;
        public string Band;
        public string RadioType;
        public double? ReceiveRateMbps;
        public double? TransmitRateMbps;
        public string SignalSource;
        public string SignalPrecision;
        public string ChannelSource;
        public string ChannelPrecision;
        public string BandSource;
        public string BandPrecision;
        public string RadioSource;
        public string RadioPrecision;
        public string RateSource;
        public string RatePrecision;
        public string Ssid;
        public string Bssid;
        public bool AccessPointChanged;
    }
}
