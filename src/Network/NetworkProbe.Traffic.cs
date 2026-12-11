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
    internal static partial class NetworkProbe
    {
        internal static double? CalculateMegabitsPerSecond(long? currentBytes, long? previousBytes, double elapsedSeconds)
        {
            if (!currentBytes.HasValue || !previousBytes.HasValue || elapsedSeconds <= 0 || currentBytes.Value < previousBytes.Value) return null;
            return (currentBytes.Value - previousBytes.Value) * 8.0 / elapsedSeconds / 1000000.0;
        }

        internal static bool TryGetPrimaryTrafficCounters(out long bytesReceived, out long bytesSent, out string interfaceId)
        {
            bytesReceived = 0;
            bytesSent = 0;
            interfaceId = null;
            try
            {
                int? ipv4Index = GetBestInterfaceIndex("1.1.1.1");
                bool ipv6Route = !ipv4Index.HasValue;
                int? routeIndex = ipv4Index ?? GetBestInterfaceIndex("2606:4700:4700::1111");
                if (!routeIndex.HasValue) return false;
                foreach (NetworkInterface networkInterface in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (networkInterface.OperationalStatus != OperationalStatus.Up) continue;
                    try
                    {
                        IPInterfaceProperties properties = networkInterface.GetIPProperties();
                        int index = ipv6Route ? properties.GetIPv6Properties().Index : properties.GetIPv4Properties().Index;
                        if (index != routeIndex.Value) continue;
                        IPv4InterfaceStatistics counters = networkInterface.GetIPv4Statistics();
                        bytesReceived = counters.BytesReceived;
                        bytesSent = counters.BytesSent;
                        interfaceId = networkInterface.Id;
                        return true;
                    }
                    catch { }
                }
            }
            catch { }
            return false;
        }

        private static void GetTrafficCounters(string gateway, out long? bytesReceived, out long? bytesSent, out string interfaceId)
        {
            bytesReceived = null;
            bytesSent = null;
            interfaceId = null;
            if (String.IsNullOrEmpty(gateway)) return;
            try
            {
                NetworkInterface[] interfaces = NetworkInterface.GetAllNetworkInterfaces();
                int? bestIndex = GetBestInterfaceIndex(gateway) ?? GetBestInterfaceIndex("1.1.1.1") ?? GetBestInterfaceIndex("2606:4700:4700::1111");
                NetworkInterface selected = bestIndex.HasValue ? interfaces.FirstOrDefault(delegate(NetworkInterface ni)
                {
                    try { return ni.OperationalStatus == OperationalStatus.Up && ni.GetIPProperties().GetIPv4Properties().Index == bestIndex.Value; }
                    catch { return false; }
                }) : null;
                if (selected == null)
                    selected = interfaces.FirstOrDefault(delegate(NetworkInterface ni)
                    {
                        if (ni.OperationalStatus != OperationalStatus.Up) return false;
                        try
                        {
                            return ni.GetIPProperties().GatewayAddresses.Any(delegate(GatewayIPAddressInformation address)
                            {
                                return address.Address.AddressFamily == IPAddress.Parse(gateway).AddressFamily && String.Equals(address.Address.ToString(), gateway, StringComparison.OrdinalIgnoreCase);
                            });
                        }
                        catch { return false; }
                    });
                if (selected != null)
                {
                    IPv4InterfaceStatistics counters = selected.GetIPv4Statistics();
                    bytesReceived = counters.BytesReceived;
                    bytesSent = counters.BytesSent;
                    interfaceId = selected.Id;
                }
            }
            catch { bytesReceived = null; bytesSent = null; interfaceId = null; }
        }
    }
}
