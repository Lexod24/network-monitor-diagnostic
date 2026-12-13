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
    internal static class DnsProbe
    {
        internal const int TimeoutMs = 2500;

        private static readonly string[] DnsProbeHosts = new string[] { "www.microsoft.com", "www.google.com", "www.cloudflare.com" };

        internal static string GetHostName(int index)
        {
            return DnsProbeHosts[index];
        }

        internal static List<ProbeResult> Execute()
        {
            return Execute(SystemProbeIO.Instance);
        }

        internal static List<ProbeResult> Execute(IProbeIO io)
        {
            Task<ProbeResult>[] tasks = DnsProbeHosts.Select(delegate(string host)
            {
                return Task.Factory.StartNew(delegate
                {
                    Stopwatch watch = Stopwatch.StartNew();
                    try
                    {
                        IPAddress[] addresses = io.Resolve(host);
                        return new ProbeResult { Status = addresses != null && addresses.Length > 0 ? "Success" : "Failed", LatencyMs = watch.Elapsed.TotalMilliseconds };
                    }
                    catch { return new ProbeResult { Status = "Failed", LatencyMs = watch.Elapsed.TotalMilliseconds }; }
                });
            }).ToArray();
            try { Task.WaitAll(tasks, TimeoutMs); } catch { }
            List<ProbeResult> results = new List<ProbeResult>();
            foreach (Task<ProbeResult> task in tasks)
                results.Add(task.IsCompleted && !task.IsFaulted ? task.Result : new ProbeResult { Status = "Timeout", LatencyMs = TimeoutMs });
            return results;
        }
    }
}
