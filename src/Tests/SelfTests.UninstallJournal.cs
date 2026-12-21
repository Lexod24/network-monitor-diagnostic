using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Gate = NetworkMonitorApp.UninstallOperationGate;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode,
            EntryPoint = "CreateHardLinkW", ExactSpelling = true)]
        private static extern bool JournalHardLink(string link, string target, IntPtr reserved);

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode,
            EntryPoint = "CreateSymbolicLinkW", ExactSpelling = true, SetLastError = true)]
        private static extern byte JournalSymlink(string link, string target, int flags);

        private static void TestJournal(List<string> results)
        {
            Action<string, bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | journal | " + name);
            var utc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var id = Guid.NewGuid();
            var root = Path.Combine(Path.GetTempPath(), "NSM-Journal-" + id.ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                var files = new JournalFiles(root);
                var wrote = new ManualResetEventSlim();
                const string secret = "PRIVATE-TEST-SID-COMMAND";
                var target = new ApplicationIdentity(Microsoft.Win32.RegistryHive.CurrentUser,
                    Microsoft.Win32.RegistryView.Registry32, secret, Guid.NewGuid());
                using (var journal = new UninstallJournal((line, time) =>
                {
                    files.Append(line, time);
                    if (System.Text.Encoding.UTF8.GetString(line).Contains("Unconfirmed")) wrote.Set();
                }, () => utc))
                {
                    var op = Gate.TryEnter(id, CancellationToken.None);
                    op.Started();
                    op.HandOff(PlanKind.Msi, target);
                    op.Failed(MonitorFailure.Wait, FailureStage.Waiting, new IOException(secret));
                    op.TryPublish(id, op.Generation, new OperationStatus(op, 5, UninstallOutcome.Unconfirmed,
                        reason: secret, code: 3010));
                    check("event delivered", wrote.Wait(2000));
                    check("ownership", op.IsCurrent);
                    Gate.ResetForTests();
                }
                var found = Directory.GetFiles(root);
                var data = found.Length == 1 ? File.ReadAllText(found[0]) : "";
                check("allowlist", data.Contains(id.ToString()) && data.Contains("RebootRequired") &&
                    data.Contains("Waiting") && data.Contains("LaunchAccepted") && !data.Contains(secret) &&
                    !data.Contains(target.ProductCode.ToString()) && !data.Contains(root) && !data.Contains("IOException"));
                string first = found.Length == 1 ? found[0] : Path.Combine(root, "none");
                if (found.Length == 1)
                {
                    using (var locked = File.Open(first, FileMode.Open, FileAccess.Read, FileShare.None))
                    {
                        var log = new UninstallJournal(files.Append, () => utc);
                        log.Failed(id);
                        log.Dispose();
                        check("locked rerouted", log.Dropped == 0 &&
                            Array.Exists(Directory.GetFiles(root), path => path != first &&
                                File.ReadAllText(path).Contains("MonitorError")));
                    }
                }
                check("locked", found.Length == 1 && File.ReadAllText(first) == data);
                var unrelated = Path.Combine(root, "notes.jsonl");
                File.WriteAllText(unrelated, secret);
                Func<DateTime, byte[]> row = time => System.Text.Encoding.UTF8.GetBytes(data.Replace(
                    utc.ToString("O"), time.ToString("O")));
                var lineBytes = row(utc);
                if (lineBytes.Length > 0)
                {
                    for (int i = 0; i < 4; i++)
                    {
                        var paths = Directory.GetFiles(root, "nsm-*.jsonl");
                        Array.Sort(paths, StringComparer.Ordinal);
                        using (var file = File.OpenWrite(paths[paths.Length - 1])) file.SetLength(1048576);
                        files.Append(row(utc.AddSeconds(i + 1)), utc.AddSeconds(i + 1));
                    }
                }
                found = Directory.GetFiles(root, "nsm-*.jsonl");
                check("1 MiB rotation", found.Length == 3 && Array.TrueForAll(found, path => new FileInfo(path).Length <= 1048576));
                check("fourth file", found.Length == 3 && !File.Exists(first) && File.ReadAllText(unrelated) == secret);
                if (lineBytes.Length > 0) files.Append(row(utc.AddDays(15)), utc.AddDays(15));
                check("14 days", Directory.GetFiles(root, "nsm-*.jsonl").Length == 1 &&
                    Array.TrueForAll(found, path => !File.Exists(path)) && File.ReadAllText(unrelated) == secret);
                foreach (bool expired in new[] { false, true })
                foreach (string kind in new[] { "empty", "prefix", "mimic" })
                {
                    foreach (var old in Directory.GetFiles(root, "nsm-*.jsonl")) File.Delete(old);
                    var time = utc.AddDays(20);
                    var stamp = time.AddDays(expired ? -15 : -1);
                    string segment = Path.Combine(root, "nsm-" + stamp.Ticks.ToString("D19") + "-" + id.ToString("N") + ".jsonl");
                    string content = kind == "empty" ? "" : data.Substring(0, 24) + (kind == "mimic" ? "!" : "");
                    File.WriteAllText(segment, content);
                    bool ok = false;
                    try
                    {
                        for (int i = 0; i < 4; i++)
                        {
                            var now = time.AddSeconds(i);
                            files.Append(row(now), now);
                            string current = Path.Combine(root, "nsm-" + now.Ticks.ToString("D19") + "-" + id.ToString("N") + ".jsonl");
                            if (!File.Exists(current) || File.ReadAllText(current) != System.Text.Encoding.UTF8.GetString(row(now))) break;
                            if (i < 3)
                                using (var full = File.OpenWrite(current)) full.SetLength(1048576);
                            else ok = true;
                        }
                    }
                    catch (IOException) { }
                    bool foreign = kind == "mimic";
                    check((expired ? "expired " : "recent ") + kind, ok &&
                        Directory.GetFiles(root, "nsm-*.jsonl").Length == (foreign ? 4 : 3) &&
                        (foreign ? File.ReadAllText(segment) == content : !File.Exists(segment)));
                }
                foreach (var old in Directory.GetFiles(root, "nsm-*.jsonl")) File.Delete(old);
                foreach (var kind in new[] { "hardlink", "exclusive lock", "symlink" })
                {
                    string link = Path.Combine(root, "nsm-" + utc.Ticks.ToString("D19") + "-" + id.ToString("N") + ".jsonl");
                    string targetFile = Path.Combine(root, "target.txt");
                    File.WriteAllText(targetFile, secret);
                    if (kind == "hardlink" && !JournalHardLink(link, targetFile, IntPtr.Zero))
                    {
                        check(kind, false);
                        continue;
                    }
                    if (kind == "symlink" && JournalSymlink(link, targetFile, 2) == 0)
                    {
                        results.Add("SKIP | journal | symlink | N/A Win32 " + System.Runtime.InteropServices.Marshal.GetLastWin32Error());
                        continue;
                    }
                    if (kind == "exclusive lock") File.WriteAllText(link, secret);
                    bool written = false;
                    try
                    {
                        using (kind == "exclusive lock" ? File.Open(link, FileMode.Open, FileAccess.Read, FileShare.None) : null)
                        {
                            files.Append(row(utc), utc);
                            written = Array.Exists(Directory.GetFiles(root, "nsm-*.jsonl"),
                                path => path != link && File.ReadAllText(path) == data);
                        }
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                    check(kind, written && File.ReadAllText(link) == secret && File.ReadAllText(targetFile) == secret);
                    foreach (var segment in Directory.GetFiles(root, "nsm-*.jsonl")) File.Delete(segment);
                }
                string collision = Path.Combine(root, "nsm-" + utc.Ticks.ToString("D19") + "-" + id.ToString("N") + ".jsonl");
                File.WriteAllText(collision, secret);
                bool appended = false;
                try
                {
                    files.Append(row(utc), utc);
                    files.Append(row(utc), utc);
                    var other = Array.Find(Directory.GetFiles(root, "nsm-*.jsonl"), p => p != collision);
                    appended = other != null && File.ReadAllText(other) == data + data;
                }
                catch (IOException) { }
                check("mimic at new segment name", appended && File.ReadAllText(collision) == secret);
                string mimic = Path.Combine(root, "nsm-0000000000000000001-" + id.ToString("N") + ".jsonl");
                File.WriteAllText(mimic, "{\"OperationId\":\"" + secret);
                using (var log = new UninstallJournal(files.Append, () => utc.AddDays(16))) log.Failed(id);
                check("foreign mimic retained", File.Exists(mimic) && File.ReadAllText(mimic).Contains(secret));
            }
            finally
            {
                Gate.ResetForTests();
                foreach (var path in Directory.GetFiles(root)) File.Delete(path);
                Directory.Delete(root);
            }

            using (var box = new CleanupSandbox(results))
            {
                box.Folder(box.Root);
                box.Folder(box.Other);
                box.MakeJunction();
                bool rejected = false;
                try { new JournalFiles(box.Link).Append(new byte[] { 10 }, utc); }
                catch (IOException) { rejected = true; }
                check("junction", rejected && Directory.GetFileSystemEntries(box.Other).Length == 0);
            }

            int count = 0, active = 0, overlap = 0;
            using (var log = new UninstallJournal((line, time) =>
            {
                if (Interlocked.Increment(ref active) != 1 || !Thread.CurrentThread.IsBackground) overlap++;
                Interlocked.Increment(ref count);
                Interlocked.Decrement(ref active);
            }))
            {
                var writers = Array.ConvertAll(new int[8], _ => new Thread(() =>
                {
                    for (int n = 0; n < 8; n++) log.Failed(id);
                }));
                foreach (var writer in writers) writer.Start();
                foreach (var writer in writers) writer.Join();
            }
            check("concurrent writers", count == 64 && overlap == 0);

            var blocked = new ManualResetEventSlim();
            var resume = new ManualResetEventSlim();
            using (var log = new UninstallJournal((line, time) => { blocked.Set(); resume.Wait(5000); }))
            {
                log.Failed(id);
                bool entered = blocked.Wait(1500);
                var producer = new Thread(() => { for (int i = 0; i < 512; i++) log.Failed(id); });
                producer.Start();
                bool fast = producer.Join(1000);
                check("bounded queue", entered && fast && log.Dropped > 0 && log.Pending <= 128);
                resume.Set();
                producer.Join();
            }
            foreach (var error in new Exception[] { new IOException("full"), new UnauthorizedAccessException() })
            {
                int attempts = 0;
                using (var log = new UninstallJournal((line, time) =>
                {
                    if (Interlocked.Increment(ref attempts) == 1) throw error;
                }))
                {
                    log.Failed(id);
                    log.Failed(id);
                }
                check(error.GetType().Name, attempts == 2);
            }
            using (var log = new UninstallJournal((line, time) => { throw new IOException("private"); }))
            {
                var sample = new MonitorCase { Journal = log };
                check("monitor continues", sample.Run("dispose error", UninstallOutcome.Confirmed) && sample.Last.DisposeFailed);
            }
        }
    }
}
