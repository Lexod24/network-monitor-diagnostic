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
    internal static class LoadLatencyAnalysis
    {
        internal static LoadLatencyComparison Compare(IList<Sample> samples)
        {
            List<Sample> quiet = (samples ?? new List<Sample>()).Where(delegate(Sample s)
            {
                return s.InternetLatencyMs.HasValue && s.DownloadMbps.HasValue && s.UploadMbps.HasValue && s.DownloadMbps.Value < 0.25 && s.UploadMbps.Value < 0.25;
            }).ToList();
            List<Sample> active = (samples ?? new List<Sample>()).Where(delegate(Sample s)
            {
                return s.InternetLatencyMs.HasValue && s.DownloadMbps.HasValue && s.UploadMbps.HasValue && (s.DownloadMbps.Value >= 1.0 || s.UploadMbps.Value >= 1.0);
            }).ToList();
            return new LoadLatencyComparison
            {
                QuietSamples = quiet.Count,
                ActiveSamples = active.Count,
                QuietMedianMs = quiet.Count < 3 ? (double?)null : Median(quiet.Select(delegate(Sample s) { return s.InternetLatencyMs.Value; })),
                ActiveMedianMs = active.Count < 3 ? (double?)null : Median(active.Select(delegate(Sample s) { return s.InternetLatencyMs.Value; })),
                GatewayQuietMedianMs = quiet.Count(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; }) < 3 ? (double?)null : Median(quiet.Where(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; }).Select(delegate(Sample s) { return s.GatewayLatencyMs.Value; })),
                GatewayActiveMedianMs = active.Count(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; }) < 3 ? (double?)null : Median(active.Where(delegate(Sample s) { return s.GatewayLatencyMs.HasValue; }).Select(delegate(Sample s) { return s.GatewayLatencyMs.Value; }))
            };
        }

        private static double Median(IEnumerable<double> values)
        {
            List<double> ordered = values.OrderBy(delegate(double value) { return value; }).ToList();
            if (ordered.Count == 0) return 0;
            return ordered.Count % 2 == 0 ? (ordered[ordered.Count / 2 - 1] + ordered[ordered.Count / 2]) / 2.0 : ordered[ordered.Count / 2];
        }
    }
}
