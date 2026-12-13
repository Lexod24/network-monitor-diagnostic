using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private const string ChildMarker = "NSM_MEMORY_TEST_CHILD";

        private sealed class ChildWindow : Form
        {
            protected override bool ShowWithoutActivation { get { return true; } }
        }

        // Only reached through --self-test in a fresh copy of the test process.
        private static int RunMemoryChild(string token)
        {
            Guid id;
            if (!Guid.TryParseExact(token, "N", out id)) return 2;
            using (var watchdog = new System.Threading.Timer(delegate { Environment.Exit(3); }, null, 30000, Timeout.Infinite))
            using (var ready = EventWaitHandle.OpenExisting(token + "-ready"))
            using (var stop = EventWaitHandle.OpenExisting(token + "-stop"))
            using (var window = new ChildWindow())
            using (var poll = new System.Windows.Forms.Timer { Interval = 30 })
            {
                bool refuse = Environment.GetEnvironmentVariable(ChildMarker) == "refuse";
                window.Text = token;
                window.ShowInTaskbar = true;
                window.StartPosition = FormStartPosition.Manual;
                window.Location = new Point(-20000, -20000);
                window.FormClosing += delegate(object sender, FormClosingEventArgs e)
                {
                    if (refuse && e.CloseReason != CloseReason.WindowsShutDown) e.Cancel = true;
                };
                poll.Tick += delegate
                {
                    if (!stop.WaitOne(0)) return;
                    refuse = false;
                    window.Close();
                };
                window.Shown += delegate { poll.Start(); ready.Set(); };
                Application.Run(window);
                return 0;
            }
        }

        // Retain the original process handle until teardown. Never enumerate desktop processes.
        private sealed class OwnedMemoryChild : IMemoryProcesses, IDisposable
        {
            private readonly Process child;
            private readonly EventWaitHandle stop;
            private readonly WindowsMemoryProcesses windows = new WindowsMemoryProcesses();
            private readonly string token = Guid.NewGuid().ToString("N");
            private readonly long started;
            public int CurrentId { get { return windows.CurrentId; } }
            internal bool Exited { get { return child.HasExited; } }

            internal OwnedMemoryChild(bool refuse)
            {
                var info = new ProcessStartInfo(Application.ExecutablePath, "--self-test")
                {
                    UseShellExecute = false, CreateNoWindow = true
                };
                info.EnvironmentVariables[ChildMarker] = refuse ? "refuse" : "accept";
                info.EnvironmentVariables[ChildMarker + "_ID"] = token;
                using (var ready = new EventWaitHandle(false, EventResetMode.ManualReset, token + "-ready"))
                {
                    stop = new EventWaitHandle(false, EventResetMode.ManualReset, token + "-stop");
                    try
                    {
                        child = Process.Start(info);
                        started = child.StartTime.ToUniversalTime().Ticks;
                        if (!ready.WaitOne(10000) || child.HasExited) throw new TimeoutException("Test window did not start");
                    }
                    catch { Dispose(); throw; }
                }
            }

            public IEnumerable<IMemoryProcess> All()
            {
                yield return Find(child.Id);
            }

            public IMemoryProcess Find(int id)
            {
                if (id != child.Id || child.HasExited) throw new ArgumentException("Test child unavailable");
                var process = windows.Find(id);
                try
                {
                    if (process.Id != child.Id || process.StartTime.ToUniversalTime().Ticks != started ||
                        child.HasExited || !process.HasWindow || child.MainWindowTitle != token)
                        throw new InvalidOperationException("Test child identity mismatch");
                    return process;
                }
                catch { process.Dispose(); throw; }
            }

            internal bool ExitVoluntarily()
            {
                stop.Set();
                return child.WaitForExit(5000);
            }

            public void Dispose()
            {
                try
                {
                    if (child != null && !child.HasExited && !ExitVoluntarily())
                    {
                        try { child.Kill(); }
                        catch (InvalidOperationException) { if (!child.HasExited) throw; }
                        if (!child.WaitForExit(5000)) throw new TimeoutException("Test child did not exit");
                    }
                }
                finally
                {
                    if (child != null) child.Dispose();
                    stop.Dispose();
                }
            }
        }

        private static void TestMemoryChildClose(List<string> results)
        {
            Action<bool, string> check = (ok, name) => results.Add((ok ? "PASS" : "FAIL") + " | RAM child | " + name);
            bool exited, ask;
            string failure;
            using (var owned = new OwnedMemoryChild(false))
            {
                var apps = new MemoryApplications(owned);
                var selected = apps.Largest(owned.CurrentId).Single();
                check(selected.CanClose && selected.HasUserWindow, "only suite window selected");
                apps.RequestClose(selected, false, out exited, out ask, out failure);
                check(exited && !ask && failure == null && owned.Exited, "CloseMainWindow completed");
            }
            using (var owned = new OwnedMemoryChild(true))
            {
                var apps = new MemoryApplications(owned);
                var selected = apps.Largest(owned.CurrentId).Single();
                apps.RequestClose(selected, false, out exited, out ask, out failure);
                bool pending = !exited && ask && failure == null && !owned.Exited;
                check(pending, "cancelled window close requires explicit confirmation after timeout");
                if (pending) apps.ForceClose(selected, false, out exited, out failure);
                check(pending && exited && failure == null && owned.Exited, "Kill confirmed on the same child");
            }
            using (var owned = new OwnedMemoryChild(false))
            {
                var apps = new MemoryApplications(owned);
                var selected = apps.Largest(owned.CurrentId).Single();
                check(owned.ExitVoluntarily(), "child exits between listing and request");
                apps.RequestClose(selected, false, out exited, out ask, out failure);
                check(!exited && !ask && failure != null, "normal close rejects vanished process");
                apps.ForceClose(selected, false, out exited, out failure);
                check(!exited && failure != null, "force close rejects vanished process");
            }

            // Keep a second handle to verify that an interrupted test also tears down its child.
            IMemoryProcess witness = null;
            try
            {
                using (var owned = new OwnedMemoryChild(true))
                {
                    var snapshot = new MemoryApplications(owned).Largest(owned.CurrentId).Single();
                    witness = owned.Find(snapshot.ProcessId);
                    throw new OperationCanceledException();
                }
            }
            catch (OperationCanceledException)
            {
                check(witness != null && witness.HasExited, "child reaped on exceptional exit");
            }
            finally { if (witness != null) witness.Dispose(); }
        }
    }
}
