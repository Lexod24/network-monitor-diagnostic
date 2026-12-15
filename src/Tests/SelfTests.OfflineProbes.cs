using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private static Action<bool, string> ProbeChecks(List<string> results)
        {
            return (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | offline probes | " + name);
        }

        private sealed class OfflineResponse : RealProxy
        {
            private readonly int code;
            private readonly string mime, body;
            private OfflineResponse(int code, string mime, string body) : base(typeof(HttpWebResponse))
            {
                this.code = code;
                this.mime = mime;
                this.body = body;
            }
            internal static HttpWebResponse Create(int code, string mime, string body)
            {
                return (HttpWebResponse)new OfflineResponse(code, mime, body).GetTransparentProxy();
            }

            // .NET Framework marks HttpWebResponse constructors as compiler errors.
            public override IMessage Invoke(IMessage message)
            {
                var call = (IMethodCallMessage)message;
                object value;
                switch (call.MethodName)
                {
                    case "get_StatusCode": value = (HttpStatusCode)code; break;
                    case "get_ContentType": value = mime; break;
                    case "GetResponseStream": value = body == null ? new BrokenHttpsBody() : new MemoryStream(Encoding.UTF8.GetBytes(body)); break;
                    case "Close":
                    case "Dispose": value = null; break;
                    default: return new ReturnMessage(new NotSupportedException(call.MethodName), call);
                }
                return new ReturnMessage(value, null, 0, call.LogicalCallContext, call);
            }
        }

        private sealed class OfflineIO : IProbeIO, IWebProxy
        {
            internal Func<string, IPAddress[]> ResolveHost;
            internal IPStatus Status;
            internal bool ThrowPing, UseProxy;
            internal int PingTimeout, RequestTimeout, ReadTimeout;
            internal bool FollowRedirects;
            internal Func<HttpWebResponse> Reply;
            public IPAddress[] Resolve(string host) { return ResolveHost(host); }
            public IPStatus Send(string address, int timeout, out long elapsed)
            {
                PingTimeout = timeout;
                if (ThrowPing) throw new PingException("Simulated failure");
                elapsed = 17;
                return Status;
            }
            public IWebProxy Proxy(HttpWebRequest request) { return this; }
            public bool IsBypassed(Uri uri) { return !UseProxy; }
            public Uri GetProxy(Uri uri) { throw new InvalidOperationException("No proxy routing in tests"); }
            public ICredentials Credentials { get; set; }
            public HttpWebResponse Receive(HttpWebRequest request)
            {
                RequestTimeout = request.Timeout;
                ReadTimeout = request.ReadWriteTimeout;
                FollowRedirects = request.AllowAutoRedirect;
                return Reply();
            }
        }

        private static void TestOfflineDns(List<string> results)
        {
            var check = ProbeChecks(results);
            var io = new OfflineIO();
            io.ResolveHost = delegate(string host)
            {
                if (host == "www.microsoft.com") return new[] { IPAddress.Loopback };
                if (host == "www.google.com") return new IPAddress[0];
                throw new SocketException((int)SocketError.HostNotFound);
            };
            var answers = DnsProbe.Execute(io);
            check(answers.Count == 3 && answers[0].Status == "Success", "DNS address returned");
            check(answers[1].Status == "Failed", "DNS empty address array");
            check(answers[2].Status == "Failed", "DNS nonexistent name");
            check(answers.All(x => x.LatencyMs >= 0 && !x.UsedProxy), "DNS result metadata");

            var release = new TaskCompletionSource<bool>();
            var finished = new TaskCompletionSource<bool>();
            io.ResolveHost = delegate(string host)
            {
                if (host != "www.google.com") return new[] { IPAddress.IPv6Loopback };
                try { release.Task.Wait(10000); return null; }
                finally { finished.TrySetResult(true); }
            };
            try
            {
                answers = DnsProbe.Execute(io);
                check(DnsProbe.TimeoutMs == 2500 && answers[1].Status == "Timeout" && answers[1].LatencyMs == 2500,
                    "DNS timeout at 2500 ms");
                check(answers[0].Status == "Success" && answers[2].Status == "Success", "DNS preserves completed targets in order");
            }
            finally { release.TrySetResult(true); }
            check(finished.Task.Wait(5000) && answers[1].Status == "Timeout", "late DNS response cannot overwrite result");
        }

        private static void TestOfflineIcmp(List<string> results)
        {
            var check = ProbeChecks(results);
            var io = new OfflineIO { Status = IPStatus.Success };
            const string address = "192.0.2.1";
            var reply = IcmpProbe.Execute(address, io);
            check(io.PingTimeout == 900 && IcmpProbe.TimeoutMs == 900, "ICMP timeout argument");
            check(reply.Status == "Success" && reply.LatencyMs == 17 && !reply.UsedProxy, "ICMP success");
            io.Status = IPStatus.TimedOut;
            reply = IcmpProbe.Execute(address, io);
            check(reply.Status == "TimedOut" && !reply.LatencyMs.HasValue, "ICMP timeout has no measured latency");
            io.Status = IPStatus.DestinationHostUnreachable;
            reply = IcmpProbe.Execute(address, io);
            check(reply.Status == "DestinationHostUnreachable" && !reply.LatencyMs.HasValue, "ICMP unreachable");
            io.ThrowPing = true;
            reply = IcmpProbe.Execute(address, io);
            check(reply.Status == "Unavailable" && !reply.LatencyMs.HasValue, "ICMP unavailable");
        }

        private static void TestOfflineHttps(List<string> results)
        {
            TestHttpsFailures(results);
            var check = ProbeChecks(results);
            const string google = "https://www.google.com/generate_204";
            const string microsoft = "https://www.msftconnecttest.com/connecttest.txt";
            var io = new OfflineIO { Reply = () => OfflineResponse.Create(204, null, "") };
            var result = HttpsProbe.Execute(google, io);
            check(result.Status == "Success" && result.LatencyMs >= 0 && !result.UsedProxy, "expected 204 without proxy");
            check(io.RequestTimeout == 3000 && io.ReadTimeout == 3000 && !io.FollowRedirects, "HTTPS deadlines and redirects");
            io.UseProxy = true;
            io.Reply = () => OfflineResponse.Create(302, "text/plain", "");
            result = HttpsProbe.Execute(google, io);
            check(result.Status == "PortalOrIntercept" && result.UsedProxy, "proxy and redirect");
            io.Reply = () => OfflineResponse.Create(200, "TEXT/HTML; charset=utf-8", "<html>login</html>");
            check(HttpsProbe.Execute(microsoft, io).Status == "PortalOrIntercept", "unexpected login page");
            io.Reply = () => OfflineResponse.Create(200, "text/plain", "");
            check(HttpsProbe.Execute(microsoft, io).Status == "HTTP_200", "empty body is not expected content");
            io.Reply = () => OfflineResponse.Create(200, "text/plain", "Microsoft Connect Test\r\n");
            check(HttpsProbe.Execute(microsoft, io).Status == "Success", "expected body");
            io.Reply = () => null;
            check(HttpsProbe.Execute(google, io).Status == "Failed", "missing HTTPS response");
            io.Reply = delegate { throw new WebException("fixture", WebExceptionStatus.TrustFailure); };
            result = HttpsProbe.Execute(google, io);
            check(result.Status == "Failed" && result.UsedProxy && result.LatencyMs >= 0, "invalid certificate fails closed");
            io.Reply = delegate { throw new WebException("fixture", WebExceptionStatus.Timeout); };
            result = HttpsProbe.Execute(google, io);
            check(result.Status == "Failed" && result.UsedProxy && result.LatencyMs >= 0, "transport timeout without response");
            io.Reply = delegate { throw new WebException("fixture", null, WebExceptionStatus.ProtocolError,
                OfflineResponse.Create(503, "text/plain", "")); };
            check(HttpsProbe.Execute(google, io).Status == "HTTP_503", "HTTP status from error response");
        }

        private sealed class MixedTransport : IProbeTransport
        {
            internal bool Portal;
            internal Func<string, ProbeResult> HttpsAnswer;
            internal List<ProbeResult> DnsAnswers;
            public ProbeResult Ping(string address)
            {
                return address == "1.1.1.1" || address == "router"
                    ? new ProbeResult { Status = "Success", LatencyMs = 7 }
                    : new ProbeResult { Status = "TimedOut" };
            }
            public List<ProbeResult> Resolve()
            {
                if (DnsAnswers != null) return DnsAnswers;
                return new List<ProbeResult> { new ProbeResult { Status = "Success", LatencyMs = 4 },
                    new ProbeResult { Status = "Failed" }, new ProbeResult { Status = "Timeout", LatencyMs = 2500 } };
            }
            public ProbeResult Request(string url)
            {
                if (HttpsAnswer != null) return HttpsAnswer(url);
                if (url.Contains("google.com")) return new ProbeResult { Status = "Success", LatencyMs = 12 };
                return new ProbeResult { Status = Portal ? "PortalOrIntercept" : "Failed", UsedProxy = true };
            }
        }

        private static void TestOfflineClassification(List<string> results)
        {
            var check = ProbeChecks(results);
            var fixture = new CaptureFixture();
            var transport = new MixedTransport();
            var capture = new NetworkSampleCapture(fixture, transport, fixture);
            var at = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
            var sample = capture.Capture(new List<Sample>(), at, true);
            check(sample.Connectivity == "Partial" && sample.InternetPingStatus == "Partial" &&
                sample.InternetLatencyMs == 7 && sample.InternetTargetSucceeded == 1, "one IPv4 target succeeds");
            check(sample.HttpsUsedProxy && sample.HttpsSucceeded == 1 && sample.HttpsAttempted == 3 &&
                sample.HttpsLatencyMs == 12, "mixed HTTPS summary");
            check(sample.DnsSucceeded == 1 && sample.DnsAttempted == 3 && sample.DnsStatus == "Success", "mixed DNS counts");
            check(sample.DnsLatencyMs == 4, "DNS 1/3 excludes the 2500 ms timeout");
            var codes = sample.Events.Split(';');
            check(codes.Contains("InternetTargetDisagreement") && codes.Contains("DNSProbeDisagreement") &&
                codes.Contains("HTTPSProbeDisagreement"), "disagreement events");
            check(!NetworkProbe.IsCaptivePortalSuspected(new[] { new ProbeResult { Status = "PortalOrIntercept" } }),
                "single redirect insufficient");
            transport.Portal = true;
            var portal = capture.Capture(new List<Sample>(), at, true);
            check(portal.CaptivePortalSuspected && portal.Connectivity == "Degraded" &&
                portal.Events.Split(';').Contains("CaptivePortalSuspected"), "two portal signals take precedence");
            var io = new OfflineIO { ResolveHost = host => new IPAddress[0] };
            transport.Portal = false;
            transport.DnsAnswers = DnsProbe.Execute(io);
            var failed = capture.Capture(new List<Sample>(), at, true);
            check(failed.DnsStatus == "AllFailed" && failed.DnsSucceeded == 0 && failed.DnsAttempted == 3,
                "DNS 0/3 keeps AllFailed");
            check(!failed.DnsLatencyMs.HasValue, "DNS 0/3 has no latency");
            var cells = CsvLogger.FormatSampleRow(failed).Split(',');
            check(CsvLogger.CsvColumnCount == 50 && cells.Length == 50 && cells[39] == "AllFailed" &&
                cells[40] == "" && cells[41] == failed.DnsEndpointResults && cells[42] == "0" && cells[43] == "3",
                "DNS CSV leaves column 41 empty and preserves all 50 columns");

            io.ResolveHost = host => new[] { IPAddress.Loopback };
            transport.DnsAnswers = DnsProbe.Execute(io);
            transport.DnsAnswers[0].LatencyMs = 4;
            transport.DnsAnswers[1].LatencyMs = 17;
            transport.DnsAnswers[2].LatencyMs = 9;
            var all = capture.Capture(new List<Sample>(), at, true);
            check(all.DnsStatus == "Success" && all.DnsSucceeded == 3 && all.DnsAttempted == 3 &&
                all.DnsLatencyMs == 17, "DNS 3/3 uses maximum successful latency");

            io.ResolveHost = host => host == DnsProbe.GetHostName(1) ? new IPAddress[0] : new[] { IPAddress.Loopback };
            transport.DnsAnswers = DnsProbe.Execute(io);
            transport.DnsAnswers[0].LatencyMs = 4;
            transport.DnsAnswers[1].LatencyMs = 93;
            transport.DnsAnswers[2].LatencyMs = 9;
            var mixed = capture.Capture(new List<Sample>(), at, true);
            check(mixed.DnsStatus == "Success" && mixed.DnsSucceeded == 2 && mixed.DnsAttempted == 3 &&
                mixed.DnsLatencyMs == 9, "DNS 2/3 ignores slower failed resolution");

            var en = AppLanguage.English;
            var ro = AppLanguage.Romanian;
            var targets = sample.InternetTargetResults;
            check(NetworkProbe.FormatInternetTargets(targets, en) == "Cloudflare 7 ms; Google Timed out; Quad9 Timed out",
                "English target order and timeout");
            check(NetworkProbe.FormatInternetTargets(targets, ro) == "Cloudflare 7 ms; Google A expirat; Quad9 A expirat",
                "Romanian target order and timeout");
            check(NetworkProbe.FormatInternetTargets(null, en) == "Unavailable" &&
                NetworkProbe.FormatInternetTargets(null, ro) == "Indisponibil", "empty target labels");
            check(Localization.Status(en, "Partial") == "Partial response" && Localization.Status(ro, "Partial") == "Raspuns partial",
                "partial response labels");
            check(Localization.Event(en, "DNSFailure") == "DNS failure" && Localization.Event(ro, "DNSFailure") == "Esec DNS",
                "DNS failure labels");
            check(Localization.Event(en, "CaptivePortalSuspected") == "Captive portal or HTTPS interception suspected" &&
                Localization.Event(ro, "CaptivePortalSuspected") == "Portal captiv sau interceptare HTTPS suspectata", "portal labels");
            check(Localization.Status(en, "Timeout") == Localization.Status(en, "TimedOut") &&
                Localization.Status(ro, "Timeout") == Localization.Status(ro, "TimedOut"), "timeout alias parity");
        }
    }
}
