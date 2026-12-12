using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web;
using System.Web.Script.Serialization;

namespace NetworkMonitorApp
{
    internal static partial class ChatGptPlanClient
    {
        private static string StorageDirectory
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NetworkMonitor"); }
        }

        private static string CredentialsPath { get { return Path.Combine(StorageDirectory, "chatgpt-session.bin"); } }
        private static string HostIdPath { get { return Path.Combine(StorageDirectory, "chatgpt-host-id.txt"); } }
        private static string RegisteredClientIdPath { get { return Path.Combine(StorageDirectory, "chatgpt-client-id.txt"); } }

        private static ChatGptCredentials GetFreshCredentials()
        {
            lock (Gate)
            {
                ChatGptCredentials credentials = LoadCredentialsUnlocked();
                if (credentials == null) return null;
                if (credentials.ExpiresUtc > DateTime.UtcNow.AddMinutes(2)) return credentials;
                using (Mutex refreshMutex = new Mutex(false, "Local\\NetworkMonitorChatGptRefresh"))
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
                        if (credentials.ExpiresUtc > DateTime.UtcNow.AddMinutes(2)) return credentials;
                        Dictionary<string, string> form = new Dictionary<string, string>();
                        form["grant_type"] = "refresh_token";
                        form["client_id"] = credentials.ClientId;
                        form["refresh_token"] = credentials.RefreshToken;
                        form["resource"] = Resource;
                        Dictionary<string, object> token = (Dictionary<string, object>)Json.DeserializeObject(PostForm(TokenEndpoint, form));
                        string access = GetString(token, "access_token");
                        string refresh = GetString(token, "refresh_token");
                        string scopes = GetString(token, "scope");
                        if (String.IsNullOrEmpty(access) || String.IsNullOrEmpty(refresh)) throw new InvalidOperationException("ChatGPT could not renew the session. Reconnect the account.");
                        if (!String.IsNullOrEmpty(scopes) && !HasScope(scopes, RequiredScope)) throw new InvalidOperationException("ChatGPT plan permission is no longer available. Reconnect the account.");
                        credentials.AccessToken = access;
                        credentials.RefreshToken = refresh;
                        credentials.ExpiresUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, GetLong(token, "expires_in", 3600)));
                        SaveCredentialsUnlocked(credentials);
                        return credentials;
                    }
                    finally { refreshMutex.ReleaseMutex(); }
                }
            }
        }

        private static ChatGptCredentials LoadCredentials()
        {
            lock (Gate) return LoadCredentialsUnlocked();
        }

        private static ChatGptCredentials LoadCredentialsUnlocked()
        {
            if (cached != null) return cached;
            try
            {
                if (!File.Exists(CredentialsPath)) return null;
                byte[] encrypted = File.ReadAllBytes(CredentialsPath);
                byte[] clear = ProtectedData.Unprotect(encrypted, Entropy, DataProtectionScope.CurrentUser);
                Dictionary<string, object> values = (Dictionary<string, object>)Json.DeserializeObject(Encoding.UTF8.GetString(clear));
                cached = new ChatGptCredentials
                {
                    ClientId = GetString(values, "client_id"),
                    AccessToken = GetString(values, "access_token"),
                    RefreshToken = GetString(values, "refresh_token"),
                    IdToken = GetString(values, "id_token"),
                    Subject = GetString(values, "subject"),
                    HostId = GetString(values, "host_id"),
                    ExpiresUtc = new DateTime(GetLong(values, "expires_utc_ticks", 0), DateTimeKind.Utc)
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

        private static void SaveCredentials(ChatGptCredentials credentials)
        {
            lock (Gate) SaveCredentialsUnlocked(credentials);
        }

        private static void SaveCredentialsUnlocked(ChatGptCredentials credentials)
        {
            Directory.CreateDirectory(StorageDirectory);
            Dictionary<string, object> values = new Dictionary<string, object>();
            values["client_id"] = credentials.ClientId;
            values["access_token"] = credentials.AccessToken;
            values["refresh_token"] = credentials.RefreshToken;
            values["id_token"] = credentials.IdToken;
            values["subject"] = credentials.Subject;
            values["host_id"] = credentials.HostId;
            values["expires_utc_ticks"] = credentials.ExpiresUtc.Ticks;
            byte[] clear = Encoding.UTF8.GetBytes(Json.Serialize(values));
            byte[] encrypted = ProtectedData.Protect(clear, Entropy, DataProtectionScope.CurrentUser);
            string temp = CredentialsPath + ".tmp";
            using (FileStream stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(encrypted, 0, encrypted.Length);
                stream.Flush(true);
            }
            if (File.Exists(CredentialsPath)) File.Replace(temp, CredentialsPath, null);
            else File.Move(temp, CredentialsPath);
            cached = credentials;
        }

        private static string LoadOrCreateHostId()
        {
            try
            {
                if (File.Exists(HostIdPath))
                {
                    string existing = File.ReadAllText(HostIdPath).Trim();
                    Guid parsed;
                    if (existing.StartsWith("urn:uuid:", StringComparison.Ordinal) && Guid.TryParse(existing.Substring(9), out parsed)) return existing;
                }
            }
            catch { }
            Directory.CreateDirectory(StorageDirectory);
            string value = "urn:uuid:" + Guid.NewGuid().ToString("D");
            File.WriteAllText(HostIdPath, value, new UTF8Encoding(false));
            return value;
        }

        private static string LoadRegisteredClientId()
        {
            try
            {
                if (!File.Exists(RegisteredClientIdPath)) return null;
                string value = File.ReadAllText(RegisteredClientIdPath).Trim();
                return IsValidIssuedClientId(value) ? value : null;
            }
            catch { return null; }
        }

        private static void SaveRegisteredClientId(string clientId)
        {
            if (!IsValidIssuedClientId(clientId)) throw new InvalidOperationException("OpenAI returned an invalid app registration ID.");
            Directory.CreateDirectory(StorageDirectory);
            string temp = RegisteredClientIdPath + ".tmp";
            File.WriteAllText(temp, clientId, new UTF8Encoding(false));
            if (File.Exists(RegisteredClientIdPath)) File.Replace(temp, RegisteredClientIdPath, null);
            else File.Move(temp, RegisteredClientIdPath);
        }

        private static bool IsValidIssuedClientId(string value)
        {
            return !String.IsNullOrWhiteSpace(value) && value.Length <= 256 && value != DynamicClientId &&
                value.All(delegate(char c) { return Char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.'; });
        }

        internal static string ResolveIssuedClientId(string savedClientId, string pendingClientId, string callbackClientId)
        {
            if (!String.IsNullOrEmpty(savedClientId)) return savedClientId;
            if (!String.IsNullOrEmpty(pendingClientId)) return pendingClientId;
            return callbackClientId;
        }

        private static void ClearRegisteredClientId()
        {
            try { if (File.Exists(RegisteredClientIdPath)) File.Delete(RegisteredClientIdPath); } catch { }
            try { if (File.Exists(RegisteredClientIdPath + ".tmp")) File.Delete(RegisteredClientIdPath + ".tmp"); } catch { }
        }
    }
}
