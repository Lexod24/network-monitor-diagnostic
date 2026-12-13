using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Text;

namespace NetworkMonitorApp
{
    internal interface IPlanHttp
    {
        string GetJson(string url);
        string PostForm(string url, Dictionary<string, string> form);
        string GetFirstAvailableModel(string accessToken);
        string PostResponses(string accessToken, Dictionary<string, object> body);
    }

    internal sealed class PlanHttp : IPlanHttp
    {
        private readonly Func<HttpWebRequest, byte[], Func<TextReader, string>, string> send;

        internal PlanHttp() : this(Send) { }

        internal PlanHttp(Func<HttpWebRequest, byte[], Func<TextReader, string>, string> send)
        {
            this.send = send;
        }

        public string GetFirstAvailableModel(string accessToken)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(PlanProtocol.Resource + "/models");
            request.Method = "GET"; request.Timeout = 20000; request.ReadWriteTimeout = 20000;
            request.Headers[HttpRequestHeader.Authorization] = "Bearer " + accessToken;
            return send(request, null, PlanResponse.Model);
        }

        public string PostResponses(string accessToken, Dictionary<string, object> body)
        {
            byte[] payload = Encoding.UTF8.GetBytes(PlanProtocol.Json.Serialize(body));
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(PlanProtocol.Resource + "/responses");
            request.Method = "POST"; request.ContentType = "application/json"; request.Accept = "text/event-stream";
            request.Timeout = 90000; request.ReadWriteTimeout = 90000; request.KeepAlive = false;
            request.Headers[HttpRequestHeader.Authorization] = "Bearer " + accessToken;
            request.ContentLength = payload.Length;
            return send(request, payload, PlanResponse.Explanation);
        }

        public string GetJson(string url)
        {
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "GET"; request.Timeout = 15000; request.ReadWriteTimeout = 15000;
            return send(request, null, reader => reader.ReadToEnd());
        }

        public string PostForm(string url, Dictionary<string, string> form)
        {
            byte[] payload = Encoding.UTF8.GetBytes(PlanProtocol.FormEncode(form));
            HttpWebRequest request = (HttpWebRequest)WebRequest.Create(url);
            request.Method = "POST"; request.ContentType = "application/x-www-form-urlencoded";
            request.Timeout = 30000; request.ReadWriteTimeout = 30000; request.ContentLength = payload.Length;
            return send(request, payload, reader => reader.ReadToEnd());
        }

        private static string Send(HttpWebRequest request, byte[] payload, Func<TextReader, string> parse)
        {
            if (payload != null)
            {
                using (Stream stream = request.GetRequestStream()) stream.Write(payload, 0, payload.Length);
            }
            using (HttpWebResponse response = (HttpWebResponse)request.GetResponse())
            using (StreamReader reader = new StreamReader(response.GetResponseStream())) return parse(reader);
        }
    }
}
