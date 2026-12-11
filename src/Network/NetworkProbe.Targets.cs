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
        internal static ProbeResult AggregateInternetTargets(IList<InternetTargetObservation> results)
        {
            if (results == null || results.Count == 0) return new ProbeResult { Status = "Unavailable", LatencyMs = null };
            List<double> successfulLatencies = results.Where(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success" && result.LatencyMs.HasValue; })
                .Select(delegate(InternetTargetObservation result) { return result.LatencyMs.Value; }).OrderBy(delegate(double value) { return value; }).ToList();
            int successes = results.Count(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; });
            string status = successes == 0 ? "AllFailed" : (successes == results.Count ? "Success" : (successes >= 2 ? "Success" : "Partial"));
            double? latency = null;
            if (successfulLatencies.Count > 0)
                latency = successfulLatencies.Count % 2 == 0
                    ? (successfulLatencies[successfulLatencies.Count / 2 - 1] + successfulLatencies[successfulLatencies.Count / 2]) / 2.0
                    : successfulLatencies[successfulLatencies.Count / 2];
            return new ProbeResult { Status = status, LatencyMs = latency };
        }

        private static double? RollingTargetLoss(IList<Sample> samples)
        {
            int attempted = 0;
            int failed = 0;
            foreach (Sample sample in samples)
            {
                if (sample.InternetTargetResults != null && sample.InternetTargetResults.Count > 0)
                {
                    attempted += sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; });
                    failed += sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable" && result.Status != "Success"; });
                }
                else if (sample.InternetPingStatus != "Unavailable" && sample.InternetPingStatus != "NoGateway" && sample.InternetPingStatus != "NotChecked")
                {
                    attempted++;
                    if (sample.InternetPingStatus != "Success") failed++;
                }
            }
            return attempted == 0 ? (double?)null : Math.Round(100.0 * failed / attempted, 1);
        }

        internal static string FormatInternetTargets(IList<InternetTargetObservation> results, AppLanguage language)
        {
            if (results == null || results.Count == 0) return Localization.Get(language, "Unavailable");
            return String.Join("; ", results.Select(delegate(InternetTargetObservation result)
            {
                string state = result.Status == "Success" && result.LatencyMs.HasValue
                    ? result.LatencyMs.Value.ToString("0", CultureInfo.InvariantCulture) + " ms"
                    : Localization.Status(language, result.Status);
                return result.Name + " " + state;
            }).ToArray());
        }

        internal static string FormatInternetTargets(IList<InternetTargetObservation> ipv4, IList<InternetTargetObservation> ipv6, AppLanguage language)
        {
            string v4 = FormatInternetTargets(ipv4, language);
            string v6 = FormatInternetTargets(ipv6, language);
            if (ipv4 == null || ipv4.Count == 0) return "IPv6: " + v6;
            if (ipv6 == null || ipv6.Count == 0) return "IPv4: " + v4;
            return "IPv4: " + v4 + "; IPv6: " + v6;
        }
    }
}
