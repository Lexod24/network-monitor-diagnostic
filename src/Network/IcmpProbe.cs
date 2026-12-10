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
    internal static class IcmpProbe
    {
        internal const int TimeoutMs = 900;

        internal static ProbeResult Execute(string address)
        {
            try
            {
                using (Ping ping = new Ping())
                {
                    PingReply reply = ping.Send(address, TimeoutMs);
                    if (reply.Status == IPStatus.Success)
                        return new ProbeResult { Status = "Success", LatencyMs = reply.RoundtripTime };
                    return new ProbeResult { Status = reply.Status.ToString(), LatencyMs = null };
                }
            }
            catch
            {
                return new ProbeResult { Status = "Unavailable", LatencyMs = null };
            }
        }
    }
}
