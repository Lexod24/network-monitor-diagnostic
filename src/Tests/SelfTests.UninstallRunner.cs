using System.IO;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Threading;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class RunnerScenario : IStartedUninstaller
        {
            internal readonly ExecutionCase Case = new ExecutionCase();
            internal readonly CancellationTokenSource Cancel = new CancellationTokenSource();
            internal string Mode;
            internal int Calls;
            internal bool Locked, Released, Disposed, Configured;
            internal int Waited;

            internal IStartedUninstaller Start(ProcessStartInfo info)
            {
                Calls++;
                Locked = Case.Source.LeaseOpen;
                Configured = info.UseShellExecute && !info.ErrorDialog && String.IsNullOrEmpty(info.Verb) &&
                    info.FileName == Case.Plan.Executable && info.Arguments == Case.Plan.Arguments &&
                    info.WorkingDirectory == RecheckFake.Location;
                if (Mode == "UAC") throw new Win32Exception(1223);
                if (Mode == "start error") throw new Win32Exception(5);
                if (Mode == "no handle") return null;
                if (Mode == "unexpected") throw new NullReferenceException();
                return this;
            }

            public bool WaitForExit(int milliseconds)
            {
                Released = !Case.Source.LeaseOpen;
                Waited += milliseconds;
                if (Mode == "wait error") throw new InvalidOperationException();
                if (Mode == "cancel") Cancel.Cancel();
                return Mode == "exit";
            }

            public void Dispose() { Disposed = true; }

            internal ExecutionResult Execute()
            {
                var f = Case.Source;
                var coordinator = new UninstallExecutionCoordinator(f, RecheckFake.Own, f, f, f,
                    Case.Runner, new WindowsUninstallProcessRunner(Start));
                var token = coordinator.Confirm(Case.App, Case.Plan);
                return coordinator.Execute(Case.App, Case.Plan, token, Cancel.Token);
            }
        }

        private static void TestUninstallRunner(List<string> results)
        {
            Action<string,bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | runner | " + name);
            foreach (string mode in new[] { "exit", "UAC", "start error", "no handle", "wait error",
                "timeout", "cancel", "blocked", "changed", "unexpected" })
            {
                var s = new RunnerScenario { Mode = mode };
                s.Case.Source.LeaseMode = mode;
                try
                {
                    ExecutionResult result = null;
                    bool propagated = false;
                    try { result = s.Execute(); }
                    catch (NullReferenceException) { propagated = true; }
                    bool rejected = mode == "blocked" || mode == "changed";
                    bool free = UninstallOperationGate.TryEnter();
                    check(mode + " gate", free == (rejected || mode == "UAC"));
                    check(mode + " starts", s.Calls == (rejected ? 0 : 1) && !s.Case.Source.LeaseOpen);
                    if (mode == "unexpected") check("unexpected propagated", propagated);
                    else if (rejected)
                        check(mode + " refusal", result != null && result.Reason == ExecutionReason.RevalidationFailed &&
                            result.Detail == (mode == "blocked" ? RevalidationReason.UnsafeFile : RevalidationReason.FileChanged));
                    else
                    {
                        ExecutionReason expected = mode == "exit" ? ExecutionReason.None :
                            mode == "timeout" ? ExecutionReason.TimedOut :
                            mode == "UAC" ? ExecutionReason.UacCancelled :
                            mode == "no handle" ? ExecutionReason.Unconfirmed :
                            mode == "cancel" ? ExecutionReason.WaitingCancelled : ExecutionReason.RunnerFailed;
                        check(mode + " result", result != null && result.Reason == expected && s.Locked);
                    }
                    if (mode == "exit")
                    {
                        check("shell settings", s.Configured);
                        check("release before wait", s.Released && s.Disposed);
                    }
                    if (mode == "timeout") check("15 minute limit", s.Waited == 900000 && s.Disposed);
                    if (mode == "wait error" || mode == "cancel") check(mode + " disposed", s.Disposed);
                }
                finally
                {
                    UninstallOperationGate.Exit(); // Only simulated operations exist in this isolated test.
                    s.Cancel.Dispose();
                }
            }
            int releases = 0;
            var lease = new ExecutableLease(new ExecutableIdentity(1,2,3,4,5), () => releases++);
            lease.Dispose();
            lease.Dispose();
            check("release once", releases == 1);
            var clock = new StopwatchClock();
            var before = clock.Now;
            check("elapsed advances", SpinWait.SpinUntil(() => clock.Now > before, 1000));
            TestLeaseFileSystem(results);
        }

        private static void TestLeaseFileSystem(List<string> results)
        {
            string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var reader = new WindowsExecutableIdentityReader();
                Action<string, bool, bool, Action<string>> verify = (name, held, expectIOException, operation) =>
                {
                    // Independent fixtures keep an unexpected delete or rename from masking later results.
                    string parent = Path.Combine(root, Guid.NewGuid().ToString("N"));
                    Directory.CreateDirectory(parent);
                    string path = Path.Combine(parent, "dummy.exe");
                    File.WriteAllText(path, "test data only");
                    string label = " | lease fs | " + name;
                    using (var lease = reader.Acquire(path))
                    {
                        if (lease == null)
                        {
                            results.Add("FAIL" + label + " | Acquire returned null");
                            return;
                        }
                        if (!held) lease.Dispose();
                        try
                        {
                            operation(path);
                            results.Add(expectIOException ? "FAIL" + label + " | operation succeeded" : "PASS" + label);
                        }
                        catch (IOException e)
                        {
                            bool blocked = !(e is FileNotFoundException || e is DirectoryNotFoundException);
                            results.Add(expectIOException && blocked ? "PASS" + label :
                                "FAIL" + label + " | " + e.GetType().Name + " " + e.HResult.ToString("X8"));
                        }
                        catch (UnauthorizedAccessException)
                        {
                            results.Add("FAIL" + label + " | UnauthorizedAccessException");
                        }
                    }
                };

                Action<string> rename = path => File.Move(path, path + ".renamed");
                Action<string> renameParent = path =>
                {
                    string parent = Path.GetDirectoryName(path);
                    Directory.Move(parent, parent + ".renamed");
                };
                verify("write blocked", true, true, path =>
                {
                    using (File.Open(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { }
                });
                verify("delete blocked", true, true, File.Delete);
                verify("rename blocked", true, true, rename);
                verify("parent rename blocked", true, true, renameParent);
                verify("read allowed", true, false, path =>
                {
                    using (var stream = File.OpenRead(path))
                        if (stream.ReadByte() != 't') throw new IOException("Unexpected test data");
                });
                verify("rename after dispose", false, false, rename);
                verify("parent rename after dispose", false, false, renameParent);
                verify("delete after dispose", false, false, path =>
                {
                    File.Delete(path);
                    if (File.Exists(path)) throw new IOException("Test file still exists");
                });
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }
    }
}
