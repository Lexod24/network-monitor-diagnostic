using System;
using System.Collections.Generic;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private static void TestReconciliation(List<string> results)
        {
            Action<string, bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | reconcile | " + name);
            const TargetedResult absent = TargetedResult.Absent;
            const ProcessState exited = ProcessState.Exited;
            Func<int, TimeSpan> ms = i => TimeSpan.FromMilliseconds(i);
            var c = new AbsenceConfirmer(false);
            Func<int, AbsenceState> observe = i => c.Observe(ms(i), exited, absent, null);
            check("first", observe(0) == AbsenceState.Counting && c.Count == 1);
            check("100 ms", observe(100) == AbsenceState.Counting && c.Count == 1);
            check("1999 ms", observe(1999) == AbsenceState.Counting);
            check("2000 ms", observe(2000) == AbsenceState.Confirmed && c.Count == 2);
            check("reappeared", c.Observe(ms(4000), exited, TargetedResult.Present, null) ==
                AbsenceState.Blocked && c.Count == 0);

            foreach (TargetedResult r in Enum.GetValues(typeof(TargetedResult)))
            {
                if (r == absent) continue;
                c = new AbsenceConfirmer(false);
                observe(0);
                check("registry " + r, c.Observe(ms(2000), exited, r, null) == AbsenceState.Blocked &&
                    c.RegistryBlock == r && c.Count == 0 && observe(4000) == AbsenceState.Counting);
            }
            foreach (var state in new MsiProductState?[] { null, MsiProductState.Installed,
                MsiProductState.Unknown, MsiProductState.Ambiguous, MsiProductState.Advertised,
                MsiProductState.AccessDenied })
            {
                c = new AbsenceConfirmer(true);
                c.Observe(ms(0), exited, absent, MsiProductState.Absent);
                check("MSI " + (state.HasValue ? state.ToString() : "missing"),
                    c.Observe(ms(2000), exited, absent, state) == AbsenceState.Blocked &&
                    c.MsiBlock == (state ?? MsiProductState.Unknown) && c.Count == 0);
            }
            c = new AbsenceConfirmer(true);
            check("MSI absent", c.Observe(ms(0), exited, absent, MsiProductState.Absent) == AbsenceState.Counting &&
                c.Observe(ms(2000), exited, absent, MsiProductState.Absent) == AbsenceState.Confirmed);
            foreach (var p in new[] { ProcessState.Running, ProcessState.UnknownNoHandle })
            {
                c = new AbsenceConfirmer(false);
                observe(0);
                var expected = p == ProcessState.Running ? AbsenceState.ProductAbsentProcessRunning :
                    AbsenceState.ProductAbsentProcessUnknown;
                check("process " + p, c.Observe(ms(2000), p, absent, null) == expected &&
                    c.Count == 0 && observe(4000) == AbsenceState.Counting && observe(6000) == AbsenceState.Confirmed);
            }
            var codes = new Dictionary<int, MsiExitInterpretation> {
                {0, MsiExitInterpretation.ReconcileRequired}, {3010, MsiExitInterpretation.RebootRequired},
                {1641, MsiExitInterpretation.RebootInitiated}, {1602, MsiExitInterpretation.UserCancelled},
                {1603, MsiExitInterpretation.FatalError}, {1605, MsiExitInterpretation.UnknownProduct},
                {1618, MsiExitInterpretation.AnotherInstallActive}, {5, MsiExitInterpretation.Unknown}
            };
            foreach (var pair in codes)
            {
                check("exit " + pair.Key, MsiExit.Interpret(PlanKind.Msi, pair.Key) == pair.Value);
                check("EXE " + pair.Key, MsiExit.Interpret(PlanKind.Exe, pair.Key) == MsiExitInterpretation.Unknown);
            }
            check("exit null", MsiExit.Interpret(PlanKind.Msi, null) == MsiExitInterpretation.Unknown);
            TestTargetedRegistry(check);
        }

        private static void TestTargetedRegistry(Action<string, bool> check)
        {
            string root = @"Software\NSM-Test-" + Guid.NewGuid().ToString("N");
            const RegistryHive hive = RegistryHive.CurrentUser;
            var views = Environment.Is64BitOperatingSystem
                ? new[] { RegistryView.Registry64, RegistryView.Registry32 } : new[] { RegistryView.Registry32 };
            foreach (var view in views)
            using (var user = RegistryKey.OpenBaseKey(hive, view))
            {
                try
                {
                    using (var sandbox = user.CreateSubKey(root))
                    {
                        var id = new ApplicationIdentity(hive, view, "Product", null);
                        var reader = new RegistryTargetedReader(v => root);
                        check(view + " absent", reader.Read(id) == TargetedResult.Absent);
                        using (sandbox.CreateSubKey("Product")) { }
                        check(view + " present", reader.Read(id) == TargetedResult.Present);
                        check(view + " invalid", reader.Read(new ApplicationIdentity(hive, view,
                            @"Product\Child", null)) == TargetedResult.Incomplete);
                        using (var product = sandbox.OpenSubKey("Product", true))
                            product.SetValue("WindowsInstaller", 1);
                        check(view + " changed", reader.Read(id) == TargetedResult.IdentityChanged);
                        if (views.Length == 1) continue;

                        var other = view == RegistryView.Registry64 ? RegistryView.Registry32 : RegistryView.Registry64;
                        var opposite = new ApplicationIdentity(hive, other, "OnlyHere", null);
                        using (sandbox.CreateSubKey("OnlyHere")) { }
                        using (var second = RegistryKey.OpenBaseKey(hive, other))
                        using (var alias = second.OpenSubKey(root + @"\OnlyHere"))
                        {
                            bool shared = alias != null;
                            check(view + (shared ? " shared" : " redirected"), reader.Read(opposite) ==
                                (shared ? TargetedResult.Present : TargetedResult.OtherViewPresent));
                        }
                        // HKCU\Software can be shared. Isolate the views under the same disposable root.
                        using (sandbox.CreateSubKey("Empty")) { }
                        var separate = new RegistryTargetedReader(v => v == view ? root : root + @"\Empty");
                        check(view + " other view", separate.Read(opposite) == TargetedResult.OtherViewPresent);
                    }
                }
                finally { user.DeleteSubKeyTree(root, false); }
            }
        }
    }
}
