using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class FixedDiagnosticContext : IDiagnosticEventContext
        {
            public string AccessKey() { return "WindowsEventAccessDenied"; }
            public DateTimeOffset LocalTime(DateTimeOffset timestamp)
            {
                return timestamp.ToOffset(TimeSpan.FromHours(2));
            }
        }

        private static void TestDiagnosticRules(List<string> results)
        {
            Action<bool, string> check = delegate(bool ok, string name)
            {
                results.Add((ok ? "PASS" : "FAIL") + " | diagnostic rules | " + name);
            };
            var en = AppLanguage.English;
            var at = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var samples = new List<Sample>();
            check(SegmentAssessment.AssessLikelySegment(null, en) == "Insufficient data to localize the issue.", "missing input");
            check(DiagnosticStatistics.Average(new double[0]) == null, "empty average");
            check(DiagnosticStatistics.Average(new double[] { 1, 3 }) == 2, "average");
            check(DiagnosticStatistics.AverageIntervalSeconds(samples) == null, "no intervals");
            for (int i = 0; i < 3; i++)
            {
                Sample item = BaseSample();
                item.Timestamp = at.AddSeconds(i * i);
                item.WifiSignalPercent = 35;
                samples.Add(item);
            }
            check(DiagnosticStatistics.AverageIntervalSeconds(samples) == 2, "irregular intervals");
            check(SegmentAssessment.AssessLikelySegment(samples, en).StartsWith("Insufficient data"), "signal at threshold");
            foreach (Sample item in samples) item.WifiSignalPercent = 34;
            check(SegmentAssessment.AssessLikelySegment(samples, en).Contains("Wi-Fi link merits checking"), "three weak samples");
            check(DiagnosticEngine.Analyze(samples, en).Contains("below 35% in 3 samples"), "English Wi-Fi percentage");
            check(DiagnosticEngine.Analyze(samples, AppLanguage.Romanian).Contains("sub 35% in 3 esantioane"), "Romanian Wi-Fi percentage");

            var session = HealthyWindow();
            const string portal = "- Captive portal or HTTPS interception suspected in ";
            const string proxy = "- HTTPS checks used the Windows-configured proxy in ";
            string healthy = DiagnosticEngine.Analyze(session, en);
            check(!healthy.Contains(portal) && !healthy.Contains(proxy), "no spurious portal or proxy findings");
            session[0].CaptivePortalSuspected = true;
            session[0].HttpsUsedProxy = session[1].HttpsUsedProxy = true;
            string report = DiagnosticEngine.Analyze(session, en);
            check(report.Contains(portal + "1 sample(s)") && report.IndexOf(portal, StringComparison.Ordinal) ==
                report.LastIndexOf(portal, StringComparison.Ordinal), "single portal finding");
            check(report.Contains(proxy + "2 sample(s)") && report.IndexOf(proxy, StringComparison.Ordinal) ==
                report.LastIndexOf(proxy, StringComparison.Ordinal), "single proxy finding");

            samples[0].ActiveInterfaceChanged = true;
            check(SegmentAssessment.AssessLikelySegment(samples, en).Contains("switched the active route interface"), "route change precedence");
            samples[0].DnsEndpointResults = "bad;WWW.GOOGLE.COM=Success;www.google.com=Failed;other=Success";
            samples[1].DnsEndpointResults = "NotChecked";
            samples[2].DnsEndpointResults = null;
            check(DiagnosticStatistics.FormatEndpointStats(samples, false, en).Contains("www.google.com 1/2"), "DNS endpoint filtering");
            samples[0].HttpsEndpointResults = "cp.cloudflare.com=Success@7ms";
            check(DiagnosticStatistics.FormatEndpointStats(samples, true, en).Contains("cp.cloudflare.com 1/1"), "HTTPS timing suffix");
            samples[0].Events = "WindowsDnsTimeout:2;WindowsDnsTimeout:x;unknown";
            samples[1].Events = "WindowsDnsTimeout";
            samples[0].WindowsEventMarkers = new List<WindowsEventObservation> {
                new WindowsEventObservation { Timestamp = at.AddSeconds(5), Category = "WindowsDnsTimeout", EventId = 2 },
                null,
                new WindowsEventObservation { Timestamp = at, Category = "WindowsDnsTimeout", EventId = 1 }
            };
            string summary = DiagnosticEvidence.FormatWindowsEventSummary(new FixedDiagnosticContext(), samples, en);
            check(summary.StartsWith(Localization.Get(en, "WindowsEventAccessDenied")), "injected access status");
            check(summary.Contains(Localization.Event(en, "WindowsDnsTimeout:3")), "aggregate valid event counts");
            check(summary.Contains("02:00:00.000") && summary.Contains("02:00:05.000") &&
                summary.IndexOf("ID 1", StringComparison.Ordinal) < summary.IndexOf("ID 2", StringComparison.Ordinal), "local timeline order");
            var windows = new WindowsDiagnosticEventContext();
            check(windows.LocalTime(at).Offset == at.ToLocalTime().Offset, "system time zone");
            check(DiagnosticEvidence.FormatLoadComparison(samples, en).Contains("not enough samples"), "limited traffic evidence");
        }
    }
}
