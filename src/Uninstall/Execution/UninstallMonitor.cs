using System;
using System.Threading;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static class UninstallRegistryRoots
    {
        internal static string Path(RegistryView view)
        {
            return @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
        }
    }

    internal enum UninstallOutcome
    {
        Confirmed, Unconfirmed, TimedOut, ProductAbsentProcessRunning,
        ProductAbsentProcessUnknown, WaitingCancelled, ReleasedByUser
    }

    internal sealed class MonitorResult
    {
        internal readonly Guid Id;
        internal readonly UninstallOutcome Outcome;
        internal readonly string Reason;
        internal readonly int? ExitCode;
        internal readonly bool Reboot;

        internal MonitorResult(Guid id, UninstallOutcome outcome, string reason, int? code, bool reboot)
        {
            Id = id;
            Outcome = outcome;
            Reason = reason;
            ExitCode = code;
            Reboot = reboot;
        }
    }

    internal interface IMonitorLog { void Failed(Guid id); }

    internal sealed class UninstallMonitor : IUninstallMonitor
    {
        private readonly IClock clock;
        private readonly ITargetedApplicationReader registry;
        private readonly IMsiProductQuery msi;
        private readonly Action<MonitorResult> sink;
        private readonly Func<ThreadStart, Thread> factory;
        private readonly IMonitorLog log;
        private readonly Action<CancellationToken, int> delay;

        internal UninstallMonitor(IClock clock, ITargetedApplicationReader registry, IMsiProductQuery msi,
            Action<MonitorResult> sink, Func<ThreadStart, Thread> factory = null, IMonitorLog log = null,
            Action<CancellationToken, int> delay = null)
        {
            this.clock = clock;
            this.registry = registry;
            this.msi = msi;
            this.sink = sink;
            this.factory = factory ?? (action => new Thread(action));
            this.log = log;
            this.delay = delay ?? ((token, ms) => Thread.Sleep(ms));
        }

        public bool TryAccept(UninstallHandoff h)
        {
            try
            {
                var thread = factory(() => Run(h));
                thread.IsBackground = true;
                thread.Start();
                return true;
            }
            catch (Exception e)
            {
                if (Fatal(e)) throw;
                return false;
            }
        }

        private static bool Fatal(Exception e)
        {
            return e is OutOfMemoryException || e is StackOverflowException ||
                e is AccessViolationException || e is ThreadAbortException;
        }

        private void Run(UninstallHandoff h)
        {
            bool confirmed = false;
            try
            {
                var child = h.Child;
                MonitorResult result;
                try { result = Observe(h, ref child); }
                finally { if (child != null) child.Dispose(); }
                if (h.Operation.Token.IsCancellationRequested || !h.Operation.IsCurrent) result = Cancelled(h);
                sink(result);
                confirmed = result.Outcome == UninstallOutcome.Confirmed;
            }
            catch (Exception e)
            {
                if (Fatal(e)) throw;
                try { sink(new MonitorResult(h.OperationId, UninstallOutcome.Unconfirmed, "MonitorError", null, false)); }
                catch (Exception failure) { if (Fatal(failure)) throw; }
                try { if (log != null) log.Failed(h.OperationId); }
                catch (Exception failure) { if (Fatal(failure)) throw; }
            }
            finally { h.Operation.Complete(h.OperationId, confirmed); }
        }

        private static MonitorResult Cancelled(UninstallHandoff h)
        {
            var outcome = h.Operation.IsCurrent ? UninstallOutcome.WaitingCancelled : UninstallOutcome.ReleasedByUser;
            return new MonitorResult(h.OperationId, outcome, null, null, false);
        }

        private MonitorResult Observe(UninstallHandoff h, ref IStartedUninstaller child)
        {
            var token = h.Operation.Token;
            var deadline = h.ReturnedAt + TimeSpan.FromMinutes(15);
            var next = h.ReturnedAt;
            bool installer = h.Kind == PlanKind.Msi;
            var confirmer = new AbsenceConfirmer(installer);
            var process = child == null ? ProcessState.UnknownNoHandle : ProcessState.Running;
            int? code = null;
            bool passive = false, reported = false;
            var reason = "NotConfirmed";
            while (!token.IsCancellationRequested)
            {
                if (child != null && child.WaitForExit(500))
                {
                    if (token.IsCancellationRequested) break;
                    process = ProcessState.Exited;
                    next = clock.Now;
                    var grace = next + TimeSpan.FromSeconds(30);
                    if (deadline < grace) deadline = grace;
                    var exited = child;
                    child = null;
                    using (exited)
                    {
                        try { code = exited.ExitCode; }
                        catch (Exception e) { if (Fatal(e)) throw; }
                    }
                }
                if (token.IsCancellationRequested || !h.Operation.IsCurrent) break;
                var now = clock.Now;
                if (process == ProcessState.Running && now >= deadline && !passive)
                {
                    passive = true;
                    sink(new MonitorResult(h.OperationId, UninstallOutcome.TimedOut, null, null, false));
                }
                if (token.IsCancellationRequested) break;
                if (now >= next)
                {
                    var key = registry.Read(h.Target);
                    MsiProductState? product = installer && h.ProductCode.HasValue ?
                        msi.Query(h.Target) : (MsiProductState?)null;
                    var observed = clock.Now;
                    if (token.IsCancellationRequested || !h.Operation.IsCurrent) break;
                    var state = confirmer.Observe(observed, process, key, product);
                    next = observed + TimeSpan.FromSeconds(2);
                    if (state == AbsenceState.Confirmed)
                    {
                        bool restart = installer && MsiExit.Interpret(h.Kind, code) == MsiExitInterpretation.RebootRequired;
                        return new MonitorResult(h.OperationId, UninstallOutcome.Confirmed, null, code, restart);
                    }
                    if (state == AbsenceState.ProductAbsentProcessUnknown)
                        return new MonitorResult(h.OperationId, UninstallOutcome.ProductAbsentProcessUnknown, null, null, false);
                    if (!passive && !reported && state == AbsenceState.ProductAbsentProcessRunning)
                    {
                        reported = true;
                        sink(new MonitorResult(h.OperationId, UninstallOutcome.ProductAbsentProcessRunning, null, null, false));
                    }
                    reason = confirmer.RegistryBlock.HasValue ? key.ToString() :
                        confirmer.MsiBlock.HasValue ? confirmer.MsiBlock.ToString() : state.ToString();
                }
                if (child == null)
                {
                    if (clock.Now >= deadline)
                        return new MonitorResult(h.OperationId, UninstallOutcome.Unconfirmed, reason, code, false);
                    delay(token, 500);
                }
            }
            return Cancelled(h);
        }
    }
}
