using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class MonitorFixture : ISampleSource, IReportStorage, IAnalysisClient, IRouteProbe, ISamplingDelay
        {
            internal int Elapsed;
            public void Sleep(int milliseconds) { Elapsed += milliseconds; }
            public Task Delay(int milliseconds)
            {
                Elapsed += milliseconds;
                return Task.FromResult(true);
            }

            public DateTimeOffset Now { get; set; }
            public DateTime UtcNow { get { return Now.UtcDateTime; } }
            public bool Connected { get; set; }
            public bool Configured { get; set; }
            public string Target { get { return "192.0.2.1"; } }
            public string Run(AppLanguage language) { throw new NotSupportedException(); }
            public void Disconnect() { throw new NotSupportedException(); }
            public string Connect() { throw new NotSupportedException(); }
            public AiProvider LoadProvider() { return Configured ? AiProvider.Ollama : AiProvider.None; }
            public string ChatExplanation(IList<Sample> samples, AppLanguage language) { return "chat"; }
            public string AlternativeExplanation(IList<Sample> samples, AppLanguage language)
            {
                if (Fail) throw new InvalidOperationException("offline");
                return "local";
            }

            internal bool Fail, Collect, Dns, RejectWrite;
            internal int Launches, Previous;
            internal string Saved;
            internal Sample Written;
            internal Action DuringCapture;
            public void Begin(DateTimeOffset now, bool collectEvents) { Collect = collectEvents; }
            public void OpenLogs() { Launches++; }
            public void Save(string path, string text) { Saved = path + "|" + text; }
            public void Write(Sample value)
            {
                if (RejectWrite) throw new InvalidOperationException();
                Written = value;
            }
            public Sample Capture(List<Sample> previous, DateTimeOffset now, bool checkDns)
            {
                if (Fail) throw new InvalidOperationException();
                if (DuringCapture != null) DuringCapture();
                Previous = previous.Count;
                Dns = checkDns;
                return new Sample { Timestamp = now, DnsStatus = checkDns ? "Success" : "NotChecked" };
            }
        }

        private static void TestMainFormLogic(List<string> results)
        {
            Action<bool, string> check = delegate(bool passed, string name)
            {
                results.Add((passed ? "PASS" : "FAIL") + " | MainForm | " + name);
            };
            AppLanguage en = AppLanguage.English;
            MonitorFixture fixture = new MonitorFixture { Now = new DateTimeOffset(2020, 1, 1, 0, 0, 0, TimeSpan.Zero) };
            MonitoringSession session = new MonitoringSession(fixture);
            session.Begin(true);
            SamplingWait wait = new SamplingWait(fixture);
            wait.BeforeReport(delegate { return true; });
            check(fixture.Elapsed == 12000, "report wait ceiling");
            fixture.Elapsed = 0;
            check(!wait.BeforeLoadTest(delegate { return true; }).GetAwaiter().GetResult() && fixture.Elapsed == 30000,
                "load test wait ceiling");
            check(wait.BeforeLoadTest(delegate { return false; }).GetAwaiter().GetResult() && fixture.Elapsed == 30000,
                "idle sampler does not wait");
            bool blocked = false;
            fixture.DuringCapture = delegate { blocked = session.Busy && session.Capture() == null; };
            Sample first = session.Capture();
            fixture.DuringCapture = null;
            check(fixture.Collect && fixture.Dns && blocked && !session.Busy && fixture.Written == first, "first probe and overlap guard");
            fixture.Now = fixture.Now.AddSeconds(59);
            Sample second = session.Capture();
            check(!fixture.Dns && fixture.Previous == 1 && session.DnsSample(second) == first, "DNS cached at 59 seconds");
            second.WifiState = "Connected";
            second.WifiSignalPercent = 75;
            second.DownloadMbps = 1;
            second.UploadMbps = 2;
            second.HttpsStatus = "Success";
            MetricValues metrics = new MetricValues(second, en, session);
            check(metrics.Wifi.EndsWith("75%") && metrics.DnsSample == first && metrics.InternetAvailable &&
                metrics.Upload.EndsWith(" Mbps") && metrics.Download.EndsWith(" Mbps"), "metric labels and fallback");
            fixture.Now = fixture.Now.AddSeconds(1);
            session.Capture();
            check(fixture.Dns, "DNS due at 60 seconds");
            fixture.Fail = true;
            Sample failed = session.Capture();
            check(failed.Events == "ProbeError" && failed.Connectivity == "Degraded" && fixture.Written == failed, "probe failure");
            fixture.Fail = false;
            session.Clear();
            fixture.RejectWrite = true;
            Sample writeError = session.Capture();
            check(writeError.Events == "ProbeError" && session.Snapshot().Count == 2 && !session.Busy,
                "existing CSV error fallback and sampler release");
            fixture.RejectWrite = false;
            session.Clear();
            session.ResetDns();
            check(session.Empty && session.DnsSample(second) == second, "reset removes cached DNS");
            session.Mark("start", "running");
            session.Mark("end", "complete");
            bool truncated;
            check(session.Markers(out truncated).Count == 2 && !truncated, "load test markers");
            for (int i = 0; i < 17281; i++) session.Capture();
            check(session.Snapshot().Count == 17025 && session.Chart().Count == 60 &&
                fixture.Previous == NetworkProbe.LatencySpikeHistorySamples && session.Markers(out truncated).Count == 2 && truncated,
                "retention, chart and spike history limits");

            List<Sample> empty = new List<Sample>();
            SessionReportText text = new SessionReportText(session);
            check(text.BuildLocalizedReport(empty, en).Contains("24 hours"), "truncated report");
            session.Clear();
            text.Attempted = true;
            text.Explanation = "response";
            text.Provider = "local";
            text.Language = AppLanguage.Romanian;
            check(text.BuildLocalizedReport(empty, en).EndsWith("response") && text.PanelText(en, false).StartsWith("response") &&
                text.PanelText(en, true) == Localization.Get(en, "AIAnalyzingStatus"), "report language and progress");
            text.Failed = true;
            text.FailureDetails = "offline";
            check(text.PanelText(en, false).EndsWith("offline") && text.BuildLocalizedReport(empty, en).EndsWith("offline"), "failure details");

            SessionAnalysis analysis = new SessionAnalysis(fixture);
            check(!analysis.Attempted && analysis.Run(empty, en, "").Contains(Localization.Get(en, "AIDataNotice")) &&
                SessionAnalysis.Status(fixture) == "AINotConnectedStatus", "no provider");
            fixture.Connected = true;
            analysis = new SessionAnalysis(fixture);
            check(analysis.Attempted && analysis.Run(empty, en, "").EndsWith("chat") &&
                SessionAnalysis.Status(fixture) == "AIConnectedStatus", "connected provider");
            fixture.Configured = true;
            analysis = new SessionAnalysis(fixture);
            check(analysis.Run(empty, en, "").EndsWith("local") && analysis.ProviderName == "Ollama" &&
                SessionAnalysis.Status(fixture) == "AIProviderReady", "configured provider precedence");
            fixture.Fail = true;
            analysis = new SessionAnalysis(fixture);
            check(analysis.Run(empty, en, "").EndsWith("offline") && analysis.Failed, "provider failure");

            ReportFiles files = new ReportFiles(fixture);
            files.OpenLogs();
            fixture.Now = fixture.Now.AddMilliseconds(1199);
            files.OpenLogs();
            bool suppressed = fixture.Launches == 1;
            fixture.Now = fixture.Now.AddMilliseconds(1);
            files.OpenLogs();
            files.Save("report", "sample");
            check(suppressed && fixture.Launches == 2 && fixture.Saved == "report|sample", "log debounce and export");
            UpdateOffers offers = new UpdateOffers();
            UpdateManifest update = new UpdateManifest { Version = new Version(1, 2, 3) };
            check(offers.Receive(update, true) && !offers.Receive(update, true) && offers.Take(true, false) == null &&
                offers.Take(false, true) == null && offers.Take(false, false) == update, "deferred update notice");
            offers.Defer(update);
            check(offers.Take(false, false) == null, "duplicate offer");
            offers.Retry(update);
            check(offers.Take(false, false) == update && offers.Take(false, false) == null, "retry after failure");
            RouteSummary route = new RouteSummary("  1    1 ms    2 ms    3 ms    192.0.2.1", en, fixture);
            check(route.AnyResponse && route.ReachedTarget && !new RouteSummary("", en, fixture).AnyResponse, "route summary");
            SystemSamplingDelay delay = new SystemSamplingDelay();
            delay.Sleep(0);
            check(delay.Delay(0).IsCompleted, "zero delay");
            bool labels = MonitorLabels.LanguageFromIndex(-1) == en && MonitorLabels.LanguageFromIndex(7) == en;
            for (int i = 0; i < 7; i++)
            {
                AppLanguage language = MonitorLabels.LanguageFromIndex(i);
                labels &= language == (AppLanguage)i && MonitorLabels.ExitText(language, "cancel") == MonitorLabels.ExitText(language, "unknown");
            }
            check(labels && MonitorLabels.ExitText(en, "title") == "Automatic cleanup on exit", "language selection and cleanup labels");
        }
    }
}
