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
        private const string DynamicClientId = "dynamic_agent_client";
        private const string AuthEndpoint = "https://auth.openai.com/api/accounts/authorize";
        private const string TokenEndpoint = "https://auth.openai.com/api/accounts/oauth/token";
        private const string JwksEndpoint = "https://auth.openai.com/.well-known/jwks.json";
        private const string Resource = "https://api.openai.com/v1";
        private const string RequiredScope = "chatgpt.tokens.use.direct";
        private const int PreferredLoopbackPort = 1455;
        private const int CallbackTimeoutMinutes = 15;
        private const string Scope = "openid profile email offline_access resource.invoke chatgpt.tokens.use.direct";
        private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("NetworkMonitor.ChatGPT.credentials.v1");
        private static readonly object Gate = new object();
        private static ChatGptCredentials cached;
        private static readonly JavaScriptSerializer Json = CreateSerializer();

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 4 * 1024 * 1024;
            serializer.RecursionLimit = 64;
            return serializer;
        }

        public static bool IsConnected { get { return LoadCredentials() != null; } }

        public static string Connect()
        {
            ChatGptCredentials previous = LoadCredentials();
            string registeredClientId = previous == null ? LoadRegisteredClientId() : previous.ClientId;
            string hostId = LoadOrCreateHostId();
            string state = RandomBase64Url(32);
            string nonce = RandomBase64Url(32);
            string verifier = RandomBase64Url(32);
            string challenge = CreateCodeChallenge(verifier);
            int port;
            TcpListener listener = StartLoopbackListener(out port);
            string redirectUri = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/auth/callback";
            Dictionary<string, string> query = new Dictionary<string, string>();
            string requestStage = "opening the authorization page";
            query["client_id"] = previous == null && String.IsNullOrEmpty(registeredClientId) ? DynamicClientId : registeredClientId;
            query["response_type"] = "code";
            query["redirect_uri"] = redirectUri;
            query["scope"] = Scope;
            query["resource"] = Resource;
            query["state"] = state;
            query["nonce"] = nonce;
            query["code_challenge_method"] = "S256";
            query["code_challenge"] = challenge;
            query["ext_agent_host_id"] = hostId;
            if (previous == null && String.IsNullOrEmpty(registeredClientId))
                query["agent_name_hint"] = "Network & System Monitor";
            else if (previous != null)
            {
                query["id_token_hint"] = previous.IdToken;
            }

            try
            {
                {
                    string authorizeUrl = AuthEndpoint + "?" + FormEncode(query);
                    ProcessBrowser(authorizeUrl);
                    Dictionary<string, string> callback = ReadCallback(listener, redirectUri, TimeSpan.FromMinutes(CallbackTimeoutMinutes));
                    if (!callback.ContainsKey("state") || !SecureEquals(state, callback["state"]))
                        throw new InvalidOperationException("The sign-in response could not be validated. Please try again.");
                    if (callback.ContainsKey("error"))
                    {
                        if (callback["error"] == "access_denied") throw new InvalidOperationException("ChatGPT access was not approved. Local diagnosis is still available.");
                        throw new InvalidOperationException("ChatGPT sign-in did not complete: " + SafeMessage(callback.ContainsKey("error_description") ? callback["error_description"] : callback["error"]));
                    }
                    if (!callback.ContainsKey("code")) throw new InvalidOperationException("ChatGPT did not return an authorization code.");

                    string issuedClientId = ResolveIssuedClientId(previous == null ? null : previous.ClientId,
                        registeredClientId, callback.ContainsKey("client_id") ? callback["client_id"] : null);
                    if (String.IsNullOrWhiteSpace(issuedClientId) || issuedClientId == DynamicClientId)
                        throw new InvalidOperationException("OpenAI did not issue a client ID for this app registration.");
                    if (previous != null && callback.ContainsKey("client_id") && callback["client_id"] != previous.ClientId)
                        throw new InvalidOperationException("The returned ChatGPT registration did not match the selected account.");
                    if (previous == null && String.IsNullOrEmpty(registeredClientId))
                        SaveRegisteredClientId(issuedClientId);

                    Dictionary<string, string> tokenForm = new Dictionary<string, string>();
                    tokenForm["grant_type"] = "authorization_code";
                    tokenForm["client_id"] = issuedClientId;
                    tokenForm["code"] = callback["code"];
                    tokenForm["code_verifier"] = verifier;
                    tokenForm["redirect_uri"] = redirectUri;
                    tokenForm["resource"] = Resource;
                    requestStage = "exchanging the authorization code";
                    Dictionary<string, object> token = (Dictionary<string, object>)Json.DeserializeObject(PostForm(TokenEndpoint, tokenForm));
                    string accessToken = GetString(token, "access_token");
                    string refreshToken = GetString(token, "refresh_token");
                    string idToken = GetString(token, "id_token");
                    string scopes = GetString(token, "scope");
                    if (String.IsNullOrEmpty(accessToken) || String.IsNullOrEmpty(refreshToken) || String.IsNullOrEmpty(idToken))
                        throw new InvalidOperationException("ChatGPT sign-in returned an incomplete token response.");
                    if (!HasScope(scopes, RequiredScope))
                        throw new InvalidOperationException("The ChatGPT plan permission was not approved. Local diagnosis is still available.");

                    requestStage = "validating the identity token";
                    Dictionary<string, object> claims = OidcTokenValidator.Validate(idToken, GetJson(JwksEndpoint), issuedClientId, nonce, DateTime.UtcNow);
                    string subject = GetString(claims, "sub");
                    if (previous != null && subject != previous.Subject)
                        throw new InvalidOperationException("The signed-in ChatGPT account did not match the selected account.");
                    long expiresIn = GetLong(token, "expires_in", 3600);
                    ChatGptCredentials credentials = new ChatGptCredentials
                    {
                        ClientId = issuedClientId,
                        AccessToken = accessToken,
                        RefreshToken = refreshToken,
                        IdToken = idToken,
                        Subject = subject,
                        HostId = hostId,
                        ExpiresUtc = DateTime.UtcNow.AddSeconds(Math.Max(60, expiresIn))
                    };
                    SaveCredentials(credentials);
                    ClearRegisteredClientId();
                    return "ChatGPT is connected. The app will use this account for AI explanations after each monitoring session.";
                }
            }
            catch (WebException ex)
            {
                string oauthError = GetOAuthErrorCode(ex);
                string httpStatus = GetHttpStatus(ex, oauthError);
                throw new InvalidOperationException(BuildSignInFailureMessage(oauthError, requestStage, httpStatus));
            }
            finally
            {
                try { listener.Stop(); } catch { }
            }
        }

        public static string Disconnect()
        {
            bool revoked = false;
            ChatGptCredentials current = LoadCredentials();
            if (current != null && !String.IsNullOrEmpty(current.RefreshToken))
            {
                try
                {
                    Dictionary<string, object> discovery = (Dictionary<string, object>)Json.DeserializeObject(GetJson("https://auth.openai.com/.well-known/openid-configuration"));
                    string endpoint = GetString(discovery, "revocation_endpoint");
                    if (!String.IsNullOrEmpty(endpoint))
                    {
                        Dictionary<string, string> form = new Dictionary<string, string>();
                        form["token"] = current.RefreshToken;
                        form["token_type_hint"] = "refresh_token";
                        form["client_id"] = current.ClientId;
                        PostForm(endpoint, form);
                        revoked = true;
                    }
                }
                catch { }
            }
            lock (Gate) cached = null;
            if (File.Exists(CredentialsPath)) File.Delete(CredentialsPath);
            ClearRegisteredClientId();
            return revoked
                ? "Signed out on this device and the ChatGPT session was revoked."
                : "Signed out on this device. Remote revocation could not be confirmed; remove this app in ChatGPT Settings if you want to revoke access.";
        }

        internal static string CreateCodeChallenge(string verifier)
        {
            using (SHA256 sha = SHA256.Create())
                return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
        }

        private static void ProcessBrowser(string url)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }

        private static bool HasScope(string scopes, string expected)
        {
            return !String.IsNullOrEmpty(scopes) && scopes.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Contains(expected, StringComparer.Ordinal);
        }

        private static string RandomBase64Url(int bytes)
        {
            byte[] value = new byte[bytes];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(value);
            return Base64Url(value);
        }

        private static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static bool SecureEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            byte[] x = Encoding.UTF8.GetBytes(a); byte[] y = Encoding.UTF8.GetBytes(b);
            int diff = x.Length ^ y.Length;
            for (int i = 0; i < Math.Min(x.Length, y.Length); i++) diff |= x[i] ^ y[i];
            return diff == 0;
        }
    }
}
