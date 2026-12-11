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
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int GetBestInterface(uint destinationAddress, out uint interfaceIndex);
        [DllImport("iphlpapi.dll", ExactSpelling = true)]
        private static extern int GetBestInterfaceEx(ref SockAddrIn6 destinationAddress, out uint interfaceIndex);
        [StructLayout(LayoutKind.Sequential)]
        private struct SockAddrIn6
        {
            public ushort Family;
            public ushort Port;
            public uint FlowInfo;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 16)]
            public byte[] Address;
            public uint ScopeId;
        }

        internal static int? GetBestInterfaceIndex(string destination)
        {
            try
            {
                IPAddress address = IPAddress.Parse(destination);
                uint index;
                if (address.AddressFamily == AddressFamily.InterNetwork)
                {
                    byte[] bytes = address.GetAddressBytes();
                    if (GetBestInterface(BitConverter.ToUInt32(bytes, 0), out index) != 0 || index == 0) return null;
                }
                else if (address.AddressFamily == AddressFamily.InterNetworkV6)
                {
                    SockAddrIn6 socketAddress = new SockAddrIn6
                    {
                        Family = (ushort)AddressFamily.InterNetworkV6,
                        Port = 0,
                        FlowInfo = 0,
                        Address = address.GetAddressBytes(),
                        ScopeId = (uint)address.ScopeId
                    };
                    if (GetBestInterfaceEx(ref socketAddress, out index) != 0 || index == 0) return null;
                }
                else return null;
                return checked((int)index);
            }
            catch { return null; }
        }

        internal static string DescribeInterfaceType(NetworkInterfaceType type)
        {
            if (type == NetworkInterfaceType.Wireless80211) return "Wi-Fi";
            if (type == NetworkInterfaceType.Ethernet || type == NetworkInterfaceType.GigabitEthernet) return "Ethernet";
            if (type == NetworkInterfaceType.Tunnel) return "Tunnel";
            return "Other";
        }

        private static string GetNetworkSnapshot(out int? signalPercent, out WifiTelemetry wifiTelemetry, out string gateway, out string activeInterfaceType)
        {
            signalPercent = null;
            wifiTelemetry = new WifiTelemetry();
            gateway = null;
            activeInterfaceType = "Unavailable";
            NetworkInterface[] interfaces;
            try { interfaces = NetworkInterface.GetAllNetworkInterfaces(); }
            catch { return "Unavailable"; }

            NetworkInterface[] wifi = interfaces.Where(delegate(NetworkInterface ni)
            {
                return ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
            }).ToArray();

            NetworkInterface wifiUp = wifi.FirstOrDefault(delegate(NetworkInterface ni)
            {
                return ni.OperationalStatus == OperationalStatus.Up;
            });

            string state;
            if (wifi.Length == 0)
                state = "Unavailable";
            else if (wifiUp != null)
                state = "Connected";
            else
                state = "Disconnected";

            int? ipv4RouteIndex = GetBestInterfaceIndex("1.1.1.1");
            bool ipv6Route = !ipv4RouteIndex.HasValue && GetBestInterfaceIndex("2606:4700:4700::1111").HasValue;
            int? bestIndex = ipv4RouteIndex ?? (ipv6Route ? GetBestInterfaceIndex("2606:4700:4700::1111") : (int?)null);
            NetworkInterface activeInterface = bestIndex.HasValue ? interfaces.FirstOrDefault(delegate(NetworkInterface ni)
            {
                try { return ni.OperationalStatus == OperationalStatus.Up && ni.GetIPProperties().GetIPv4Properties().Index == bestIndex.Value; }
                catch { return false; }
            }) : null;
            if (activeInterface == null) activeInterface = wifiUp;
            if (activeInterface != null)
            {
                activeInterfaceType = DescribeInterfaceType(activeInterface.NetworkInterfaceType);
                gateway = GetGateway(activeInterface, ipv6Route ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork);
                if (activeInterface.NetworkInterfaceType == NetworkInterfaceType.Wireless80211)
                {
                    wifiTelemetry = WifiTelemetryReader.Read(activeInterface.Id, activeInterface.Name);
                    signalPercent = wifiTelemetry.SignalPercent;
                }
            }

            bool routeInterfaceKnown = bestIndex.HasValue && activeInterface != null;
            if (gateway == null && !routeInterfaceKnown)
            {
                NetworkInterface fallback = interfaces.FirstOrDefault(delegate(NetworkInterface ni)
                {
                    return ni.OperationalStatus == OperationalStatus.Up && GetGateway(ni, AddressFamily.InterNetwork) != null;
                });
                if (fallback != null)
                {
                    gateway = GetGateway(fallback, AddressFamily.InterNetwork);
                    activeInterfaceType = DescribeInterfaceType(fallback.NetworkInterfaceType);
                }
            }
            return state;
        }

        private static string GetGateway(NetworkInterface networkInterface, AddressFamily preferredFamily)
        {
            try
            {
                foreach (GatewayIPAddressInformation item in networkInterface.GetIPProperties().GatewayAddresses)
                {
                    IPAddress address = item.Address;
                    if (address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any)) continue;
                    if (address.AddressFamily == preferredFamily) return address.ToString();
                }
            }
            catch { }
            return null;
        }

        internal static int Ipv6SockAddrSize()
        {
            return Marshal.SizeOf(typeof(SockAddrIn6));
        }
    }
}
