using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static class HttpsProbe
    {
        internal const int TimeoutMs = 3000;

        internal static ProbeResult Execute(string url)
        {
            return Execute(url, SystemProbeIO.Instance);
        }

        internal static ProbeResult Execute(string url, IProbeIO io)
        {
            Stopwatch watch = Stopwatch.StartNew();
            HttpWebRequest request = null;
            bool usedProxy = false;
            try
            {
                request = (HttpWebRequest)WebRequest.Create(url);
                request.Method = "GET";
                request.Timeout = TimeoutMs;
                request.ReadWriteTimeout = TimeoutMs;
                request.AllowAutoRedirect = false;
                request.UserAgent = "Windows-Network-Monitor/1.0";
                usedProxy = IsUsingProxy(io.Proxy(request), new Uri(url));
                using (HttpWebResponse response = io.Receive(request))
                {
                    string status = ClassifyHttpsResponse(url, response);
                    watch.Stop();
                    return new ProbeResult { Status = status, LatencyMs = watch.Elapsed.TotalMilliseconds, UsedProxy = usedProxy,
                        FailureKind = response == null ? ProbeFailureKind.Other : ProbeFailureKind.None };
                }
            }
            catch (WebException exception)
            {
                HttpWebResponse response = exception.Response as HttpWebResponse;
                if (response != null)
                {
                    string status = ClassifyHttpsResponse(url, response);
                    response.Close();
                    watch.Stop();
                    return new ProbeResult { Status = status, LatencyMs = watch.Elapsed.TotalMilliseconds, UsedProxy = usedProxy };
                }
                ProbeFailureKind kind;
                switch (exception.Status)
                {
                    case WebExceptionStatus.Timeout:
                        kind = ProbeFailureKind.Timeout;
                        break;
                    case WebExceptionStatus.TrustFailure:
                    case WebExceptionStatus.SecureChannelFailure:
                        kind = ProbeFailureKind.TlsOrCertificate;
                        break;
                    default:
                        kind = ProbeFailureKind.Other;
                        break;
                }
                return new ProbeResult { Status = "Failed", LatencyMs = watch.Elapsed.TotalMilliseconds, UsedProxy = usedProxy, FailureKind = kind };
            }
            catch
            {
                return new ProbeResult { Status = "Failed", LatencyMs = watch.Elapsed.TotalMilliseconds, UsedProxy = usedProxy, FailureKind = ProbeFailureKind.Other };
            }
            finally
            {
                if (request != null) request.Abort();
            }
        }

        internal static bool IsUsingProxy(IWebProxy proxy, Uri destination)
        {
            if (proxy == null || destination == null) return false;
            try { return !proxy.IsBypassed(destination); }
            catch { return false; }
        }

        internal static string ClassifyUnexpectedHttpsResponse(int statusCode, string contentType, bool expectedResponse)
        {
            if (expectedResponse) return "Success";
            if ((statusCode >= 300 && statusCode < 400) ||
                (statusCode == 200 && (contentType ?? "").IndexOf("text/html", StringComparison.OrdinalIgnoreCase) >= 0))
                return "PortalOrIntercept";
            return "HTTP_" + statusCode.ToString(CultureInfo.InvariantCulture);
        }

        internal static string ClassifyHttpsResponse(string url, HttpWebResponse response)
        {
            if (response == null) return "Failed";
            int code = (int)response.StatusCode;
            return ClassifyUnexpectedHttpsResponse(code, response.ContentType, IsExpectedHttpsResponse(url, response));
        }

        private static bool IsExpectedHttpsResponse(string url, HttpWebResponse response)
        {
            string host = new Uri(url).Host;
            if (host == "www.google.com" || host == "cp.cloudflare.com")
                return (int)response.StatusCode == 204;
            if (host == "www.msftconnecttest.com" && (int)response.StatusCode == 200)
            {
                using (StreamReader reader = new StreamReader(response.GetResponseStream()))
                    return MatchesConnectTest(reader);
            }
            return false;
        }

        internal static bool MatchesConnectTest(TextReader reader)
        {
            char[] sample = new char[65];
            int count = reader.ReadBlock(sample, 0, sample.Length);
            return count < sample.Length && new string(sample, 0, count).Trim() == "Microsoft Connect Test";
        }
    }
}
