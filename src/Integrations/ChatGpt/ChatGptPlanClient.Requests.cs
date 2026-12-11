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
        private static string GetFirstAvailableModel(string accessToken)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(Resource + "/models");
            request.Method = "GET"; request.Timeout = 20000; request.ReadWriteTimeout = 20000;
            request.Headers[HttpRequestHeader.Authorization] = "Bearer " + accessToken;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream()))
            {
                Dictionary<string, object> root = (Dictionary<string, object>)Json.DeserializeObject(reader.ReadToEnd());
                IEnumerable models = root.ContainsKey("models") ? root["models"] as IEnumerable : null;
                if (models == null) throw new InvalidOperationException("ChatGPT did not return an available model list.");
                foreach (object item in models)
                {
                    Dictionary<string, object> model = item as Dictionary<string, object>;
                    if (model != null && GetString(model, "visibility") == "list" && !String.IsNullOrEmpty(GetString(model, "slug")))
                        return GetString(model, "slug");
                }
                throw new InvalidOperationException("No ChatGPT model is available for this account.");
            }
        }

        private static string PostResponses(string accessToken, Dictionary<string, object> body)
        {
            byte[] payload = Encoding.UTF8.GetBytes(Json.Serialize(body));
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(Resource + "/responses");
            request.Method = "POST"; request.ContentType = "application/json"; request.Accept = "text/event-stream";
            request.Timeout = 90000; request.ReadWriteTimeout = 90000; request.KeepAlive = false;
            request.Headers[HttpRequestHeader.Authorization] = "Bearer " + accessToken;
            request.ContentLength = payload.Length;
            using (Stream requestStream = request.GetRequestStream()) requestStream.Write(payload, 0, payload.Length);
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream()))
            {
                StringBuilder output = new StringBuilder();
                bool completed = false;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;
                    string data = line.Substring(5).Trim();
                    if (data == "[DONE]") { completed = true; break; }
                    Dictionary<string, object> item;
                    try { item = Json.DeserializeObject(data) as Dictionary<string, object>; }
                    catch { continue; }
                    if (item == null) continue;
                    string type = GetString(item, "type");
                    if (type == "response.output_text.delta") output.Append(GetString(item, "delta"));
                    else if (type == "response.completed") completed = true;
                    else if (type == "error" || type == "response.failed")
                        throw new InvalidOperationException("ChatGPT could not complete the explanation. Local diagnosis remains available.");
                    if (completed) break;
                }
                if (!completed) throw new InvalidOperationException("The ChatGPT response stream ended before completion.");
                return output.ToString().Trim();
            }
        }

        private static string GetJson(string url)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET"; request.Timeout = 15000; request.ReadWriteTimeout = 15000;
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream())) return reader.ReadToEnd();
        }

        private static string PostForm(string url, Dictionary<string, string> form)
        {
            byte[] payload = Encoding.UTF8.GetBytes(FormEncode(form));
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "POST"; request.ContentType = "application/x-www-form-urlencoded";
            request.Timeout = 30000; request.ReadWriteTimeout = 30000; request.ContentLength = payload.Length;
            using (Stream stream = request.GetRequestStream()) stream.Write(payload, 0, payload.Length);
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream())) return reader.ReadToEnd();
        }

        private static string FormEncode(IDictionary<string, string> values)
        {
            return String.Join("&", values.Select(delegate(KeyValuePair<string, string> item)
            {
                return Uri.EscapeDataString(item.Key) + "=" + Uri.EscapeDataString(item.Value ?? "").Replace("%20", "+");
            }).ToArray());
        }

        private static string GetString(IDictionary<string, object> values, string key)
        {
            if (values == null || !values.ContainsKey(key) || values[key] == null) return null;
            return Convert.ToString(values[key], CultureInfo.InvariantCulture);
        }

        private static long GetLong(IDictionary<string, object> values, string key, long fallback)
        {
            long result;
            return values != null && values.ContainsKey(key) && Int64.TryParse(Convert.ToString(values[key], CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out result) ? result : fallback;
        }
    }
}
