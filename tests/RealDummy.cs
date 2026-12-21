using System;
using System.IO;
using System.Diagnostics;
using System.Threading;
using Microsoft.Win32;

class RealDummy
{
    static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("NSM_REAL_UNINSTALL") != "1" ||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true") return 90;
        var root = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'));
        Guid id;
        if (!root.Name.StartsWith("NSM-Test-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(root.Name.Substring(9), "N", out id)) return 91;
        string key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + root.Name;
        string exe = typeof(RealDummy).Assembly.Location;
        using (var item = Registry.CurrentUser.OpenSubKey(key))
            if (item == null || !Equals(item.GetValue("Publisher"), "NSM Test") ||
                !Equals(item.GetValue("InstallLocation"), root.FullName.TrimEnd('\\'))) return 92;
        string mode = args[0];
        File.WriteAllText(Path.Combine(root.FullName, "started-" + Process.GetCurrentProcess().Id), mode);
        if (mode == "UserCancel") return 1;
        if (mode == "FailedUninstall") return 5;
        if (mode == "ChildContinues")
        {
            using (Process.Start(new ProcessStartInfo(exe, "Child") { UseShellExecute = false })) { }
            return 0;
        }
        if (mode == "Child") Thread.Sleep(6000);
        if (mode == "DelayedSuccess") Thread.Sleep(5000);
        Registry.CurrentUser.DeleteSubKey(key);
        if (mode == "SelfDeleteCmd")
        {
            if (exe.IndexOfAny(new[] { '%', '!', '"', '\r', '\n' }) >= 0) return 93;
            var cmd = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/d /c ping -n 4 127.0.0.1 > nul & del /f /q \"" + exe + "\"")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Environment.SystemDirectory
            };
            using (Process.Start(cmd)) { }
        }
        if (mode == "Child") Thread.Sleep(3000);
        if (mode == "SelfDelete")
        {
            try { File.Delete(exe); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        if (mode == "ExitCode") return Int32.Parse(args[1]);
        return mode == "Exit3010" ? 3010 : 0;
    }
}
