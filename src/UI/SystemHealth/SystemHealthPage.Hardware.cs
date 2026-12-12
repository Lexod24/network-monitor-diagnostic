using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed partial class SystemHealthPage
    {
        private static double? ReadCpuUsage()
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT PercentProcessorTime FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'"))
                    foreach (ManagementObject item in searcher.Get()) return Convert.ToDouble(item["PercentProcessorTime"], CultureInfo.InvariantCulture);
            }
            catch { }
            return null;
        }

        private static double? ReadGpuUsage()
        {
            try
            {
                List<KeyValuePair<string, double>> engines = new List<KeyValuePair<string, double>>();
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(HardwareUsagePolicy.GpuEngineQuery))
                    foreach (ManagementObject item in searcher.Get())
                        engines.Add(new KeyValuePair<string, double>(Convert.ToString(item["Name"], CultureInfo.InvariantCulture), Convert.ToDouble(item["UtilizationPercentage"], CultureInfo.InvariantCulture)));
                return HardwareUsagePolicy.AggregateGpuEngineUsage(engines);
            }
            catch { return null; }
        }

        private List<DriveMetric> BuildDriveSummary(AppLanguage currentLanguage, List<HardwareAlert> alerts)
        {
            List<DriveMetric> drives = new List<DriveMetric>();
            foreach (DriveInfo drive in DriveInfo.GetDrives().Where(delegate(DriveInfo d) { return d.IsReady && d.DriveType == DriveType.Fixed; }).OrderBy(delegate(DriveInfo d) { return d.Name; }))
            {
                long total = drive.TotalSize, free = drive.AvailableFreeSpace;
                bool system = String.Equals(Path.GetPathRoot(Environment.SystemDirectory), drive.Name, StringComparison.OrdinalIgnoreCase);
                int severity = HardwareAlertPolicy.DiskSeverity(free, total, system);
                alerts.Add(new HardwareAlert { Key = "disk:" + drive.Name, Severity = severity, Message = Localization.Pair(currentLanguage, "Low disk space on ", "Spațiu redus pe ") + drive.Name + ": " + FormatBytes(free) + Localization.Pair(currentLanguage, " free", " liberi") });
                drives.Add(new DriveMetric { Name = drive.Name.TrimEnd('\\'), TotalBytes = total, FreeBytes = free, IsSystem = system, Severity = severity });
            }
            return drives;
        }

        private string BuildConfiguration(AppLanguage currentLanguage)
        {
            string cpu = FirstValue("SELECT Name FROM Win32_Processor", "Name");
            string gpu = FirstValue("SELECT Name FROM Win32_VideoController", "Name");
            string memory = FirstValue("SELECT TotalPhysicalMemory FROM Win32_ComputerSystem", "TotalPhysicalMemory");
            string os = FirstValue("SELECT Caption FROM Win32_OperatingSystem", "Caption");
            string board = FirstValue("SELECT Manufacturer, Product FROM Win32_BaseBoard", "Manufacturer") + " " + FirstValue("SELECT Product FROM Win32_BaseBoard", "Product");
            string ramText;
            long ram;
            ramText = Int64.TryParse(memory, NumberStyles.Integer, CultureInfo.InvariantCulture, out ram) ? FormatBytes(ram) : Localization.Pair(currentLanguage, "unavailable", "indisponibilă");
            List<string> lines = new List<string>();
            lines.Add(Localization.Pair(currentLanguage, "Processor: ", "Procesor: ") + EmptyFallback(cpu));
            lines.Add(Localization.Pair(currentLanguage, "Graphics: ", "Placă video: ") + EmptyFallback(gpu));
            lines.Add(Localization.Pair(currentLanguage, "Installed RAM: ", "Memorie RAM instalată: ") + ramText);
            lines.Add(Localization.Pair(currentLanguage, "Operating system: ", "Sistem: ") + EmptyFallback(os));
            lines.Add(Localization.Pair(currentLanguage, "Baseboard: ", "Placă de bază: ") + EmptyFallback(board.Trim()));
            AddPhysicalDiskLines(lines, currentLanguage);
            AddDeviceLines(lines, Localization.Pair(currentLanguage, "Audio devices", "Plăci de sunet"), "SELECT Name, Status FROM Win32_SoundDevice", "Name", 8);
            AddNetworkDeviceLines(lines, currentLanguage);
            int usbControllers = CountDevices("SELECT DeviceID FROM Win32_USBController");
            int usbDevices = CountDevices("SELECT DeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE 'USB%'");
            lines.Add(Localization.Pair(currentLanguage, "USB detected: ", "USB detectat: ") + usbControllers.ToString(CultureInfo.CurrentCulture) + Localization.Pair(currentLanguage, "controllers, ", "controlere, ") + usbDevices.ToString(CultureInfo.CurrentCulture) + Localization.Pair(currentLanguage, "devices (not a physical port count)", "dispozitive (nu reprezintă numărul mufelor fizice)"));
            lines.Add(Localization.Pair(currentLanguage, "Physical HDMI/USB-C port counts are not reliably exposed by Windows.", "Numărul mufelor HDMI/USB-C nu este expus fiabil de Windows."));
            return String.Join(Environment.NewLine, lines.ToArray());
        }

        private static void AddDeviceLines(List<string> lines, string heading, string query, string property, int maximum)
        {
            List<string> values = ReadValues(query, property, maximum);
            lines.Add(heading + ": " + (values.Count == 0 ? "—" : String.Join("; ", values.ToArray())));
        }

        private static void AddPhysicalDiskLines(List<string> lines, AppLanguage language)
        {
            List<string> disks = new List<string>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT Model, InterfaceType, Size FROM Win32_DiskDrive"))
                    foreach (ManagementObject item in searcher.Get())
                    {
                        string model = Convert.ToString(item["Model"], CultureInfo.InvariantCulture);
                        if (String.IsNullOrWhiteSpace(model)) continue;
                        string detail = model.Trim();
                        long size;
                        string rawSize = Convert.ToString(item["Size"], CultureInfo.InvariantCulture);
                        if (Int64.TryParse(rawSize, NumberStyles.Integer, CultureInfo.InvariantCulture, out size) && size > 0) detail += " · " + FormatBytes(size);
                        string interfaceType = Convert.ToString(item["InterfaceType"], CultureInfo.InvariantCulture);
                        if (!String.IsNullOrWhiteSpace(interfaceType)) detail += " · " + interfaceType.Trim();
                        disks.Add(detail);
                        if (disks.Count >= 8) break;
                    }
            }
            catch { }
            lines.Add(Localization.Pair(language, "Physical drives: ", "Discuri fizice: ") + (disks.Count == 0 ? "—" : String.Join("; ", disks.ToArray())));
        }

        private static void AddNetworkDeviceLines(List<string> lines, AppLanguage language)
        {
            List<string> wired = new List<string>(), wireless = new List<string>(), other = new List<string>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT Name, PhysicalAdapter, AdapterType FROM Win32_NetworkAdapter WHERE PhysicalAdapter=True"))
                    foreach (ManagementObject item in searcher.Get())
                    {
                        string name = Convert.ToString(item["Name"], CultureInfo.InvariantCulture);
                        if (String.IsNullOrWhiteSpace(name)) continue;
                        string adapterType = Convert.ToString(item["AdapterType"], CultureInfo.InvariantCulture);
                        string lowerType = (adapterType ?? String.Empty).ToLowerInvariant();
                        string lowerName = name.ToLowerInvariant();
                        bool wifi = lowerType.Contains("wireless") || lowerType.Contains("802.11") || lowerName.Contains("wi-fi") || lowerName.Contains("wifi") || lowerName.Contains("wireless") || lowerName.Contains("802.11") || lowerName.Contains("wlan");
                        bool ethernet = lowerType.Contains("ethernet") || lowerType.Contains("802.3");
                        List<string> target = wifi ? wireless : ethernet ? wired : other;
                        if (!target.Contains(name)) target.Add(name);
                    }
            }
            catch { }
            lines.Add(Localization.Pair(language, "Wired network: ", "Rețea cablată: ") + (wired.Count == 0 ? "—" : String.Join("; ", wired.Take(8).ToArray())));
            lines.Add(Localization.Pair(language, "Wireless: ", "Wi-Fi: ") + (wireless.Count == 0 ? "—" : String.Join("; ", wireless.Take(8).ToArray())));
            lines.Add(Localization.Pair(language, "Other network adapters: ", "Alte adaptoare de rețea: ") + (other.Count == 0 ? "—" : String.Join("; ", other.Take(8).ToArray())));
        }

        private static List<string> ReadValues(string query, string property, int maximum)
        {
            List<string> values = new List<string>();
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query))
                    foreach (ManagementObject item in searcher.Get())
                    {
                        string value = Convert.ToString(item[property], CultureInfo.InvariantCulture);
                        if (!String.IsNullOrWhiteSpace(value) && !values.Contains(value.Trim())) values.Add(value.Trim());
                        if (values.Count >= maximum) break;
                    }
            }
            catch { }
            return values;
        }

        private static int CountDevices(string query)
        {
            try { using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query)) return searcher.Get().Count; }
            catch { return 0; }
        }

        private static string FirstValue(string query, string property)
        {
            try { using (ManagementObjectSearcher searcher = new ManagementObjectSearcher(query)) foreach (ManagementObject item in searcher.Get()) return Convert.ToString(item[property], CultureInfo.InvariantCulture); }
            catch { }
            return null;
        }
    }
}
