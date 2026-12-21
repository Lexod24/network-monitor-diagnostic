using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;
using NetworkMonitorApp;
using Gate = NetworkMonitorApp.UninstallOperationGate;

class RealProbe : IMsiProductQuery
{
    readonly string name = "NSM-Test-" + Guid.NewGuid().ToString("N");
    readonly CancellationTokenSource stop = new CancellationTokenSource();
    readonly Stopwatch watch = new Stopwatch();
    readonly Guid id = UninstallOperationId.Create();
    string folder, exe, key;
    int calls;
    volatile bool disposed;
    Process observer;
    Gate owner;
    Guid active;
    public MsiProductState Query(NetworkMonitorApp.ApplicationIdentity target) { throw new InvalidOperationException(); }

    static void Require(bool ok, string detail)
    {
        if (!ok) throw new Exception(detail);
    }

    static bool Blocked(Action action)
    {
        try { action(); return false; }
        catch (IOException e) { return e.HResult == unchecked((int)0x80070020); }
        catch (UnauthorizedAccessException) { return true; }
    }

    IDisposable Start(ProcessStartInfo info)
    {
        Require(info.FileName == exe && info.UseShellExecute, "unexpected launch");
        owner = (Gate)typeof(Gate).GetField("current", BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);
        bool w = Blocked(() => File.OpenWrite(exe).Dispose());
        bool d = Blocked(() => File.Delete(exe));
        bool r = Blocked(() => File.Move(exe, exe + ".moved"));
        Console.WriteLine("lease write/delete/rename blocked={0}/{1}/{2}", w, d, r);
        Require(w && d && r, "lease");
        stage = "Start";
        var process = Process.Start(info);
        Interlocked.Increment(ref calls);
        process.Disposed += delegate { disposed = true; };
        observer = Process.GetProcessById(process.Id);
        return process;
    }

    bool Present()
    {
        using (var k = Registry.CurrentUser.OpenSubKey(key)) return k != null;
    }

    int Starts() { return Directory.GetFiles(folder, "started-*").Length; }

    Process child;
    string stage = "Setup";

    void Error(Exception e)
    {
        Console.WriteLine("stage={0} type={1} HRESULT=0x{2:X8}", stage, e.GetType().Name, e.HResult);
    }

    bool? ChildAlive()
    {
        stage = "ChildAlive";
        try
        {
            if (child == null)
            {
                var path = Directory.GetFiles(folder, "started-*").Single(p => File.ReadAllText(p) == "Child");
                child = Process.GetProcessById(Int32.Parse(Path.GetFileName(path).Substring(8)));
                if (child.Handle == IntPtr.Zero) return null;
            }
            return !child.HasExited;
        }
        catch (System.ComponentModel.Win32Exception e) { Error(e); }
        catch (InvalidOperationException e) { Error(e); }
        catch (UnauthorizedAccessException e) { Error(e); }
        return null;
    }

    void Cleanup()
    {
        stage = "Cleanup";
        for (int i = 0; ; i++)
        {
            try { Directory.Delete(folder, true); return; }
            catch (Exception e)
            {
                Error(e);
                if (i == 5 || !(e is IOException || e is UnauthorizedAccessException)) throw;
                Thread.Sleep(300);
            }
        }
    }

    static bool Until(Func<bool> done, int ms)
    {
        var timer = Stopwatch.StartNew();
        while (!done())
        {
            if (timer.ElapsedMilliseconds >= ms) return false;
            Thread.Sleep(20);
        }
        return true;
    }

