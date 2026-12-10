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
    internal static class WifiTelemetryReader
    {
        private static readonly object Gate = new object();
        private static string lastBssid;

        internal static void BeginSession()
        {
            lock (Gate) lastBssid = null;
            NativeWifiReader.BeginSession();
        }

        internal static WifiTelemetry Parse(string output)
        {
            return Parse(output, null);
        }

        internal static WifiTelemetry Parse(string output, string interfaceName)
        {
            WifiTelemetry result = new WifiTelemetry();
            if (String.IsNullOrWhiteSpace(output)) return result;
            output = SelectInterfaceBlock(output, interfaceName);
            if (String.IsNullOrWhiteSpace(output)) return result;
            Match match = Regex.Match(output, @"(?im)^\s*(?:Signal|Semnal)\s*:\s*(\d{1,3})\s*%");
            int integer;
            if (match.Success && Int32.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out integer) && integer <= 100)
                result.SignalPercent = integer;
            match = Regex.Match(output, @"(?im)^\s*(?:Channel|Canal)\s*:\s*(\d{1,3})\s*$");
            if (match.Success && Int32.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out integer) && integer > 0 && integer <= 233)
                result.Channel = integer;
            match = Regex.Match(output, @"(?im)^\s*(?:Band|Banda)\s*:\s*(2\.4|5|6)\s*GHz\s*$");
            if (match.Success) result.Band = match.Groups[1].Value + " GHz";
            else
            {
                match = Regex.Match(output, @"(?im)^\s*(?:Frequency|Frecven(?:c|ț)ă)\s*:\s*(\d{4,5})\s*MHz\s*$");
                double frequency;
                if (match.Success && Double.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out frequency))
                    result.Band = frequency < 2500 ? "2.4 GHz" : (frequency < 5925 ? "5 GHz" : (frequency <= 7125 ? "6 GHz" : null));
            }
            match = Regex.Match(output, @"(?im)^\s*(?:Radio type|Tip radio|Tip de radio)\s*:\s*(.*?)\s*$");
            if (match.Success && Regex.IsMatch(match.Groups[1].Value.Trim(), @"^802\.11[a-z0-9. -]{0,16}$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)) result.RadioType = match.Groups[1].Value.Trim();
            result.ReceiveRateMbps = ParseRate(output, @"(?:Receive rate|Rata de primire|Rata de recep(?:t|ț)ie)\s*\(Mbps\)");
            result.TransmitRateMbps = ParseRate(output, @"(?:Transmit rate|Rata de transmitere|Rata de transmisie)\s*\(Mbps\)");
            return result;
        }

        internal static WifiTelemetry Read(string interfaceId, string interfaceName)
        {
            NativeWifiSnapshot native = NativeWifiReader.Read(interfaceId);
            WifiTelemetry result = new WifiTelemetry
            {
                SignalPercent = native.SignalPercent,
                Channel = native.Channel,
                Band = native.Band,
                RadioType = native.RadioType,
                SignalSource = native.SignalSource,
                SignalPrecision = native.SignalPrecision,
                ChannelSource = native.ChannelSource,
                ChannelPrecision = native.ChannelPrecision,
                BandSource = native.BandSource,
                BandPrecision = native.BandPrecision,
                RadioSource = native.RadioSource,
                RadioPrecision = native.RadioPrecision,
                RateSource = null,
                RatePrecision = null,
                Ssid = native.Ssid,
                Bssid = native.Bssid,
                AccessPointChanged = native.AccessPointChanged
            };
            try
            {
                string netsh = Path.Combine(Environment.SystemDirectory, "netsh.exe");
                if (!File.Exists(netsh)) return result;
                ProcessStartInfo info = new ProcessStartInfo(netsh, "wlan show interfaces");
                info.UseShellExecute = false;
                info.CreateNoWindow = true;
                info.RedirectStandardOutput = true;
                info.RedirectStandardError = true;
                using (Process process = Process.Start(info))
                {
                    if (!process.WaitForExit(1500)) { try { process.Kill(); } catch { } return result; }
                    string output = SelectInterfaceBlock(process.StandardOutput.ReadToEnd(), interfaceName);
                    WifiTelemetry fallback = Parse(output);
                    if (!result.SignalPercent.HasValue && fallback.SignalPercent.HasValue)
                    {
                        result.SignalPercent = fallback.SignalPercent;
                        result.SignalSource = "Windows netsh fallback (wlan show interfaces)";
                        result.SignalPrecision = "Whole-number percentage reported by the Windows WLAN driver; not a direct measure of interference.";
                    }
                    if (!result.Channel.HasValue && fallback.Channel.HasValue)
                    {
                        result.Channel = fallback.Channel;
                        result.ChannelSource = "Windows netsh fallback (wlan show interfaces)";
                        result.ChannelPrecision = "Whole-number channel reported by Windows; band is not inferred from channel.";
                    }
                    if (String.IsNullOrEmpty(result.Band) && !String.IsNullOrEmpty(fallback.Band))
                    {
                        result.Band = fallback.Band;
                        result.BandSource = "Windows netsh fallback (explicit band/frequency field)";
                        result.BandPrecision = "Band is used only when Windows explicitly reports it or reports frequency.";
                    }
                    if (String.IsNullOrEmpty(result.RadioType) && !String.IsNullOrEmpty(fallback.RadioType))
                    {
                        result.RadioType = fallback.RadioType;
                        result.RadioSource = "Windows netsh fallback (wlan show interfaces)";
                        result.RadioPrecision = "Radio type reported by the Windows WLAN driver.";
                    }
                    if (!result.ReceiveRateMbps.HasValue && fallback.ReceiveRateMbps.HasValue) result.ReceiveRateMbps = fallback.ReceiveRateMbps;
                    if (!result.TransmitRateMbps.HasValue && fallback.TransmitRateMbps.HasValue) result.TransmitRateMbps = fallback.TransmitRateMbps;
                    if (fallback.ReceiveRateMbps.HasValue || fallback.TransmitRateMbps.HasValue)
                    {
                        result.RateSource = "Windows netsh (explicit Mbps field)";
                        result.RatePrecision = "Rounded Mbps value reported by Windows/driver; link rate, not measured Internet throughput.";
                    }
                    Match bssid = Regex.Match(output ?? "", @"(?im)^\s*BSSID\s*:\s*([0-9a-f]{2}(?:-[0-9a-f]{2}){5})\s*$");
                    if (String.IsNullOrEmpty(result.Bssid) && bssid.Success)
                    {
                        result.Bssid = bssid.Groups[1].Value.ToUpperInvariant();
                        Match ssid = Regex.Match(output ?? "", @"(?im)^\s*SSID\s*:\s*(?:\d+\s*)?(.*?)\s*$");
                        if (ssid.Success) result.Ssid = ssid.Groups[1].Value.Trim();
                        string current;
                        using (SHA256 sha = SHA256.Create())
                            current = Convert.ToBase64String(sha.ComputeHash(Encoding.ASCII.GetBytes(result.Bssid)));
                        lock (Gate)
                        {
                            result.AccessPointChanged = result.AccessPointChanged || (!String.IsNullOrEmpty(lastBssid) && !String.Equals(lastBssid, current, StringComparison.Ordinal));
                            lastBssid = current;
                        }
                    }
                    return result;
                }
            }
            catch { return result; }
        }

        private static double? ParseRate(string output, string labelPattern)
        {
            Match match = Regex.Match(output, @"(?im)^\s*" + labelPattern + @"\s*:\s*(\d+(?:[.,]\d+)?)");
            double value;
            if (!match.Success || !Double.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value) || value < 0 || value > 100000)
                return null;
            return value;
        }

        private static string SelectInterfaceBlock(string output, string interfaceName)
        {
            if (String.IsNullOrWhiteSpace(output)) return "";
            MatchCollection names = Regex.Matches(output, @"(?im)^\s*(?:Name|Nume)\s*:\s*(.*?)\s*$");
            if (names.Count == 0) return output;
            if (!String.IsNullOrWhiteSpace(interfaceName))
            {
                for (int i = 0; i < names.Count; i++)
                {
                    int start = names[i].Index;
                    int end = i + 1 < names.Count ? names[i + 1].Index : output.Length;
                    if (String.Equals(names[i].Groups[1].Value.Trim(), interfaceName.Trim(), StringComparison.OrdinalIgnoreCase))
                        return output.Substring(start, end - start);
                }
            }
            if (names.Count == 1) return output.Substring(names[0].Index);
            return "";
        }
    }
}
