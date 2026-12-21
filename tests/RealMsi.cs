using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;
using NetworkMonitorApp;
using Gate = NetworkMonitorApp.UninstallOperationGate;

using Identity = NetworkMonitorApp.ApplicationIdentity;

class RealMsi : IMsiProductQuery
{
    readonly WindowsMsiProductQuery query = new WindowsMsiProductQuery();
    readonly RegistryTargetedReader keys = new RegistryTargetedReader(UninstallRegistryRoots.Path);
    readonly StopwatchClock clock = new StopwatchClock();
    readonly Guid id = UninstallOperationId.Create();
    Guid code;
    Process observer;
    int launches;
    TimeSpan? last;
    double gap;
    bool blocked;

    static void Check(bool success, string reason)
    {
        if (!success) throw new Exception(reason);
    }

    public MsiProductState Query(Identity target)
    {
        var state = query.Query(target);
        var now = clock.Now;
        if (state == MsiProductState.Absent)
        {
            if (last.HasValue) gap = (now - last.Value).TotalMilliseconds;
            last = now;
        }
        else last = null;
        Console.WriteLine("query={0} at={1:F1}", state, now.TotalMilliseconds);
        return state;
    }

    IDisposable Start(ProcessStartInfo info)
    {
        Check(info.FileName == Path.Combine(Environment.SystemDirectory, "msiexec.exe") &&
            info.Arguments == "/x" + code.ToString("B") && info.UseShellExecute, "command");
        // Request a handle only. Never write, truncate, move or delete the system file.
        try
        {
            using (File.Open(info.FileName, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                Console.WriteLine("lease write handle granted");
        }
        catch (Exception e)
        {
            Console.WriteLine("lease HRESULT={0:X8}", e.HResult);
            blocked = e.HResult == unchecked((int)0x80070020);
        }
        var process = Process.Start(info);
        if (process != null)
        {
            Interlocked.Increment(ref launches);
            observer = Process.GetProcessById(process.Id);
        }
        return process;
    }

    void MissingKey(Identity target, UninstallMonitor monitor)
    {
        string path = UninstallRegistryRoots.Path(target.View) + "\\" + target.SubKey;
        using (var root = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, target.View))
        {
            using (var key = root.OpenSubKey(path))
                Check((string)key.GetValue("Publisher") == "NSM Test" && key.SubKeyCount == 0, "ownership");
            root.DeleteSubKey(path);
        }
        var registry = keys.Read(target);
        var product = query.Query(target);
        Console.WriteLine("deleted key registry={0} MSI={1}", registry, product);
        Check(registry == TargetedResult.Absent && product == MsiProductState.Installed, "fixture state");
        // Exercise the real monitor with no process handle and a shortened remaining deadline.
        var gate = Gate.TryEnter(id, CancellationToken.None);
        gate.Starting();
        gate.Started();
        Check(gate.HandOff(PlanKind.Msi, target), "handoff");
        Check(monitor.TryAccept(new UninstallHandoff(id, PlanKind.Msi, null,
            clock.Now - TimeSpan.FromSeconds(897), gate, ExecutionReason.Unconfirmed, target)), "monitor");
        SpinWait.SpinUntil(() => Gate.Status(id).CanRecheck, 8000);
        var status = Gate.Status(id);
        Console.WriteLine("state={0} reason={1} occupied={2}", status.State, status.Reason, gate.IsCurrent);
        Check(status.State == UninstallOutcome.Unconfirmed && status.Reason == "Installed" &&
            gate.IsCurrent && !status.CanScanLeftovers, "false absence");
    }

    void Run(string mode)
    {
        var registry = new WindowsApplicationRegistry();
        var own = AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        var inventory = ApplicationInventoryResult.Read(registry, own);
        var entry = inventory.Entries.Single(x => x.Application.Identity.ProductCode == code);
        var app = entry.Application;
        var target = app.Identity;
        Check(target.Hive == RegistryHive.CurrentUser && app.Publisher == "NSM Test" &&
            app.DisplayName == "NSM Test " + code.ToString("N") && Guid.Parse(target.SubKey) == code, "identity");
        var monitor = new UninstallMonitor(clock, keys, this);
        if (mode == "MissingKey") { MissingKey(target, monitor); return; }
        var files = new CommandFiles();
        var plan = UninstallCommandPolicy.Build(entry, inventory, files);
        Console.WriteLine("plan={0} reason={1}", plan.Kind, plan.Reason);
        Check(plan.Kind == PlanKind.Msi && plan.ProductCode == code, "plan");
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var wrap = typeof(WindowsUninstallProcessRunner).GetField("wrap", flags);
        var runner = new WindowsUninstallProcessRunner(Start,
            (Func<IDisposable, IStartedUninstaller>)wrap.GetValue(new WindowsUninstallProcessRunner()));
        var coordinator = new UninstallExecutionCoordinator(registry, own, files,
            new WindowsExecutableIdentityReader(), this, clock, runner, monitor);
        typeof(UninstallExecutionCoordinator).GetField("testGate", flags).SetValue(coordinator,
            Activator.CreateInstance(typeof(UninstallTestGate), flags, null, new object[] { new[] { code } }, null));
        var token = coordinator.Confirm(app, plan);
        Check(token != null, "confirmation");
        if (mode == "Absent")
        {
            using (var p = Process.Start(plan.Executable, plan.Arguments + " /qn /norestart"))
                Check(p.WaitForExit(30000) && p.ExitCode == 0, "setup removal");
            Check(Query(target) == MsiProductState.Absent, "not absent");
        }
        ExecutionResult other = null;
        Thread worker = null;
        var barrier = new Barrier(2);
        if (mode == "Race")
        {
            var second = coordinator.Confirm(app, plan);
            worker = new Thread(() => {
                barrier.SignalAndWait();
                other = coordinator.Execute(UninstallOperationId.Create(), app, plan, second);
            });
            worker.Start();
            barrier.SignalAndWait();
        }
        var result = coordinator.Execute(id, app, plan, token);
        if (worker != null) worker.Join();
        Console.WriteLine("Execute={0} detail={1} native={2} launches={3}", result.Reason,
            result.Detail, result.NativeErrorCode, launches);
        if (mode == "Absent")
        {
            Check(result.Reason == ExecutionReason.RevalidationFailed && launches == 0, "absent launch");
            return;
        }
        if (other != null)
        {
            Console.WriteLine("second={0}", other.Reason);
            Check((other.Reason == ExecutionReason.AnotherOperationActive ||
                result.Reason == ExecutionReason.AnotherOperationActive) && launches == 1, "race");
            if (other.Reason == ExecutionReason.LaunchAccepted) result = other;
        }
        Check(result.Reason == ExecutionReason.LaunchAccepted && launches == 1, "launch");
        if (mode == "Race") return;
        if (mode == "Release")
        {
            if (observer.HasExited) { Console.WriteLine("N/A exited before release"); return; }
            bool released = Gate.ReleaseByUser(id);
            Console.WriteLine("released={0} alive={1}", released, !observer.HasExited);
            Check(released && !observer.HasExited, "release");
            return;
        }
        bool ended = observer.WaitForExit(15000);
        if (ended) SpinWait.SpinUntil(() => Gate.Status(id).State == UninstallOutcome.Confirmed, 10000);
        var snapshot = Gate.Status(id);
        var key = keys.Read(target);
        var msi = query.Query(target);
        var next = Gate.TryEnter(UninstallOperationId.Create(), CancellationToken.None);
        Console.WriteLine("state={0} exit={1} registry={2} MSI={3} gapMs={4:F1} free={5} alive={6}",
            snapshot.State, snapshot.ExitCode, key, msi, gap, next != null, !ended);
        if (!ended) throw new Exception(observer.MainWindowHandle != IntPtr.Zero ?
            "blocat de UI" : "timeout; possible UI without visible window");
        Check(snapshot.State == UninstallOutcome.Confirmed && snapshot.ExitCode == 0 &&
            key == TargetedResult.Absent && msi == MsiProductState.Absent && gap >= 2000 &&
            snapshot.ValidObservations >= 2 && next != null, "confirmation");
        Check(blocked, "lease not proven");
    }

    static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("NSM_REAL_UNINSTALL") != "1" ||
            Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" ||
            Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return 2;
        var probe = new RealMsi { code = Guid.Parse(args[1]) };
        try { probe.Run(args[0]); Console.WriteLine("PASS " + args[0]); return 0; }
        catch (Exception e) { Console.WriteLine("FAIL {0} {1}", e.GetType().Name, e.Message); return 1; }
        finally
        {
            var p = probe.observer;
            if (p != null)
            {
                if (!p.HasExited) p.CloseMainWindow();
                p.Dispose();
            }
        }
    }
}
