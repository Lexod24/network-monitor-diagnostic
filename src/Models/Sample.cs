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
    internal sealed class Sample
    {
        public DateTimeOffset Timestamp;
        public string WifiState;
        public int? WifiSignalPercent;
        public int? WifiChannel;
        public string WifiBand;
        public string WifiRadioType;
        public double? WifiReceiveRateMbps;
        public double? WifiTransmitRateMbps;
        public string WifiSignalSource;
        public string WifiSignalPrecision;
        public string WifiChannelSource;
        public string WifiChannelPrecision;
        public string WifiBandSource;
        public string WifiBandPrecision;
        public string WifiRadioSource;
        public string WifiRadioPrecision;
        public string WifiRateSource;
        public string WifiRatePrecision;
        public string WifiSsid; // memory only; excluded from CSV and AI
        public string WifiBssid; // memory only; excluded from CSV and AI
        public string GatewayPingStatus;
        public double? GatewayLatencyMs;
        public double? GatewayLossPct;
        public string InternetPingStatus;
        public double? InternetLatencyMs;
        public double? InternetLossPct;
        public List<InternetTargetObservation> InternetTargetResults;
        public double? Ipv6LatencyMs;
        public List<InternetTargetObservation> Ipv6TargetResults;
        public int? InternetTargetSucceeded;
        public int? InternetTargetAttempted;
        public string ActiveInterfaceType;
        public bool ActiveInterfaceChanged;
        public bool WifiRelevant;
        public bool HttpsUsedProxy;
        public bool CaptivePortalSuspected;
        public long? NetworkBytesReceived;
        public long? NetworkBytesSent;
        public double? DownloadMbps;
        public double? UploadMbps;
        public string NetworkInterfaceId; // retained only in memory to detect adapter switches; never written to logs or sent to AI
        public string HttpsStatus;
        public double? HttpsLatencyMs;
        public string HttpsEndpointResults;
        public int? HttpsSucceeded;
        public int? HttpsAttempted;
        public string DnsStatus;
        public double? DnsLatencyMs;
        public string DnsEndpointResults;
        public int? DnsSucceeded;
        public int? DnsAttempted;
        public string Connectivity;
        public string Events;
        public List<WindowsEventObservation> WindowsEventMarkers = new List<WindowsEventObservation>();
        public string WindowsEventAccess;
    }
}
