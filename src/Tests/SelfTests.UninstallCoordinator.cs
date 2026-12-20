using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private sealed class FakeUninstallProcessRunner : IUninstallProcessRunner, IClock
        {
            internal int Calls;
            internal Action DuringRun;
            internal UninstallOperationGate Operation;
            public TimeSpan Now { get; set; }
            public StartResult Start(UninstallPlan plan, ExecutableLease lease, UninstallOperationGate operation)
            {
                Operation = operation;
                operation.Started();
                Interlocked.Increment(ref Calls);
                if (DuringRun != null) DuringRun();
                return new StartResult(ExecutionReason.None);
            }
        }

        private sealed class ExecutionCase
        {
            internal readonly RecheckFake Source;
            internal readonly FakeUninstallProcessRunner Runner = new FakeUninstallProcessRunner();
            internal readonly UninstallExecutionCoordinator Coordinator;
            internal readonly InstalledApplication App;
            internal UninstallPlan Plan;
            internal UninstallConfirmation Token;

            internal ExecutionCase(bool msi = false, bool admitDummy = false,
                string publisher = "NSM Test", string key = "NSM-Test-Sample")
            {
                Source = new RecheckFake(msi);
                Source.Values["Publisher"] = publisher;
                Source.TestKey = key;
                var inventory = ApplicationInventoryResult.Read(Source, RecheckFake.Own);
                var item = inventory.Entries[0];
                App = item.Application;
                Plan = UninstallCommandPolicy.Build(item, inventory, Source);
                Coordinator = new UninstallExecutionCoordinator(Source, RecheckFake.Own, Source, Source,
                    Source, Runner, Runner, new TestMonitor());
                // Only this fake instance sees a synthetic MSI list. Production has no list override.
                if (admitDummy)
                    typeof(UninstallExecutionCoordinator).GetField("testGate", BindingFlags.NonPublic |
                        BindingFlags.Instance).SetValue(Coordinator, Activator.CreateInstance(
                            typeof(UninstallTestGate), BindingFlags.Instance | BindingFlags.NonPublic,
                            null, new object[] { new[] { App.Identity.ProductCode.Value } }, null));
                Token = Coordinator.Confirm(App, Plan);
            }

            internal ExecutionResult Execute() { return Coordinator.Execute(UninstallOperationId.Create(), App, Plan, Token); }
        }

        private static void TestUninstallCoordinator(List<string> results)
        {
            Action<string, bool> check = (name, ok) =>
                results.Add((ok ? "PASS" : "FAIL") + " | coordinator | " + name);
            Action<string,ExecutionCase,ExecutionReason> refuse = (name, c, reason) =>
            {
                var r = c.Execute();
                check(name, !r.ProcessMayHaveStarted && r.Reason != ExecutionReason.None && r.Reason == reason && c.Runner.Calls == 0);
            };
            Action<string,Action<ExecutionCase>,RevalidationReason> changed = (name, change, reason) =>
            {
                var c = new ExecutionCase();
                change(c);
                var r = c.Execute();
                check(name, !r.ProcessMayHaveStarted && r.Reason != ExecutionReason.None && r.Reason == ExecutionReason.RevalidationFailed &&
                    r.Detail == reason && c.Runner.Calls == 0);
            };
            refuse("publisher case", new ExecutionCase(false,false,"nsm test"), ExecutionReason.NotInTestList);
            refuse("publisher suffix", new ExecutionCase(false,false,"NSM Test "), ExecutionReason.NotInTestList);
            refuse("wrong key", new ExecutionCase(false,false,"NSM Test","other"), ExecutionReason.NotInTestList);
            refuse("empty MSI list", new ExecutionCase(true), ExecutionReason.NotInTestList);
            changed("protected", c => c.Source.Values["NoRemove"] = 1, RevalidationReason.Protected);
            changed("disappeared", c => c.Source.Mode = "absent", RevalidationReason.KeyAbsent);
            changed("incomplete", c => c.Source.Mode = "incomplete", RevalidationReason.Incomplete);
            changed("registry changed", c => c.Source.Values["DisplayVersion"] = "9", RevalidationReason.FingerprintChanged);
            changed("registry publisher changed", c => c.Source.Values["Publisher"] = "Other", RevalidationReason.FingerprintChanged);
            changed("replaced", c => c.Source.Current = new ExecutableIdentity(9,2,3,4,5), RevalidationReason.FileChanged);
            changed("junction", c => c.Source.Link = true, RevalidationReason.UnsafeFile);
            foreach (MsiProductState state in Enum.GetValues(typeof(MsiProductState)))
            {
                if (state == MsiProductState.Installed) continue;
                var c = new ExecutionCase(true,true);
                c.Source.State = state;
                var r = c.Execute();
                check("MSI " + state, !r.ProcessMayHaveStarted && r.Reason != ExecutionReason.None && r.Detail == RevalidationReason.MsiNotInstalled && c.Runner.Calls == 0);
            }
            foreach (var kind in new[] { PlanKind.Fallback, PlanKind.Refused })
            {
                var c = new ExecutionCase();
                c.Plan = new UninstallPlan(kind, PlanReason.Ineligible, c.Plan.Fingerprint);
                refuse(kind.ToString(), c, ExecutionReason.NotInTestList);
            }
            var expired = new ExecutionCase();
            expired.Runner.Now = TimeSpan.FromSeconds(60);
            refuse("expired", expired, ExecutionReason.ConfirmationInvalid);
            var modified = new ExecutionCase();
            var original = modified.Plan;
            modified.Plan = new UninstallPlan(original.Kind, original.Reason, original.Fingerprint,
                original.Executable, "/changed");
            refuse("modified arguments", modified, ExecutionReason.ConfirmationInvalid);
            modified.Plan = original;
            refuse("invalidated after mismatch", modified, ExecutionReason.ConfirmationInvalid);
            var other = new ExecutionCase();
            other.App.Identity = new ExecutionCase(false,false,"NSM Test","NSM-Test-other").App.Identity;
            refuse("different identity", other, ExecutionReason.ConfirmationInvalid);
            var spoof = new ExecutionCase(false,false,"Other");
            spoof.App.Publisher = "NSM Test";
            refuse("spoofed publisher", spoof, ExecutionReason.ConfirmationInvalid);
            var missing = new ExecutionCase();
            missing.Source.Current = null;
            missing.Token = missing.Coordinator.Confirm(missing.App, missing.Plan);
            refuse("no file at confirmation", missing, ExecutionReason.ConfirmationInvalid);
            foreach (bool msi in new[] { false, true })
            {
                var c = new ExecutionCase(msi,msi);
                c.Runner.Now = TimeSpan.FromSeconds(59);
                var launched = c.Execute();
                check(msi ? "MSI once" : "EXE once", launched.Reason == ExecutionReason.LaunchAccepted &&
                    launched.State == LaunchState.Started && c.Runner.Calls == 1);
                UninstallOperationGate.ResetForTests(); // Simulate reconciliation after the fake launch.
                var retry = c.Execute();
                check(msi ? "MSI replay" : "EXE replay", !retry.ProcessMayHaveStarted &&
                    retry.Reason == ExecutionReason.ConfirmationInvalid && c.Runner.Calls == 1);
            }
            var first = new ExecutionCase();
            var second = new ExecutionCase();
            using (var entered = new ManualResetEvent(false))
            using (var release = new ManualResetEvent(false))
            {
                first.Runner.DuringRun = () => { entered.Set(); release.WaitOne(5000); };
                var thread = new Thread(() => { first.Execute(); entered.Set(); });
                thread.Start();
                try
                {
                    entered.WaitOne(5000);
                    refuse("already active", second, ExecutionReason.AnotherOperationActive);
                }
                finally { release.Set(); thread.Join(); UninstallOperationGate.ResetForTests(); }
                check("concurrent single launch", first.Runner.Calls + second.Runner.Calls == 1);
            }
        }
    }
}
