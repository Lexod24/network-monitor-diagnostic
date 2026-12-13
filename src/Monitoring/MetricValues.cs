using System;
using System.Globalization;

namespace NetworkMonitorApp
{
    internal sealed class MetricValues
    {
        internal readonly string Wifi, Gateway, Internet, Detail, Dns, Download, Upload;
        internal readonly Sample DnsSample;
        internal readonly bool InternetAvailable;

        internal MetricValues(Sample sample, AppLanguage language, MonitoringSession session)
        {
            Wifi = Localization.Status(language, sample.WifiState) + " · " + (sample.WifiSignalPercent.HasValue ? sample.WifiSignalPercent.Value.ToString(CultureInfo.InvariantCulture) + "%" : Localization.Get(language, "NoValue"));
            Gateway = SampleDisplayFormatter.FormatProbe(sample.GatewayLatencyMs, sample.GatewayPingStatus, language);
            Internet = SampleDisplayFormatter.FormatInternetCardValue(sample, language);
            Detail = SampleDisplayFormatter.FormatInternetCardDetail(sample, language);
            DnsSample = session.DnsSample(sample);
            Dns = Localization.Status(language, DnsSample.DnsStatus);
            Download = sample.DownloadMbps.HasValue ? SampleDisplayFormatter.Format(sample.DownloadMbps) + " Mbps" : Localization.Get(language, "NoValue");
            Upload = sample.UploadMbps.HasValue ? SampleDisplayFormatter.Format(sample.UploadMbps) + " Mbps" : Localization.Get(language, "NoValue");
            InternetAvailable = NetworkProbe.CountExternalSuccesses(sample) > 0 || sample.HttpsStatus == "Success";
        }
    }
}
