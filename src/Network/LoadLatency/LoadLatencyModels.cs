using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace NetworkMonitorApp
{
    internal sealed class LoadLatencySessionMarker
    {
        internal DateTimeOffset Timestamp;
        internal string Kind;
        internal string Outcome;
    }

    internal sealed class LoadLatencyResult
    {
        internal string Outcome;
        internal double? UnloadedLatencyMs;
        internal double? DownloadLoadedLatencyMs;
        internal double? UploadLoadedLatencyMs;
        internal double? DownloadMbps;
        internal double? UploadMbps;
        internal int PayloadBytes;
        internal double DurationSeconds;
    }

    internal sealed class LoadLatencyRequestBudget
    {
        internal int DownloadRequests;
        internal int UploadRequests;
        internal int ZeroByteRequests;
        internal long PayloadBytes;
    }
}
