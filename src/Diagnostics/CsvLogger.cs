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
    internal static class CsvLogger
    {
        private const long MaxBytes = 10L * 1024L * 1024L;
        private const int RetainedRotatedFiles = 10;
        private const string CsvHeader = "TimestampLocal,WifiState,WifiSignalPercent,WifiChannel,WifiBand,WifiRadioType,WifiReceiveRateMbps,WifiTransmitRateMbps,WifiSignalSource,WifiSignalPrecision,WifiChannelSource,WifiChannelPrecision,WifiBandSource,WifiBandPrecision,WifiRadioSource,WifiRadioPrecision,WifiRateSource,WifiRatePrecision,ActiveInterfaceType,GatewayPingStatus,GatewayLatencyMs,GatewayIcmpNonResponsePctRolling60s,InternetPingStatus,InternetIpv4LatencyMs,InternetIpv4IcmpNonResponsePctRolling60s,InternetIpv4Targets,InternetIpv4TargetsSucceeded,InternetIpv4TargetsAttempted,InternetIpv6LatencyMs,InternetIpv6Targets,InternetIpv6TargetsSucceeded,InternetIpv6TargetsAttempted,HttpsStatus,HttpsLatencyMs,HttpsEndpoints,HttpsSucceeded,HttpsAttempted,HttpsUsedWindowsProxy,CaptivePortalSuspected,DnsStatus,DnsLatencyMs,DnsEndpoints,DnsSucceeded,DnsAttempted,Connectivity,Events,WindowsEventAccess,WindowsEventMarkers,NetworkDownloadMbps,NetworkUploadMbps";
        private static readonly object Gate = new object();
        public static readonly string LogDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetworkMonitor", "Logs");
        public static readonly string CsvPath = Path.Combine(LogDirectory, "connection-monitor-app.csv");

        public static void Write(Sample sample)
        {
            lock (Gate)
            {
                Directory.CreateDirectory(LogDirectory);
                RotateIfNeeded();
                EnsureCsvSchema();
                if (!File.Exists(CsvPath))
                    File.WriteAllText(CsvPath, CsvHeader + "\r\n", Encoding.UTF8);
                File.AppendAllText(CsvPath, FormatSampleRow(sample) + "\r\n", Encoding.UTF8);
            }
        }

        internal static string FormatSampleRow(Sample sample)
        {
            string[] cells = new string[]
                {
                    sample.Timestamp.ToString("yyyy-MM-dd HH:mm:ss.fff zzz", CultureInfo.InvariantCulture),
                    sample.WifiState,
                    sample.WifiSignalPercent.HasValue ? sample.WifiSignalPercent.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.WifiChannel.HasValue ? sample.WifiChannel.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.WifiBand,
                    sample.WifiRadioType,
                    Number(sample.WifiReceiveRateMbps),
                    Number(sample.WifiTransmitRateMbps),
                    sample.WifiSignalSource,
                    sample.WifiSignalPrecision,
                    sample.WifiChannelSource,
                    sample.WifiChannelPrecision,
                    sample.WifiBandSource,
                    sample.WifiBandPrecision,
                    sample.WifiRadioSource,
                    sample.WifiRadioPrecision,
                    sample.WifiRateSource,
                    sample.WifiRatePrecision,
                    sample.ActiveInterfaceType,
                    sample.GatewayPingStatus,
                    Number(sample.GatewayLatencyMs),
                    Number(sample.GatewayLossPct),
                    sample.InternetPingStatus,
                    Number(sample.InternetLatencyMs),
                    Number(sample.InternetLossPct),
                    NetworkProbe.FormatInternetTargets(sample.InternetTargetResults, sample.Ipv6TargetResults, AppLanguage.English),
                    sample.InternetTargetSucceeded.HasValue ? sample.InternetTargetSucceeded.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.InternetTargetAttempted.HasValue ? sample.InternetTargetAttempted.Value.ToString(CultureInfo.InvariantCulture) : "",
                    Number(sample.Ipv6LatencyMs),
                    NetworkProbe.FormatInternetTargets(sample.Ipv6TargetResults, AppLanguage.English),
                    sample.Ipv6TargetResults == null ? "" : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status == "Success"; }).ToString(CultureInfo.InvariantCulture),
                    sample.Ipv6TargetResults == null ? "" : sample.Ipv6TargetResults.Count(delegate(InternetTargetObservation result) { return result.Status != "Unavailable"; }).ToString(CultureInfo.InvariantCulture),
                    sample.HttpsStatus,
                    Number(sample.HttpsLatencyMs),
                    sample.HttpsEndpointResults,
                    sample.HttpsSucceeded.HasValue ? sample.HttpsSucceeded.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.HttpsAttempted.HasValue ? sample.HttpsAttempted.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.HttpsUsedProxy ? "true" : "false",
                    sample.CaptivePortalSuspected ? "true" : "false",
                    sample.DnsStatus,
                    Number(sample.DnsLatencyMs),
                    sample.DnsEndpointResults,
                    sample.DnsSucceeded.HasValue ? sample.DnsSucceeded.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.DnsAttempted.HasValue ? sample.DnsAttempted.Value.ToString(CultureInfo.InvariantCulture) : "",
                    sample.Connectivity,
                    sample.Events,
                    sample.WindowsEventAccess,
                    String.Join(";", (sample.WindowsEventMarkers ?? new List<WindowsEventObservation>()).Select(delegate(WindowsEventObservation item)
                    {
                        return item.Timestamp.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) + "|" + item.Category + "|" + item.ChannelCategory + "|" + item.EventId.ToString(CultureInfo.InvariantCulture);
                    }).ToArray()),
                    Number(sample.DownloadMbps),
                    Number(sample.UploadMbps)
                };
            return String.Join(",", cells.Select(CsvEscape).ToArray());
        }

        private static void RotateIfNeeded()
        {
            if (!File.Exists(CsvPath) || new FileInfo(CsvPath).Length < MaxBytes) return;
            File.Move(CsvPath, GetRotatedPath());
            RetainRotatedFiles();
        }

        internal static bool HeaderMatches(string line) { return String.Equals((line ?? "").TrimStart('\uFEFF'), CsvHeader, StringComparison.Ordinal); }
        internal static int CsvColumnCount { get { return CsvHeader.Split(',').Length; } }

        private static void EnsureCsvSchema()
        {
            if (!File.Exists(CsvPath)) return;
            string header;
            using (StreamReader reader = new StreamReader(CsvPath, Encoding.UTF8, true)) header = reader.ReadLine();
            if (HeaderMatches(header)) return;
            File.Move(CsvPath, GetRotatedPath());
            RetainRotatedFiles();
        }

        private static string GetRotatedPath()
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            string rotated = Path.Combine(LogDirectory, "connection-monitor-app-" + stamp + ".csv");
            int index = 1;
            while (File.Exists(rotated)) rotated = Path.Combine(LogDirectory, "connection-monitor-app-" + stamp + "-" + (index++).ToString(CultureInfo.InvariantCulture) + ".csv");
            return rotated;
        }

        private static void RetainRotatedFiles()
        {
            List<FileInfo> older = Directory.GetFiles(LogDirectory, "connection-monitor-app-*.csv")
                .Select(delegate(string path) { return new FileInfo(path); })
                .OrderByDescending(delegate(FileInfo file) { return file.LastWriteTimeUtc; })
                .Skip(RetainedRotatedFiles).ToList();
            foreach (FileInfo file in older)
            {
                try { file.Delete(); } catch { }
            }
        }

        private static string Number(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "";
        }

        private static string CsvEscape(string value)
        {
            if (value == null) return "";
            if (value.IndexOfAny(new char[] { ',', '"', '\r', '\n' }) < 0) return value;
            return "\"" + value.Replace("\"", "\"\"") + "\"";
        }
    }
}
