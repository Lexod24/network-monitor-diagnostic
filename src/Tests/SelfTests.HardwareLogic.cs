using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class HardwareFixture : IHardwareClock, IHardwareQuery, IHardwareVolumes
        {
            public DateTime Now { get { return UtcNow.ToLocalTime(); } }
            public DateTime UtcNow { get; set; }
            public string SystemRoot { get { return @"z:\"; } }
            internal bool Fail;
            internal readonly List<IHardwareVolume> Volumes = new List<IHardwareVolume>();
            internal readonly Dictionary<string, List<Func<string, object>>> Tables =
                new Dictionary<string, List<Func<string, object>>>();

            public IEnumerable<IHardwareVolume> Drives() { return Volumes; }

            internal void Add(string table, params object[] fields)
            {
                var values = new Dictionary<string, object>();
                for (int i = 0; i < fields.Length; i += 2) values.Add((string)fields[i], fields[i + 1]);
                if (!Tables.ContainsKey(table)) Tables.Add(table, new List<Func<string, object>>());
                Tables[table].Add(property => values[property]);
            }

            public IEnumerable<Func<string, object>> Rows(string query)
            {
                if (Fail) throw new UnauthorizedAccessException();
                string table = query.Split(new[] { " FROM " }, StringSplitOptions.None)[1].Split(' ')[0];
                if (Tables.ContainsKey(table)) return Tables[table];
                return new Func<string, object>[0];
            }

            public int Count(string query)
            {
                if (Fail) throw new UnauthorizedAccessException();
                return query.Contains("Win32_USBController") ? 2 : 7;
            }
        }

        private sealed class FixtureVolume : IHardwareVolume
        {
            public string Name { get; set; }
            public bool IsReady { get; set; }
            public DriveType DriveType { get; set; }
            public long TotalSize { get; set; }
            public long AvailableFreeSpace { get; set; }
        }

        private static void TestHardwareLogic(List<string> results)
        {
            Action<bool, string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | hardware: " + name);
            var f = new HardwareFixture { UtcNow = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc) };
            var usage = new HardwareUsage(f);
            check(!usage.ReadCpuUsage().HasValue && !usage.ReadGpuUsage().HasValue, "empty counters are unavailable");
            f.Add("Win32_PerfFormattedData_PerfOS_Processor", "PercentProcessorTime", "0");
            check(usage.ReadCpuUsage() == 0, "zero CPU differs from unavailable");
            f.Add("Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine", "Name", "pid_1_luid_a_eng_0", "UtilizationPercentage", 15);
            f.Add("Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine", "Name", "pid_2_luid_a_eng_0", "UtilizationPercentage", 45);
            f.Add("Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine", "Name", "pid_2_luid_b_eng_1", "UtilizationPercentage", 50);
            check(usage.ReadGpuUsage() == 60, "busiest engine across processes and adapters");
            f.Add("Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine", "Name", "pid_3_luid_a_eng_0", "UtilizationPercentage", 75);
            check(usage.ReadGpuUsage() == 100, "engine aggregation cap");
            f.Fail = true;
            check(!usage.ReadCpuUsage().HasValue && !usage.ReadGpuUsage().HasValue, "counter access denied");
            var config = new HardwareConfiguration(f);
            AppLanguage en = AppLanguage.English;
            string missing = config.BuildConfiguration(en);
            check(missing.Contains("Processor: —") && missing.Contains("Installed RAM: unavailable")
                && missing.Contains("USB detected: 0"), "WMI failure fallbacks");
            f.Fail = false;
            f.Add("Win32_Processor", "Name", "  Demo processor ");
            f.Add("Win32_Processor", "Name", "Second processor");
            f.Add("Win32_ComputerSystem", "TotalPhysicalMemory", "1073741824");
            f.Add("Win32_BaseBoard", "Manufacturer", "Board", "Product", "Demo");
            f.Add("Win32_DiskDrive", "Model", " ");
            f.Add("Win32_DiskDrive", "Model", " Demo SSD ", "Size", 1024, "InterfaceType", " SATA ");
            f.Add("Win32_DiskDrive", "Model", "Drive", "Size", "unknown", "InterfaceType", null);
            f.Add("Win32_SoundDevice", "Name", " Audio ");
            f.Add("Win32_SoundDevice", "Name", "Audio");
            f.Add("Win32_NetworkAdapter", "Name", "WLAN", "AdapterType", "Ethernet");
            f.Add("Win32_NetworkAdapter", "Name", "LAN", "AdapterType", "802.3");
            f.Add("Win32_NetworkAdapter", "Name", "Radio", "AdapterType", "Wireless");
            f.Add("Win32_NetworkAdapter", "Name", "Radio", "AdapterType", "Wireless");
            f.Add("Win32_NetworkAdapter", "Name", "Other", "AdapterType", "");
            string text = config.BuildConfiguration(en);
            check(text.Contains("Processor: Demo processor") && !text.Contains("Second processor")
                && text.Contains("Graphics: —"), "partial inventory and first CPU");
            check(text.Contains("Baseboard: Board Demo") && text.Contains("Installed RAM: " + HardwareText.FormatBytes(1073741824)), "board and RAM");
            check(text.Contains("Physical drives: Demo SSD · " + HardwareText.FormatBytes(1024) + " · SATA; Drive"), "optional disk fields");
            check(text.Contains("Audio devices: Audio" + Environment.NewLine), "trim and deduplicate audio devices");
            check(text.Contains("Wireless: WLAN; Radio" + Environment.NewLine)
                && text.Contains("Wired network: LAN" + Environment.NewLine)
                && text.Contains("Other network adapters: Other"), "network groups and wireless precedence");
            check(text.Contains("USB detected: 2 controllers, 7 devices") && text.Contains("HDMI/USB-C"), "USB inventory and port disclaimer");
            check(config.BuildConfiguration(AppLanguage.Romanian).Contains("2 controlere, 7 dispozitive"), "USB Romanian");
            check(config.BuildConfiguration(AppLanguage.French).Contains("2 contr\u00f4leurs, 7 appareils"), "USB French");
            check(config.BuildConfiguration(AppLanguage.Spanish).Contains("2 controladores, 7 dispositivos"), "USB Spanish");
            check(config.BuildConfiguration(AppLanguage.Italian).Contains("2 controller, 7 dispositivi"), "USB Italian");
            check(config.BuildConfiguration(AppLanguage.German).Contains("2 Controller, 7 Ger\u00e4te"), "USB German");
            check(config.BuildConfiguration(AppLanguage.Portuguese).Contains("2 controladores, 7 dispositivos"), "USB Portuguese");

            var gate = new HardwareRefreshGate();
            System.Threading.WaitCallback work = delegate { gate.Complete(); };
            check(!gate.TryQueue(delegate { return false; }, work), "Rejected refresh");
            check(gate.TryQueue(delegate { return true; }, work), "Retry after rejection");
            check(!gate.TryQueue(delegate { return true; }, work), "Prevent concurrent refresh");
            work(null);
            check(!gate.TryQueue(delegate { throw new NotSupportedException(); }, work), "Unsupported queue");
            check(!gate.TryQueue(delegate { throw new InvalidOperationException(); }, work), "Unavailable queue");
            check(gate.TryQueue(delegate { return true; }, work), "Retry after queue exception");
            work(null);
            for (int i = 1; i <= 9; i++)
            {
                f.Add("Win32_SoundDevice", "Name", "Audio" + i);
                f.Add("Win32_DiskDrive", "Model", "Disk" + i, "Size", "0", "InterfaceType", null);
            }
            text = config.BuildConfiguration(en);
            check(text.Contains("Audio7") && !text.Contains("Audio8") && text.Contains("Disk6") && !text.Contains("Disk7"), "eight device limit");
            check(config.BuildConfiguration(AppLanguage.Romanian).Contains("Procesor: Demo processor"), "localized inventory");

            var disks = new HardwareDrives(f);
            var alerts = new List<HardwareAlert>();
            check(disks.BuildDriveSummary(en, alerts).Count == 0 && alerts.Count == 0, "no fixed volumes");
            const long gb = 1024L * 1024 * 1024;
            f.Volumes.Add(new FixtureVolume { Name = @"Z:\", IsReady = true, DriveType = DriveType.Fixed, TotalSize = 100 * gb, AvailableFreeSpace = 12 * gb });
            f.Volumes.Add(new FixtureVolume { Name = @"X:\", IsReady = true, DriveType = DriveType.Removable });
            f.Volumes.Add(new FixtureVolume { Name = @"Y:\", IsReady = false, DriveType = DriveType.Fixed });
            f.Volumes.Add(new FixtureVolume { Name = @"D:\", IsReady = true, DriveType = DriveType.Fixed, TotalSize = 100 * gb, AvailableFreeSpace = 12 * gb });
            var drives = disks.BuildDriveSummary(en, alerts);
            check(drives.Count == 2 && drives[0].Name == "D:" && drives[1].Name == "Z:", "filter and sort ready fixed drives");
            check(!drives[0].IsSystem && drives[0].Severity == 0 && drives[1].IsSystem && drives[1].Severity == 1, "system drive threshold without assuming C");
            check(alerts.Count == 2 && alerts[1].Key == @"disk:Z:\" && alerts[1].Message.EndsWith(" free"), "alert key and units");
            check(HardwareText.DriveDetail(drives[1], en).EndsWith("12% free")
                && HardwareText.UsedFraction(drives[1]) == 0.88, "free label and used bar");
            check(HardwareText.UsedFraction(new DriveMetric()) == 0
                && HardwareText.UsedFraction(new DriveMetric { TotalBytes = 1, FreeBytes = 2 }) == 0, "zero and inconsistent capacity");

            var tracker = new HardwareAlerts(f);
            int sent = 0;
            Action notify = () => sent++;
            tracker.Check("a", 1, notify);
            tracker.Check("A", 1, notify);
            check(sent == 1, "deduplicate case-insensitive key");
            tracker.Check("b", 1, notify);
            check(sent == 2, "independent volumes");
            tracker.Check("a", 2, notify);
            check(sent == 3, "escalation during cooldown");
            f.UtcNow = f.UtcNow.AddSeconds(1799);
            tracker.Check("a", 2, notify);
            check(sent == 3, "before 30 minutes");
            f.UtcNow = f.UtcNow.AddSeconds(1);
            tracker.Check("a", 2, notify);
            check(sent == 4, "exact 30 minute boundary");
            tracker.Check("a", 1, notify);
            tracker.Check("a", 0, notify);
            check(sent == 4, "no notification on recovery");
            tracker.Check("a", 1, notify);
            check(sent == 5, "warning after recovery");
            try { tracker.Check("c", 1, () => { throw new InvalidOperationException(); }); }
            catch (InvalidOperationException) { }
            tracker.Check("c", 1, notify);
            check(sent == 6, "failed notification does not start cooldown");

            check(HardwareText.FormatPercent(null) == "—" && HardwareText.FormatPercent(Double.NaN) == "—"
                && HardwareText.FormatPercent(0) == "0%", "percent placeholders");
            check(HardwareText.UsageBar(-1) == 0 && HardwareText.UsageBar(101) == 100
                && HardwareText.UsageBar(Double.PositiveInfinity) == null, "usage bounds");
            check(HardwareText.FormatBytes(-1) == "0 B" && HardwareText.FormatBytes(1023) == "1023 B"
                && HardwareText.FormatBytes(1024).EndsWith(" KB"), "binary unit conversion");
            check(HardwareText.Tooltip(2, null, 64) == "CPU 2% · GPU — · RAM 64%"
                && HardwareText.Tooltip(null, null, null).EndsWith("RAM —"), "tray tooltip");
            check(HardwareText.Balloon(new string('a', 240)).EndsWith("a")
                && HardwareText.Balloon(new string('a', 241)) == new string('a', 237) + "...", "balloon length");
            check(HardwareText.Updated(en, f.Now).EndsWith(f.Now.ToString("HH:mm:ss", CultureInfo.CurrentCulture)), "local update time");
            var windows = new WindowsHardware();
            check(windows.UtcNow.Kind == DateTimeKind.Utc && windows.Now.Kind == DateTimeKind.Local
                && !String.IsNullOrEmpty(windows.SystemRoot), "Windows clock and system volume");
        }
    }
}
