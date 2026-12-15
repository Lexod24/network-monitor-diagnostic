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
    internal enum ProbeFailureKind { None = 0, Timeout, TlsOrCertificate, Other }

    internal sealed class ProbeResult
    {
        public string Status;
        public ProbeFailureKind FailureKind = ProbeFailureKind.None;
        public double? LatencyMs;
        public bool UsedProxy;
    }
}
