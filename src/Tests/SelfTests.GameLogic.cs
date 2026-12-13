using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class GameFixture : IGameSettings, IGamePower, IGameProcesses, IGamePriority
        {
            internal readonly Dictionary<string, object> Values = new Dictionary<string, object>();
            internal bool DenyWrite, DenyPriority, Exited, DenyPlan;
            internal int Visits;
            internal string Image = "arena.exe";
            internal Guid? Plan = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
            internal ProcessPriorityClass Priority = ProcessPriorityClass.Normal;
            public PowerLineStatus Supply { get; set; }
            public string MachineName { get { return "fixture"; } }
            public object Read(string name, object fallback)
            {
                object value;
                return Values.TryGetValue(name, out value) ? value : fallback;
            }
            public void Write(string name, object value, RegistryValueKind kind)
            {
                if (DenyWrite) throw new UnauthorizedAccessException();
                Values[name] = value;
            }
            public void Delete(string name) { Values.Remove(name); }
            public Guid? Current() { return Plan; }
            public uint Set(Guid value)
            {
                if (DenyPlan) return 1;
                Plan = value;
                return 0;
            }

            public string Read(int pid) { return Image; }
            public string[] Paths(string profile) { return new[] { profile }; }
            public void Visit(HashSet<string> names, Action<string, int, string> visit)
            {
                Visits++;
                if (names.Contains("arena")) visit("arena", 42, Image);
            }

            public SafeProcessHandle OpenForPriority(int pid) { return new SafeProcessHandle(new IntPtr(42), false); }
            public string Read(SafeProcessHandle game) { return Image; }
            public ProcessPriorityClass ReadPriority(int pid, string path) { return Priority; }
            public ProcessPriorityClass GetPriorityClass(SafeProcessHandle game) { return Priority; }
            public bool HasExited(SafeProcessHandle game) { return Exited; }
            public bool SetPriorityClass(SafeProcessHandle game, ProcessPriorityClass value)
            {
                if (DenyPriority) return false;
                Priority = value;
                return true;
            }
        }

        private static void TestGameLogic(List<string> results)
        {
            Action<bool, string> check = delegate(bool passed, string name)
            {
                results.Add((passed ? "PASS" : "FAIL") + " | Game logic | " + name);
            };
            GameTranslation translate = delegate(string[] labels) { return labels[0]; };
            var system = new GameFixture();
            var catalog = new GameProfiles(system);
            system.Values["Executable"] = "arena.exe";
            catalog.Load(true);
            check(catalog.Items.Count == 1 && (string)system.Values["Executable"] == "", "legacy profile migration");
            check(catalog.ReadPriorityBoostSetting() && catalog.ReadPowerPlanSetting(), "defaults enabled");
            catalog.Add("arena.exe", " Test\tgame ");
            var copy = new GameProfiles(system);
            copy.Load(false);
            check(copy.ProfileDisplayName("ARENA.EXE") == "Test game", "name round trip");
            system.DenyWrite = true;
            try { catalog.Add("other.exe", "Other"); } catch (UnauthorizedAccessException) { }
            try { catalog.Remove("arena.exe"); } catch (UnauthorizedAccessException) { }
            check(catalog.Items.Count == 1 && catalog.Items[0] == "arena.exe", "profile rollback");
            system.DenyWrite = false;
            check(!catalog.Remove("absent.exe") && catalog.Remove("arena.exe") && catalog.Items.Count == 0, "profile removal");

            var paths = new Dictionary<string, string[]>();
            string[] ordered = { "arena.exe" };
            var scan = GameDetection.ScanGames(system, ordered, paths, 0, null);
            check(scan.ProcessId == 42 && scan.Profile == "arena.exe", "process matching");
            scan = GameDetection.ScanGames(system, ordered, paths, 42, "arena.exe");
            check(scan.ProcessId == 42 && system.Visits == 1, "active process fast path");
            system.Image = null;
            check(GameDetection.ScanGames(system, ordered, paths, 0, null).Inaccessible, "inaccessible process");
            system.Image = "other/arena.exe";
            check(GameDetection.ScanGames(system, ordered, paths, 0, null).DifferentLocation, "different directory");

            var priority = new GamePriority(system, translate);
            priority.Apply(42, true, "arena.exe");
            check(!priority.Applied && system.Priority == ProcessPriorityClass.Normal, "reject process mismatch");
            system.Image = "arena.exe";
            var power = new GamePowerPlan(system, system, translate);
            Guid? original = system.Plan;
            power.Apply(true);
            check(power.Original == null && system.Plan == original, "battery protection");
            system.Supply = PowerLineStatus.Online;
            system.DenyWrite = true;
            power.Apply(true);
            check(!power.Pending && system.Plan == original, "no power change without recovery record");
            system.DenyWrite = false;
            system.DenyPlan = true;
            power.Apply(true);
            check(!power.Original.HasValue && !system.Values.ContainsKey("PreviousPowerScheme.fixture"), "failed power change");
            system.DenyPlan = false;
            power.Apply(true);
            check(power.Original == original && system.Plan == GamePowerPlan.HighPerformanceScheme, "temporary scheme");
            var config = BenchmarkConfiguration.Read(true, BenchmarkMode.PowerPlan, system, system, 42, system.Image,
                power, priority, true, false);
            check(config != null && config.Context.StartsWith(original.Value.ToString("D")), "power benchmark baseline");
            var recovery = new GamePowerPlan(system, system, translate);
            recovery.Recover();
            check(recovery.Pending && recovery.Original == original, "restart recovery");
            system.DenyPlan = true;
            recovery.Restore();
            check(recovery.Pending, "failed restoration stays pending");
            system.DenyPlan = false;
            recovery.Reconcile(false, false);
            check(system.Plan == original && !recovery.Pending, "retry restoration");
            system.Plan = new Guid("11111111-2222-3333-4444-555555555555");
            power.Reconcile(true, true);
            check(system.Plan != original && !power.Original.HasValue, "respect manual plan change");
            system.Plan = original;
            power.Apply(true);
            system.Supply = PowerLineStatus.Offline;
            power.Reconcile(true, true);
            check(system.Plan == original && !power.Pending, "unplug restoration");
            system.Supply = PowerLineStatus.Online;
            priority.Apply(42, true, system.Image);
            check(priority.Applied && system.Priority == ProcessPriorityClass.AboveNormal, "priority boost");
            config = BenchmarkConfiguration.Read(true, BenchmarkMode.Priority, system, system, 42, system.Image,
                power, priority, false, true);
            check(config != null && BenchmarkConfiguration.SameBenchmarkConfiguration(config, config), "priority baseline");
            system.DenyPriority = true;
            priority.Restore();
            check(priority.Applied, "preserve handle after denied restoration");
            system.DenyPriority = false;
            priority.Restore();
            check(!priority.Applied && system.Priority == ProcessPriorityClass.Normal, "priority restoration");
            priority.Apply(42, true, system.Image);
            system.Priority = ProcessPriorityClass.High;
            priority.Restore();
            check(!priority.Applied && system.Priority == ProcessPriorityClass.High, "respect manual priority");
            priority.Apply(42, true, system.Image);
            check(!priority.Applied, "keep high priority");
            system.Priority = ProcessPriorityClass.Normal;
            priority.Apply(42, true, system.Image);
            system.Exited = true;
            priority.Restore();
            check(!priority.Applied, "release exited handle");

            system.Exited = false;
            system.Priority = ProcessPriorityClass.Normal;
            power.Apply(true);
            priority.Apply(42, true, system.Image);
            var boost = new BenchmarkBoost(priority, power);
            boost.Begin(BenchmarkMode.Reference, 42, system.Image);
            check(!priority.Applied && !power.Original.HasValue, "reference disables both boosts");
            boost.End(true, true, 42, system.Image, true, true);
            check(priority.Applied && power.Original.HasValue, "restore both boosts");
            boost.Begin(BenchmarkMode.Priority, 42, system.Image);
            boost.End(true, false, 42, system.Image, true, true);
            check(priority.Applied && !power.Original.HasValue, "skip resume after configuration change");
            priority.Restore();
            boost.Begin(BenchmarkMode.PowerPlan, 42, system.Image);
            boost.End(true, true, 42, system.Image, false, false);
            check(!power.Original.HasValue && !priority.Applied, "remove temporary plan");

            var peaks = new GamePeaks();
            DateTimeOffset now = DateTimeOffset.MinValue.AddDays(1);
            peaks.Begin(now);
            peaks.ObserveHardware(12, 30, 60);
            peaks.ObserveHardware(null, 10, 70);
            peaks.ObserveNetwork(new Sample { Timestamp = now.AddSeconds(-1), GatewayLatencyMs = 99 });
            peaks.ObserveNetwork(new Sample { Timestamp = now, GatewayLatencyMs = 2 });
            check(peaks.Cpu == 12 && peaks.Gpu == 30 && peaks.Ram == 70 && peaks.Gateway == 2, "session peaks");
            peaks.Begin(now);
            check(!peaks.Cpu.HasValue && GamePeaks.Metric(null, " ms") == "—", "reset peaks");

            var history = new BenchmarkHistory(system);
            string feedback = "old";
            history.Load(system.Image, ref feedback);
            var summary = new BenchmarkSummary(history, translate);
            var lines = new List<string>();
            summary.AddComparisonResults(lines);
            check(feedback == null && lines.Count == 1, "empty benchmark history");
            var metrics = new FrameMetrics { AverageFps = 60, P99FrameTimeMs = 20 };
            var mode = new BenchmarkConfiguration { Mode = BenchmarkMode.Reference, Context = "test" };
            for (int i = 0; i < 46; i++) history.Record(mode, metrics);
            check(history.Runs.Count == 45 && history.BenchmarkSamples("test", BenchmarkMode.Reference).Length == 5,
                "history and comparison limits");
            mode.Mode = BenchmarkMode.Priority;
            metrics.AverageFps = 80;
            for (int i = 0; i < 3; i++) history.Record(mode, metrics);
            lines.Clear();
            summary.AddComparisonResults(lines);
            check(lines.Count == 3 && lines[1].Contains("80 FPS"), "comparison summary");
            mode.Mode = BenchmarkMode.Current;
            history.Record(mode, metrics);
            history.Record(mode, metrics);
            var restored = new BenchmarkHistory(system);
            restored.Load(system.Image, ref feedback);
            check(restored.Runs.Count == 45 && restored.Runs.Count(x => x.Mode == BenchmarkMode.Current) == 1, "persist current result");
            system.DenyWrite = true;
            check(!history.Record(mode, metrics), "in-memory result on storage failure");
            system.DenyWrite = false;
            history.Reset();
            check(history.Runs.Count == 0, "reset results");
        }
    }
}
