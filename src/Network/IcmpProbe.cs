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
            return Execute(address, SystemProbeIO.Instance);
        }

        internal static ProbeResult Execute(string address, IProbeIO io)
        {
            try
            {
                long elapsed;
                IPStatus status = io.Send(address, TimeoutMs, out elapsed);
                if (status == IPStatus.Success)
                    return new ProbeResult { Status = "Success", LatencyMs = elapsed };
                return new ProbeResult { Status = status.ToString(), LatencyMs = null };
            }
            catch
            {
                return new ProbeResult { Status = "Unavailable", LatencyMs = null };
            }
        }
    }
}
