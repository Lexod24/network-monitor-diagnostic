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
    internal static partial class DiagnosticEngine
    {
        private static double? Average(IEnumerable<double> values)
        {
            List<double> list = values.ToList();
            if (list.Count == 0) return null;
            return list.Average();
        }

        private static string FormatLatencyStatistics(IEnumerable<double?> values, AppLanguage language)
        {
            LatencyStatistics stats = LatencyStatistics.Calculate(values);
            if (stats.Count == 0) return Localization.Get(language, "NoValue") + " (" + Localization.Get(language, "NoSuccessfulSamples") + ")";
            return String.Format(CultureInfo.InvariantCulture, "{0} {1:0.0}, {2} {3:0.0}, {4} {5:0.0}, {6} {7:0.0} ms, {8} {9}",
                Localization.Get(language, "Minimum"),
                stats.Minimum.Value, Localization.Get(language, "Median"), stats.Median.Value,
                Localization.Get(language, "P95"), stats.P95.Value, Localization.Get(language, "Maximum"), stats.Maximum.Value, Localization.Get(language, "Jitter"),
                stats.Jitter.HasValue ? stats.Jitter.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : Localization.Get(language, "NoValue"));
        }

        private static string FormatInterfaceStats(IList<Sample> samples, AppLanguage language)
        {
            string[] types = new string[] { "Wi-Fi", "Ethernet", "Tunnel", "Other", "Unavailable" };
            return String.Join(", ", types.Select(delegate(string type)
            {
                int count = samples.Count(delegate(Sample sample) { return String.Equals(sample.ActiveInterfaceType ?? "Unavailable", type, StringComparison.OrdinalIgnoreCase); });
                string displayType = language == AppLanguage.Romanian
                    ? type == "Tunnel" ? "Tunel" : type == "Other" ? "Alt tip" : type == "Unavailable" ? "Indisponibil" : type
                    : type;
                return displayType + " " + count.ToString(CultureInfo.InvariantCulture);
            }).ToArray());
        }

        private static string FormatInternetTargetStats(IList<Sample> samples, AppLanguage language)
        {
            string[] names = new string[] { "Cloudflare", "Google", "Quad9", "Cloudflare IPv6", "Google IPv6", "Quad9 IPv6" };
            List<string> formatted = new List<string>();
            foreach (string name in names)
            {
                int attempted = 0;
                int succeeded = 0;
                List<double?> latency = new List<double?>();
                foreach (Sample sample in samples)
                {
                    IList<InternetTargetObservation> targets = name.EndsWith("IPv6", StringComparison.Ordinal)
                        ? sample.Ipv6TargetResults : sample.InternetTargetResults;
                    if (targets == null) continue;
                    foreach (InternetTargetObservation result in targets.Where(delegate(InternetTargetObservation item) { return item != null && item.Name == name; }))
                    {
                        if (result.Status == "Unavailable") continue;
                        attempted++;
                        if (result.Status == "Success")
                        {
                            succeeded++;
                            latency.Add(result.LatencyMs);
                        }
                    }
                }
                LatencyStatistics stats = LatencyStatistics.Calculate(latency);
                formatted.Add(name + " " + succeeded.ToString(CultureInfo.InvariantCulture) + "/" + attempted.ToString(CultureInfo.InvariantCulture) +
                    (stats.Median.HasValue ? ", " + Localization.Get(language, "Median") + " " + stats.Median.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : ""));
            }
            return String.Join("; ", formatted.ToArray());
        }

        private static string FormatEndpointStats(IList<Sample> samples, bool https, AppLanguage language)
        {
            string[] hosts = https
                ? new string[] { "www.msftconnecttest.com", "www.google.com", "cp.cloudflare.com" }
                : new string[] { "www.microsoft.com", "www.google.com", "www.cloudflare.com" };
            List<string> output = new List<string>();
            foreach (string host in hosts)
            {
                int attempted = 0;
                int successful = 0;
                foreach (Sample sample in samples)
                {
                    string details = https ? sample.HttpsEndpointResults : sample.DnsEndpointResults;
                    if (String.IsNullOrEmpty(details) || details == "NotNeeded" || details == "NotChecked") continue;
                    foreach (string item in details.Split(';'))
                    {
                        int equals = item.IndexOf('=');
                        if (equals < 0 || !String.Equals(item.Substring(0, equals), host, StringComparison.OrdinalIgnoreCase)) continue;
                        attempted++;
                        string result = item.Substring(equals + 1);
                        if (result.StartsWith("Success", StringComparison.Ordinal)) successful++;
                    }
                }
                output.Add(host + " " + successful.ToString(CultureInfo.InvariantCulture) + "/" + attempted.ToString(CultureInfo.InvariantCulture));
            }
            return String.Join(", ", output.ToArray()) + (language == AppLanguage.Romanian ? " (reușite/încercări)" : " (success/attempts)");
        }

        private static double? AverageIntervalSeconds(IList<Sample> samples)
        {
            if (samples == null || samples.Count < 2) return null;
            double total = 0;
            for (int i = 1; i < samples.Count; i++)
                total += (samples[i].Timestamp - samples[i - 1].Timestamp).TotalSeconds;
            return total / (samples.Count - 1);
        }

        private static string Format(double? value, string suffix)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) + suffix : "n/a";
        }

        private static string FormatLocalized(double? value, string suffix, AppLanguage language)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) + suffix : Localization.Get(language, "NoValue");
        }
    }
}
