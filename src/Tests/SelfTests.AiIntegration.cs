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
        private static void TestAiIntegration(List<string> results)
        {
            bool pkce = ChatGptPlanClient.CreateCodeChallenge("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk") == "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";
            results.Add((pkce ? "PASS" : "FAIL") + " | PKCE S256 | " + (pkce ? "RFC challenge vector matches" : "challenge mismatch"));
            bool loopbackCallback = false;
            string loopbackError = "";
            try { loopbackCallback = ChatGptPlanClient.SelfTestLoopbackCallback(); }
            catch (Exception exception) { loopbackError = exception.Message; }
            results.Add((loopbackCallback ? "PASS" : "FAIL") + " | OAuth loopback callback | " + (loopbackCallback ? "local callback received and parsed" : "local callback failed: " + loopbackError));
            bool pendingClientIdRetained = ChatGptPlanClient.ResolveIssuedClientId(null, "issued-client", "new-callback-client") == "issued-client" &&
                ChatGptPlanClient.ResolveIssuedClientId("saved-client", "pending-client", "callback-client") == "saved-client";
            results.Add((pendingClientIdRetained ? "PASS" : "FAIL") + " | OAuth client registration retry | " + (pendingClientIdRetained ? "saved registration ID wins on retry" : "retry registration ID selection failed"));
            string invalidGrantMessage = ChatGptPlanClient.BuildSignInFailureMessage("invalid_grant", "exchanging the authorization code", "(HTTP 400; OAuth error: invalid_grant)");
            bool actionableInvalidGrant = invalidGrantMessage.IndexOf("fresh sign-in", StringComparison.OrdinalIgnoreCase) >= 0 &&
                invalidGrantMessage.IndexOf("kept", StringComparison.OrdinalIgnoreCase) >= 0 &&
                invalidGrantMessage.IndexOf("expired or was already used", StringComparison.OrdinalIgnoreCase) < 0;
            results.Add((actionableInvalidGrant ? "PASS" : "FAIL") + " | OAuth invalid_grant recovery | " + (actionableInvalidGrant ? "retry guidance preserves registration" : "invalid_grant retry guidance missing"));
            bool requestIdSanitized = ChatGptPlanClient.SanitizeRequestId("req_ABC-123") == "req_ABC-123" &&
                ChatGptPlanClient.SanitizeRequestId("req_ABC;secret") == null;
            results.Add((requestIdSanitized ? "PASS" : "FAIL") + " | OAuth request ID display | " + (requestIdSanitized ? "safe request IDs retained; other text rejected" : "request ID sanitization failed"));
            TestOidc(results);
            IList<Sample> privacySamples = HealthyWindow();
            privacySamples[0].Ipv6TargetResults = new List<InternetTargetObservation> { new InternetTargetObservation { Name = "Cloudflare IPv6", Status = "Success" } };
            privacySamples[0].WifiChannel = 44; privacySamples[0].WifiBand = "5 GHz"; privacySamples[0].WifiRadioType = "802.11ax";
            privacySamples[0].WifiReceiveRateMbps = 1201; privacySamples[0].WifiTransmitRateMbps = 960;
            privacySamples[0].Events = "WindowsWifiDisconnected:2;WindowsDhcpIssue:1;WifiAccessPointChanged;MyPrivateWifi;WindowsRawMessage:secret";
            string summary = ChatGptPlanClient.BuildAggregatedSummary(privacySamples, AppLanguage.English);
            bool sanitized = summary.IndexOf("192.0.2.45", StringComparison.Ordinal) < 0 && summary.IndexOf("MyPrivateWifi", StringComparison.Ordinal) < 0 &&
                summary.IndexOf("1.1.1.1", StringComparison.Ordinal) < 0 && summary.IndexOf("8.8.8.8", StringComparison.Ordinal) < 0 &&
                summary.IndexOf("2606:4700:4700::1111", StringComparison.Ordinal) < 0 && summary.IndexOf("AA-BB-CC-DD-EE-FF", StringComparison.Ordinal) < 0 &&
                summary.IndexOf("WindowsRawMessage", StringComparison.Ordinal) < 0 && summary.Contains("WindowsWifiDisconnected:2") && summary.Contains("wifi_channel=44");
            results.Add((sanitized ? "PASS" : "FAIL") + " | AI summary privacy | " + (sanitized ? "no raw network identifiers" : "raw identifier present"));
            privacySamples[privacySamples.Count - 1].WifiSsid = "Private Test Network";
            privacySamples[privacySamples.Count - 1].WifiBssid = "AA-BB-CC-DD-EE-FF";
            string reportPreviewDefault = ReportExportFormatter.BuildPreview("base report", privacySamples, false, AppLanguage.English);
            string reportPreviewDisclosed = ReportExportFormatter.BuildPreview("base report", privacySamples, true, AppLanguage.English);
            bool reportPrivacyGate = reportPreviewDefault == "base report" && reportPreviewDisclosed.Contains("Private Test Network") && reportPreviewDisclosed.Contains("AA-BB-CC-DD-EE-FF");
            results.Add((reportPrivacyGate ? "PASS" : "FAIL") + " | report export identifier disclosure | " + (reportPrivacyGate ? "identifiers hidden by default and revealed only by explicit preview choice" : "report identifier disclosure policy failed"));
            Dictionary<string, object> aiPayload = ChatGptPlanClient.CreateResponsesPayload("test-model",
                new Dictionary<string, object> { { "role", "developer" }, { "content", "instructions" } },
                new Dictionary<string, object> { { "role", "user" }, { "content", summary } });
            bool noStoreStreaming = aiPayload.ContainsKey("store") && aiPayload["store"].Equals(false) && aiPayload.ContainsKey("stream") && aiPayload["stream"].Equals(true);
            results.Add((noStoreStreaming ? "PASS" : "FAIL") + " | Responses privacy flags | " + (noStoreStreaming ? "store=false and stream=true" : "required request flags missing"));
            bool aiEndpoints = AiProviderClient.GetEndpoint(AiProvider.Ollama) == "http://127.0.0.1:11434/api/chat" &&
                AiProviderClient.GetEndpoint(AiProvider.Gemini).StartsWith("https://generativelanguage.googleapis.com/", StringComparison.Ordinal) &&
                AiProviderClient.GetEndpoint(AiProvider.Groq) == "https://api.groq.com/openai/v1/chat/completions";
            results.Add((aiEndpoints ? "PASS" : "FAIL") + " | alternate AI provider endpoints | " + (aiEndpoints ? "local Ollama and HTTPS cloud providers configured" : "provider endpoint mismatch"));
            bool aiPrompt = AiProviderClient.BuildPrompt("aggregate-only-test", AppLanguage.Romanian).StartsWith("Explain this network-monitoring report in plain Romanian.", StringComparison.Ordinal) &&
                AiProviderClient.BuildPrompt("aggregate-only-test", AppLanguage.English).Contains("aggregate-only-test");
            results.Add((aiPrompt ? "PASS" : "FAIL") + " | alternate AI prompt language and report | " + (aiPrompt ? "language and aggregated report included" : "prompt content mismatch"));
            bool rejectsMissingCloudKey = false;
            try { AiProviderClient.Validate(new AiProviderSettings { Provider = AiProvider.Groq, Model = "test-model", ApiKey = "" }); }
            catch (InvalidOperationException) { rejectsMissingCloudKey = true; }
            bool acceptsOllamaWithoutKey = true;
            try { AiProviderClient.Validate(new AiProviderSettings { Provider = AiProvider.Ollama, Model = "qwen3:4b", ApiKey = "" }); }
            catch { acceptsOllamaWithoutKey = false; }
            bool providerValidation = rejectsMissingCloudKey && acceptsOllamaWithoutKey;
            results.Add((providerValidation ? "PASS" : "FAIL") + " | alternate AI credential validation | " + (providerValidation ? "cloud key required; local Ollama key not required" : "provider credential validation failed"));
            bool aiResponseParsing = AiProviderClient.ParseOllamaResponse("{\"message\":{\"content\":\"local answer\"}}") == "local answer" &&
                AiProviderClient.ParseGeminiResponse("{\"candidates\":[{\"content\":{\"parts\":[{\"text\":\"gemini answer\"}]}}]}") == "gemini answer" &&
                AiProviderClient.ParseOpenAiCompatibleResponse("{\"choices\":[{\"message\":{\"content\":\"groq answer\"}}]}") == "groq answer";
            results.Add((aiResponseParsing ? "PASS" : "FAIL") + " | alternate AI response parsing | " + (aiResponseParsing ? "Ollama, Gemini, and Groq response shapes parsed" : "provider response parsing mismatch"));
            bool dpapiSettingsRoundTrip = false;
            try
            {
                string testSettings = "{\"provider\":\"Groq\",\"apiKey\":\"test-secret\"}";
                byte[] protectedSettings = AiProviderClient.ProtectSettings(testSettings);
                dpapiSettingsRoundTrip = Encoding.UTF8.GetString(protectedSettings) != testSettings && AiProviderClient.UnprotectSettings(protectedSettings) == testSettings;
            }
            catch { dpapiSettingsRoundTrip = false; }
            results.Add((dpapiSettingsRoundTrip ? "PASS" : "FAIL") + " | AI settings DPAPI protection | " + (dpapiSettingsRoundTrip ? "per-user encrypted settings round trip" : "settings encryption round trip failed"));
        }
    }
}
