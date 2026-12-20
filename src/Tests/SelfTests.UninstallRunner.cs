using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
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

            public int ExitCode { get { return 0; } }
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
                return coordinator.Execute(UninstallOperationId.Create(), Case.App, Case.Plan, token, Cancel.Token);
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
                    bool free = UninstallOperationGate.TryEnter(Guid.NewGuid(), CancellationToken.None) != null;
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
                    UninstallOperationGate.ResetForTests(); // Only simulated operations exist in this isolated test.
                    s.Cancel.Dispose();
                }
            }
            int releases = 0;
            var lease = new ExecutableLease("test.exe", new ExecutableIdentity(1,2,3,4,5), () => releases++);
            lease.Dispose();
            lease.Dispose();
            check("release once", releases == 1);
            var clock = new StopwatchClock();
            var before = clock.Now;
            check("elapsed advances", SpinWait.SpinUntil(() => clock.Now > before, 1000));
            TestExecutionState(results);
            TestLeaseFileSystem(results);
            TestLeaseBoundaries(results);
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

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", EntryPoint = "CreateFileW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern SafeFileHandle OpenLeaseTestDir(string path, uint access, uint share, IntPtr sa, int mode, int flags, IntPtr template);

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", EntryPoint = "DeviceIoControl", SetLastError = true)]
        private static extern bool SetLeaseJunction(SafeFileHandle h, uint code, byte[] input, int length, IntPtr output, int size, out int bytes, IntPtr asyncData);

        private static bool LeaseBlocked(Action action)
        {
            try { action(); return false; }
            catch (IOException e) { return e.HResult == unchecked((int)0x80070020); }
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", EntryPoint = "GetShortPathNameW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
        private static extern uint LeaseShortPath(string path, System.Text.StringBuilder buffer, uint size);

        private static void TestLeaseShortName(string root, WindowsExecutableIdentityReader reader, List<string> results)
        {
            string folder = Path.Combine(root, "ShortNameLeaseFixture");
            Directory.CreateDirectory(folder);
            string file = Path.Combine(folder, "dummy.exe");
            File.WriteAllText(file, "test only");
            var buffer = new System.Text.StringBuilder(32768);
            uint length = LeaseShortPath(file, buffer, (uint)buffer.Capacity);
            const string label = " | lease fs | short name | ";
            if (length == 0 || length >= buffer.Capacity)
            {
                results.Add("FAIL" + label + "GetShortPathName Win32 " + Marshal.GetLastWin32Error());
                return;
            }
            string alias = buffer.ToString();
            if (String.Equals(alias, file, StringComparison.OrdinalIgnoreCase))
            {
                results.Add("SKIP" + label + "N/A: 8.3 dezactivat");
                return;
            }
            if (!File.Exists(alias)) { results.Add("FAIL" + label + "alias missing"); return; }
            using (var lease = reader.Acquire(alias))
            {
                if (lease == null) { results.Add("PASS" + label + "null"); return; }
                bool write = LeaseBlocked(() => { using (File.Open(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { } });
                bool rename = LeaseBlocked(() => File.Move(file, file + ".moved"));
                if (!rename) File.Move(file + ".moved", file);
                bool delete = LeaseBlocked(() => File.Delete(file));
                results.Add((write && rename && delete && File.Exists(file) ? "PASS" : "FAIL") +
                    label + "lease blocked write=" + write + " rename=" + rename + " delete=" + delete);
            }
        }

        private static void TestLeaseBoundaries(List<string> results)
        {
            var reader = new WindowsExecutableIdentityReader();
            Action<string, bool> check = (name, ok) => results.Add((ok ? "PASS" : "FAIL") + " | lease fs | " + name);
            string root = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
            string a = Path.Combine(root, "first"), b = Path.Combine(a, "second"), c = Path.Combine(b, "third.exe");
            string file = Path.Combine(c, "dummy.exe");
            Directory.CreateDirectory(root);
            try
            {
                TestLeaseShortName(root, reader, results);
                Directory.CreateDirectory(c);
                File.WriteAllText(file, "test only");
                foreach (string dir in new[] { a, b, c })
                {
                    string moved = dir + ".moved", name = Path.GetFileName(dir);
                    bool denied = false;
                    using (var lease = reader.Acquire(file))
                    {
                        if (lease != null)
                        {
                            try { Directory.Move(dir, moved); }
                            catch (Exception e)
                            {
                                denied = (e is IOException || e is UnauthorizedAccessException) &&
                                    (e.HResult == unchecked((int)0x80070020) || e.HResult == unchecked((int)0x80070005));
                            }
                        }
                        denied = denied && Directory.Exists(dir) && File.Exists(file) &&
                            !Directory.Exists(moved) && !File.Exists(moved);
                    }
                    bool restored = Directory.Exists(dir) && !Directory.Exists(moved);
                    if (restored) Directory.Move(dir, moved);
                    check(name + " blocked", denied && restored && Directory.Exists(moved) && !Directory.Exists(dir));
                    check(name + " after dispose", restored && Directory.Exists(moved));
                    Directory.Move(moved, dir);
                }
                using (File.Open(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                using (var lease = reader.Acquire(file)) check("writer active", lease == null);
                using (var lease = reader.Acquire(file)) check("writer closed", lease != null);
                using (var lease = reader.Acquire(c)) check("directory", lease == null);
                using (var lease = reader.Acquire(file + ".missing.exe")) check("missing", lease == null);

                var forms = new Dictionary<string, string> {
                    { "forward slash", file.Replace('\\', '/') }, { "double separator", c + @"\\dummy.exe" },
                    { "trailing separator", file + "\\" }, { "parent segment", c + @"\..\third.exe\dummy.exe" },
                    { "case", Path.Combine(c, "DUMMY.EXE") }, { "extended", @"\\?\" + file },
                    { "UNC syntax", @"\\localhost\" + file[0] + "$" + file.Substring(2) }
                };
                foreach (var form in forms)
                {
                    using (var lease = reader.Acquire(form.Value))
                    {
                        if (lease == null) { check(form.Key + " null", true); continue; }
                        // Probe the canonical path, never the alias, to avoid false passes on malformed paths.
                        bool write = LeaseBlocked(() => { using (File.Open(file, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { } });
                        bool rename = LeaseBlocked(() => File.Move(file, file + ".moved"));
                        if (!rename) File.Move(file + ".moved", file);
                        bool delete = LeaseBlocked(() => File.Delete(file));
                        check(form.Key + " lease blocked write=" + write + " rename=" + rename + " delete=" + delete,
                            write && rename && delete && File.Exists(file));
                    }
                    if (!File.Exists(file)) File.WriteAllText(file, "test only");
                }

                string link = Path.Combine(root, "link");
                Directory.CreateDirectory(link);
                try
                {
                    // IO_REPARSE_TAG_MOUNT_POINT with a local substitute name and empty print name.
                    byte[] target = System.Text.Encoding.Unicode.GetBytes(@"\??\" + c);
                    byte[] data = new byte[20 + target.Length];
                    using (var w = new BinaryWriter(new MemoryStream(data)))
                    {
                        w.Write(0xA0000003u); w.Write((ushort)(data.Length - 8)); w.Write((ushort)0);
                        w.Write((ushort)0); w.Write((ushort)target.Length);
                        w.Write((ushort)(target.Length + 2)); w.Write((ushort)0); w.Write(target);
                    }
                    int bytes;
                    using (var h = OpenLeaseTestDir(link, 0x40000000, 7, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero))
                        if (h.IsInvalid || !SetLeaseJunction(h, 0x900A4, data, data.Length, IntPtr.Zero, 0, out bytes, IntPtr.Zero))
                        {
                            int error = Marshal.GetLastWin32Error();
                            bool unavailable = error == 5 || error == 1314 || error == 1 || error == 50;
                            results.Add((unavailable ? "SKIP" : "FAIL") + " | lease fs | junction Win32 " + error);
                            return;
                        }
                    string alias = Path.Combine(link, "dummy.exe");
                    using (var lease = reader.Acquire(alias))
                        check("junction rejected", File.Exists(alias) && lease == null);
                }
                finally { Directory.Delete(link); }
            }
            finally { Directory.Delete(root, true); }
            check("junction cleanup", !Directory.Exists(root));
        }
    }
}
