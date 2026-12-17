using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal static partial class SelfTests
    {
        private static void TestGameProfilesAndBenchmarks(List<string> results)
        {
            bool gameProfileMatching = GameDetection.Matches(@"C:\Games\WorldOfTanks\WorldOfTanks.exe", @"c:\games\worldoftanks\worldoftanks.EXE") && !GameDetection.Matches(@"C:\Games\WorldOfTanks\WorldOfTanks.exe", @"D:\Other\WorldOfTanks.exe") && !GameDetection.Matches(null, @"C:\Games\game.exe");
            results.Add((gameProfileMatching ? "PASS" : "FAIL") + " | game profile process matching | configured executable path is matched case-insensitively and rejects a different install path");
            List<string> normalizedGameProfiles = GameProfiles.NormalizeProfiles(new[] { @"C:\Games\A.exe", @"c:\games\a.EXE", "", @"C:\Games\readme.txt" });
            bool gameProfiles = normalizedGameProfiles.Count == 1 && String.Equals(normalizedGameProfiles[0], @"C:\Games\A.exe", StringComparison.OrdinalIgnoreCase);
            results.Add((gameProfiles ? "PASS" : "FAIL") + " | multiple game profile validation | de-duplicates paths case-insensitively and rejects non-executable entries");
            VerifyInstalledGameDiscovery(results);
            results.Add((VerifyGameSessionReport() ? "PASS" : "FAIL") + " | Game Booster session | localized waiting, live peaks, completed report and dismissal");
            bool gameBoosterLayout = VerifyGameBoosterLayout();
            results.Add((gameBoosterLayout ? "PASS" : "FAIL") + " | Game Booster layout | panels and the Remove button stay inside the viewport when shrinking and expanding");
            bool benchmarkModeSelection = VerifyBenchmarkModeSelection();
            results.Add((benchmarkModeSelection ? "PASS" : "FAIL") + " | game benchmark mode selection | one-click capture uses current settings, and optional comparison controls fit when expanded");
            bool updateProgressStrip = VerifyUpdateProgressStrip();
            results.Add((updateProgressStrip ? "PASS" : "FAIL") + " | update progress strip | localized stage text fits from compact to wide windows");
            bool comboPopupBounds = VerifyGlassComboPopupBounds();
            results.Add((comboPopupBounds ? "PASS" : "FAIL") + " | selector popup bounds | wide, compact and secondary-monitor lists stay inside the owning window");
            bool boostDefaults = GameProfiles.ResolveBoostSetting(null) && GameProfiles.ResolveBoostSetting(1) &&
                !GameProfiles.ResolveBoostSetting(0) && !GameProfiles.ResolveBoostSetting("invalid");
            results.Add((boostDefaults ? "PASS" : "FAIL") + " | default Game Booster options | both options default to enabled and explicit opt-outs are preserved");
            bool gamePriorityPolicy = GamePriority.CanPromotePriority(ProcessPriorityClass.Normal) && GamePriority.CanPromotePriority(ProcessPriorityClass.BelowNormal) &&
                !GamePriority.CanPromotePriority(ProcessPriorityClass.Idle) && !GamePriority.CanPromotePriority(ProcessPriorityClass.AboveNormal) &&
                !GamePriority.CanPromotePriority(ProcessPriorityClass.High) && !GamePriority.CanPromotePriority(ProcessPriorityClass.RealTime);
            results.Add((gamePriorityPolicy ? "PASS" : "FAIL") + " | game priority boost policy | only Normal or BelowNormal can be temporarily raised; elevated and Idle priorities remain unchanged");
            string priorityRoundTrip = VerifyGamePriorityRoundTrip();
            results.Add(priorityRoundTrip + " | native game priority round trip | exercises only the running self-test process");
            bool powerPlanRestorePolicy = GamePowerPlan.ShouldRestorePowerPlan(new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"), new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c")) &&
                !GamePowerPlan.ShouldRestorePowerPlan(new Guid("381b4222-f694-41f0-9685-ff5bb260df2e"), new Guid("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"));
            results.Add((powerPlanRestorePolicy ? "PASS" : "FAIL") + " | temporary game power plan restore policy | restores only while the app's temporary plan is still active, preserving a user-changed plan");
            Guid originalScheme = new Guid("381b4222-f694-41f0-9685-ff5bb260df2e");
            bool powerRecoveryRecord = GamePowerPlan.ParsePowerRecovery(originalScheme.ToString("D")) == originalScheme &&
                GamePowerPlan.ParsePowerRecovery("unknown") == null &&
                GamePowerPlan.ParsePowerRecovery("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c") == null &&
                GamePowerPlan.ParsePowerRecovery(Guid.Empty.ToString("D")) == null;
            results.Add((powerRecoveryRecord ? "PASS" : "FAIL") + " | game power plan recovery record | reads a saved previous plan and rejects invalid or temporary plan values");
            string[] boosterTabNames = Enum.GetValues(typeof(AppLanguage)).Cast<AppLanguage>().Select(delegate(AppLanguage value) { return Localization.Get(value, "GameBoosterTab"); }).ToArray();
            bool boosterNavigationLocalized = boosterTabNames.Length == 7 && boosterTabNames.All(delegate(string value) { return !String.IsNullOrWhiteSpace(value); }) && boosterTabNames.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 7;
            results.Add((boosterNavigationLocalized ? "PASS" : "FAIL") + " | Game Booster navigation localization | all seven app languages have a distinct non-empty module label");
            double frameInterval;
            double p95 = PresentMonCapture.HistogramPercentile(new long[] { 0, 1, 0, 1, 1 }, 3, .95);
            bool frameTimingParsing = PresentMonCapture.TryParseFrameInterval(new[] { "60.000" }, 0, out frameInterval) && Math.Abs(frameInterval - 60.0) < .001 &&
                !PresentMonCapture.TryParseFrameInterval(new[] { "0" }, 0, out frameInterval) &&
                !PresentMonCapture.TryParseFrameInterval(new[] { "1001" }, 0, out frameInterval) && Math.Abs(p95 - .4) < .001;
            results.Add((frameTimingParsing ? "PASS" : "FAIL") + " | game frame timing metrics | parses bounded invariant-culture frame intervals and computes p95 correctly");
            PresentStreamStatistics streams = new PresentStreamStatistics();
            streams.Add("0x1234", 10);
            streams.Add("0x2345", 100);
            streams.Add("0x1234", 30);
            FrameMetrics mainStream = streams.Snapshot();
            bool separatePresentStreams = mainStream.Frames == 2 && Math.Abs(mainStream.AverageFps - 50) < .001 &&
                Math.Abs(mainStream.P95FrameTimeMs - 30) < .001;
            results.Add((separatePresentStreams ? "PASS" : "FAIL") + " | separate game swap-chain metrics | average and p95 use the stream with the most measured presents");
            PresentStreamStatistics benchmarkFrames = new PresentStreamStatistics();
            benchmarkFrames.Add("0x1234", 1505);
            bool longDisplayFrame = Math.Abs(benchmarkFrames.Snapshot().P99FrameTimeMs - 1510) < .001 &&
                PresentMonCapture.TryParseFrameInterval(new[] { "1505" }, 0, out frameInterval, true) &&
                !PresentMonCapture.TryParseFrameInterval(new[] { "NA" }, 0, out frameInterval, true);
            results.Add((longDisplayFrame ? "PASS" : "FAIL") + " | displayed-frame benchmark | keeps long displayed intervals and rejects non-displayed frames");
            GameBenchmarkRun[] referenceRuns = MakeBenchmarkRuns(BenchmarkMode.Reference, 60, 16, 59, 17, 61, 18);
            GameBenchmarkRun[] clearImprovement = MakeBenchmarkRuns(BenchmarkMode.Priority, 65, 14, 64, 13, 66, 14);
            GameBenchmarkRun[] mixed = MakeBenchmarkRuns(BenchmarkMode.Priority, 65, 20, 64, 22, 66, 21);
            GameBenchmarkRun[] overlapping = MakeBenchmarkRuns(BenchmarkMode.Priority, 60, 17, 61, 15, 62, 16);
            GameBenchmarkRun decodedRun = GameBenchmarkRun.Parse(referenceRuns[0].Serialize());
            bool benchmarkComparison =
                GameBenchmarkRun.Compare(referenceRuns, clearImprovement) == BenchmarkOutcome.Better &&
                GameBenchmarkRun.Compare(clearImprovement, referenceRuns) == BenchmarkOutcome.Worse &&
                GameBenchmarkRun.Compare(referenceRuns, mixed) == BenchmarkOutcome.Mixed &&
                GameBenchmarkRun.Compare(referenceRuns, overlapping) == BenchmarkOutcome.NoClearChange &&
                GameBenchmarkRun.Compare(referenceRuns, clearImprovement.Take(2).ToArray()) == BenchmarkOutcome.NeedMoreRuns &&
                decodedRun != null && decodedRun.Mode == BenchmarkMode.Reference && decodedRun.Context == "sample" &&
                Math.Abs(decodedRun.Fps - 60) < .001 && Math.Abs(decodedRun.P99 - 16) < .001 &&
                GameBenchmarkRun.Parse("1|sample|NaN|10") == null;
            results.Add((benchmarkComparison ? "PASS" : "FAIL") + " | game benchmark comparison | requires three runs, accounts for variation and rejects corrupted summaries");
        }
    }
}
