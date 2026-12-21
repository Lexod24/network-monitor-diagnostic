using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class MonitorCase : IClock, ITargetedApplicationReader, IMsiProductQuery,
            IStartedUninstaller, IMonitorLog
        {
            internal IMonitorLog Journal;
            internal string Mode;
            internal int PresentReads, PassiveReads, PassiveQueries;
            internal readonly Guid Id = Guid.NewGuid();
            internal readonly CancellationTokenSource Stop = new CancellationTokenSource();
            internal UninstallOperationGate Gate;
            internal Thread Worker;
            internal OperationStatus Last;
            internal int Disposals, Logs, Reads, ExitAt, ExitReads;
            internal bool Background, TimeoutHeld, RunningAbsent, BadPoll;
            internal MsiProductState Msi = MsiProductState.Absent;
            public TimeSpan Now { get; private set; }

            public bool WaitForExit(int ms)
            {
                Background = Thread.CurrentThread == Worker && Worker.IsBackground;
                var status = UninstallOperationGate.Status(Id);
                if (status.State == UninstallOutcome.ProductAbsentProcessRunning) RunningAbsent = true;
                if (status.State == UninstallOutcome.TimedOut && !TimeoutHeld)
                {
                    TimeoutHeld = Now.TotalMinutes == 15 && Disposals == 0 && Gate.DisposeCount == 0 && Gate.IsCurrent;
                    if (Mode == "release") UninstallOperationGate.ReleaseByUser(Id);
                }
                if (ms != 500 || Disposals != 0) BadPoll = true;
                if (Mode == "cancel") Stop.Cancel();
                if (Now.TotalMilliseconds < ExitAt) Now += TimeSpan.FromMilliseconds(ms);
                if (Mode == "cancel exit" && Now.TotalMilliseconds >= ExitAt) Stop.Cancel();
                return Now.TotalMilliseconds >= ExitAt;
            }

            public int ExitCode
            {
                get
                {
                    ExitReads++;
                    if (Mode == "exit error") throw new InvalidOperationException();
                    return 3010;
                }
            }

            public void Dispose()
            {
                Disposals++;
                if (Mode == "dispose error") throw new InvalidOperationException();
            }

            public TargetedResult Read(ApplicationIdentity target)
            {
                Background = Thread.CurrentThread == Worker && Worker.IsBackground;
                if (Now.TotalMinutes >= 15 && Now.TotalMilliseconds < ExitAt) PassiveReads++;
                Reads++;
                if (Reads <= PresentReads) return TargetedResult.Present;
                if (Mode == "error" || Mode == "bad log") throw new InvalidOperationException();
                return Mode == "other" || Mode == "grace" ? TargetedResult.OtherViewPresent : TargetedResult.Absent;
            }

            public MsiProductState Query(ApplicationIdentity target)
            {
                if (!target.ProductCode.HasValue) throw new InvalidOperationException();
                if (Now.TotalMinutes >= 15 && Now.TotalMilliseconds < ExitAt) PassiveQueries++;
                return Msi;
            }

            public void Failed(Guid id)
            {
                Logs++;
                if (Mode == "bad log") throw new InvalidOperationException();
            }

            internal bool Run(string mode, UninstallOutcome expected, bool msi = false)
            {
                Mode = mode;
                Gate = UninstallOperationGate.TryEnter(Id, Stop.Token);
                Gate.Started();
                Gate.HandOff(msi ? PlanKind.Msi : PlanKind.Exe);
                var target = new ApplicationIdentity(RegistryHive.CurrentUser, RegistryView.Registry32,
                    "test", msi ? Guid.NewGuid() : (Guid?)null);
                var h = new UninstallHandoff(Id, msi ? PlanKind.Msi : PlanKind.Exe, mode == "missing" ? null : this,
                    TimeSpan.Zero, Gate, ExecutionReason.None, target);
                var monitor = new UninstallMonitor(this, this, this, action =>
                {
                    if (mode == "worker") throw new InvalidOperationException();
                    return Worker = new Thread(action);
                }, Journal ?? this, (token, ms) => Now += TimeSpan.FromMilliseconds(ms));
                try
                {
                    bool accepted = monitor.TryAccept(h);
                    if (mode == "worker")
                        return !accepted && Last == null && Disposals == 0 && Gate.IsCurrent && Gate.DisposeCount == 0;
                    if (!accepted || !Worker.Join(5000)) return false;
                    Last = UninstallOperationGate.Status(Id);
                    bool reserved = expected != UninstallOutcome.Confirmed && expected != UninstallOutcome.ReleasedByUser;
                    return Background && Last != null && Last.State == expected && Last.OperationId == Id && !BadPoll &&
                        (Msi == MsiProductState.Absent || (Last.MsiState == Msi && Last.ExitCode == 3010 &&
                            Last.RegistryResult == TargetedResult.Absent)) &&
                        Gate.IsCurrent == reserved && Gate.DisposeCount == 1 && Disposals == (mode == "missing" ? 0 : 1) &&
                        (!reserved || UninstallOperationGate.ReleaseByUser(Id));
                }
                finally
                {
                    Stop.Cancel();
                    if (Worker != null && Worker.IsAlive) Worker.Join(1000);
                    UninstallOperationGate.ResetForTests();
                    Stop.Dispose();
                }
            }
        }

        private static void TestMonitorLoop(List<string> results)
        {
            Action<string, bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | monitor | " + name);
            const UninstallOutcome yes = UninstallOutcome.Confirmed;
            const UninstallOutcome no = UninstallOutcome.Unconfirmed;
            TestJournal(results);
            TestClosing(results);
            TestOperationStatus(results);
            var hour = new MonitorCase { ExitAt = 4500000 };
            check("passive hour", hour.Run("passive", yes, true) && hour.PassiveReads == 119 &&
                hour.PassiveQueries == 119 && hour.Now.TotalSeconds == 4502);
            var read = new MonitorCase();
            check("exit diagnostics", read.Run("exit error", yes) && read.Last.ExitCodeReadFailed &&
                read.Last.FailureStage == FailureStage.ReadingExitCode && read.Last.MonitorFailure == MonitorFailure.ExitCode);
            var close = new MonitorCase();
            check("dispose diagnostics", close.Run("dispose error", yes) && close.Last.DisposeFailed &&
                close.Last.FailureStage == FailureStage.Disposing && close.Last.MonitorFailure == MonitorFailure.Dispose);
            var disposal = new MonitorCase();
            check("dispose after exit", disposal.Run("dispose error", yes) && disposal.Logs == 1);
            var fast = new MonitorCase();
            check("immediate EXE", fast.Run("fast", yes) && fast.Now.TotalSeconds == 2 &&
                !fast.Last.RebootRequired && fast.Last.ExitCode == 3010 && fast.Reads == 2);
            var late = new MonitorCase { ExitAt = 1200000 };
            check("20:02", late.Run("late", yes) && late.TimeoutHeld && late.RunningAbsent &&
                late.Now.TotalSeconds == 1202 && late.ExitReads == 1);
            var grace = new MonitorCase { ExitAt = 899000 };
            check("14:59 grace", grace.Run("grace", no) && grace.Now.TotalSeconds >= 929 && !grace.TimeoutHeld);
            var lost = new MonitorCase();
            check("exit inaccessible", lost.Run("exit error", yes) && lost.Last.ExitCode == null && lost.ExitReads == 1);
            check("no handle", new MonitorCase().Run("missing", UninstallOutcome.ProductAbsentProcessUnknown));
            foreach (string mode in new[] { "error", "bad log" })
            {
                var fault = new MonitorCase { ExitAt = 9000 };
                check(mode, fault.Run(mode, no) && fault.Logs == 1 && fault.Last.Reason != null);
            }
            var released = new MonitorCase { ExitAt = 1200000 };
            check("release after timeout", released.Run("release", UninstallOutcome.ReleasedByUser) && released.TimeoutHeld);
            check("shutdown", new MonitorCase { ExitAt = 5000 }.Run("cancel", UninstallOutcome.WaitingCancelled));
            check("cancel exit", new MonitorCase().Run("cancel exit", UninstallOutcome.WaitingCancelled));
            check("worker refused", new MonitorCase().Run("worker", no));
            check("other view and late release", new MonitorCase().Run("other", no));
            var reboot = new MonitorCase();
            check("MSI 3010", reboot.Run("msi", yes, true) && reboot.Last.RebootRequired);
            foreach (MsiProductState state in Enum.GetValues(typeof(MsiProductState)))
                if (state != MsiProductState.Absent)
                    check("MSI " + state, new MonitorCase { Msi = state }.Run("msi", no, true));

            string root = UninstallRegistryRoots.Path(RegistryView.Registry64);
            check("shared root", root == @"Software\Microsoft\Windows\CurrentVersion\Uninstall" &&
                root == UninstallRegistryRoots.Path(RegistryView.Registry32) && !root.Contains("Wow6432Node"));
            foreach (var view in Environment.Is64BitOperatingSystem
                ? new[] { RegistryView.Registry32, RegistryView.Registry64 } : new[] { RegistryView.Registry32 })
            {
                var reader = new RegistryTargetedReader(UninstallRegistryRoots.Path);
                check(view + " absent", reader.Read(new ApplicationIdentity(RegistryHive.CurrentUser,
                    view, Guid.NewGuid().ToString("B"), null)) == TargetedResult.Absent);
                ApplicationIdentity found = null;
                foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
                {
                    using (var user = RegistryKey.OpenBaseKey(hive, view))
                    using (var key = user.OpenSubKey(root))
                    {
                        if (key == null) continue;
                        foreach (var name in key.GetSubKeyNames())
                        {
                            try
                            {
                                using (var entry = key.OpenSubKey(name))
                                {
                                    if (entry == null || entry.GetValue("WindowsInstaller") != null) continue;
                                    found = new ApplicationIdentity(hive, view, name, null);
                                    break;
                                }
                            }
                            catch (UnauthorizedAccessException) { }
                            catch (System.Security.SecurityException) { }
                        }
                    }
                    if (found != null) break;
                }
                if (found == null) results.Add("SKIP | monitor | " + view + " N/A: no readable non-MSI entry");
                else check(view + " present", reader.Read(found) == TargetedResult.Present);
            }
        }
    }
}
