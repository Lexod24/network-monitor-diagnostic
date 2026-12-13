using System;
using System.Collections.Generic;
using System.Text;
using System.Threading;

namespace NetworkMonitorApp
{
    internal sealed class PlanSession
    {
        private readonly object Gate = new object();
        private ChatGptCredentials cached;
        private readonly IPlanStore store;
        private readonly IPlanHttp http;
        private readonly IPlanRuntime runtime;

        internal PlanSession(IPlanStore store, IPlanHttp http, IPlanRuntime runtime)
        {
            this.store = store;
            this.http = http;
            this.runtime = runtime;
        }

        internal ChatGptCredentials GetFreshCredentials()
        {
            lock (Gate)
            {
                ChatGptCredentials credentials = LoadCredentialsUnlocked();
                if (credentials == null) return null;
                if (credentials.ExpiresUtc > runtime.UtcNow.AddMinutes(2)) return credentials;
                using (IPlanRefreshLock refreshMutex = runtime.RefreshLock())
                {
                    bool ownsMutex = false;
                    try { ownsMutex = refreshMutex.WaitOne(30000); }
                    catch (AbandonedMutexException) { ownsMutex = true; }
                    if (!ownsMutex) throw new InvalidOperationException("Another Network & System Monitor window is renewing ChatGPT access. Please retry shortly.");
                    try
                    {
                        cached = null;
                        credentials = LoadCredentialsUnlocked();
                        if (credentials == null) return null;
                        if (credentials.ExpiresUtc > runtime.UtcNow.AddMinutes(2)) return credentials;
                        Dictionary<string, string> form = new Dictionary<string, string>();
                        form["grant_type"] = "refresh_token";
                        form["client_id"] = credentials.ClientId;
                        form["refresh_token"] = credentials.RefreshToken;
                        form["resource"] = PlanProtocol.Resource;
                        Dictionary<string, object> token = (Dictionary<string, object>)PlanProtocol.Json.DeserializeObject(http.PostForm(PlanProtocol.TokenEndpoint, form));
                        string access = PlanProtocol.GetString(token, "access_token");
                        string refresh = PlanProtocol.GetString(token, "refresh_token");
                        string scopes = PlanProtocol.GetString(token, "scope");
                        if (String.IsNullOrEmpty(access) || String.IsNullOrEmpty(refresh)) throw new InvalidOperationException("ChatGPT could not renew the session. Reconnect the account.");
                        if (!String.IsNullOrEmpty(scopes) && !PlanProtocol.HasScope(scopes, PlanProtocol.RequiredScope)) throw new InvalidOperationException("ChatGPT plan permission is no longer available. Reconnect the account.");
                        credentials.AccessToken = access;
                        credentials.RefreshToken = refresh;
                        credentials.ExpiresUtc = runtime.UtcNow.AddSeconds(Math.Max(60, PlanProtocol.GetLong(token, "expires_in", 3600)));
                        SaveCredentialsUnlocked(credentials);
                        return credentials;
                    }
                    finally { refreshMutex.ReleaseMutex(); }
                }
            }
        }

        internal ChatGptCredentials LoadCredentials()
        {
            lock (Gate) return LoadCredentialsUnlocked();
        }

        private ChatGptCredentials LoadCredentialsUnlocked()
        {
            if (cached != null) return cached;
            try
            {
                byte[] clear = store.ReadSession();
                if (clear == null) return null;
                Dictionary<string, object> values = (Dictionary<string, object>)PlanProtocol.Json.DeserializeObject(Encoding.UTF8.GetString(clear));
                cached = new ChatGptCredentials
                {
                    ClientId = PlanProtocol.GetString(values, "client_id"),
                    AccessToken = PlanProtocol.GetString(values, "access_token"),
                    RefreshToken = PlanProtocol.GetString(values, "refresh_token"),
                    IdToken = PlanProtocol.GetString(values, "id_token"),
                    Subject = PlanProtocol.GetString(values, "subject"),
                    HostId = PlanProtocol.GetString(values, "host_id"),
                    ExpiresUtc = new DateTime(PlanProtocol.GetLong(values, "expires_utc_ticks", 0), DateTimeKind.Utc)
                };
                if (String.IsNullOrEmpty(cached.ClientId) || String.IsNullOrEmpty(cached.RefreshToken) || String.IsNullOrEmpty(cached.Subject))
                {
                    cached = null;
                    return null;
                }
                return cached;
            }
            catch { cached = null; return null; }
        }

        internal void SaveCredentials(ChatGptCredentials credentials)
        {
            lock (Gate) SaveCredentialsUnlocked(credentials);
        }

        private void SaveCredentialsUnlocked(ChatGptCredentials credentials)
        {
            store.EnsureDirectory();
            Dictionary<string, object> values = new Dictionary<string, object>();
            values["client_id"] = credentials.ClientId;
            values["access_token"] = credentials.AccessToken;
            values["refresh_token"] = credentials.RefreshToken;
            values["id_token"] = credentials.IdToken;
            values["subject"] = credentials.Subject;
            values["host_id"] = credentials.HostId;
            values["expires_utc_ticks"] = credentials.ExpiresUtc.Ticks;
            byte[] clear = Encoding.UTF8.GetBytes(PlanProtocol.Json.Serialize(values));
            store.WriteSession(clear);
            cached = credentials;
        }

        internal string Disconnect()
        {
            bool revoked = false;
            ChatGptCredentials current = LoadCredentials();
            if (current != null && !String.IsNullOrEmpty(current.RefreshToken))
            {
                try
                {
                    Dictionary<string, object> discovery = (Dictionary<string, object>)PlanProtocol.Json.DeserializeObject(http.GetJson("https://auth.openai.com/.well-known/openid-configuration"));
                    string endpoint = PlanProtocol.GetString(discovery, "revocation_endpoint");
                    if (!String.IsNullOrEmpty(endpoint))
                    {
                        Dictionary<string, string> form = new Dictionary<string, string>();
                        form["token"] = current.RefreshToken;
                        form["token_type_hint"] = "refresh_token";
                        form["client_id"] = current.ClientId;
                        http.PostForm(endpoint, form);
                        revoked = true;
                    }
                }
                catch { }
            }
            lock (Gate) cached = null;
            store.DeleteSession();
            store.ClearRegisteredClientId();
            return revoked
                ? "Signed out on this device and the ChatGPT session was revoked."
                : "Signed out on this device. Remote revocation could not be confirmed; remove this app in ChatGPT Settings if you want to revoke access.";
        }
    }
}
