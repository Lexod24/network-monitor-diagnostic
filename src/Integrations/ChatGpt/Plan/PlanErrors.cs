using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;

namespace NetworkMonitorApp
{
    internal static class PlanErrors
    {
        internal static string BuildSignInFailureMessage(string oauthError, string requestStage, string httpStatus)
        {
            if (oauthError == "invalid_grant")
                return "OpenAI rejected the authorization code (invalid_grant) while " + requestStage + ". The issued client ID was kept locally. Start a fresh sign-in once; if the error repeats, contact OpenAI Support and include the request ID shown here. " + httpStatus;
            return "Could not complete ChatGPT sign-in while " + requestStage + ". Check the Internet connection and try again. " + httpStatus;
        }

        internal static string GetOAuthErrorCode(WebException exception)
        {
            HttpWebResponse response = exception.Response as HttpWebResponse;
            if (response == null) return null;
            try
            {
                using (Stream stream = response.GetResponseStream())
                using (StreamReader reader = new StreamReader(stream))
                {
                    Dictionary<string, object> body = PlanProtocol.Json.DeserializeObject(reader.ReadToEnd()) as Dictionary<string, object>;
                    string code = PlanProtocol.GetString(body, "error");
                    if (String.IsNullOrEmpty(code) || code.Length > 64 ||
                        !code.All(delegate(char c) { return Char.IsLetterOrDigit(c) || c == '_' || c == '-'; })) return null;
                    return code;
                }
            }
            catch { return null; }
        }

        internal static string GetHttpStatus(WebException exception, string oauthError)
        {
            HttpWebResponse response = exception.Response as HttpWebResponse;
            if (response == null) return "(network error)";
            string result = "(HTTP " + ((int)response.StatusCode).ToString(CultureInfo.InvariantCulture);
            if (!String.IsNullOrEmpty(oauthError)) result += "; OAuth error: " + oauthError;
            string requestId = SanitizeRequestId(response.Headers["x-request-id"]);
            if (!String.IsNullOrEmpty(requestId)) result += "; OpenAI request ID: " + requestId;
            return result + ")";
        }

        internal static string SanitizeRequestId(string value)
        {
            if (String.IsNullOrWhiteSpace(value) || value.Length > 100 ||
                !value.All(delegate(char c) { return Char.IsLetterOrDigit(c) || c == '-' || c == '_'; })) return null;
            return value;
        }

        internal static string SafeMessage(string value)
        {
            if (String.IsNullOrEmpty(value)) return "unknown error";
            string safe = value.Replace("\r", " ").Replace("\n", " ");
            return safe.Length > 180 ? safe.Substring(0, 180) : safe;
        }
    }
}
