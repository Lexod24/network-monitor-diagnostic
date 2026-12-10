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
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            WebView2EmbeddedRuntime.RegisterAssemblyResolver();
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
            if (args.Length > 0 && String.Equals(args[0], "--apply-update", StringComparison.OrdinalIgnoreCase))
                return AutoUpdater.ApplyStagedUpdate(args);
            if (args.Length > 0 && String.Equals(args[0], "--self-test", StringComparison.OrdinalIgnoreCase))
            {
                string outputPath = args.Length > 1 ? args[1] : null;
                return SelfTests.Run(outputPath);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool createdNew;
            using (Mutex instance = new Mutex(true, @"Local\NetworkSystemMonitor.Main", out createdNew))
            {
                if (!createdNew) return 0;
                try
                {
                    Application.Run(new MainForm());
                    return 0;
                }
                catch (Exception ex)
                {
                    GlassMessageDialog.Show("Network & System Monitor could not start:\r\n\r\n" + ex, "Network & System Monitor - Startup error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
                finally { instance.ReleaseMutex(); }
            }
        }
    }
}
