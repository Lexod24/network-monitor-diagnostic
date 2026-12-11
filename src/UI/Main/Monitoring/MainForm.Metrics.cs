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
    internal sealed partial class MainForm
    {
        private void ResetMetrics()
        {
            string noValue = Localization.Get(language, "NoValue");
            wifiLabel.Text = noValue;
            gatewayLabel.Text = noValue;
            internetLabel.Text = noValue;
            internetDetailLabel.Text = noValue;
            dnsLabel.Text = noValue;
            downloadLabel.Text = noValue;
            uploadLabel.Text = noValue;
            routePanel.SetSample(null, language);
        }

        private void UpdateMetricValues(Sample sample)
        {
            wifiLabel.Text = Localization.Status(language, sample.WifiState) + " · " + (sample.WifiSignalPercent.HasValue ? sample.WifiSignalPercent.Value.ToString(CultureInfo.InvariantCulture) + "%" : Localization.Get(language, "NoValue"));
            gatewayLabel.Text = SampleDisplayFormatter.FormatProbe(sample.GatewayLatencyMs, sample.GatewayPingStatus, language);
            internetLabel.Text = SampleDisplayFormatter.FormatInternetCardValue(sample, language);
            internetDetailLabel.Text = SampleDisplayFormatter.FormatInternetCardDetail(sample, language);
            Sample dnsSample = sample;
            if (sample.DnsStatus == "NotChecked")
            {
                lock (samplesGate)
                    dnsSample = samples.LastOrDefault(delegate(Sample item) { return item.DnsStatus != "NotChecked" && item.DnsStatus != "Unavailable"; }) ?? sample;
            }
            dnsLabel.Text = Localization.Status(language, dnsSample.DnsStatus);
            downloadLabel.Text = sample.DownloadMbps.HasValue ? SampleDisplayFormatter.Format(sample.DownloadMbps) + " Mbps" : Localization.Get(language, "NoValue");
            uploadLabel.Text = sample.UploadMbps.HasValue ? SampleDisplayFormatter.Format(sample.UploadMbps) + " Mbps" : Localization.Get(language, "NoValue");
            routePanel.SetSample(sample, language, dnsSample);
            gatewayLabel.ForeColor = sample.GatewayLatencyMs.HasValue ? LiquidGlassTheme.Text : LiquidGlassTheme.MutedText;
            internetLabel.ForeColor = NetworkProbe.CountExternalSuccesses(sample) > 0 || sample.HttpsStatus == "Success" ? LiquidGlassTheme.Good : LiquidGlassTheme.Danger;
            dnsLabel.ForeColor = dnsSample.DnsStatus == "AllFailed" ? LiquidGlassTheme.Danger : LiquidGlassTheme.Text;
        }

        private void UpdateOverviewMonitoringPill()
        {
            string key = monitoring ? (awaitingInitialSample ? "StartingMonitoring" : "Monitoring") : "StoppedShort";
            Color color = monitoring ? (awaitingInitialSample ? LiquidGlassTheme.Sapphire : LiquidGlassTheme.Good) : LiquidGlassTheme.SecondaryText;
            overviewMonitoringText.Text = Localization.Get(language, key);
            overviewMonitoringText.ForeColor = color;
            overviewMonitoringDot.Color = color;
            overviewMonitoringDot.Invalidate();
            overviewMonitoringPill.Invalidate();
        }
    }
}
