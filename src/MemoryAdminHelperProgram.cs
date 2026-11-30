using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;

namespace NetworkMonitorApp
{
    internal static class MemoryAdminHelperProgram
    {
        private const uint ProcessSetQuota = 0x0100;
        private const uint ProcessQueryLimitedInformation = 0x1000;

        [DllImport("kernel32.dll", SetLastError = true)] private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(IntPtr process, out NativeFileTime creation, out NativeFileTime exit, out NativeFileTime kernel, out NativeFileTime user);
        [DllImport("kernel32.dll", SetLastError = true, EntryPoint = "K32EmptyWorkingSet")] private static extern bool EmptyWorkingSet(IntPtr process);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", SetLastError = true)] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool GetWindowRect(IntPtr window, out NativeRect rectangle);

        [StructLayout(LayoutKind.Sequential)] private struct NativeRect { internal int Left; internal int Top; internal int Right; internal int Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct NativeFileTime { internal uint Low; internal uint High; }

        [STAThread]
        private static int Main(string[] args)
        {
            if (args == null || args.Length != 2 || !String.Equals(args[0], "--memory-helper", StringComparison.Ordinal) ||
                args[1].Length != 53 || !args[1].StartsWith("NetworkMonitorMemory-", StringComparison.Ordinal)) return 2;
            try
            {
                using (NamedPipeClientStream pipe = new NamedPipeClientStream(".", args[1], PipeDirection.InOut, PipeOptions.None))
                {
                    pipe.Connect(30000);
                    using (StreamReader reader = new StreamReader(pipe, new UTF8Encoding(false), false, 1024, true))
                    using (StreamWriter writer = new StreamWriter(pipe, new UTF8Encoding(false), 1024, true) { AutoFlush = true })
                    {
                        writer.WriteLine("READY");
                        while (true)
                        {
                            string line = ReadBoundedLine(reader, 4096);
                            if (line == null || line == "EXIT") break;
                            if (line == "SENSORS")
                            {
                                double? cpu, gpu;
                                ReadThermalSensors(out cpu, out gpu);
                                writer.WriteLine("TEMP|" + FormatTemperature(cpu) + "|" + FormatTemperature(gpu));
                                continue;
                            }
                            int count; long bytes;
                            if (TryTrim(line, out count, out bytes)) writer.WriteLine("OK|" + count.ToString(CultureInfo.InvariantCulture) + "|" + bytes.ToString(CultureInfo.InvariantCulture));
                            else writer.WriteLine("ERR|0|0");
                        }
                    }
                }
                return 0;
            }
            catch { return 1; }
        }

        private static void ReadThermalSensors(out double? cpu, out double? gpu)
        {
            cpu = null; gpu = null;
            try
            {
                using (System.Management.ManagementObjectSearcher searcher = new System.Management.ManagementObjectSearcher("root\\wmi", "SELECT CurrentTemperature, InstanceName FROM MSAcpi_ThermalZoneTemperature"))
                    foreach (System.Management.ManagementObject item in searcher.Get())
                    {
                        string name = Convert.ToString(item["InstanceName"], CultureInfo.InvariantCulture) ?? String.Empty;
                        string component = name.IndexOf("CPU", StringComparison.OrdinalIgnoreCase) >= 0 ? "CPU" : name.IndexOf("GPU", StringComparison.OrdinalIgnoreCase) >= 0 ? "GPU" : null;
                        if (component == null) continue;
                        double celsius = (Convert.ToDouble(item["CurrentTemperature"], CultureInfo.InvariantCulture) / 10.0) - 273.15;
                        if (celsius < -20 || celsius > 150) continue;
                        if (component == "CPU" && !cpu.HasValue) cpu = celsius;
                        if (component == "GPU" && !gpu.HasValue) gpu = celsius;
                    }
            }
            catch { cpu = null; gpu = null; }
        }

        private static string FormatTemperature(double? value)
        {
            return value.HasValue ? value.Value.ToString("0.0", CultureInfo.InvariantCulture) : "NA";
        }

        private static string ReadBoundedLine(StreamReader reader, int maximumCharacters)
        {
            StringBuilder value = new StringBuilder();
            while (value.Length <= maximumCharacters)
            {
                int next = reader.Read();
                if (next < 0) return value.Length == 0 ? null : value.ToString();
                if (next == '\n') return value.ToString().TrimEnd('\r');
                value.Append((char)next);
            }
            return null;
        }

        private static bool TryTrim(string request, out int trimmed, out long estimatedBytes)
        {
            trimmed = 0; estimatedBytes = 0;
            string[] sections = request.Split('|');
            int ownerPid, reportedForegroundPid;
            if (sections.Length != 5 || sections[0] != "TRIM" ||
                !Int32.TryParse(sections[1], NumberStyles.None, CultureInfo.InvariantCulture, out ownerPid) || ownerPid <= 0 ||
                !Int32.TryParse(sections[2], NumberStyles.None, CultureInfo.InvariantCulture, out reportedForegroundPid) || reportedForegroundPid < 0 ||
                (sections[3] != "0" && sections[3] != "1")) return false;
            int foregroundPid = GetForegroundProcessId();
            if (IsForegroundFullScreen()) return true;
            string[] records = String.IsNullOrEmpty(sections[4]) ? new string[0] : sections[4].Split(';');
            if (records.Length > 6) return false;
            foreach (string record in records)
            {
                string[] fields = record.Split(',');
                int pid; long startTicks;
                if (fields.Length != 3 || !Int32.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out pid) || pid <= 4 ||
                    !Int64.TryParse(fields[1], NumberStyles.None, CultureInfo.InvariantCulture, out startTicks) || startTicks <= 0) continue;
                string expectedName;
                try { expectedName = Encoding.UTF8.GetString(Convert.FromBase64String(fields[2])); }
                catch { continue; }
                if (expectedName.Length == 0 || expectedName.Length > 128 || pid == ownerPid || pid == Process.GetCurrentProcess().Id ||
                    pid == foregroundPid || pid == reportedForegroundPid || IsProtectedName(expectedName)) continue;
                long before;
                try
                {
                    using (Process target = Process.GetProcessById(pid))
                    {
                        if (!String.Equals(target.ProcessName, expectedName, StringComparison.OrdinalIgnoreCase) || target.StartTime.ToUniversalTime().Ticks != startTicks) continue;
                        before = target.WorkingSet64;
                    }
                }
                catch { continue; }
                IntPtr handle = OpenProcess(ProcessSetQuota | ProcessQueryLimitedInformation, false, pid);
                if (handle == IntPtr.Zero) continue;
                try
                {
                    NativeFileTime creation, exit, kernel, user;
                    if (!GetProcessTimes(handle, out creation, out exit, out kernel, out user)) continue;
                    long creationFileTime = ((long)creation.High << 32) | creation.Low;
                    if (DateTime.FromFileTimeUtc(creationFileTime).Ticks != startTicks) continue;
                    if (!EmptyWorkingSet(handle)) continue;
                    try
                    {
                        using (Process target = Process.GetProcessById(pid))
                        {
                            if (target.StartTime.ToUniversalTime().Ticks == startTicks)
                                estimatedBytes += Math.Max(0, before - target.WorkingSet64);
                        }
                    }
                    catch { }
                    trimmed++;
                }
                finally { CloseHandle(handle); }
            }
            return true;
        }

        private static bool IsProtectedName(string name)
        {
            string[] protectedNames = { "System", "Idle", "Registry", "Memory Compression", "Secure System", "smss", "csrss", "wininit", "winlogon", "services", "lsass", "svchost", "dwm", "fontdrvhost", "audiodg" };
            foreach (string protectedName in protectedNames)
                if (String.Equals(name, protectedName, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static int GetForegroundProcessId()
        {
            uint id = 0;
            IntPtr window = GetForegroundWindow();
            if (window != IntPtr.Zero) GetWindowThreadProcessId(window, out id);
            return id > Int32.MaxValue ? -1 : (int)id;
        }

        private static bool IsForegroundFullScreen()
        {
            IntPtr window = GetForegroundWindow();
            NativeRect rect;
            if (window == IntPtr.Zero || !GetWindowRect(window, out rect)) return false;
            foreach (System.Windows.Forms.Screen screen in System.Windows.Forms.Screen.AllScreens)
                if (rect.Left <= screen.Bounds.Left + 2 && rect.Top <= screen.Bounds.Top + 2 && rect.Right >= screen.Bounds.Right - 2 && rect.Bottom >= screen.Bounds.Bottom - 2) return true;
            return false;
        }
    }
}
