using System;
using System.Collections.Generic;
using System.Linq;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private static string[] ProtectedMemoryNames()
        {
            return new[] { null, "", "  ", "System", "Idle", "Registry", "Memory Compression", "Secure System",
                "smss", "csrss", "wininit", "winlogon", "services", "lsass", "svchost", "dwm", "fontdrvhost",
                "audiodg", "  SvChOsT  " };
        }

        private static SimulatedApp MemoryTestApp(int pid, string name)
        {
            return new SimulatedApp { Id = pid, ProcessName = name, StartTime = new DateTime(100, DateTimeKind.Utc),
                HasWindow = true, WorkingSet64 = 1000 };
        }

        private static void TestMemoryClosePolicy(List<string> results)
        {
            Action<bool, string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | RAM policy | " + name);
            var fixture = new MemoryFixture();
            var apps = new MemoryApplications(fixture);
            var app = MemoryTestApp(201, "fixture");
            fixture.Apps.Add(app);
            string[] shell = { "explorer", "sihost", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost",
                "SearchApp", "RuntimeBroker", "ApplicationFrameHost", "TextInputHost", "ctfmon", "  EXPLORER  " };
            foreach (string name in ProtectedMemoryNames().Concat(shell))
            {
                app.ProcessName = name;
                check(!apps.Largest(fixture.CurrentId).Single().CanClose, "exclude " +
                    (name == null ? "null name" : name.Length == 0 ? "empty name" : name.Trim().Length == 0 ? "blank name" : name));
            }
            app.ProcessName = "fixture";
            foreach (int id in new[] { 0, 4, fixture.CurrentId })
            {
                app.Id = id;
                check(!apps.Largest(fixture.CurrentId).Single().CanClose, "protected id " + id);
            }
            app.Id = 201;
            app.HasWindow = false;
            check(!apps.Largest(fixture.CurrentId).Single().CanClose, "background window excluded");
            app.HasWindow = true;
            var selected = apps.Largest(fixture.CurrentId).Single();
            bool exited, ask;
            string failure;
            app.HasExited = true;
            apps.RequestClose(selected, false, out exited, out ask, out failure);
            check(!exited && !ask && failure != null && app.Wait == 0, "exited handle is not signalled");
            apps.ForceClose(selected, false, out exited, out failure);
            check(!exited && failure != null && !app.Killed, "exited handle is not killed");
            app.HasExited = false;
            app.Reject = true;
            apps.RequestClose(selected, false, out exited, out ask, out failure);
            check(!exited && !ask && failure != null && !app.Killed && app.Wait == 0, "rejected close never escalates");
            app.Reject = false;
            apps.RequestClose(selected, false, out exited, out ask, out failure);
            check(!exited && ask && !app.Killed && app.Wait == 5000, "normal timeout waits for confirmation");
            app.HasWindow = false;
            apps.ForceClose(selected, false, out exited, out failure);
            check(!exited && !app.Killed && failure != null, "window lost between confirmation and force");
            app.HasWindow = true;
            app.Wait = 0;
            apps.ForceClose(selected, false, out exited, out failure);
            check(app.Killed && !exited && app.Wait == 5000, "force timeout does not report exit");

            foreach (string name in ProtectedMemoryNames().Concat(shell))
            {
                var protectedApp = MemoryTestApp(202, name);
                fixture.Apps.Clear();
                fixture.Apps.Add(protectedApp);
                var blocked = apps.Largest(fixture.CurrentId).Single();
                apps.RequestClose(blocked, false, out exited, out ask, out failure);
                check(!blocked.CanClose && !exited && !ask && failure != null && protectedApp.CloseCalls == 0 &&
                    !protectedApp.Killed, "protected selection rejects normal close: " + name);
                apps.ForceClose(blocked, false, out exited, out failure);
                check(!exited && failure != null && !protectedApp.Killed && protectedApp.CloseCalls == 0,
                    "protected selection rejects force: " + name);
            }

            // The UI's earlier decision cannot authorize a now-protected process.
            var changed = MemoryTestApp(203, "fixture");
            fixture.Apps.Clear();
            fixture.Apps.Add(changed);
            var allowed = apps.Largest(fixture.CurrentId).Single();
            changed.ProcessName = "explorer";
            apps.RequestClose(allowed, false, out exited, out ask, out failure);
            check(allowed.CanClose && !exited && !ask && failure != null && changed.CloseCalls == 0,
                "live shell name blocks stale normal close");
            changed.ProcessName = null;
            apps.ForceClose(allowed, false, out exited, out failure);
            check(!exited && failure != null && !changed.Killed, "unknown live name blocks stale force");
            changed.ProcessName = "fixture";
            changed.Id = allowed.ProcessId = fixture.CurrentId;
            apps.RequestClose(allowed, false, out exited, out ask, out failure);
            apps.ForceClose(allowed, false, out exited, out failure);
            check(changed.CloseCalls == 0 && !changed.Killed, "current process cannot be closed by stale selection");
        }

        private static void TestMemoryPassExclusions(List<string> results)
        {
            Action<bool, string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | RAM pass | " + name);
            var fixture = new MemoryFixture { ForegroundId = 101, IsConnected = true };
            var candidates = new List<MemoryProcessSnapshot>();
            int pid = 200;
            foreach (var name in ProtectedMemoryNames())
                candidates.Add(new MemoryProcessSnapshot { Name = name, ProcessId = pid++, StartTimeUtcTicks = 100 });
            foreach (var id in new[] { 0, 4, fixture.CurrentId, fixture.ForegroundId })
                candidates.Add(new MemoryProcessSnapshot { Name = "fixture", ProcessId = id, StartTimeUtcTicks = 100 });
            long bytes;
            int count, measured;
            Exception error;
            new WorkingSetPass(fixture, fixture, fixture, fixture, candidates).Run(out bytes, out count, out measured, out error);
            check(error == null && count == 0 && measured == 0 && bytes == 0 && fixture.Released == 0 &&
                fixture.Attempts == 0 && fixture.Elevated == 0, "protected names and ids never opened or trimmed");
            fixture.BlockOpen = true;
            new WorkingSetPass(fixture, fixture, fixture, fixture, candidates).Run(out bytes, out count, out measured, out error);
            check(error == null && count == 0 && fixture.Elevated == 0, "excluded candidates never sent to helper");
            fixture.BlockOpen = false;
            var vanished = MemoryTestApp(301, "vanished");
            var survivor = MemoryTestApp(302, "survivor");
            fixture.Apps.Add(vanished);
            fixture.Apps.Add(survivor);
            var listed = new MemoryApplications(fixture).Largest(fixture.CurrentId);
            fixture.Apps.Remove(vanished);
            survivor.Disposed = false;
            new WorkingSetPass(fixture, fixture, fixture, fixture, listed).Run(out bytes, out count, out measured, out error);
            check(error == null && count == 1 && measured == 1 && bytes == 10 && fixture.Attempts == 1,
                "disappearing candidate does not interrupt the next trim");
            check(fixture.Released == 2 && survivor.Disposed && fixture.Elevated == 0, "handles released on both paths");
            fixture.Apps.Clear();
            for (int i = 0; i < 8; i++)
            {
                var app = MemoryTestApp(400 + i, "fixture");
                app.WorkingSet64 += i;
                fixture.Apps.Add(app);
            }
            listed = new MemoryApplications(fixture).Largest(fixture.CurrentId);
            listed.Reverse();
            new WorkingSetPass(fixture, fixture, fixture, fixture, listed).Run(out bytes, out count, out measured, out error);
            check(error == null && count == 6 && fixture.Apps.All(a => a.WorkingSet64 ==
                1000 + a.Id - 400 - (a.Id >= 402 ? 10 : 0)), "only the six largest eligible processes trimmed");
        }

        private static void TestMemoryScheduleBoundaries(List<string> results)
        {
            Action<bool, string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | RAM schedule | " + name);
            var clock = new MemoryFixture { Now = new DateTime(2025, 1, 1) };
            var schedule = new MemorySchedule(clock);
            Func<bool> due = () => schedule.ShouldRun(9.99, 10, 0, true);
            check(!due(), "first low sample");
            clock.Now = clock.Now.AddSeconds(29);
            check(!schedule.ShouldRun(10, 10, 0, true), "recovery at equality interrupts low interval");
            clock.Now = clock.Now.AddSeconds(1);
            check(!due(), "previous low time not reused");
            clock.Now = clock.Now.AddSeconds(30).AddTicks(-1);
            check(!due(), "one tick before low interval");
            clock.Now = clock.Now.AddTicks(1);
            check(!schedule.ShouldRun(9, 10, 0, false) && due(), "disabled switch blocks eligible run");
            schedule.Completed();
            check(!due(), "completion starts a new interval");
            clock.Now = clock.Now.AddMinutes(1).AddTicks(-1);
            check(!due(), "cooldown clamped to at least one minute");
            clock.Now = clock.Now.AddTicks(1);
            check(due(), "minimum cooldown elapsed");
            schedule.Record(25);
            var snapshot = schedule.History;
            snapshot[0] = 0;
            check(schedule.History[0] == 75, "history returned as independent snapshot");
        }
    }
}
