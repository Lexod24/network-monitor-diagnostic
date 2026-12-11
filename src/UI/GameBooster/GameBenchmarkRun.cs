using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace NetworkMonitorApp
{
    internal enum BenchmarkMode { Reference, Priority, PowerPlan, Current }
    internal enum BenchmarkOutcome { NeedMoreRuns, NoClearChange, Better, Worse, Mixed }

    internal sealed class GameBenchmarkRun
    {
        internal BenchmarkMode Mode;
        internal string Context;
        internal double Fps;
        internal double P99;

        internal string Serialize()
        {
            return (int)Mode + "|" + Context + "|" + Fps.ToString("R", CultureInfo.InvariantCulture) + "|" +
                P99.ToString("R", CultureInfo.InvariantCulture);
        }

        internal static GameBenchmarkRun Parse(string value)
        {
            string[] parts = value.Split('|');
            int mode;
            double fps, p99;
            if (parts.Length != 4 || parts[1].Length > 70 || parts[1].Length == 0 ||
                !Int32.TryParse(parts[0], out mode) || mode < 0 || mode > (int)BenchmarkMode.Current ||
                !Double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out fps) ||
                !Double.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out p99) ||
                !(fps > 0 && fps <= 10000 && p99 > 0 && p99 <= 60000))
                return null;
            return new GameBenchmarkRun { Mode = (BenchmarkMode)mode, Context = parts[1], Fps = fps, P99 = p99 };
        }

        internal static double Median(IEnumerable<double> values)
        {
            double[] ordered = values.OrderBy(value => value).ToArray();
            int middle = ordered.Length / 2;
            return ordered.Length % 2 == 0 ? (ordered[middle - 1] + ordered[middle]) / 2 : ordered[middle];
        }

        internal static BenchmarkOutcome Compare(GameBenchmarkRun[] reference, GameBenchmarkRun[] boosted)
        {
            if (reference.Length < 3 || boosted.Length < 3) return BenchmarkOutcome.NeedMoreRuns;
            int fps = CompareMetric(reference.Select(run => run.Fps), boosted.Select(run => run.Fps));
            int slowFrames = -CompareMetric(reference.Select(run => run.P99), boosted.Select(run => run.P99));
            if (fps * slowFrames < 0) return BenchmarkOutcome.Mixed;
            if (fps < 0 || slowFrames < 0) return BenchmarkOutcome.Worse;
            if (fps > 0 || slowFrames > 0) return BenchmarkOutcome.Better;
            return BenchmarkOutcome.NoClearChange;
        }

        private static int CompareMetric(IEnumerable<double> reference, IEnumerable<double> observed)
        {
            // Require separation between the runs plus a margin to ignore tiny differences.
            if (observed.Min() > reference.Max() * 1.02) return 1;
            if (observed.Max() < reference.Min() * .98) return -1;
            return 0;
        }
    }
}
