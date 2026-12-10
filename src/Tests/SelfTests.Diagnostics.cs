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
    internal static partial class SelfTests
    {
        private static void Test(List<string> results, string name, IList<Sample> samples, string expectedText)
        {
            string report = DiagnosticEngine.Analyze(samples);
            bool passed = report.IndexOf(expectedText, StringComparison.OrdinalIgnoreCase) >= 0;
            results.Add((passed ? "PASS" : "FAIL") + " | " + name + " | " + (passed ? "expected finding present" : "expected finding missing"));
        }

        private static IList<Sample> HealthyWindow()
        {
            List<Sample> samples = new List<Sample>();
            for (int i = 0; i < 6; i++)
            {
                Sample s = BaseSample();
                s.Timestamp = DateTimeOffset.Now.AddSeconds(-30 + i * 5);
                samples.Add(s);
            }
            return samples;
        }

        private static IList<Sample> WindowWith(Action<Sample> change)
        {
            List<Sample> samples = HealthyWindow().Cast<Sample>().ToList();
            foreach (Sample s in samples) change(s);
            return samples;
        }

        private static Sample BaseSample()
        {
            return new Sample
            {
                Timestamp = DateTimeOffset.Now,
                WifiState = "Connected",
                ActiveInterfaceType = "Wi-Fi",
                WifiRelevant = true,
                WifiSignalPercent = 75,
                GatewayPingStatus = "Success",
                GatewayLatencyMs = 2,
                GatewayLossPct = 0,
                InternetPingStatus = "Success",
                InternetLatencyMs = 20,
                InternetLossPct = 0,
                HttpsStatus = "NotNeeded",
                DnsStatus = "Success",
                DnsLatencyMs = 8,
                Connectivity = "OK",
                Events = ""
            };
        }
    }
}
