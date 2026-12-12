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
    internal static class OidcTokenValidator
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public static Dictionary<string, object> Validate(string jwt, string jwksJson, string clientId, string expectedNonce, DateTime utcNow)
        {
            if (String.IsNullOrEmpty(jwt)) throw new InvalidOperationException("Missing OpenID token.");
            string[] parts = jwt.Split('.');
            if (parts.Length != 3) throw new InvalidOperationException("Malformed OpenID token.");
            Dictionary<string, object> header = Json.DeserializeObject(Encoding.UTF8.GetString(DecodeBase64Url(parts[0]))) as Dictionary<string, object>;
            Dictionary<string, object> claims = Json.DeserializeObject(Encoding.UTF8.GetString(DecodeBase64Url(parts[1]))) as Dictionary<string, object>;
            if (header == null || claims == null || Convert.ToString(header["alg"], CultureInfo.InvariantCulture) != "RS256")
                throw new InvalidOperationException("Unsupported OpenID token signature.");
            string kid = header.ContainsKey("kid") ? Convert.ToString(header["kid"], CultureInfo.InvariantCulture) : null;
            Dictionary<string, object> jwks = Json.DeserializeObject(jwksJson) as Dictionary<string, object>;
            IEnumerable keys = jwks != null && jwks.ContainsKey("keys") ? jwks["keys"] as IEnumerable : null;
            Dictionary<string, object> key = keys == null ? null : keys.Cast<object>().Select(delegate(object item) { return item as Dictionary<string, object>; })
                .FirstOrDefault(delegate(Dictionary<string, object> item) { return item != null && Convert.ToString(item.ContainsKey("kid") ? item["kid"] : null, CultureInfo.InvariantCulture) == kid && Convert.ToString(item.ContainsKey("kty") ? item["kty"] : null, CultureInfo.InvariantCulture) == "RSA"; });
            if (key == null)
            {
                string seen = keys == null ? "no keys array" : String.Join(",", keys.Cast<object>().Select(delegate(object item)
                {
                    Dictionary<string, object> candidate = item as Dictionary<string, object>;
                    return candidate == null ? "non-object" : Convert.ToString(candidate.ContainsKey("kid") ? candidate["kid"] : null, CultureInfo.InvariantCulture) + "/" + Convert.ToString(candidate.ContainsKey("kty") ? candidate["kty"] : null, CultureInfo.InvariantCulture);
                }).ToArray());
                throw new InvalidOperationException("OpenID signing key was not found (kid=" + kid + ", keys=" + seen + ").");
            }
            RSAParameters parameters = new RSAParameters { Modulus = DecodeBase64Url(Convert.ToString(key["n"], CultureInfo.InvariantCulture)), Exponent = DecodeBase64Url(Convert.ToString(key["e"], CultureInfo.InvariantCulture)) };
            byte[] signed = Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]);
            using (RSACryptoServiceProvider rsa = new RSACryptoServiceProvider())
            using (SHA256 sha = SHA256.Create())
            {
                rsa.ImportParameters(parameters);
                if (!rsa.VerifyData(signed, sha, DecodeBase64Url(parts[2]))) throw new InvalidOperationException("OpenID token signature is invalid.");
            }
            if (GetClaim(claims, "iss") != "https://auth.openai.com") throw new InvalidOperationException("Unexpected OpenID issuer.");
            if (!HasAudience(claims.ContainsKey("aud") ? claims["aud"] : null, clientId)) throw new InvalidOperationException("OpenID token audience does not match the app registration.");
            long expiry;
            if (!Int64.TryParse(Convert.ToString(claims.ContainsKey("exp") ? claims["exp"] : null, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out expiry) || expiry <= new DateTimeOffset(utcNow).ToUnixTimeSeconds())
                throw new InvalidOperationException("OpenID token has expired or has no expiry.");
            if (GetClaim(claims, "nonce") != expectedNonce) throw new InvalidOperationException("OpenID nonce did not match this sign-in attempt.");
            if (String.IsNullOrEmpty(GetClaim(claims, "sub"))) throw new InvalidOperationException("OpenID token has no subject.");
            return claims;
        }

        private static string GetClaim(IDictionary<string, object> claims, string name)
        {
            return claims.ContainsKey(name) && claims[name] != null ? Convert.ToString(claims[name], CultureInfo.InvariantCulture) : null;
        }

        private static bool HasAudience(object audience, string clientId)
        {
            if (audience is string) return String.Equals((string)audience, clientId, StringComparison.Ordinal);
            IEnumerable values = audience as IEnumerable;
            if (values == null) return false;
            foreach (object item in values) if (String.Equals(Convert.ToString(item, CultureInfo.InvariantCulture), clientId, StringComparison.Ordinal)) return true;
            return false;
        }

        private static byte[] DecodeBase64Url(string value)
        {
            string base64 = value.Replace('-', '+').Replace('_', '/');
            switch (base64.Length % 4) { case 2: base64 += "=="; break; case 3: base64 += "="; break; }
            return Convert.FromBase64String(base64);
        }
    }
}
