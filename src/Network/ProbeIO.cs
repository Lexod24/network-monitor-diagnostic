using System.Net;
using System.Net.NetworkInformation;

namespace NetworkMonitorApp
{
    // IProbeTransport returns classified results. This boundary supplies raw observations.
    internal interface IProbeIO
    {
        IPAddress[] Resolve(string host);
        IPStatus Send(string address, int timeout, out long elapsed);
        IWebProxy Proxy(HttpWebRequest request);
        HttpWebResponse Receive(HttpWebRequest request);
    }

    internal sealed class SystemProbeIO : IProbeIO
    {
        internal static readonly SystemProbeIO Instance = new SystemProbeIO();

        public IPAddress[] Resolve(string host) { return Dns.GetHostAddresses(host); }

        public IPStatus Send(string address, int timeout, out long elapsed)
        {
            using (Ping ping = new Ping())
            {
                PingReply reply = ping.Send(address, timeout);
                elapsed = reply.Status == IPStatus.Success ? reply.RoundtripTime : 0;
                return reply.Status;
            }
        }

        public IWebProxy Proxy(HttpWebRequest request) { return request.Proxy; }
        public HttpWebResponse Receive(HttpWebRequest request) { return (HttpWebResponse)request.GetResponse(); }
    }
}
