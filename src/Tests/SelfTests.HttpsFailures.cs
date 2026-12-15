using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class BrokenHttpsBody : MemoryStream
        {
            public override int Read(byte[] buffer, int offset, int count)
            {
                throw new IOException("fixture");
            }
        }

        private static ProbeResult OfflineFailure(WebExceptionStatus reason, string message = "fixture", bool proxy = false)
        {
            return HttpsProbe.Execute("https://www.google.com/generate_204", new OfflineIO
            {
                UseProxy = proxy,
                Reply = delegate { throw new WebException(message, reason); }
            });
        }

        private static bool FailedWith(ProbeResult result, ProbeFailureKind kind)
        {
            return result.Status == "Failed" && result.FailureKind == kind;
        }

        private static void TestHttpsFailures(List<string> results)
        {
            var check = ProbeChecks(results);
            var timeout = OfflineFailure(WebExceptionStatus.Timeout);
            var trust = OfflineFailure(WebExceptionStatus.TrustFailure);
            check(FailedWith(timeout, ProbeFailureKind.Timeout), "HTTPS Timeout");
            check(FailedWith(trust, ProbeFailureKind.TlsOrCertificate), "HTTPS TrustFailure");
            check(FailedWith(OfflineFailure(WebExceptionStatus.SecureChannelFailure), ProbeFailureKind.TlsOrCertificate),
                "HTTPS SecureChannelFailure");
            foreach (var reason in new[] { WebExceptionStatus.NameResolutionFailure, WebExceptionStatus.ConnectFailure,
                WebExceptionStatus.ReceiveFailure, WebExceptionStatus.ConnectionClosed, WebExceptionStatus.RequestCanceled,
                WebExceptionStatus.UnknownError })
                check(FailedWith(OfflineFailure(reason), ProbeFailureKind.Other), "HTTPS " + reason);

            const string google = "https://www.google.com/generate_204";
            const string microsoft = "https://www.msftconnecttest.com/connecttest.txt";
            var io = new OfflineIO { Reply = delegate { throw new InvalidOperationException("fixture"); } };
            check(FailedWith(HttpsProbe.Execute(google, io), ProbeFailureKind.Other), "HTTPS generic exception");
            io.Reply = () => null;
            check(FailedWith(HttpsProbe.Execute(google, io), ProbeFailureKind.Other), "HTTPS null response");
            check(FailedWith(OfflineFailure(WebExceptionStatus.Timeout, "certificate"), ProbeFailureKind.Timeout),
                "HTTPS timeout ignores certificate text");
            check(FailedWith(OfflineFailure(WebExceptionStatus.TrustFailure, "timeout"), ProbeFailureKind.TlsOrCertificate),
                "HTTPS trust ignores timeout text");
            io.Reply = delegate { throw new Exception("timeout"); };
            check(FailedWith(HttpsProbe.Execute(google, io), ProbeFailureKind.Other), "HTTPS generic ignores timeout text");
            check(FailedWith(OfflineFailure(WebExceptionStatus.Timeout, "A expirat"), ProbeFailureKind.Timeout) &&
                FailedWith(OfflineFailure(WebExceptionStatus.Timeout, "Timed out"), ProbeFailureKind.Timeout),
                "HTTPS RO and EN timeout parity");

            io.Reply = () => OfflineResponse.Create(204, null, "");
            var ok = HttpsProbe.Execute(google, io);
            check(ok.Status == "Success" && ok.FailureKind == ProbeFailureKind.None, "HTTPS 204 neutral");
            io.Reply = () => OfflineResponse.Create(200, "text/plain", "Microsoft Connect Test");
            var body = HttpsProbe.Execute(microsoft, io);
            check(body.Status == "Success" && body.FailureKind == ProbeFailureKind.None, "HTTPS Microsoft neutral");
            io.Reply = () => OfflineResponse.Create(302, "text/plain", "");
            var redirect = HttpsProbe.Execute(google, io);
            check(redirect.Status == "PortalOrIntercept" && redirect.FailureKind == ProbeFailureKind.None, "HTTPS redirect neutral");
            io.Reply = () => OfflineResponse.Create(200, "text/html", "login");
            var portal = HttpsProbe.Execute(microsoft, io);
            check(portal.Status == "PortalOrIntercept" && portal.FailureKind == ProbeFailureKind.None, "HTTPS HTML neutral");
            io.Reply = delegate { throw new WebException("fixture", null, WebExceptionStatus.ProtocolError,
                OfflineResponse.Create(503, "text/plain", "")); };
            var http = HttpsProbe.Execute(google, io);
            check(http.Status == "HTTP_503" && http.FailureKind == ProbeFailureKind.None, "HTTPS HTTP_503 neutral");
            check(trust.Status == "Failed", "HTTPS invalid certificate remains failed");
            var proxyTimeout = OfflineFailure(WebExceptionStatus.Timeout, "fixture", true);
            var proxyTls = OfflineFailure(WebExceptionStatus.TrustFailure, "fixture", true);
            check(proxyTimeout.UsedProxy && FailedWith(proxyTimeout, ProbeFailureKind.Timeout), "HTTPS proxy timeout");
            check(proxyTls.UsedProxy && FailedWith(proxyTls, ProbeFailureKind.TlsOrCertificate), "HTTPS proxy TLS");
            check(timeout.LatencyMs >= 0 && trust.LatencyMs >= 0, "HTTPS failure preserves elapsed time");

            // A body read IOException alone cannot establish a transport timeout or TLS failure.
            io.Reply = () => OfflineResponse.Create(200, "text/plain", null);
            check(FailedWith(HttpsProbe.Execute(microsoft, io), ProbeFailureKind.Other), "HTTPS body IOException");

            var mixed = CaptureHttpsAnswers(ok, timeout, trust);
            check(mixed.HttpsStatus == "Success" && mixed.HttpsSucceeded == 1 && mixed.HttpsAttempted == 3,
                "HTTPS mixed 1/3");
            var expired = CaptureHttpsAnswers(timeout, timeout, timeout);
            check(expired.HttpsStatus == "AllFailed" && expired.HttpsSucceeded == 0 && expired.HttpsAttempted == 3,
                "HTTPS timeouts 0/3");
            var tls = CaptureHttpsAnswers(trust, trust, trust);
            check(tls.HttpsStatus == "AllFailed" && tls.HttpsSucceeded == 0 && tls.HttpsAttempted == 3, "HTTPS TLS 0/3");
            check(CaptureHttpsAnswers(redirect, portal, timeout).CaptivePortalSuspected, "HTTPS portal consensus with timeout");
            check(!CaptureHttpsAnswers(trust, trust, timeout).CaptivePortalSuspected, "HTTPS TLS is not a portal");
            io.ResolveHost = host => new IPAddress[0];
            io.Status = System.Net.NetworkInformation.IPStatus.TimedOut;
            check(DnsProbe.Execute(io).All(p => p.FailureKind == ProbeFailureKind.None) &&
                IcmpProbe.Execute("127.0.0.1", io).FailureKind == ProbeFailureKind.None, "DNS and ICMP neutral");
            check(System.Text.RegularExpressions.Regex.IsMatch(mixed.HttpsEndpointResults,
                @"^www\.msftconnecttest\.com=Success@\d+ms;www\.google\.com=Failed@\d+ms;cp\.cloudflare\.com=Failed@\d+ms$"),
                "HTTPS endpoint format preserved");
            var cells = CsvLogger.FormatSampleRow(mixed).Split(',');
            check(CsvLogger.CsvColumnCount == 50 && cells.Length == 50 && cells[32] == "Success" &&
                cells[34] == mixed.HttpsEndpointResults, "HTTPS CSV keeps 50 columns");
        }

        private static Sample CaptureHttpsAnswers(ProbeResult microsoft, ProbeResult google, ProbeResult cloudflare)
        {
            var fixture = new CaptureFixture();
            var transport = new MixedTransport
            {
                HttpsAnswer = url => url.Contains("google.com") ? google :
                    url.Contains("cloudflare.com") ? cloudflare : microsoft
            };
            return new NetworkSampleCapture(fixture, transport, fixture).Capture(new List<Sample>(),
                new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero), true);
        }
    }
}
