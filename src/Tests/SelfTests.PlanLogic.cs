using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class PlanFixture : IPlanStore, IPlanRuntime, IPlanHttp, IPlanCallback, IPlanRefreshLock
        {
            internal byte[] Data;
            internal string Pending, Failure, Mode;
            internal bool Stopped, Released, Revoked, Streamed, HasHint;
            internal int Posts, Timeout;
            internal string Subject = "fixture";
            internal TimeSpan Deadline;
            private string state;
            internal readonly PlanSession Session;
            internal PlanFixture() { Session = new PlanSession(this, this, this); }
            internal string Connect() { return new PlanSignIn(Session, this, this, this).Connect(this); }
            public DateTime UtcNow { get { return new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc); } }
            public byte[] ReadSession() { return Data; }
            public void WriteSession(byte[] clear) { Data = clear; }
            public void DeleteSession() { Data = null; }
            public void EnsureDirectory() { }
            public string LoadRegisteredClientId() { return Pending; }
            public void SaveRegisteredClientId(string clientId) { Pending = clientId; }
            public void ClearRegisteredClientId() { Pending = null; }
            public string LoadOrCreateHostId() { return "fixture"; }
            public IPlanRefreshLock RefreshLock() { return this; }
            public bool WaitOne(int timeout)
            {
                Timeout = timeout;
                if (Mode == "abandoned") throw new AbandonedMutexException();
                if (Mode == "removed") Data = null;
                if (Mode == "updated")
                {
                    var copy = new PlanSession(this, this, this);
                    var current = copy.LoadCredentials();
                    current.ExpiresUtc = UtcNow.AddHours(1);
                    copy.SaveCredentials(current);
                }
                return Mode != "busy";
            }
            public void ReleaseMutex() { Released = true; }
            public void Dispose() { }
            public Dictionary<string, object> Validate(string id, string keys, string client, string nonce, DateTime now)
            {
                return new Dictionary<string, object> { { "sub", Subject } };
            }
            public int Start() { return 12345; }
            public void Stop() { Stopped = true; }
            public void ProcessBrowser(string url)
            {
                var query = HttpUtility.ParseQueryString(new Uri(url).Query);
                state = query["state"];
                HasHint = query["id_token_hint"] != null;
            }
            public Dictionary<string, string> Receive(string uri, TimeSpan timeout)
            {
                Deadline = timeout;
                var callback = new Dictionary<string, string> { { "state", Mode == "mismatch" ? "" : state } };
                if (Failure != null) callback["error"] = Failure;
                if (Mode != "no-code") callback["code"] = "fixture";
                if (Mode != "no-client") callback["client_id"] = Mode == "changed" ? "other" : "fixture";
                return callback;
            }
            public string GetJson(string url)
            {
                if (Mode == "offline") throw new WebException();
                return "{\"revocation_endpoint\":\"fixture\"}";
            }
            public string PostForm(string url, Dictionary<string, string> form)
            {
                Posts++;
                if (url == "fixture") { Revoked = true; return ""; }
                if (Mode == "network") throw new WebException();
                if (Mode == "missing") return "{}";
                return PlanProtocol.Json.Serialize(new {
                    access_token = "fixture", refresh_token = "fixture", id_token = "fixture",
                    scope = Mode == "permission" ? "other" : PlanProtocol.RequiredScope, expires_in = 1
                });
            }
            public string GetFirstAvailableModel(string accessToken) { return "fixture"; }
            public string PostResponses(string accessToken, Dictionary<string, object> body)
            {
                Streamed = (bool)body["stream"] && !(bool)body["store"];
                return "example";
            }
        }

        private static bool PlanFails(Action action, string expected)
        {
            try { action(); }
            catch (InvalidOperationException ex) { return ex.Message.Contains(expected); }
            return false;
        }

        private static void TestPlanLogic(List<string> results)
        {
            Action<bool, string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | ChatGPT: " + name);
            var f = new PlanFixture();
            var explanation = new PlanExplanation(f.Session, f);
            check(PlanFails(() => explanation.Explain(null, AppLanguage.English), "Connect"), "offline session");
            f.Data = Encoding.UTF8.GetBytes("{}");
            check(f.Session.LoadCredentials() == null, "incomplete local data");
            f.Data = new byte[] { 0xff };
            check(f.Session.LoadCredentials() == null, "malformed local data");
            f.Data = null;
            f.Mode = "mismatch";
            check(PlanFails(() => f.Connect(), "validated") && f.Stopped && f.Posts == 0, "callback state and cleanup");
            f.Mode = null;
            f.Failure = "access_denied";
            check(PlanFails(() => f.Connect(), "not approved"), "consent declined");
            f.Failure = "other";
            check(PlanFails(() => f.Connect(), "did not complete"), "callback error");
            f.Failure = null;
            f.Mode = "no-code";
            check(PlanFails(() => f.Connect(), "authorization code"), "missing authorization code");
            f.Mode = "no-client";
            check(PlanFails(() => f.Connect(), "client ID"), "missing registration");
            f.Mode = "network";
            check(PlanFails(() => f.Connect(), "network error") && f.Pending == "fixture", "retry keeps registration");
            f.Mode = "missing";
            check(PlanFails(() => f.Connect(), "incomplete"), "incomplete response");
            f.Mode = "permission";
            check(PlanFails(() => f.Connect(), "permission"), "scope required");
            f.Mode = null;
            check(f.Connect().Contains("connected") && f.Pending == null && f.Deadline.TotalMinutes == 15, "successful connection");
            check(f.Session.LoadCredentials().ExpiresUtc == f.UtcNow.AddSeconds(60), "minimum session lifetime");
            f.Mode = "changed";
            check(PlanFails(() => f.Connect(), "registration") && f.HasHint, "registration mismatch");
            f.Mode = null;
            f.Subject = "other";
            check(PlanFails(() => f.Connect(), "account"), "account mismatch");
            f.Mode = "busy";
            check(PlanFails(() => f.Session.GetFreshCredentials(), "retry") && f.Timeout == 30000 && !f.Released, "refresh lock timeout");
            f.Mode = "missing";
            check(PlanFails(() => f.Session.GetFreshCredentials(), "renew") && f.Released, "release after renewal failure");
            f.Mode = "permission";
            check(PlanFails(() => f.Session.GetFreshCredentials(), "permission"), "scope lost");
            f.Mode = "abandoned";
            check(explanation.Explain(null, AppLanguage.Romanian) == "example" && f.Streamed, "recover abandoned lock");
            f.Mode = "updated";
            int before = f.Posts;
            check(f.Session.GetFreshCredentials() != null && f.Posts == before, "reuse concurrent refresh");
            check(explanation.Explain(null, AppLanguage.English) == "example" && f.Posts == before, "reuse fresh session");
            check(f.Session.Disconnect().Contains("revoked") && f.Revoked && f.Data == null, "confirmed sign out");
            f = new PlanFixture();
            f.Connect();
            f.Mode = "offline";
            check(f.Session.Disconnect().Contains("could not be confirmed") && f.Data == null, "offline sign out");
            f = new PlanFixture();
            f.Connect();
            f.Mode = "removed";
            check(f.Session.GetFreshCredentials() == null && f.Released, "session removed during wait");

            Func<string, string> model = text => PlanResponse.Model(new StringReader(text));
            check(PlanFails(() => model("{}"), "model list"), "missing model list");
            check(PlanFails(() => model("{\"models\":[]}"), "No ChatGPT"), "empty model list");
            check(model("{\"models\":[null,{\"visibility\":\"list\",\"slug\":\"first\"}]}") == "first", "first available model");
            Func<string, string> parse = text => PlanResponse.Explanation(new StringReader(text));
            string delta = "data: {\"type\":\"response.output_text.delta\",\"delta\":\"abc\"}\n";
            check(parse("event: test\ndata: {\ndata: null\n" + delta + delta + "data: [DONE]") == "abcabc", "combine valid deltas");
            check(parse(delta + "data: {\"type\":\"response.completed\"}") == "abc", "completion event");
            check(PlanFails(() => parse(delta), "before completion"), "truncated stream");
            check(PlanFails(() => parse("data: {\"type\":\"response.failed\"}"), "could not complete"), "failed stream");
            check(PlanErrors.SafeMessage(null) == "unknown error" && PlanErrors.SafeMessage("a\r\nb") == "a  b"
                && PlanErrors.SafeMessage(new string('x', 181)).Length == 180, "short single-line error");
            check(PlanProtocol.FormEncode(new Dictionary<string, string> { { "x", "a &" } }) == "x=a+%26", "form encoding");
            check(!PlanProtocol.IsValidIssuedClientId(PlanProtocol.DynamicClientId) && !PlanProtocol.IsValidIssuedClientId("a b"), "invalid registration");
            check(PlanSummary.BuildAggregatedSummary(null, AppLanguage.Romanian) == "Nu sunt probe.", "empty aggregate");
            var runtime = new PlanRuntime();
            check(runtime.UtcNow.Kind == DateTimeKind.Utc &&
                PlanFails(() => runtime.Validate(null, "{}", "fixture", "fixture", runtime.UtcNow), "Missing OpenID"), "UTC and identity validation");
            HttpWebRequest sent = null;
            byte[] data = null;
            string response = "{}";
            var http = new PlanHttp((request, payload, parseBody) =>
            {
                sent = request;
                data = payload;
                return parseBody(new StringReader(response));
            });
            check(http.GetJson(PlanProtocol.JwksEndpoint) == "{}" && sent.Method == "GET"
                && sent.Timeout == 15000 && sent.ReadWriteTimeout == 15000 && data == null, "JSON request");
            http.PostForm(PlanProtocol.TokenEndpoint, new Dictionary<string, string> { { "value", "a b" } });
            check(sent.Method == "POST" && sent.ContentType == "application/x-www-form-urlencoded" &&
                sent.Timeout == 30000 && sent.ReadWriteTimeout == 30000 && Encoding.UTF8.GetString(data) == "value=a+b", "form request");
            response = "{\"models\":[{\"visibility\":\"list\",\"slug\":\"first\"}]}";
            check(http.GetFirstAvailableModel("fixture") == "first" && sent.RequestUri.AbsolutePath.EndsWith("/models") &&
                sent.Timeout == 20000 && sent.ReadWriteTimeout == 20000 && sent.Method == "GET", "model request");
            response = delta + "data: [DONE]";
            check(http.PostResponses("fixture", new Dictionary<string, object>()) == "abc"
                && sent.Method == "POST" && sent.ContentType == "application/json" && sent.Accept == "text/event-stream"
                && sent.Timeout == 90000 && sent.ReadWriteTimeout == 90000 && !sent.KeepAlive
                && sent.ContentLength == data.Length && sent.RequestUri.AbsolutePath.EndsWith("/responses"), "stream request");
            TestWindowsPlanStore(check);
        }

        private static void TestWindowsPlanStore(Action<bool, string> check)
        {
            string root = Path.Combine(Path.GetTempPath(), "NetworkMonitor-PlanTest-" + Guid.NewGuid().ToString("N"));
            var store = new WindowsPlanStore(root);
            try
            {
                check(store.ReadSession() == null && store.LoadRegisteredClientId() == null, "empty isolated storage");
                string host = store.LoadOrCreateHostId();
                check(host.StartsWith("urn:uuid:") && store.LoadOrCreateHostId() == host, "persistent host id");
                check(PlanFails(() => store.SaveRegisteredClientId("!"), "invalid"), "reject invalid registration");
                store.SaveRegisteredClientId("first");
                store.SaveRegisteredClientId("second");
                check(store.LoadRegisteredClientId() == "second", "replace registration");
                store.ClearRegisteredClientId();
                check(store.LoadRegisteredClientId() == null, "clear registration");
                store.EnsureDirectory();
                store.WriteSession(new byte[] { 1 });
                byte[] sample = new byte[] { 2, 3 };
                store.WriteSession(sample);
                check(store.ReadSession().SequenceEqual(sample)
                    && !File.ReadAllBytes(Path.Combine(root, "chatgpt-session.bin")).SequenceEqual(sample), "protected session round trip");
                store.DeleteSession();
                check(store.ReadSession() == null, "local session removal");
            }
            finally
            {
                if (Directory.Exists(root))
                {
                    foreach (string name in new[] { "chatgpt-host-id.txt", "chatgpt-client-id.txt", "chatgpt-session.bin",
                        "chatgpt-client-id.txt.tmp", "chatgpt-session.bin.tmp" }) File.Delete(Path.Combine(root, name));
                    Directory.Delete(root);
                }
            }
        }
    }
}
