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
    internal static class SampleDisplayFormatter
    {
        internal static List<object[]> FormatSampleGridRows(IList<Sample> values, AppLanguage language)
        {
            List<object[]> rows = new List<object[]>();
            if (values == null) return rows;
            int first = Math.Max(0, values.Count - 1000);
            for (int i = values.Count - 1; i >= first; i--) rows.Add(FormatSampleGridRow(values[i], language));
            return rows;
        }

        internal static object[] FormatSampleGridRow(Sample sample, AppLanguage language)
        {
            string gateway = FormatProbe(sample.GatewayLatencyMs, sample.GatewayPingStatus, language);
            string internet = FormatInternetProbe(sample, language);
            string signal = sample.WifiSignalPercent.HasValue
                ? sample.WifiSignalPercent.Value.ToString(CultureInfo.InvariantCulture) + "%"
                : Localization.Get(language, "NoValue");
            string noReply = Localization.Get(language, "IcmpNoReply");
            string[] events = (sample.Events ?? String.Empty).Split(new char[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(delegate(string code) { return Localization.Event(language, code); }).ToArray();
            return new object[]
            {
                sample.Timestamp.ToString("HH:mm:ss", CultureInfo.InvariantCulture),
                Localization.Status(language, sample.WifiState),
                signal,
                gateway + " / " + noReply + Format(sample.GatewayLossPct) + "%",
                internet + " / IPv4 " + noReply + Format(sample.InternetLossPct) + "%",
                NetworkProbe.FormatInternetTargets(sample.InternetTargetResults, sample.Ipv6TargetResults, language),
                Localization.Status(language, sample.DnsStatus),
                Localization.Status(language, sample.Connectivity),
                String.Join("; ", events)
            };
        }

        internal static string ConnectivityLabel(string connectivity, AppLanguage language)
        {
            bool ro = language == AppLanguage.Romanian;
            if (connectivity == "OutageSuspected") return ro ? "Conexiune întreruptă — verifică traseul" : "Connection interruption suspected";
            if (connectivity == "Degraded") return ro ? "Conexiune cu probleme" : "Connection needs attention";
            if (connectivity == "Partial") return ro ? "Răspuns parțial — verificările diferă" : "Partial reachability — checks disagree";
            return ro ? "Conexiune disponibilă" : "Connection available";
        }

        internal static string NextStepSummary(Sample sample, AppLanguage language)
        {
            bool ro = language == AppLanguage.Romanian;
            string events = sample.Events ?? "";
            if (sample.Connectivity == "OutageSuspected")
                return ro ? "Nu au răspuns probele externe și HTTPS. Verifică dacă dispozitivele conectate la aceeași rețea au aceeași problemă." : "External targets and HTTPS did not respond. Check whether other devices on this network have the same issue.";
            if (sample.CaptivePortalSuspected)
                return ro ? "Răspunsurile HTTPS sugerează o redirecționare sau interceptare. Verifică autentificarea în rețea; indiciul nu confirmă un portal captiv." : "HTTPS responses suggest redirection or interception. Check network sign-in; this clue does not confirm a captive portal.";
            if (events.IndexOf("DNSFailure", StringComparison.Ordinal) >= 0)
                return ro ? "DNS nu a rezolvat toate numele de test. Dacă probele către IP răspund, verifică DNS-ul sau VPN-ul." : "DNS did not resolve every test name. If IP probes respond, check DNS or VPN settings.";
            if (sample.Connectivity == "Partial")
                return ro ? "Unele verificări răspund, altele nu. Lasă monitorul pornit pentru a vedea dacă diferența se repetă." : "Some checks respond and others do not. Keep monitoring to see whether the difference repeats.";
            if (sample.Connectivity == "Degraded")
                return ro ? "A apărut un indiciu de degradare. Păstrează monitorizarea până când problema se reproduce sau trece." : "A degradation clue was observed. Keep monitoring until the issue repeats or passes.";
            return ro ? "Probe independente către Internet au răspuns. Continuă monitorizarea dacă problema apare intermitent." : "Independent Internet checks responded. Keep monitoring if the issue is intermittent.";
        }

        internal static string FormatProbe(double? latency, string status, AppLanguage language)
        {
            return latency.HasValue ? latency.Value.ToString("0.0", CultureInfo.InvariantCulture) + " ms" : Localization.Status(language, status);
        }

        internal static string FormatInternetCardValue(Sample sample, AppLanguage language)
        {
            if (sample.InternetTargetSucceeded.HasValue && sample.InternetTargetAttempted.HasValue)
                return sample.InternetTargetSucceeded.Value.ToString(CultureInfo.InvariantCulture) + "/" + sample.InternetTargetAttempted.Value.ToString(CultureInfo.InvariantCulture) + " " + Localization.Get(language, "MetricTargetsShort");
            if (sample.HttpsStatus == "Success") return Localization.Get(language, "Connected");
            return FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
        }

        internal static string FormatInternetCardDetail(Sample sample, AppLanguage language)
        {
            string median = FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
            int attempted = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status != "Unavailable"; });
            int succeeded = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; });
            string ipv6 = attempted == 0 ? "IPv6 " + Localization.Get(language, "NoValue") : "IPv6 " + succeeded.ToString(CultureInfo.InvariantCulture) + "/" + attempted.ToString(CultureInfo.InvariantCulture);
            return median + " · " + ipv6;
        }

        private static string FormatInternetProbe(Sample sample, AppLanguage language)
        {
            if (sample.InternetTargetSucceeded.HasValue && sample.InternetTargetAttempted.HasValue)
            {
                int ipv6Attempted = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status != "Unavailable"; });
                int ipv6Succeeded = sample.Ipv6TargetResults == null ? 0 : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; });
                string median = Localization.Get(language, "Median");
                string noValue = Localization.Get(language, "NoValue");
                string v4 = sample.InternetTargetSucceeded.Value.ToString(CultureInfo.InvariantCulture) + "/" + sample.InternetTargetAttempted.Value.ToString(CultureInfo.InvariantCulture) +
                    " IPv4; " + median + " " + FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
                string v6 = ipv6Attempted == 0 ? "IPv6 " + noValue : "IPv6 " + ipv6Succeeded.ToString(CultureInfo.InvariantCulture) + "/" + ipv6Attempted.ToString(CultureInfo.InvariantCulture) +
                    "; " + median + " " + FormatProbe(sample.Ipv6LatencyMs, sample.Ipv6LatencyMs.HasValue ? "Success" : "Unavailable", language);
                return v4 + "; " + v6;
            }
            return FormatProbe(sample.InternetLatencyMs, sample.InternetPingStatus, language);
        }

        internal static string Format(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "n/a";
        }
    }
}
