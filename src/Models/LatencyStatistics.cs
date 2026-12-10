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
    internal sealed class LatencyStatistics
    {
        public int Count;
        public double? Minimum;
        public double? Median;
        public double? P95;
        public double? Maximum;
        public double? Jitter;

        public static LatencyStatistics Calculate(IEnumerable<double?> values)
        {
            List<double?> sequence = values.ToList();
            List<double> samples = sequence.Where(delegate(double? value) { return value.HasValue && !Double.IsNaN(value.Value) && !Double.IsInfinity(value.Value) && value.Value >= 0; })
                .Select(delegate(double? value) { return value.Value; }).ToList();
            if (samples.Count == 0) return new LatencyStatistics();
            List<double> ordered = samples.OrderBy(delegate(double value) { return value; }).ToList();
            double jitterTotal = 0;
            int jitterIntervals = 0;
            double? previous = null;
            foreach (double? value in sequence)
            {
                if (!value.HasValue || Double.IsNaN(value.Value) || Double.IsInfinity(value.Value) || value.Value < 0) { previous = null; continue; }
                if (previous.HasValue) { jitterTotal += Math.Abs(value.Value - previous.Value); jitterIntervals++; }
                previous = value;
            }
            double median = ordered.Count % 2 == 0 ? (ordered[ordered.Count / 2 - 1] + ordered[ordered.Count / 2]) / 2.0 : ordered[ordered.Count / 2];
            int p95Index = Math.Max(0, (int)Math.Ceiling(0.95 * ordered.Count) - 1);
            return new LatencyStatistics
            {
                Count = samples.Count,
                Minimum = ordered[0],
                Median = median,
                P95 = ordered[p95Index],
                Maximum = ordered[ordered.Count - 1],
                Jitter = jitterIntervals > 0 ? (double?)(jitterTotal / jitterIntervals) : null
            };
        }
    }
}
