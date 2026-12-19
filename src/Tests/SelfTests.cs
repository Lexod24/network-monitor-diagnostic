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
        public static int Run(string outputPath)
        {
            string childToken = Environment.GetEnvironmentVariable(ChildMarker + "_ID");
            if (childToken != null) return RunMemoryChild(childToken);
            List<string> results = new List<string>();
            TestCleanupAndProcessSafety(results);
            TestMemoryChildClose(results);
            TestMemoryClosePolicy(results);
            TestMemoryPassExclusions(results);
            TestMemoryScheduleBoundaries(results);
            TestSystemAndWidget(results);
            TestHardwareLogic(results);
            TestGameProfilesAndBenchmarks(results);
            TestGameLogic(results);
            TestCleanupLogic(results);
            TestReviewedStorage(results);
            TestCleanupBoundaries(results);
            TestCleanupChanges(results);
            TestCleanupJunction(results);
            TestWorkspaceAndMaintenance(results);
            TestNetworkTelemetry(results);
            TestUninstallInventory(results);
            TestUninstallPolicy(results);
            TestUninstallPage(results);
            TestUninstallCommands(results);
            TestStrictInventory(results);
            TestMsiQuery(results);
            TestUninstallRevalidation(results);
            TestUninstallCoordinator(results);
            TestUninstallRunner(results);
            TestOfflineDns(results);
            TestOfflineIcmp(results);
            TestOfflineHttps(results);
            TestOfflineClassification(results);
            TestMainFormLogic(results);
            TestConnectionDiagnosis(results);
            TestReportsAndUpdates(results);
            TestAiIntegration(results);
            TestPlanLogic(results);
            TestConnectionHistoryAndAlerts(results);
            TestLocalizationRules(results);
            TestSpeedTestAndDashboard(results);
            string text = String.Join(Environment.NewLine, results.ToArray());
            if (!String.IsNullOrWhiteSpace(outputPath))
                File.WriteAllText(outputPath, text, new UTF8Encoding(true));
            else
                Console.WriteLine(text);

            return results.Any(delegate(string line) { return line.StartsWith("FAIL", StringComparison.Ordinal); }) ? 1 : 0;
        }
    }
}
