using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web;

namespace NetworkMonitorApp
{
    internal interface IPlanCallback
    {
        int Start();
        void ProcessBrowser(string url);
        Dictionary<string, string> Receive(string redirectUri, TimeSpan timeout);
        void Stop();
    }

    internal sealed class PlanCallback : IPlanCallback
    {
        private TcpListener active;
        public int Start()
        {
            int port;
            active = StartLoopbackListener(out port);
            return port;
        }

        public Dictionary<string, string> Receive(string redirectUri, TimeSpan timeout)
        {
            return ReadCallback(active, redirectUri, timeout);
        }

        public void Stop() { active.Stop(); }

        public void ProcessBrowser(string url)
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
        }

        private static TcpListener StartLoopbackListener(out int port)
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, PlanProtocol.PreferredLoopbackPort);
            try
            {
                listener.Start(1);
            }
            catch (SocketException)
            {
                try { listener.Stop(); } catch { }
                listener = new TcpListener(IPAddress.Loopback, 0);
                try
                {
                    listener.Start(1);
                }
                catch (SocketException ex)
                {
                    try { listener.Stop(); } catch { }
                    throw new InvalidOperationException("The local ChatGPT sign-in callback could not start. Close another sign-in attempt and try again.", ex);
                }
            }
            port = ((IPEndPoint)listener.LocalEndpoint).Port;

            // Prove that this process can reach its own callback before opening the browser.
            // This catches local bind/proxy/firewall problems early, while the app can show a useful error.
            try
            {
                using (TcpClient probe = new TcpClient(AddressFamily.InterNetwork))
                {
                    IAsyncResult pending = probe.BeginConnect(IPAddress.Loopback, port, null, null);
                    if (!pending.AsyncWaitHandle.WaitOne(TimeSpan.FromSeconds(3)))
                        throw new SocketException((int)SocketError.TimedOut);
                    probe.EndConnect(pending);
                }
                using (TcpClient accepted = listener.AcceptTcpClient()) { }
            }
            catch (Exception ex)
            {
                try { listener.Stop(); } catch { }
                throw new InvalidOperationException("Windows could not reach the local ChatGPT sign-in callback. Check whether security software is blocking local connections, then try again.", ex);
            }
            return listener;
        }

        private static Dictionary<string, string> ReadCallback(TcpListener listener, string redirectUri, TimeSpan timeout)
        {
            DateTime callbackDeadline = DateTime.UtcNow.Add(timeout);
            while (!listener.Pending())
            {
                if (DateTime.UtcNow >= callbackDeadline)
                    throw new InvalidOperationException("ChatGPT sign-in timed out. Click Continue with ChatGPT and try again.");
                Thread.Sleep(100);
            }
            using (TcpClient client = listener.AcceptTcpClient())
            {
                if (!IPAddress.IsLoopback(((IPEndPoint)client.Client.RemoteEndPoint).Address))
                    throw new InvalidOperationException("The sign-in callback was not from this computer.");
                client.ReceiveTimeout = 120000;
                using (NetworkStream stream = client.GetStream())
                {
                    string requestLine = ReadHttpLine(stream, 8192);
                    string[] parts = requestLine.Split(' ');
                    if (parts.Length < 2 || parts[0] != "GET") throw new InvalidOperationException("Invalid sign-in callback.");
                    Uri expected = new Uri(redirectUri);
                    if (!parts[1].StartsWith("/", StringComparison.Ordinal) || parts[1].StartsWith("//", StringComparison.Ordinal))
                        throw new InvalidOperationException("Invalid sign-in callback target.");
                    Uri callbackUri = new Uri(expected.GetLeftPart(UriPartial.Authority) + parts[1]);
                    if (callbackUri.AbsolutePath != expected.AbsolutePath || callbackUri.Port != expected.Port)
                        throw new InvalidOperationException("The sign-in callback did not match this attempt.");
                    string line;
                    int headers = 0;
                    do { line = ReadHttpLine(stream, 8192); headers += line.Length; if (headers > 32768) throw new InvalidOperationException("The sign-in callback was too large."); }
                    while (line.Length > 0);
                    string html = "<!doctype html><meta charset=utf-8><title>Network &amp; System Monitor</title><p>You can return to Network &amp; System Monitor now.</p>";
                    byte[] body = Encoding.UTF8.GetBytes(html);
                    byte[] head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: text/html; charset=utf-8\r\nConnection: close\r\nContent-Length: " + body.Length.ToString(CultureInfo.InvariantCulture) + "\r\n\r\n");
                    stream.Write(head, 0, head.Length); stream.Write(body, 0, body.Length); stream.Flush();
                    Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.Ordinal);
                    System.Collections.Specialized.NameValueCollection query = HttpUtility.ParseQueryString(callbackUri.Query);
                    foreach (string key in query.AllKeys) if (!String.IsNullOrEmpty(key)) values[key] = query[key];
                    return values;
                }
            }
        }

        internal static bool SelfTestLoopbackCallback()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start(1);
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            string redirectUri = "http://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/auth/callback";
            Exception clientError = null;
            Thread clientThread = new Thread(delegate()
            {
                try
                {
                    using (TcpClient client = new TcpClient(AddressFamily.InterNetwork))
                    {
                        client.Connect(IPAddress.Loopback, port);
                        client.ReceiveTimeout = 3000;
                        using (NetworkStream stream = client.GetStream())
                        {
                            byte[] request = Encoding.ASCII.GetBytes("GET /auth/callback?code=test-code&state=test-state HTTP/1.1\r\nHost: 127.0.0.1\r\nConnection: close\r\n\r\n");
                            stream.Write(request, 0, request.Length);
                            stream.Flush();
                            if (ReadHttpLine(stream, 1024).IndexOf("200 OK", StringComparison.Ordinal) < 0)
                                throw new InvalidOperationException("Loopback callback response was not successful.");
                            using (var response = new StreamReader(stream, Encoding.UTF8))
                            {
                                string remainder = response.ReadToEnd();
                                if (!remainder.Contains("You can return to Network &amp; System Monitor now."))
                                    throw new InvalidOperationException("Loopback callback response was incomplete.");
                            }
                        }
                    }
                }
                catch (Exception ex) { clientError = ex; }
            });
            clientThread.IsBackground = true;
            try
            {
                clientThread.Start();
                Dictionary<string, string> callback = ReadCallback(listener, redirectUri, TimeSpan.FromSeconds(5));
                if (!clientThread.Join(5000)) return false;
                return clientError == null && callback.ContainsKey("code") && callback["code"] == "test-code" &&
                    callback.ContainsKey("state") && callback["state"] == "test-state";
            }
            finally
            {
                try { listener.Stop(); } catch { }
                if (clientThread.IsAlive) clientThread.Join(1000);
            }
        }

        private static string ReadHttpLine(Stream stream, int maxBytes)
        {
            List<byte> bytes = new List<byte>();
            while (bytes.Count < maxBytes)
            {
                int value = stream.ReadByte();
                if (value < 0) break;
                if (value == 10) break;
                if (value != 13) bytes.Add((byte)value);
            }
            if (bytes.Count >= maxBytes) throw new InvalidOperationException("The sign-in callback was too large.");
            return Encoding.ASCII.GetString(bytes.ToArray());
        }
    }
}
