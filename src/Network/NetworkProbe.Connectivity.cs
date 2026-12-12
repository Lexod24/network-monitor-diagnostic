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
        internal static string DetermineConnectivity(Sample sample)
        {
            int targetSuccesses = CountExternalSuccesses(sample);
            bool internetReachable = targetSuccesses > 0 || sample.HttpsStatus == "Success" || sample.CaptivePortalSuspected;
            if (!internetReachable) return "OutageSuspected";
            string[] events = (sample.Events ?? "").Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
            bool actionableEvent = events.Any(delegate(string code)
            {
                return code == "WiFiDisconnected" || code == "DNSFailure" || code == "GatewayLatencySpike" ||
                    code == "InternetLatencySpike" || code == "HTTPSLatencySpike" || code == "CaptivePortalSuspected";
            });
            if (actionableEvent || sample.DnsStatus == "AllFailed") return "Degraded";
            if (events.Any(delegate(string code)
            {
                return code == "InternetTargetDisagreement" || code == "IPv6TargetDisagreement" ||
                    code == "HTTPSProbeDisagreement" || code == "DNSProbeDisagreement" ||
                    code == "ICMPUnavailableHTTPSOk";
            })) return "Partial";
            return "OK";
        }

        internal static int CountExternalSuccesses(Sample sample)
        {
            if (sample == null) return 0;
            int ipv4 = sample.InternetTargetResults == null ? (sample.InternetPingStatus == "Success" ? 1 : 0) :
                sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; });
            int ipv6 = sample.Ipv6TargetResults == null ? 0 :
                sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; });
            return ipv4 + ipv6;
        }

        internal static bool ShouldCheckHttps(bool checkDns, int successfulIpTargets)
        {
            return checkDns || successfulIpTargets < 2;
        }

        internal static bool IsCaptivePortalSuspected(IList<ProbeResult> results)
        {
            return results != null && results.Count(delegate(ProbeResult result) { return result != null && result.Status == "PortalOrIntercept"; }) >= 2;
        }

        internal static bool HasWifiIssue(Sample sample)
        {
            return sample != null && (sample.WifiRelevant || String.Equals(sample.ActiveInterfaceType, "Wi-Fi", StringComparison.OrdinalIgnoreCase)) &&
                sample.WifiState == "Disconnected";
        }

        internal static List<string> FindSampleEvents(Sample sample, IList<Sample> previousSamples)
        {
            List<string> events = new List<string>();
            int targetSuccesses = sample.InternetTargetResults == null ? (sample.InternetPingStatus == "Success" ? 1 : 0) : sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; });
            int targetAttempts = sample.InternetTargetResults == null ? (sample.InternetPingStatus == "Unavailable" || sample.InternetPingStatus == "NotChecked" ? 0 : 1) :
                sample.InternetTargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; });
            int ipv6Successes = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status == "Success"; });
            int ipv6Attempts = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result != null && result.Status != "Unavailable"; });
            if (HasWifiIssue(sample)) events.Add("WiFiDisconnected");
            if (sample.WifiRelevant && sample.WifiSignalPercent.HasValue && sample.WifiSignalPercent.Value < 35) events.Add("WeakWiFiSignal");
            if (sample.ActiveInterfaceChanged) events.Add("ActiveRouteChanged");
            if (sample.GatewayPingStatus != "Success" && sample.GatewayPingStatus != "Unavailable" && sample.GatewayPingStatus != "NoGateway")
                events.Add("GatewayUnreachable");
            if (targetAttempts > 1 && targetSuccesses > 0 && targetSuccesses < targetAttempts) events.Add("InternetTargetDisagreement");
            if (ipv6Attempts > 1 && ipv6Successes > 0 && ipv6Successes < ipv6Attempts) events.Add("IPv6TargetDisagreement");
            if (targetSuccesses == 0 && ipv6Successes > 0) events.Add("IPv6OnlyReachable");
            if (targetSuccesses == 0 && ipv6Successes == 0 && sample.HttpsStatus == "Success") events.Add("ICMPUnavailableHTTPSOk");
            if (targetSuccesses == 0 && ipv6Successes == 0 && sample.HttpsStatus == "AllFailed") events.Add("InternetOutageSuspected");
            if (sample.HttpsSucceeded.HasValue && sample.HttpsSucceeded.Value > 0 && sample.HttpsAttempted.HasValue && sample.HttpsSucceeded.Value < sample.HttpsAttempted.Value)
                events.Add("HTTPSProbeDisagreement");
            if (sample.DnsStatus == "AllFailed") events.Add("DNSFailure");
            if (sample.DnsSucceeded.HasValue && sample.DnsSucceeded.Value > 0 && sample.DnsAttempted.HasValue && sample.DnsSucceeded.Value < sample.DnsAttempted.Value)
                events.Add("DNSProbeDisagreement");
            if (sample.CaptivePortalSuspected) events.Add("CaptivePortalSuspected");
            if (IsLatencySpike(sample.GatewayLatencyMs, previousSamples.Select(delegate(Sample item) { return item.GatewayLatencyMs; }))) events.Add("GatewayLatencySpike");
            if (IsLatencySpike(sample.InternetLatencyMs, previousSamples.Select(delegate(Sample item) { return item.InternetLatencyMs; }))) events.Add("InternetLatencySpike");
            if (sample.HttpsStatus == "Success" && IsLatencySpike(sample.HttpsLatencyMs, previousSamples.Select(delegate(Sample item) { return item.HttpsLatencyMs; })))
                events.Add("HTTPSLatencySpike");
            return events;
        }
    }
}
