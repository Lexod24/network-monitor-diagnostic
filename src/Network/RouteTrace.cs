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
    internal static class RouteTrace
    {
        internal const string Target = "1.1.1.1";
        internal const string Ipv6Target = "2606:4700:4700::1111";
        private static readonly Regex HopLineRegex = new Regex(
            @"^\s*(?<hop>\d+)\s+(?<p1>\*|\d+(?:[\.,]\d+)?\s*\p{L}+)\s+(?<p2>\*|\d+(?:[\.,]\d+)?\s*\p{L}+)\s+(?<p3>\*|\d+(?:[\.,]\d+)?\s*\p{L}+)\s*(?<address>.*?)\s*$",
            RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        internal static string BuildArguments()
        {
            return BuildArguments(false);
        }

        internal static string BuildArguments(bool ipv6)
        {
            return "/d " + (ipv6 ? "/6" : "/4") + " /h 8 /w 350 " + (ipv6 ? Ipv6Target : Target);
        }

        internal static bool SelectIpv6Route(bool ipv4RouteAvailable, bool ipv6RouteAvailable)
        {
            return !ipv4RouteAvailable && ipv6RouteAvailable;
        }

        internal static List<RouteTraceHop> ParseHops(string output)
        {
            List<RouteTraceHop> hops = new List<RouteTraceHop>();
            if (String.IsNullOrWhiteSpace(output)) return hops;
            foreach (string line in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                Match match = HopLineRegex.Match(line);
                if (!match.Success) continue;
                int number;
                if (!Int32.TryParse(match.Groups["hop"].Value, NumberStyles.None, CultureInfo.InvariantCulture, out number)) continue;
                string probe1 = match.Groups["p1"].Value.Trim();
                string probe2 = match.Groups["p2"].Value.Trim();
                string probe3 = match.Groups["p3"].Value.Trim();
                bool responded = probe1 != "*" || probe2 != "*" || probe3 != "*";
                string address = match.Groups["address"].Value.Trim();
                if (!responded || address == "*") address = "";
                hops.Add(new RouteTraceHop { Number = number, Probe1 = probe1, Probe2 = probe2, Probe3 = probe3, Address = address, Responded = responded });
            }
            return hops;
        }

        internal static string Summarize(IList<RouteTraceHop> hops, string target, AppLanguage language)
        {
            if (hops == null || hops.Count == 0) return Localization.Get(language, "RouteTraceSummaryUnavailable");
            RouteTraceHop last = hops[hops.Count - 1];
            if (last.Responded && !String.IsNullOrWhiteSpace(last.Address) &&
                last.Address.IndexOf(target ?? "", StringComparison.OrdinalIgnoreCase) >= 0)
                return Localization.Get(language, "RouteTraceSummaryReached");
            if (!hops.Any(delegate(RouteTraceHop hop) { return hop.Responded; }))
                return Localization.Get(language, "RouteTraceSummaryNoReplies");
            return Localization.Get(language, "RouteTraceSummaryPartial");
        }

        internal static string SelectedTarget
        {
            get
            {
                bool ipv6 = SelectIpv6Route(NetworkProbe.GetBestInterfaceIndex(Target).HasValue, NetworkProbe.GetBestInterfaceIndex(Ipv6Target).HasValue);
                return ipv6 ? Ipv6Target : Target;
            }
        }

        internal static string Run(AppLanguage language)
        {
            string executable = Path.Combine(Environment.SystemDirectory, "tracert.exe");
            if (!File.Exists(executable)) return Localization.Get(language, "WindowsTraceUnavailable");
            bool ipv6 = SelectIpv6Route(NetworkProbe.GetBestInterfaceIndex(Target).HasValue, NetworkProbe.GetBestInterfaceIndex(Ipv6Target).HasValue);
            ProcessStartInfo info = new ProcessStartInfo(executable, BuildArguments(ipv6));
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.GetEncoding(CultureInfo.CurrentCulture.TextInfo.OEMCodePage);
            info.StandardErrorEncoding = info.StandardOutputEncoding;
            using (Process process = Process.Start(info))
            {
                if (!process.WaitForExit(12000))
                {
                    try { process.Kill(); } catch { }
                    try { process.WaitForExit(1000); } catch { }
                    return Localization.Get(language, "WindowsTraceTimeout");
                }
                string output = process.StandardOutput.ReadToEnd();
                string error = process.StandardError.ReadToEnd();
                if (String.IsNullOrWhiteSpace(output)) output = error;
                return String.IsNullOrWhiteSpace(output) ? Localization.Get(language, "WindowsTraceEmpty") : output.Trim();
            }
        }
    }
}
