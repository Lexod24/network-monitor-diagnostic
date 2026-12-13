using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace NetworkMonitorApp
{
    internal static class PlanProtocol
    {
        internal const string DynamicClientId = "dynamic_agent_client";
        internal const string AuthEndpoint = "https://auth.openai.com/api/accounts/authorize";
        internal const string TokenEndpoint = "https://auth.openai.com/api/accounts/oauth/token";
        internal const string JwksEndpoint = "https://auth.openai.com/.well-known/jwks.json";
        internal const string Resource = "https://api.openai.com/v1";
        internal const string RequiredScope = "chatgpt.tokens.use.direct";
        internal const int PreferredLoopbackPort = 1455;
        internal const int CallbackTimeoutMinutes = 15;
        internal const string Scope = "openid profile email offline_access resource.invoke chatgpt.tokens.use.direct";
        internal static readonly JavaScriptSerializer Json = CreateSerializer();

        private static JavaScriptSerializer CreateSerializer()
        {
            JavaScriptSerializer serializer = new JavaScriptSerializer();
            serializer.MaxJsonLength = 4 * 1024 * 1024;
            serializer.RecursionLimit = 64;
            return serializer;
        }

        internal static string CreateCodeChallenge(string verifier)
        {
            using (SHA256 sha = SHA256.Create())
                return Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
        }

        internal static bool HasScope(string scopes, string expected)
        {
            return !String.IsNullOrEmpty(scopes) && scopes.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Contains(expected, StringComparer.Ordinal);
        }

        internal static string RandomBase64Url(int bytes)
        {
            byte[] value = new byte[bytes];
            using (RandomNumberGenerator rng = RandomNumberGenerator.Create()) rng.GetBytes(value);
            return Base64Url(value);
        }

        internal static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        internal static bool SecureEquals(string a, string b)
        {
            if (a == null || b == null) return false;
            byte[] x = Encoding.UTF8.GetBytes(a); byte[] y = Encoding.UTF8.GetBytes(b);
            int diff = x.Length ^ y.Length;
            for (int i = 0; i < Math.Min(x.Length, y.Length); i++) diff |= x[i] ^ y[i];
            return diff == 0;
        }

        internal static string FormEncode(IDictionary<string, string> values)
        {
            return String.Join("&", values.Select(delegate(KeyValuePair<string, string> item)
            {
                return Uri.EscapeDataString(item.Key) + "=" + Uri.EscapeDataString(item.Value ?? "").Replace("%20", "+");
            }).ToArray());
        }

        internal static string GetString(IDictionary<string, object> values, string key)
        {
            if (values == null || !values.ContainsKey(key) || values[key] == null) return null;
            return Convert.ToString(values[key], CultureInfo.InvariantCulture);
        }

        internal static long GetLong(IDictionary<string, object> values, string key, long fallback)
        {
            long result;
            return values != null && values.ContainsKey(key) && Int64.TryParse(Convert.ToString(values[key], CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out result) ? result : fallback;
        }

        internal static bool IsValidIssuedClientId(string value)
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
    }
}
