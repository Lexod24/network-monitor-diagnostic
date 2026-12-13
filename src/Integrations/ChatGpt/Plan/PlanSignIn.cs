using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;

namespace NetworkMonitorApp
{
    internal sealed class PlanSignIn
    {
        private readonly PlanSession session;
        private readonly IPlanStore store;
        private readonly IPlanHttp http;
        private readonly IPlanRuntime runtime;

        internal PlanSignIn(PlanSession session, IPlanStore store, IPlanHttp http, IPlanRuntime runtime)
        {
            this.session = session;
            this.store = store;
            this.http = http;
            this.runtime = runtime;
        }

        internal string Connect(IPlanCallback listener)
        {
            ChatGptCredentials previous = session.LoadCredentials();
            string registeredClientId = previous == null ? store.LoadRegisteredClientId() : previous.ClientId;
            string hostId = store.LoadOrCreateHostId();
            string state = PlanProtocol.RandomBase64Url(32);
            string nonce = PlanProtocol.RandomBase64Url(32);
            string verifier = PlanProtocol.RandomBase64Url(32);
            string challenge = PlanProtocol.CreateCodeChallenge(verifier);
            int port = listener.Start();
            string redirectUri = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/auth/callback";
            Dictionary<string, string> query = new Dictionary<string, string>();
            string requestStage = "opening the authorization page";
            query["client_id"] = previous == null && String.IsNullOrEmpty(registeredClientId) ? PlanProtocol.DynamicClientId : registeredClientId;
            query["response_type"] = "code";
            query["redirect_uri"] = redirectUri;
            query["scope"] = PlanProtocol.Scope;
            query["resource"] = PlanProtocol.Resource;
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
                    string authorizeUrl = PlanProtocol.AuthEndpoint + "?" + PlanProtocol.FormEncode(query);
                    listener.ProcessBrowser(authorizeUrl);
                    Dictionary<string, string> callback = listener.Receive(redirectUri, TimeSpan.FromMinutes(PlanProtocol.CallbackTimeoutMinutes));
                    if (!callback.ContainsKey("state") || !PlanProtocol.SecureEquals(state, callback["state"]))
                        throw new InvalidOperationException("The sign-in response could not be validated. Please try again.");
                    if (callback.ContainsKey("error"))
                    {
                        if (callback["error"] == "access_denied") throw new InvalidOperationException("ChatGPT access was not approved. Local diagnosis is still available.");
                        throw new InvalidOperationException("ChatGPT sign-in did not complete: " + PlanErrors.SafeMessage(callback.ContainsKey("error_description") ? callback["error_description"] : callback["error"]));
                    }
                    if (!callback.ContainsKey("code")) throw new InvalidOperationException("ChatGPT did not return an authorization code.");

                    string issuedClientId = PlanProtocol.ResolveIssuedClientId(previous == null ? null : previous.ClientId,
                        registeredClientId, callback.ContainsKey("client_id") ? callback["client_id"] : null);
                    if (String.IsNullOrWhiteSpace(issuedClientId) || issuedClientId == PlanProtocol.DynamicClientId)
                        throw new InvalidOperationException("OpenAI did not issue a client ID for this app registration.");
                    if (previous != null && callback.ContainsKey("client_id") && callback["client_id"] != previous.ClientId)
                        throw new InvalidOperationException("The returned ChatGPT registration did not match the selected account.");
                    if (previous == null && String.IsNullOrEmpty(registeredClientId))
                        store.SaveRegisteredClientId(issuedClientId);

                    Dictionary<string, string> tokenForm = new Dictionary<string, string>();
                    tokenForm["grant_type"] = "authorization_code";
                    tokenForm["client_id"] = issuedClientId;
                    tokenForm["code"] = callback["code"];
                    tokenForm["code_verifier"] = verifier;
                    tokenForm["redirect_uri"] = redirectUri;
                    tokenForm["resource"] = PlanProtocol.Resource;
                    requestStage = "exchanging the authorization code";
                    Dictionary<string, object> token = (Dictionary<string, object>)PlanProtocol.Json.DeserializeObject(http.PostForm(PlanProtocol.TokenEndpoint, tokenForm));
                    string accessToken = PlanProtocol.GetString(token, "access_token");
                    string refreshToken = PlanProtocol.GetString(token, "refresh_token");
                    string idToken = PlanProtocol.GetString(token, "id_token");
                    string scopes = PlanProtocol.GetString(token, "scope");
                    if (String.IsNullOrEmpty(accessToken) || String.IsNullOrEmpty(refreshToken) || String.IsNullOrEmpty(idToken))
                        throw new InvalidOperationException("ChatGPT sign-in returned an incomplete token response.");
                    if (!PlanProtocol.HasScope(scopes, PlanProtocol.RequiredScope))
                        throw new InvalidOperationException("The ChatGPT plan permission was not approved. Local diagnosis is still available.");

                    requestStage = "validating the identity token";
                    Dictionary<string, object> claims = runtime.Validate(idToken, http.GetJson(PlanProtocol.JwksEndpoint), issuedClientId, nonce, runtime.UtcNow);
                    string subject = PlanProtocol.GetString(claims, "sub");
                    if (previous != null && subject != previous.Subject)
                        throw new InvalidOperationException("The signed-in ChatGPT account did not match the selected account.");
                    long expiresIn = PlanProtocol.GetLong(token, "expires_in", 3600);
                    ChatGptCredentials credentials = new ChatGptCredentials
                    {
                        ClientId = issuedClientId,
                        AccessToken = accessToken,
                        RefreshToken = refreshToken,
                        IdToken = idToken,
                        Subject = subject,
                        HostId = hostId,
                        ExpiresUtc = runtime.UtcNow.AddSeconds(Math.Max(60, expiresIn))
                    };
                    session.SaveCredentials(credentials);
                    store.ClearRegisteredClientId();
                    return "ChatGPT is connected. The app will use this account for AI explanations after each monitoring session.";
                }
            }
            catch (WebException ex)
            {
                string oauthError = PlanErrors.GetOAuthErrorCode(ex);
                string httpStatus = PlanErrors.GetHttpStatus(ex, oauthError);
                throw new InvalidOperationException(PlanErrors.BuildSignInFailureMessage(oauthError, requestStage, httpStatus));
            }
            finally
            {
                try { listener.Stop(); } catch { }
            }
        }
    }
}
