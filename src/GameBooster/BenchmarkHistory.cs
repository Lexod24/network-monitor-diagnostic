using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.Win32;

namespace NetworkMonitorApp
{
    internal sealed class BenchmarkHistory
    {
        private readonly IGameSettings settings;
        private string benchmarkPath;
        private readonly List<GameBenchmarkRun> benchmarkRuns = new List<GameBenchmarkRun>();
        internal List<GameBenchmarkRun> Runs { get { return benchmarkRuns; } }

        internal BenchmarkHistory(IGameSettings settings) { this.settings = settings; }

        private string BenchmarkStorageName(string gamePath)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return "Benchmark." + Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(settings.MachineName + "|" + gamePath.ToUpperInvariant())));
        }

        internal void Load(string path, ref string benchmarkFeedback)
        {
            if (String.Equals(benchmarkPath, path, StringComparison.OrdinalIgnoreCase)) return;
            benchmarkPath = path;
            benchmarkFeedback = null;
            benchmarkRuns.Clear();
            if (String.IsNullOrEmpty(benchmarkPath)) return;
            try
            {
                string[] saved = settings.Read(BenchmarkStorageName(benchmarkPath), null) as string[];
                if (saved == null) return;
                foreach (string value in saved.Skip(Math.Max(0, saved.Length - 45)))
                {
                    GameBenchmarkRun run = GameBenchmarkRun.Parse(value);
                    if (run != null) benchmarkRuns.Add(run);
                }
            }
            catch (Exception ex) { if (!GameSettings.IsRegistryError(ex)) throw; }
        }

        internal bool Record(BenchmarkConfiguration benchmarkConfiguration, FrameMetrics metrics)
        {
            if (benchmarkConfiguration.Mode == BenchmarkMode.Current)
                benchmarkRuns.RemoveAll(run => run.Mode == BenchmarkMode.Current);
            benchmarkRuns.Add(new GameBenchmarkRun
            {
                Context = benchmarkConfiguration.Context,
                Mode = benchmarkConfiguration.Mode,
                Fps = metrics.AverageFps,
                P99 = metrics.P99FrameTimeMs
            });
            if (benchmarkRuns.Count > 45) benchmarkRuns.RemoveAt(0);
            return SaveBenchmarkRuns();
        }

        private bool SaveBenchmarkRuns()
        {
            try
            {
                settings.Write(BenchmarkStorageName(benchmarkPath), benchmarkRuns.Select(run => run.Serialize()).ToArray(), RegistryValueKind.MultiString);
                return true;
            }
            catch (Exception ex) { if (!GameSettings.IsRegistryError(ex)) throw; return false; }
        }

        internal void Reset()
        {
            settings.Write(BenchmarkStorageName(benchmarkPath), new string[0], RegistryValueKind.MultiString);
            benchmarkRuns.Clear();
        }

        internal GameBenchmarkRun[] BenchmarkSamples(string context, BenchmarkMode mode)
        {
            return benchmarkRuns.AsEnumerable().Reverse().Where(run => run.Context == context && run.Mode == mode).Take(5).ToArray();
        }
    }
}
