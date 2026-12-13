using System;
using System.Collections.Generic;
using System.Linq;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class MemoryFixture : IMemoryEnvironment, IMemoryProcesses, IWorkingSetAccess, IMemoryHelper
        {
            internal readonly List<SimulatedApp> Apps = new List<SimulatedApp>();
            public DateTime Now { get; set; }
            public int ForegroundId { get; set; }
            public bool FullScreen { get; set; }
            public MemorySnapshot Read() { return new MemorySnapshot { TotalBytes = 100, AvailableBytes = 25 }; }
            public int CurrentId { get { return 100; } }
            public IEnumerable<IMemoryProcess> All() { return Apps; }
            public IMemoryProcess Find(int id) { return Apps.Single(x => x.Id == id); }
            internal int Released, Attempts, Elevated;
            internal bool BlockOpen, Denied, Mismatch, Error;
            public IntPtr Open(int id) { return BlockOpen ? IntPtr.Zero : new IntPtr(id); }
            public bool Matches(IntPtr handle, long ticks) { return !Mismatch && ticks == 100; }
            public bool Trim(IntPtr handle)
            {
                Attempts++;
                if (Error) throw new NotSupportedException();
                return !Denied;
            }
            public void Release(IntPtr handle) { Released++; }
            public bool IsConnected { get; set; }
            public void Start() { IsConnected = true; }
            public void Dispose() { IsConnected = false; }
            public MemoryAdminTrimResult Trim(int current, int foreground, bool fullScreen, MemoryProcessSnapshot[] apps)
            {
                Elevated += apps.Length;
                return new MemoryAdminTrimResult { ProcessCount = apps.Length, EstimatedBytes = 123 };
            }
        }

        private sealed class SimulatedApp : IMemoryProcess
        {
            public int Id { get; set; }
            public string ProcessName { get; set; }
            public bool HasExited { get; set; }
            public bool HasWindow { get; set; }
            public DateTime StartTime { get; set; }
            public long WorkingSet64 { get; set; }
            public long PrivateMemorySize64 { get { return 42; } }
            internal bool Killed, Reject, Hide, Exit, Disposed;
            internal int Wait, CloseCalls;
            public void Refresh() { WorkingSet64 -= 10; }
            public bool CloseMainWindow() { CloseCalls++; return !Reject; }
            public bool WaitForExit(int timeout) { Wait = timeout; if (Hide) HasWindow = false; return Exit; }
            public void Kill() { Killed = true; }
            public void Dispose() { Disposed = true; }
        }

        private static void TestMemoryLogic(List<string> results)
        {
            Action<bool, string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | RAM: " + name);
            MemoryFixture f = new MemoryFixture { Now = new DateTime(2020, 1, 1), ForegroundId = 101 };
            MemorySchedule schedule = new MemorySchedule(f);
            check(schedule.RefreshDue, "initial process scan");
            schedule.Refreshed();
            f.Now = f.Now.AddSeconds(4);
            check(!schedule.RefreshDue, "throttle process scans");
            f.Now = f.Now.AddSeconds(1);
            check(schedule.RefreshDue, "refresh at five seconds");
            for (int i = 0; i <= 60; i++) schedule.Record(i);
            check(schedule.History.Length == 60 && schedule.History[0] == 99 && schedule.History[59] == 40, "rolling history");
            Func<bool> due = () => schedule.ShouldRun(9, 10, 5, true);
            check(!due(), "start low memory timer");
            f.Now = f.Now.AddSeconds(29);
            check(!due(), "wait 30 seconds");
            f.Now = f.Now.AddSeconds(1);
            f.FullScreen = true;
            check(!due(), "full screen exclusion");
            f.FullScreen = false;
            check(due(), "trigger after 30 seconds");
            schedule.Completed();
            check(!due(), "reset after success");
            f.Now = f.Now.AddSeconds(299);
            check(!due(), "respect cooldown");
            f.Now = f.Now.AddSeconds(1);
            check(due(), "cooldown boundary");
            check(!schedule.ShouldRun(10, 10, 5, true) && !due(), "threshold equality resets timer");
            schedule.ResetThreshold();
            f.Now = f.Now.AddMinutes(1);
            check(!due(), "changing threshold resets timer");

            AppLanguage en = AppLanguage.English;
            MemorySnapshot s = f.Read();
            check(MemoryText.AvailablePercent(s) == 25 && MemoryText.AvailablePercent(new MemorySnapshot()) == 0, "available percentage");
            check(MemoryText.Used(s, 25, en).EndsWith("75%") && MemoryText.Bar(-5) == 100 && MemoryText.Bar(105) == 0, "usage bounds");
            check(MemoryText.Available(s, en).EndsWith("available") && MemoryText.Total(s, en).EndsWith("total RAM")
                && MemoryText.Details(en).Contains("cached"), "snapshot labels");
            check(MemoryText.Status(en, true, false, false, false, 10, 5).Contains("paused"), "game precedence");
            check(MemoryText.Status(en, false, false, true, true, 10, 5).Contains("off"), "auto disabled");
            check(MemoryText.Status(en, false, true, false, true, 10, 5).Contains("disabled"), "working sets disabled");
            check(MemoryText.Status(en, false, true, true, false, 10, 5) == null, "retain previous status without data");
            check(MemoryText.Status(en, false, true, true, true, 10, 5).Contains("30 seconds"), "armed status");
            check(MemoryText.HelperFailure(new System.ComponentModel.Win32Exception(1223), en).Contains("cancelled"), "UAC declined");
            check(MemoryText.HelperFailure(new Exception("test"), en).EndsWith("test"), "helper failure");
            check(MemoryText.Result(1, 1, 0, en).Contains("Partial measurement") && MemoryText.Result(0, 0, 0, en).Contains("No working sets"), "partial measurement");
            check(MemoryText.Balloon(new string('a', 240)).EndsWith("a")
                && MemoryText.Balloon(new string('b', 241)) == new string('b', 237) + "...", "balloon text limit");
            check(!WorkingSetPass.CanStart(false, true) && !WorkingSetPass.CanStart(true, false)
                && WorkingSetPass.CanStart(false, false), "block game and concurrent trims");
            const long limit = 64L * 1024 * 1024;
            check(WorkingSetPass.ShouldNotify(true, 1, limit) && !WorkingSetPass.ShouldNotify(true, 1, limit - 1)
                && !WorkingSetPass.ShouldNotify(false, 1, limit) && !WorkingSetPass.ShouldNotify(true, 0, limit), "notification threshold");

            for (int i = 100; i < 114; i++) f.Apps.Add(new SimulatedApp { Id = i, ProcessName = "demo",
                HasWindow = true, StartTime = new DateTime(100, DateTimeKind.Utc), WorkingSet64 = i });
            MemoryApplications apps = new MemoryApplications(f);
            var top = apps.Largest(100);
            check(top.Count == 10 && top[0].ProcessId == 113 && top[9].ProcessId == 104 && f.Apps.All(x => x.Disposed), "top ten and disposal");
            var item = top[0];
            SimulatedApp app = f.Apps.Last();
            bool exited, ask;
            string failure;
            app.StartTime = app.StartTime.AddTicks(1);
            apps.RequestClose(item, false, out exited, out ask, out failure);
            check(!ask && !exited && failure.Contains("changed"), "reject reused pid");
            apps.ForceClose(item, false, out exited, out failure);
            check(!app.Killed && failure != null, "revalidate before force stop");
            app.StartTime = app.StartTime.AddTicks(-1);
            app.Reject = true;
            apps.RequestClose(item, false, out exited, out ask, out failure);
            check(!ask && failure.Contains("send"), "close denied");
            app.Reject = false;
            apps.RequestClose(item, false, out exited, out ask, out failure);
            check(ask && !app.Killed && app.Wait == 5000 && failure == null, "ask before force stop");
            app.Hide = true;
            apps.RequestClose(item, false, out exited, out ask, out failure);
            check(!ask && failure.Contains("background"), "background app left running");
            app.Hide = false;
            app.HasWindow = true;
            app.Exit = true;
            apps.RequestClose(item, false, out exited, out ask, out failure);
            check(exited && !ask && failure == null, "graceful exit");
            apps.ForceClose(item, false, out exited, out failure);
            check(app.Killed && exited && failure == null, "confirmed force stop");
            var missing = new MemoryProcessSnapshot { ProcessId = 900 };
            apps.RequestClose(missing, false, out exited, out ask, out failure);
            check(!ask && failure.Contains("failed"), "process disappeared");
            apps.ForceClose(missing, false, out exited, out failure);
            check(!exited && failure.Contains("failed"), "process disappeared before force stop");

            long bytes;
            int count, measured;
            Exception error;
            new WorkingSetPass(f, f, f, f, top).Run(out bytes, out count, out measured, out error);
            check(error == null && bytes == 60 && count == 6 && measured == 6 && f.Released == 6, "six largest candidates");
            var pass = new WorkingSetPass(f, f, f, f, new[] { item });
            f.ForegroundId = item.ProcessId;
            pass.Run(out bytes, out count, out measured, out error);
            check(count == 0 && f.Attempts == 6 && f.Released == 7, "foreground changed after selection");
            f.ForegroundId = 101;
            f.Mismatch = true;
            pass.Run(out bytes, out count, out measured, out error);
            check(count == 0 && f.Attempts == 6 && f.Released == 8, "skip changed process identity");
            f.Mismatch = false;
            f.BlockOpen = true;
            pass.Run(out bytes, out count, out measured, out error);
            check(count == 0 && f.Elevated == 0, "no implicit elevation");
            f.Start();
            pass.Run(out bytes, out count, out measured, out error);
            check(count == 1 && measured == 0 && bytes == 123 && f.Elevated == 1, "helper on inaccessible process");
            f.BlockOpen = false;
            f.Denied = true;
            pass.Run(out bytes, out count, out measured, out error);
            check(f.Elevated == 2 && f.Released == 9, "helper after denied trim");
            f.Error = true;
            pass.Run(out bytes, out count, out measured, out error);
            check(error is NotSupportedException && f.Released == 10, "release handle after failure");

            var windows = new WindowsMemoryProcesses();
            using (var self = windows.Find(windows.CurrentId))
                check(!self.HasExited && self.Id == windows.CurrentId && self.ProcessName.Length > 0, "read-only process adapter");
            using (var helper = new MemoryHelper()) check(!helper.IsConnected, "helper starts disconnected");
        }
    }
}
