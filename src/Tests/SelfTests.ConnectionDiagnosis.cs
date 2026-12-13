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
    internal static partial class SelfTests
    {
        private static void TestConnectionDiagnosis(List<string> results)
        {
            TestDiagnosticRules(results);
            Test(results, "healthy window", HealthyWindow(), "Nu s-au detectat intreruperi");
            Test(results, "wifi disconnect", WindowWith(delegate(Sample s) { s.WifiState = "Disconnected"; }), "Wi-Fi");
            Test(results, "weak signal", WindowWith(delegate(Sample s) { s.WifiSignalPercent = 20; }), "Semnal Wi-Fi");
            IList<Sample> windowsEvidence = WindowWith(delegate(Sample s)
            {
                s.WifiChannel = 44; s.WifiBand = "5 GHz"; s.WifiRadioType = "802.11ax"; s.WifiReceiveRateMbps = 1201; s.WifiTransmitRateMbps = 960;
                s.Events = "WindowsWifiDisconnected:1;WindowsDhcpIssue:2;WifiAccessPointChanged";
            });
            string windowsEvidenceReport = DiagnosticEngine.Analyze(windowsEvidence, AppLanguage.English);
            string windowsEvidenceRomanian = DiagnosticEngine.Analyze(windowsEvidence, AppLanguage.Romanian);
            bool windowsEvidenceReported = windowsEvidenceReport.Contains("channel 44") && windowsEvidenceReport.Contains("Windows log: Wi-Fi disconnected ×6") &&
                windowsEvidenceReport.Contains("Windows logs:") && windowsEvidenceRomanian.Contains("canal 44") && windowsEvidenceRomanian.Contains("Jurnal Windows: Wi-Fi deconectat ×6");
            results.Add((windowsEvidenceReported ? "PASS" : "FAIL") + " | Wi-Fi and Windows evidence report | " + (windowsEvidenceReported ? "radio details and event categories appear in English and Romanian" : "channel=" + windowsEvidenceReport.Contains("channel 44") + ", count=" + windowsEvidenceReport.Contains("Windows log: Wi-Fi disconnected ×6") + ", access=" + windowsEvidenceReport.Contains("Windows logs:") + ", roChannel=" + windowsEvidenceRomanian.Contains("canal 44") + ", roCount=" + windowsEvidenceRomanian.Contains("Jurnal Windows: Wi-Fi deconectat ×6")));
            Test(results, "gateway ICMP non-response", WindowWith(delegate(Sample s) { s.GatewayPingStatus = "TimedOut"; s.GatewayLatencyMs = null; }), "probele ICMP nu au primit răspuns");
            Test(results, "all independent probes fail", WindowWith(delegate(Sample s) { s.InternetPingStatus = "TimedOut"; s.HttpsStatus = "AllFailed"; s.HttpsSucceeded = 0; s.HttpsAttempted = 3; }), "toate tintele ICMP IPv4/IPv6 si cele trei endpointuri HTTPS au esuat impreuna");
            Test(results, "one HTTPS endpoint fails but others work", WindowWith(delegate(Sample s) { s.InternetPingStatus = "TimedOut"; s.HttpsStatus = "Success"; s.HttpsSucceeded = 2; s.HttpsAttempted = 3; }), "nu confirma o cadere de Internet");
            Test(results, "dns failure", WindowWith(delegate(Sample s) { s.DnsStatus = "Failed"; }), "DNS");
            Test(results, "all DNS names fail", WindowWith(delegate(Sample s) { s.DnsStatus = "AllFailed"; s.DnsSucceeded = 0; s.DnsAttempted = 3; }), "toate cele trei nume de test");
            Test(results, "partial DNS results", WindowWith(delegate(Sample s) { s.DnsSucceeded = 2; s.DnsAttempted = 3; }), "raspunsuri diferite");
            Test(results, "per endpoint breakdown", WindowWith(delegate(Sample s) { s.HttpsEndpointResults = "www.msftconnecttest.com=Timeout;www.google.com=Success@24ms;cp.cloudflare.com=Failed"; s.HttpsAttempted = 3; s.HttpsSucceeded = 1; }), "www.google.com 6/6");
            Test(results, "icmp filtered but https works", WindowWith(delegate(Sample s) { s.InternetPingStatus = "Unavailable"; s.HttpsStatus = "Success"; }), "nu confirma o cadere de Internet");
            IList<Sample> gatewaySpikeWindow = HealthyWindow().Cast<Sample>().ToList();
            for (int i = 0; i < gatewaySpikeWindow.Count; i++) gatewaySpikeWindow[i].GatewayLatencyMs = i == gatewaySpikeWindow.Count - 1 ? 180 : 8;
            gatewaySpikeWindow[gatewaySpikeWindow.Count - 1].Events = String.Join(";", NetworkProbe.FindSampleEvents(gatewaySpikeWindow[gatewaySpikeWindow.Count - 1],
                gatewaySpikeWindow.Take(gatewaySpikeWindow.Count - 1).ToList()));
            Test(results, "gateway latency spike relative to recent baseline", gatewaySpikeWindow, "Creștere bruscă a latenței locale");
            ProbeResult majorityTargets = NetworkProbe.AggregateInternetTargets(new InternetTargetObservation[]
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                new InternetTargetObservation { Name = "Google", Status = "Success", LatencyMs = 40 },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            });
            bool majorityTargetAggregation = majorityTargets.Status == "Success" && majorityTargets.LatencyMs == 30;
            results.Add((majorityTargetAggregation ? "PASS" : "FAIL") + " | multi-target majority and median | " + (majorityTargetAggregation ? "2/3 targets reachable; median latency selected" : "target aggregation mismatch"));
            ProbeResult oneTarget = NetworkProbe.AggregateInternetTargets(new InternetTargetObservation[]
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 18 },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            });
            ProbeResult noTargets = NetworkProbe.AggregateInternetTargets(new InternetTargetObservation[]
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            });
            bool targetFailureStates = oneTarget.Status == "Partial" && oneTarget.LatencyMs == 18 && noTargets.Status == "AllFailed" && !noTargets.LatencyMs.HasValue;
            results.Add((targetFailureStates ? "PASS" : "FAIL") + " | partial and total target failure | " + (targetFailureStates ? "single target stays reachable; all-failed stays distinct" : "target failure classification mismatch"));
            Sample filteredTarget = BaseSample();
            filteredTarget.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                new InternetTargetObservation { Name = "Google", Status = "Success", LatencyMs = 24 },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            filteredTarget.Events = "InternetTargetDisagreement";
            Sample oneTargetNoHttps = BaseSample();
            oneTargetNoHttps.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            oneTargetNoHttps.HttpsStatus = "AllFailed";
            oneTargetNoHttps.Events = "InternetTargetDisagreement";
            Sample allUnavailable = BaseSample();
            allUnavailable.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            allUnavailable.HttpsStatus = "AllFailed";
            bool connectivityConsensus = NetworkProbe.DetermineConnectivity(filteredTarget) == "Partial" &&
                NetworkProbe.DetermineConnectivity(oneTargetNoHttps) == "Partial" && NetworkProbe.DetermineConnectivity(allUnavailable) == "OutageSuspected";
            results.Add((connectivityConsensus ? "PASS" : "FAIL") + " | endpoint disagreement and outage states | " + (connectivityConsensus ? "partial endpoint reachability is separated from suspected total outage" : "connectivity consensus mismatch"));
            IList<Sample> differingTargets = WindowWith(delegate(Sample s)
            {
                s.InternetPingStatus = "Success";
                s.InternetTargetResults = new List<InternetTargetObservation>
                {
                    new InternetTargetObservation { Name = "Cloudflare", Status = "Success", LatencyMs = 20 },
                    new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Quad9", Status = "Success", LatencyMs = 24 }
                };
            });
            bool destinationFinding = DiagnosticEngine.AssessLikelySegment(differingTargets, AppLanguage.English).IndexOf("Some external destinations", StringComparison.Ordinal) >= 0;
            results.Add((destinationFinding ? "PASS" : "FAIL") + " | destination-specific response disagreement | " + (destinationFinding ? "does not mislabel a single filtered target as full outage" : "destination disagreement not diagnosed"));
            IList<Sample> upstreamOutage = WindowWith(delegate(Sample s)
            {
                s.InternetPingStatus = "AllFailed";
                s.InternetTargetResults = new List<InternetTargetObservation>
                {
                    new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
                };
                s.HttpsStatus = "AllFailed";
            });
            bool upstreamFinding = DiagnosticEngine.AssessLikelySegment(upstreamOutage, AppLanguage.English).IndexOf("Beyond the gateway", StringComparison.Ordinal) >= 0;
            results.Add((upstreamFinding ? "PASS" : "FAIL") + " | gateway-isolated external outage | " + (upstreamFinding ? "gateway success separates upstream-path suspicion" : "upstream segment not identified"));
            IList<Sample> localOutage = WindowWith(delegate(Sample s)
            {
                s.GatewayPingStatus = "TimedOut";
                s.GatewayLatencyMs = null;
                s.InternetPingStatus = "AllFailed";
                s.InternetTargetResults = new List<InternetTargetObservation>
                {
                    new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                    new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
                };
                s.HttpsStatus = "AllFailed";
            });
            bool localFinding = DiagnosticEngine.AssessLikelySegment(localOutage, AppLanguage.English).IndexOf("Local link to gateway", StringComparison.Ordinal) >= 0;
            results.Add((localFinding ? "PASS" : "FAIL") + " | local gateway-correlated outage | " + (localFinding ? "classifies the first failing segment as local" : "local segment not identified"));
            IList<Sample> routeSwitch = WindowWith(delegate(Sample s) { s.ActiveInterfaceChanged = true; });
            bool routeSwitchFinding = DiagnosticEngine.AssessLikelySegment(routeSwitch, AppLanguage.English).IndexOf("switched the active route interface", StringComparison.Ordinal) >= 0;
            results.Add((routeSwitchFinding ? "PASS" : "FAIL") + " | active route switch diagnosis | " + (routeSwitchFinding ? "notes route transitions without inferring cause" : "route switch not surfaced"));
            IList<Sample> dnsOnly = WindowWith(delegate(Sample s) { s.DnsStatus = "AllFailed"; s.InternetPingStatus = "Success"; });
            bool dnsFinding = DiagnosticEngine.AssessLikelySegment(dnsOnly, AppLanguage.English).IndexOf("DNS", StringComparison.Ordinal) >= 0;
            results.Add((dnsFinding ? "PASS" : "FAIL") + " | DNS failure while external IP remains reachable | " + (dnsFinding ? "separates name resolution from IP reachability" : "DNS segment not identified"));
            bool traceArgumentsSafe = RouteTrace.BuildArguments() == "/d /4 /h 8 /w 350 1.1.1.1" &&
                RouteTrace.BuildArguments(true) == "/d /6 /h 8 /w 350 2606:4700:4700::1111" &&
                RouteTrace.SelectIpv6Route(false, true) && !RouteTrace.SelectIpv6Route(true, true);
            results.Add((traceArgumentsSafe ? "PASS" : "FAIL") + " | bounded route trace arguments | " + (traceArgumentsSafe ? "fixed target; eight hops; 350 ms per probe" : "route trace options changed"));
            string traceFixture = "Tracing route to 1.1.1.1 over a maximum of 8 hops\r\n  1    1 ms    2 ms    3 ms  192.168.1.1\r\n  2     *       *       *     Request timed out.\r\n  3    8 ms    9 ms   10 ms  1.1.1.1\r\nTrace complete.";
            List<RouteTraceHop> parsedTrace = RouteTrace.ParseHops(traceFixture);
            bool traceParser = parsedTrace.Count == 3 && parsedTrace[0].Responded && parsedTrace[0].Address == "192.168.1.1" &&
                !parsedTrace[1].Responded && String.IsNullOrEmpty(parsedTrace[1].Address) && parsedTrace[2].Responded &&
                RouteTrace.Summarize(parsedTrace, "1.1.1.1", AppLanguage.English) == Localization.Get(AppLanguage.English, "RouteTraceSummaryReached");
            results.Add((traceParser ? "PASS" : "FAIL") + " | route trace hop parsing | " + (traceParser ? "latencies, addresses, and unanswered hops are separated" : "route trace rows were not parsed correctly"));
            List<RouteTraceHop> partialTrace = RouteTrace.ParseHops("  1    2 ms    3 ms    4 ms  192.168.1.1\r\n  2     *       *       *     Request timed out.");
            string partialTraceSummary = RouteTrace.Summarize(partialTrace, "1.1.1.1", AppLanguage.English);
            bool partialTraceIsCautious = partialTrace.Count == 2 && partialTraceSummary.IndexOf("not reached", StringComparison.OrdinalIgnoreCase) >= 0 &&
                partialTraceSummary.IndexOf("outage", StringComparison.OrdinalIgnoreCase) < 0;
            results.Add((partialTraceIsCautious ? "PASS" : "FAIL") + " | route trace partial result interpretation | " + (partialTraceIsCautious ? "timeouts are described without claiming an outage" : "partial trace was overinterpreted"));
            List<RouteTraceHop> noReplyTrace = RouteTrace.ParseHops("  1     *       *       *     Request timed out.");
            bool noReplyTraceIsCautious = noReplyTrace.Count == 1 &&
                RouteTrace.Summarize(noReplyTrace, "1.1.1.1", AppLanguage.Romanian) == Localization.Get(AppLanguage.Romanian, "RouteTraceSummaryNoReplies") &&
                RouteTrace.Summarize(new List<RouteTraceHop>(), "1.1.1.1", AppLanguage.English) == Localization.Get(AppLanguage.English, "RouteTraceSummaryUnavailable");
            results.Add((noReplyTraceIsCautious ? "PASS" : "FAIL") + " | route trace no-response and empty states | " + (noReplyTraceIsCautious ? "both states are explained without a false outage diagnosis" : "route trace empty-state handling mismatch"));
            bool interfaceTypes = NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Wireless80211) == "Wi-Fi" &&
                NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Ethernet) == "Ethernet" &&
                NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Tunnel) == "Tunnel" &&
                NetworkProbe.DescribeInterfaceType(NetworkInterfaceType.Loopback) == "Other";
            results.Add((interfaceTypes ? "PASS" : "FAIL") + " | active interface categories | " + (interfaceTypes ? "Wi-Fi, Ethernet, and other types distinguished without names" : "interface type mapping mismatch"));
            Sample ethernetWifiOff = BaseSample(); ethernetWifiOff.ActiveInterfaceType = "Ethernet"; ethernetWifiOff.WifiRelevant = false; ethernetWifiOff.WifiState = "Disconnected";
            ethernetWifiOff.Events = String.Join(";", NetworkProbe.FindSampleEvents(ethernetWifiOff, new List<Sample>()));
            bool ethernetIgnoresWifi = !NetworkProbe.HasWifiIssue(ethernetWifiOff) &&
                DiagnosticEngine.Analyze(new List<Sample> { ethernetWifiOff }).IndexOf("adaptorul deconectat", StringComparison.OrdinalIgnoreCase) < 0 &&
                NetworkProbe.DetermineConnectivity(ethernetWifiOff) == "OK";
            results.Add((ethernetIgnoresWifi ? "PASS" : "FAIL") + " | Ethernet with Wi-Fi disconnected | " + (ethernetIgnoresWifi ? "inactive Wi-Fi is not diagnosed as the active fault" : "inactive Wi-Fi created a false finding"));
            Sample wifiDisconnected = BaseSample(); wifiDisconnected.WifiState = "Disconnected"; wifiDisconnected.ActiveInterfaceType = "Wi-Fi"; wifiDisconnected.WifiRelevant = true;
            wifiDisconnected.Events = String.Join(";", NetworkProbe.FindSampleEvents(wifiDisconnected, new List<Sample>()));
            bool activeWifiRecognized = NetworkProbe.HasWifiIssue(wifiDisconnected) && wifiDisconnected.Events.Contains("WiFiDisconnected") &&
                NetworkProbe.DetermineConnectivity(wifiDisconnected) == "Degraded";
            results.Add((activeWifiRecognized ? "PASS" : "FAIL") + " | active Wi-Fi disconnect | " + (activeWifiRecognized ? "disconnect affects status only when Wi-Fi is the active route" : "active Wi-Fi disconnect not diagnosed"));
            Sample partialHttps = BaseSample(); partialHttps.HttpsStatus = "Success"; partialHttps.HttpsSucceeded = 2; partialHttps.HttpsAttempted = 3; partialHttps.Events = "HTTPSProbeDisagreement";
            bool partialHttpsIsPartial = NetworkProbe.DetermineConnectivity(partialHttps) == "Partial";
            results.Add((partialHttpsIsPartial ? "PASS" : "FAIL") + " | one HTTPS endpoint fails, others succeed | " + (partialHttpsIsPartial ? "reports partial endpoint evidence, not degraded Internet" : "partial HTTPS was overclassified"));
            Sample gatewayPingFiltered = BaseSample(); gatewayPingFiltered.GatewayPingStatus = "TimedOut"; gatewayPingFiltered.Events = "GatewayUnreachable";
            bool gatewayFilterIsNotOutage = NetworkProbe.DetermineConnectivity(gatewayPingFiltered) == "OK";
            results.Add((gatewayFilterIsNotOutage ? "PASS" : "FAIL") + " | gateway ICMP filtered but Internet works | " + (gatewayFilterIsNotOutage ? "gateway ping alone does not lower Internet status" : "gateway ICMP was overinterpreted"));
            Sample ipv6Only = BaseSample();
            ipv6Only.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            ipv6Only.InternetPingStatus = "AllFailed"; ipv6Only.InternetLatencyMs = null;
            ipv6Only.Ipv6TargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare IPv6", Status = "Success", LatencyMs = 31 },
                new InternetTargetObservation { Name = "Google IPv6", Status = "Success", LatencyMs = 35 },
                new InternetTargetObservation { Name = "Quad9 IPv6", Status = "Unavailable" }
            };
            ipv6Only.Ipv6LatencyMs = 33;
            ipv6Only.Events = String.Join(";", NetworkProbe.FindSampleEvents(ipv6Only, new List<Sample>()));
            bool ipv6Reachable = NetworkProbe.CountExternalSuccesses(ipv6Only) == 2 &&
                NetworkProbe.DetermineConnectivity(ipv6Only) == "OK" &&
                DiagnosticEngine.Analyze(new List<Sample> { ipv6Only }).Contains("Cloudflare IPv6");
            results.Add((ipv6Reachable ? "PASS" : "FAIL") + " | IPv6-only Internet reachability | " + (ipv6Reachable ? "IPv6 success prevents a false total outage" : "IPv6 reachability was lost or mislabeled"));
            bool scheduledHttps = NetworkProbe.ShouldCheckHttps(true, 3) && NetworkProbe.ShouldCheckHttps(false, 0) &&
                !NetworkProbe.ShouldCheckHttps(false, 2);
            results.Add((scheduledHttps ? "PASS" : "FAIL") + " | periodic HTTPS verification | " + (scheduledHttps ? "HTTPS runs every DNS interval and sooner on weak IP evidence" : "HTTPS schedule mismatch"));
            bool portalResponse = HttpsProbe.ClassifyUnexpectedHttpsResponse(302, "text/html", false) == "PortalOrIntercept" &&
                HttpsProbe.ClassifyUnexpectedHttpsResponse(200, "text/html; charset=utf-8", false) == "PortalOrIntercept" &&
                HttpsProbe.ClassifyUnexpectedHttpsResponse(200, "text/plain", false) == "HTTP_200" &&
                HttpsProbe.ClassifyUnexpectedHttpsResponse(204, "", true) == "Success";
            results.Add((portalResponse ? "PASS" : "FAIL") + " | captive portal/interception response classification | " + (portalResponse ? "redirect/HTML flagged as a clue without treating it as success" : "HTTP response classification mismatch"));
            bool portalConsensus = NetworkProbe.IsCaptivePortalSuspected(new ProbeResult[]
            {
                new ProbeResult { Status = "PortalOrIntercept" },
                new ProbeResult { Status = "PortalOrIntercept" },
                new ProbeResult { Status = "HTTP_403" }
            }) && !NetworkProbe.IsCaptivePortalSuspected(new ProbeResult[] { new ProbeResult { Status = "PortalOrIntercept" }, new ProbeResult { Status = "Success" } });
            Sample portalSample = BaseSample(); portalSample.InternetTargetResults = null; portalSample.InternetPingStatus = "AllFailed";
            portalSample.HttpsStatus = "AllFailed"; portalSample.CaptivePortalSuspected = true; portalSample.Events = "CaptivePortalSuspected";
            portalConsensus = portalConsensus && NetworkProbe.DetermineConnectivity(portalSample) == "Degraded" &&
                DiagnosticEngine.AssessLikelySegment(new List<Sample> { portalSample }, AppLanguage.Romanian).IndexOf("Portal captiv", StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((portalConsensus ? "PASS" : "FAIL") + " | portal needs multiple independent indications | " + (portalConsensus ? "single endpoint is not enough; portal is separated from total outage" : "portal evidence was over/under-classified"));
            bool proxyDetection = HttpsProbe.IsUsingProxy(new WebProxy("http://127.0.0.1:8888"), new Uri("https://example.com/")) &&
                !HttpsProbe.IsUsingProxy(new WebProxy(), new Uri("https://example.com/"));
            results.Add((proxyDetection ? "PASS" : "FAIL") + " | system proxy use detection | " + (proxyDetection ? "records only proxy use, not its address" : "proxy mode detection mismatch"));
            bool relativeSpike = NetworkProbe.IsLatencySpike(220, new double?[] { 78, 82, 80, 79 }) &&
                !NetworkProbe.IsLatencySpike(180, new double?[] { 178, 181, 179, 180 }) &&
                !NetworkProbe.IsLatencySpike(180, new double?[] { 25, 27 });
            results.Add((relativeSpike ? "PASS" : "FAIL") + " | relative latency spike baseline | " + (relativeSpike ? "detects a jump, not a stable high RTT or a short baseline" : "relative latency classification mismatch"));
            Sample ipv6Unavailable = BaseSample();
            ipv6Unavailable.InternetPingStatus = "AllFailed";
            ipv6Unavailable.InternetTargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Google", Status = "TimedOut" },
                new InternetTargetObservation { Name = "Quad9", Status = "TimedOut" }
            };
            ipv6Unavailable.Ipv6TargetResults = new List<InternetTargetObservation>
            {
                new InternetTargetObservation { Name = "Cloudflare IPv6", Status = "Unavailable" },
                new InternetTargetObservation { Name = "Google IPv6", Status = "Unavailable" },
                new InternetTargetObservation { Name = "Quad9 IPv6", Status = "Unavailable" }
            };
            bool unsupportedIpv6IsNotLoss = NetworkProbe.CountExternalSuccesses(ipv6Unavailable) == 0 &&
                !ipv6Unavailable.Ipv6TargetResults.Any(delegate(InternetTargetObservation result) { return result.Status != "Unavailable"; }) &&
                NetworkProbe.Ipv6SockAddrSize() == 28;
            results.Add((unsupportedIpv6IsNotLoss ? "PASS" : "FAIL") + " | IPv6 unavailable and sockaddr layout | " + (unsupportedIpv6IsNotLoss ? "unsupported IPv6 targets are excluded; Windows sockaddr layout is correct" : "IPv6 unavailable status or native layout mismatch"));
        }
    }
}
