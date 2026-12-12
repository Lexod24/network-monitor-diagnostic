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
    internal static partial class NetworkProbe
    {
        private const int LatencySpikeMinimumMs = 150;
        private const int LatencySpikeMinimumSamples = 3;
        internal const int LatencySpikeHistorySamples = 12;
        private const int LatencySpikeDeltaMs = 50;
        private const double LatencySpikeRelativeIncrease = 0.5;

        private static double? RollingLoss(List<Sample> samples, Func<Sample, string> status)
        {
            List<string> attempted = samples.Select(status).Where(delegate(string value)
            {
                return value != "Unavailable" && value != "NoGateway" && value != "NotChecked";
            }).ToList();
            if (attempted.Count == 0) return null;
            int failed = attempted.Count(delegate(string value) { return value != "Success"; });
            return Math.Round(100.0 * failed / attempted.Count, 1);
        }

        internal static bool IsLatencySpike(double? currentMs, IEnumerable<double?> history)
        {
            if (!currentMs.HasValue || currentMs.Value < LatencySpikeMinimumMs) return false;
            List<double> baseline = (history ?? Enumerable.Empty<double?>()).Where(delegate(double? value) { return value.HasValue; })
                .Select(delegate(double? value) { return value.Value; }).OrderBy(delegate(double value) { return value; }).ToList();
            if (baseline.Count < LatencySpikeMinimumSamples) return false;
            double median = baseline.Count % 2 == 0
                ? (baseline[baseline.Count / 2 - 1] + baseline[baseline.Count / 2]) / 2.0
                : baseline[baseline.Count / 2];
            double requiredIncrease = Math.Max(LatencySpikeDeltaMs, median * LatencySpikeRelativeIncrease);
            return currentMs.Value >= median + requiredIncrease;
        }
    }
}
