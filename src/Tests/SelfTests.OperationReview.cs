using System;
using System.Collections.Generic;
using System.Threading;
using Microsoft.Win32;
using Gate = NetworkMonitorApp.UninstallOperationGate;
using State = NetworkMonitorApp.UninstallOutcome;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class ReviewCase : ITargetedApplicationReader, IMsiProductQuery, IDisposable
        {
            internal readonly Gate Op;
            internal readonly Gate.Review Service;
            internal readonly FakeUninstallProcessRunner Clock = new FakeUninstallProcessRunner();
            internal readonly CancellationTokenSource Closing = new CancellationTokenSource();
            internal readonly ManualResetEventSlim Inside = new ManualResetEventSlim();
            internal readonly ManualResetEventSlim Resume = new ManualResetEventSlim(true);
            internal readonly ApplicationIdentity Target;
            internal TargetedResult Second = TargetedResult.Absent;
            internal MsiProductState Product = MsiProductState.Absent;
            internal int Reads, Queries, Waits;
            internal bool Valid = true;
            internal Thread Worker;
            internal Guid Id { get { return Op.Id; } }
            internal OperationStatus Last { get { return Gate.Status(Id); } }

            internal ReviewCase(bool ack = false, bool exited = false, bool msi = false, bool active = false)
            {
                Target = new ApplicationIdentity(RegistryHive.CurrentUser, RegistryView.Registry32,
                    "test", msi ? Guid.NewGuid() : (Guid?)null);
                Op = Gate.TryEnter(Guid.NewGuid(), CancellationToken.None);
                Op.Started();
                Op.HandOff(msi ? PlanKind.Msi : PlanKind.Exe, Target);
                Service = new Gate.Review(Op, this, this, Clock, Closing.Token, Delay);
                if (active)
                {
                    Publish(State.Running, ProcessState.Running);
                    Publish(State.TimedOut, ProcessState.Running);
                    return;
                }
                if (ack) Publish(State.ProductAbsentProcessUnknown, ProcessState.UnknownNoHandle);
                else Publish(State.Unconfirmed, exited ? ProcessState.Exited : ProcessState.UnknownNoHandle);
                Op.Complete(Id, false);
            }

            internal bool Publish(State state, ProcessState process)
            {
                return Op.TryPublish(Id, Op.Generation, new OperationStatus(Op, Last.Sequence + 1,
                    state, process, TargetedResult.Absent, Product, code: 3010, reason: "test"));
            }

            public TargetedResult Read(ApplicationIdentity target)
            {
                Worker = Thread.CurrentThread;
                Valid &= Worker.IsBackground && target == Target && !Gate.InStatusLock;
                Inside.Set();
                Valid &= Resume.Wait(4000);
                return ++Reads == 1 ? TargetedResult.Absent : Second;
            }

            public MsiProductState Query(ApplicationIdentity target)
            {
                Valid &= target == Target;
                return ++Queries == 1 ? MsiProductState.Absent : Product;
            }

            private void Delay(CancellationToken token, int ms)
            {
                Valid &= Reads == 1 && ms == (Waits == 0 ? 2000 : 1);
                Clock.Now += TimeSpan.FromMilliseconds(++Waits == 1 ? 1999 : 1);
                if (Waits > 2) throw new InvalidOperationException();
            }

            internal bool Start(bool ack)
            {
                return ack ? Service.AcknowledgeCompletion(Id) : Service.RecheckNow(Id);
            }

            internal bool Joined()
            {
                return Inside.Wait(2000) && Worker.Join(3000) && Valid && Clock.Calls == 0;
            }

            public void Dispose()
            {
                Resume.Set();
                Closing.Cancel();
                if (Worker != null) Worker.Join(5000);
                Gate.ResetForTests();
                Closing.Dispose();
            }
        }

        private static void TestReview(Action<string, bool> check)
        {
            using (var c = new ReviewCase(active: true))
            {
                ReviewRefusal why;
                check("active timeout", !c.Service.RecheckNow(c.Id, out why) && why == ReviewRefusal.MonitorActive);
                check("timeout to unknown", c.Publish(State.ProductAbsentProcessUnknown, ProcessState.UnknownNoHandle));
            }
            using (var c = new ReviewCase(active: true))
            {
                c.Publish(State.Unconfirmed, ProcessState.Exited);
                ReviewRefusal why;
                check("active unconfirmed", !c.Service.RecheckNow(c.Id, out why) && why == ReviewRefusal.MonitorActive);
                check("active flag", !c.Last.CanRecheck);
                c.Op.Complete(c.Id, false);
                check("ready flag", c.Last.CanRecheck);
                check("ended timeout disposed CTS", c.Op.DisposeCount == 1 && c.Start(false) && c.Joined() &&
                    c.Last.State == State.Confirmed && c.Last.CanScanLeftovers && !c.Op.IsCurrent);
            }
            using (var c = new ReviewCase())
            {
                check("wrong ack", !c.Start(true) && c.Reads == 0);
                check("no handle ceiling", c.Start(false) && c.Joined() && c.Reads == 2 &&
                    c.Last.State == State.ProductAbsentProcessUnknown && !c.Last.CanScanLeftovers);
            }
            using (var c = new ReviewCase(msi: true, active: true))
            {
                c.Product = MsiProductState.Unknown;
                check("timeout lacks MSI proof", !c.Publish(State.ProductAbsentProcessUnknown, ProcessState.UnknownNoHandle));
                c.Product = MsiProductState.Absent;
                check("ack active flag", c.Publish(State.ProductAbsentProcessUnknown, ProcessState.UnknownNoHandle) &&
                    !c.Last.CanAcknowledge && !c.Start(true));
            }
            using (var c = new ReviewCase())
            {
                var old = c.Op;
                Gate.ReleaseByUser(c.Id);
                var fresh = Gate.TryEnter(c.Id, CancellationToken.None);
                check("stale generation", fresh.Generation != old.Generation && !c.Start(false) && fresh.IsCurrent);
            }
            using (var c = new ReviewCase(active: true))
            {
                c.Publish(State.Unconfirmed, ProcessState.Running);
                c.Op.Complete(c.Id, false);
                check("running without exit", c.Start(false) && c.Joined() &&
                    c.Last.ProcessState == ProcessState.UnknownNoHandle && c.Last.State == State.ProductAbsentProcessUnknown);
            }
            using (var c = new ReviewCase(active: true))
            {
                var last = new OperationStatus(c.Op, Int64.MaxValue, State.ProductAbsentProcessUnknown,
                    ProcessState.UnknownNoHandle, TargetedResult.Absent);
                bool staged = c.Op.TryPublish(c.Id, c.Op.Generation, last) && c.Op.Complete(c.Id, false);
                check("rejected acknowledging", staged && !c.Start(true) && c.Last == last &&
                    c.Last.CanAcknowledge && c.Reads == 0 && Gate.ReleaseByUser(c.Id));
            }
            foreach (bool ack in new[] { false, true })
            {
                string name = ack ? "ack " : "recheck ";
                using (var c = new ReviewCase(ack, !ack, true))
                {
                    var terminal = new ManualResetEventSlim();
                    Gate.StateChanged += item => { if (item.OperationId == c.Id && item.Terminal) terminal.Set(); };
                    bool ok = c.Start(ack) && c.Joined();
                    check(name + "1999 then 2000", ok && c.Waits == 2 && c.Reads == 2 && c.Queries == 2 &&
                        c.Last.At.TotalMilliseconds == 2000 && c.Last.ValidObservations == 2);
                    check(name + "terminal event no launch", ok && terminal.Wait(2000) && c.Last.RebootRequired &&
                        c.Last.State == (ack ? State.AcknowledgedCompletion : State.Confirmed) &&
                        !c.Op.IsCurrent && c.Last.CanScanLeftovers && c.Clock.Calls == 0);
                    var last = c.Last;
                    check(name + "stale scan", Gate.TryEnter(Guid.NewGuid(), CancellationToken.None) != null &&
                        !last.CanScanLeftovers && !c.Start(ack));
                }
                foreach (string failure in new[] { "Present", "OtherViewPresent", "Unknown", "AccessDenied" })
                using (var c = new ReviewCase(ack, !ack, true))
                {
                    if (failure.EndsWith("Present", StringComparison.Ordinal))
                        c.Second = (TargetedResult)Enum.Parse(typeof(TargetedResult), failure);
                    else c.Product = (MsiProductState)Enum.Parse(typeof(MsiProductState), failure);
                    check(name + failure, c.Start(ack) && c.Joined() && c.Last.State == State.Unconfirmed &&
                        c.Last.ValidObservations == 0 && !c.Last.CanScanLeftovers && c.Op.IsCurrent);
                }
                using (var c = new ReviewCase(ack, !ack))
                using (var barrier = new Barrier(8))
                {
                    c.Resume.Reset();
                    int wins = 0;
                    var threads = Array.ConvertAll(new int[8], _ => new Thread(() =>
                    {
                        barrier.SignalAndWait();
                        if (c.Start(ack)) Interlocked.Increment(ref wins);
                    }));
                    foreach (var t in threads) t.Start();
                    foreach (var t in threads) t.Join();
                    check(name + "single request", wins == 1 && c.Inside.Wait(2000) &&
                        (!ack || c.Last.State == State.Acknowledging && c.Last.ValidObservations == 0));
                    check(name + "busy flag", wins == 1 && !c.Last.CanRecheck && !c.Last.CanAcknowledge);
                    bool released = Gate.ReleaseByUser(c.Id);
                    var next = Gate.TryEnter(Guid.NewGuid(), CancellationToken.None);
                    c.Resume.Set();
                    check(name + "release old generation", wins == 1 && released && c.Joined() && c.Reads == 1 &&
                        next != null && next.IsCurrent && !c.Last.CanScanLeftovers && c.Last.State == State.ReleasedByUser);
                }
                using (var c = new ReviewCase(ack, !ack))
                {
                    c.Resume.Reset();
                    bool ok = c.Start(ack) && c.Inside.Wait(2000);
                    c.Closing.Cancel();
                    c.Resume.Set();
                    check(name + "shutdown", ok && c.Joined() && c.Reads == 1 && c.Op.IsCurrent &&
                        !c.Last.CanScanLeftovers && c.Last.State == State.Unconfirmed && !c.Start(ack));
                }
            }
        }
    }
}