    void Run(string test)
    {
        var mode = new[] { "Race", "Release", "Shutdown" }.Contains(test) ? "DelayedSuccess" : test;
        folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", name);
        key = UninstallRegistryRoots.Path(RegistryView.Registry64) + "\\" + name;
        exe = Path.Combine(folder, "Fixture.exe");
        Require(!Present() && !Directory.Exists(folder), "collision");
        active = id;
        try
        {
            stage = "Install";
            Directory.CreateDirectory(folder);
            string own = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
            File.Copy(Path.Combine(own, "Dummy.exe"), exe);
            using (var k = Registry.CurrentUser.CreateSubKey(key))
            {
                k.SetValue("DisplayName", "NSM Fixture");
                k.SetValue("Publisher", test == "GateRefusesOther" ? "Other Co" : "NSM Test");
                k.SetValue("InstallLocation", folder);
                k.SetValue("UninstallString", "\"" + exe + "\" " + mode);
            }
            stage = "Inventory";
            var registry = new WindowsApplicationRegistry();
            var inventory = ApplicationInventoryResult.Read(registry, own);
            var item = inventory.Entries.Single(x => x.Application.Identity.SubKey == name);
            var app = item.Application;
            var files = new CommandFiles();
            var plan = UninstallCommandPolicy.Build(item, inventory, files);
            Require(plan.Kind == PlanKind.Exe && plan.Executable == exe && plan.Arguments == mode, "policy " + plan.Reason);
            var clock = new StopwatchClock();
            var monitor = new UninstallMonitor(clock, new RegistryTargetedReader(UninstallRegistryRoots.Path), this);
            var wrap = typeof(WindowsUninstallProcessRunner).GetField("wrap", BindingFlags.Instance | BindingFlags.NonPublic);
            var runner = new WindowsUninstallProcessRunner(Start,
                (Func<IDisposable, IStartedUninstaller>)wrap.GetValue(new WindowsUninstallProcessRunner()));
            var coordinator = new UninstallExecutionCoordinator(registry, own, files,
                new WindowsExecutableIdentityReader(), this, clock, runner, monitor);
            stage = "Confirm";
            var token = coordinator.Confirm(app, plan);
            ExecutionResult result;
            stage = "Execute";
            watch.Start();
            if (test == "Race")
            {
                var second = UninstallOperationId.Create();
                var other = coordinator.Confirm(app, plan);
                ExecutionResult next = null;
                using (var barrier = new Barrier(2))
                {
                    var thread = new Thread(() => {
                        barrier.SignalAndWait();
                        next = coordinator.Execute(second, app, plan, other, stop.Token);
                    });
                    thread.Start();
                    barrier.SignalAndWait();
                    result = coordinator.Execute(id, app, plan, token, stop.Token);
                    thread.Join();
                }
                if (next.Reason == ExecutionReason.LaunchAccepted)
                {
                    active = second;
                    var loser = result;
                    result = next;
                    next = loser;
                }
                Require(next.Reason == ExecutionReason.AnotherOperationActive, "race loser " + next.Reason);
            }
            else result = coordinator.Execute(id, app, plan, token, stop.Token);
            Console.WriteLine("Execute={0} native={1} calls={2}", result.Reason, result.NativeErrorCode, calls);
            if (test == "GateRefusesOther")
            {
                using (var k = Registry.CurrentUser.OpenSubKey(key))
                    Require(result.Reason == ExecutionReason.NotInTestList && calls == 0 && Starts() == 0 &&
                        k != null && Equals(k.GetValue("Publisher"), "Other Co") &&
                        Equals(k.GetValue("UninstallString"), app.UninstallString), "gate");
                Console.WriteLine("key=True starts=0");
                return;
            }
            stage = "Launch";
            Require(result.Reason == ExecutionReason.LaunchAccepted && calls == 1, "start");
            Require(Until(() => Starts() > 0, 3000), "dummy not running");
            Func<OperationStatus> status = () => Gate.Status(active);
            if (test == "FailedUninstall")
            {
                stage = "FailedUninstall";
                Thread.Sleep(10000);
                var failed = status();
                bool released = Gate.ReleaseByUser(active);
                Console.WriteLine("10s={0} exit={1} msi={2} released={3} key={4}", failed.State,
                    failed.ExitCode, failed.MsiInterpretation, released, Present());
                Require(failed.State == UninstallOutcome.Reconciling && failed.ExitCode == 5 &&
                    failed.MsiInterpretation == MsiExitInterpretation.Unknown && released && Present(), "failed");
                return;
            }
            stage = "Detach";
            if (test == "Release" || test == "Shutdown" || test == "UserCancel")
            {
                if (test == "UserCancel")
                {
                    Thread.Sleep(8000);
                    Console.WriteLine("8s={0}", status().State);
                    Require(status().State == UninstallOutcome.Reconciling && Present(), "premature");
                }
                if (test == "Shutdown") stop.Cancel();
                else Require(Gate.ReleaseByUser(active), "release");
                Until(() => disposed && !owner.IsCurrent, 1800);
                var state = status();
                Console.WriteLine("state={0} free={1} disposed={2} alive={3} key={4} scan={5}",
                    state.State, !owner.IsCurrent, disposed, !observer.HasExited, Present(), state.CanScanLeftovers);
                if (test == "Shutdown")
                {
                    var retry = coordinator.Execute(UninstallOperationId.Create(), app, plan, coordinator.Confirm(app, plan));
                    Console.WriteLine("retry=" + retry.Reason);
                    Require(state.State == UninstallOutcome.WaitingCancelled && owner.IsCurrent && disposed &&
                        !observer.HasExited && !state.CanScanLeftovers && calls == 1 &&
                        retry.Reason == ExecutionReason.AnotherOperationActive, "shutdown");
                    return;
                }
                Require(disposed && !owner.IsCurrent && !state.CanScanLeftovers &&
                    (test == "UserCancel" ? Present() : !observer.HasExited) &&
                    state.State == UninstallOutcome.ReleasedByUser, "detach");
                return;
            }
            stage = "Monitor";
            if (test == "ChildContinues")
                Require(Until(() => Starts() == 2 && Directory.GetFiles(folder, "started-*").All(p => new FileInfo(p).Length > 0), 4000) &&
                    ChildAlive() == true, "child handle");
            Until(() => status().State == UninstallOutcome.Confirmed && !owner.IsCurrent, 14000);
            var final = status();
            bool? live = test == "ChildContinues" ? ChildAlive() : false;
            Console.WriteLine("state={0} ms={1} exit={2} reboot={3} free={4} key={5} starts={6} file={7}",
                final.State, watch.ElapsedMilliseconds, final.ExitCode, final.RebootRequired, !owner.IsCurrent,
                Present(), Starts(), File.Exists(exe));
            if (test == "ChildContinues")
            {
                Console.WriteLine("childAlive={0} scanPermission={1}", live, final.CanScanLeftovers);
                if (live == true) Console.WriteLine("KNOWN LIMITATION: Confirmed while child alive");
                // Confirmed is insufficient for this fixture until the child completes.
                stage = "WaitChild";
                Require(child.WaitForExit(15000) && !Present() && final.CanScanLeftovers, "scan barrier");
                Console.WriteLine("childExited=True key=False scan=True");
                Require(Starts() == 2, "missing child");
            }
            stage = "Completion";
            if (test == "SelfDeleteCmd")
            {
                stage = "SelfDeleteCmd";
                bool early = final.State == UninstallOutcome.Confirmed && File.Exists(exe);
                Require(Until(() => !File.Exists(exe), Math.Max(0, 15000 - (int)watch.ElapsedMilliseconds)), "file retained");
                Console.WriteLine("confirmedBeforeDelete={0} file=False ms={1}", early, watch.ElapsedMilliseconds);
            }
            if (test == "ImmediateSuccess") Require(watch.ElapsedMilliseconds <= 10000, "late");
            if (test == "Race") Require(Starts() == 1, "multiple processes");
            int expected = test == "ExitCode 5" ? 5 : test == "Exit3010" ? 3010 : 0;
            Require(final.State == UninstallOutcome.Confirmed && !Present() && !owner.IsCurrent &&
                final.ExitCode == expected && !final.RebootRequired && disposed, "completion");
        }
        catch (Exception e) { Error(e); throw; }
        finally
        {
            stage = "Cleanup";
            Gate.ReleaseByUser(active);
            if (observer != null)
            {
                observer.WaitForExit(12000);
                observer.Dispose();
            }
            if (child != null) { child.WaitForExit(15000); child.Dispose(); }
            stop.Dispose();
            Gate.ResetForTests();
            Registry.CurrentUser.DeleteSubKey(key, false);
            if (Directory.Exists(folder)) Cleanup();
        }
    }

    static int Main()
    {
        if (Environment.GetEnvironmentVariable("NSM_REAL_UNINSTALL") != "1" ||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
        {
            Console.WriteLine("N/A");
            return 0;
        }
        int failures = 0;
        foreach (var mode in new[] { "ImmediateSuccess", "DelayedSuccess", "UserCancel", "ChildContinues",
            "SelfDelete", "SelfDeleteCmd", "GateRefusesOther", "FailedUninstall", "ExitCode 5", "Exit3010", "Race", "Release", "Shutdown" })
        {
            Console.WriteLine("CASE " + mode);
            var probe = new RealProbe();
            try { probe.Run(mode); Console.WriteLine("PASS " + mode); }
            catch (Exception e)
            {
                probe.Error(e);
                Console.WriteLine("FAIL {0} {1} {2}", mode, e.GetType().Name,
                    e.GetType() == typeof(Exception) ? e.Message : e.HResult.ToString());
                failures++;
            }
        }
        return failures;
    }
}
