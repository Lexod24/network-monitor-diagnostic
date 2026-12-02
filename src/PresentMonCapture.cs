using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace NetworkMonitorApp
{
    internal sealed class FrameMetrics
    {
        internal double AverageFps;
        internal double P95FrameTimeMs;
        internal double P99FrameTimeMs;
        internal double SampleSeconds;
        internal long Frames;
    }

    internal sealed class PresentStreamStatistics
    {
        private sealed class StreamMetrics
        {
            internal readonly long[] Histogram = new long[15901];
            internal long Frames;
            internal double TotalMilliseconds;
        }

        private const int MaximumStreams = 32;
        private readonly Dictionary<string, StreamMetrics> streams =
            new Dictionary<string, StreamMetrics>(StringComparer.OrdinalIgnoreCase);
        private StreamMetrics primary;

        internal void Add(string swapChain, double milliseconds)
        {
            StreamMetrics stream;
            if (!streams.TryGetValue(swapChain, out stream))
            {
                if (streams.Count >= MaximumStreams) return;
                stream = new StreamMetrics();
                streams.Add(swapChain, stream);
            }

            stream.TotalMilliseconds += milliseconds;
            stream.Frames++;
            int bucket = milliseconds <= 1000
                ? (int)Math.Ceiling(milliseconds * 10)
                : 10000 + (int)Math.Ceiling((milliseconds - 1000) / 10);
            stream.Histogram[bucket]++;
            if (primary == null || stream.Frames > primary.Frames) primary = stream;
        }

        internal FrameMetrics Snapshot()
        {
            if (primary == null) return null;
            return new FrameMetrics
            {
                AverageFps = 1000.0 * primary.Frames / primary.TotalMilliseconds,
                P95FrameTimeMs = PresentMonCapture.HistogramPercentile(primary.Histogram, primary.Frames, .95),
                P99FrameTimeMs = PresentMonCapture.HistogramPercentile(primary.Histogram, primary.Frames, .99),
                SampleSeconds = primary.TotalMilliseconds / 1000,
                Frames = primary.Frames
            };
        }
    }

    internal sealed class PresentMonCapture : IDisposable
    {
        private const ushort Amd64Machine = 0x8664;
        private const ushort Amd64ProcessorArchitecture = 9;
        private const uint UserModeEnabled = 1;
        private static readonly Lazy<bool> CanRunCaptureHelper = new Lazy<bool>(DetectCaptureSupport);
        private const long MaximumRawCsvBytes = 64L * 1024L * 1024L;
        private const int NoFrameDataTimeoutSeconds = 30;
        private readonly string tempDirectory = Path.Combine(Path.GetTempPath(), "NSM-Frames-" + Guid.NewGuid().ToString("N"));
        private readonly string csvPath;
        private readonly string executablePath;
        private readonly Timer timer = new Timer { Interval = 2000 };
        private readonly PresentStreamStatistics statistics = new PresentStreamStatistics();
        private Process process;
        private StreamReader reader;
        private int frameColumn = -1;
        private int swapChainColumn = -1;
        private bool hasFrameData;
        private bool disposed;
        private readonly Stopwatch elapsed = new Stopwatch();
        private readonly bool benchmark;
        private const int BenchmarkDelaySeconds = 5;
        internal const int BenchmarkSeconds = 60;
        internal event Action<FrameMetrics> Updated;
        internal event Action<string> Failed;
        internal event Action<FrameMetrics> BenchmarkFinished;
        internal static bool IsSupported { get { return CanRunCaptureHelper.Value; } }
        internal bool IsBenchmarkSampling { get { return benchmark && elapsed.Elapsed.TotalSeconds >= BenchmarkDelaySeconds; } }

        [DllImport("kernel32.dll")]
        private static extern int GetMachineTypeAttributes(ushort machine, out uint attributes);

        [StructLayout(LayoutKind.Sequential)]
        private struct SystemInfo
        {
            public ushort ProcessorArchitecture, Reserved;
            public uint PageSize;
            public IntPtr MinimumApplicationAddress, MaximumApplicationAddress, ActiveProcessorMask;
            public uint NumberOfProcessors, ProcessorType, AllocationGranularity;
            public ushort ProcessorLevel, ProcessorRevision;
        }

        [DllImport("kernel32.dll")]
        private static extern void GetNativeSystemInfo(out SystemInfo info);

        private static bool DetectCaptureSupport()
        {
            try
            {
                uint attributes;
                if (GetMachineTypeAttributes(Amd64Machine, out attributes) == 0)
                    return (attributes & UserModeEnabled) != 0;
            }
            catch (EntryPointNotFoundException) { }
            SystemInfo info;
            GetNativeSystemInfo(out info);
            return info.ProcessorArchitecture == Amd64ProcessorArchitecture;
        }

        internal PresentMonCapture(bool benchmark = false)
        {
            this.benchmark = benchmark;
            csvPath = Path.Combine(tempDirectory, "frames.csv");
            executablePath = Path.Combine(tempDirectory, "PresentMon.exe");
        }

        internal bool Start(int processId)
        {
            if (!IsSupported) return false;
            try
            {
                Directory.CreateDirectory(tempDirectory);
                using (Stream source = Assembly.GetExecutingAssembly().GetManifestResourceStream("NetworkMonitorApp.PresentMon.exe"))
                using (FileStream target = new FileStream(executablePath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    if (source == null) throw new InvalidOperationException("The frame capture component is missing.");
                    source.CopyTo(target);
                }
                string captureOptions = benchmark
                    ? "--v2_metrics --delay " + BenchmarkDelaySeconds + " --timed " + BenchmarkSeconds + " --terminate_after_timed"
                    : "--v1_metrics";
                string sessionName = "NSM-" + Guid.NewGuid().ToString("N");
                var startInfo = new ProcessStartInfo(executablePath, "--process_id " + processId + " --output_file \"" + csvPath + "\" --session_name " + sessionName + " --terminate_on_proc_exit --no_console_stats --no_track_input " + captureOptions)
                { UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardError = true, RedirectStandardOutput = true };
                process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs args)
                {
                    if (!String.IsNullOrWhiteSpace(args.Data)) { Action<string> failed = Failed; if (failed != null) failed(args.Data.Trim()); }
                };
                process.OutputDataReceived += delegate(object sender, DataReceivedEventArgs args)
                {
                    if (!String.IsNullOrWhiteSpace(args.Data) && args.Data.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0) { Action<string> failed = Failed; if (failed != null) failed(args.Data.Trim()); }
                };
                if (!process.Start()) throw new InvalidOperationException("PresentMon could not start.");
                elapsed.Start();
                process.BeginErrorReadLine();
                process.BeginOutputReadLine();
                timer.Tick += delegate { ReadRows(); };
                timer.Start();
                return true;
            }
            catch (Exception ex) { Action<string> failed = Failed; if (failed != null) failed(ex.Message); return false; }
        }

        private void ReadRows()
        {
            try
            {
                if (File.Exists(csvPath) && new FileInfo(csvPath).Length >= MaximumRawCsvBytes)
                {
                    timer.Stop();
                    try { if (process != null && !process.HasExited) process.Kill(); } catch { }
                    Action<string> capped = Failed; if (capped != null) capped("Frame capture stopped at its 64 MiB safety limit; metrics cover the captured part of the session.");
                    NotifyIncompleteBenchmark();
                    return;
                }
                if (benchmark && process != null && !process.HasExited)
                {
                    if (elapsed.Elapsed.TotalSeconds >= BenchmarkDelaySeconds + BenchmarkSeconds + 15)
                    {
                        timer.Stop();
                        try { process.Kill(); } catch (InvalidOperationException) { }
                        ReportFailure("Timed capture did not exit.");
                        NotifyIncompleteBenchmark();
                    }
                    return;
                }
                if (reader == null && File.Exists(csvPath))
                {
                    reader = new StreamReader(new FileStream(csvPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8);
                    string[] columns = (reader.ReadLine() ?? "").Split(',');
                    for (int i = 0; i < columns.Length; i++)
                    {
                        string column = columns[i].Trim().Trim('"');
                        if (String.Equals(column, benchmark ? "DisplayedTime" : "MsBetweenPresents", StringComparison.OrdinalIgnoreCase)) frameColumn = i;
                        if (String.Equals(column, "SwapChainAddress", StringComparison.OrdinalIgnoreCase)) swapChainColumn = i;
                    }
                    if (frameColumn < 0 || swapChainColumn < 0)
                        throw new InvalidDataException("PresentMon did not expose per-swap-chain frame timing data.");
                }
                if (reader != null)
                {
                    string line;
                    bool receivedFrames = false;
                    while ((line = reader.ReadLine()) != null)
                    {
                        string[] fields = line.Split(',');
                        double ms;
                        if (swapChainColumn >= fields.Length || !TryParseFrameInterval(fields, frameColumn, out ms, benchmark)) continue;
                        string swapChain = fields[swapChainColumn].Trim().Trim('"');
                        if (swapChain.Length == 0) continue;
                        statistics.Add(swapChain, ms);
                        receivedFrames = true;
                    }
                    if (receivedFrames)
                    {
                        hasFrameData = true;
                        Action<FrameMetrics> updated = Updated;
                        if (updated != null) updated(statistics.Snapshot());
                    }
                }
                if (process != null && process.HasExited)
                {
                    timer.Stop();
                    if (!hasFrameData)
                        ReportFailure("PresentMon exited before producing frame data. Windows may have denied ETW access.");
                    if (benchmark)
                    {
                        FrameMetrics result = statistics.Snapshot();
                        bool completed = process.ExitCode == 0 && elapsed.Elapsed.TotalSeconds >= BenchmarkDelaySeconds + BenchmarkSeconds - 1 &&
                            result != null && result.Frames >= 120 && result.SampleSeconds >= 57 && result.SampleSeconds <= 63;
                        Action<FrameMetrics> finished = BenchmarkFinished;
                        if (finished != null) finished(completed ? result : null);
                    }
                }
                else if (!hasFrameData && elapsed.Elapsed.TotalSeconds >= NoFrameDataTimeoutSeconds)
                {
                    timer.Stop();
                    try { if (process != null && !process.HasExited) process.Kill(); } catch { }
                    ReportFailure("No frame data arrived within 30 seconds; the rest of the game session will continue without FPS metrics.");
                }
            }
            catch (IOException)
            {
                if (benchmark)
                {
                    timer.Stop();
                    NotifyIncompleteBenchmark();
                }
            }
            catch (Exception ex) { timer.Stop(); ReportFailure(ex.Message); NotifyIncompleteBenchmark(); }
        }

        private void NotifyIncompleteBenchmark()
        {
            Action<FrameMetrics> finished = BenchmarkFinished;
            if (benchmark && finished != null) finished(null);
        }

        private void ReportFailure(string message)
        {
            Action<string> failed = Failed;
            if (failed != null) failed(message);
        }

        internal static bool TryParseFrameInterval(string[] fields, int column, out double milliseconds, bool includeLongFrames = false)
        {
            milliseconds = 0;
            return fields != null && column >= 0 && column < fields.Length &&
                Double.TryParse(fields[column].Trim().Trim('"'), NumberStyles.Float, CultureInfo.InvariantCulture, out milliseconds) &&
                milliseconds > 0 && milliseconds <= (includeLongFrames ? BenchmarkSeconds * 1000 : 1000);
        }

        internal static double HistogramPercentile(long[] histogram, long sampleCount, double percentile)
        {
            if (histogram == null || histogram.Length == 0 || sampleCount <= 0) return 0;
            long target = Math.Max(1, (long)Math.Ceiling(sampleCount * percentile));
            long seen = 0;
            for (int i = 0; i < histogram.Length; i++)
            {
                seen += histogram[i];
                if (seen >= target) return i <= 10000 ? i / 10.0 : 1000 + (i - 10000) * 10.0;
            }
            return 0;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            timer.Stop(); timer.Dispose();
            try { if (process != null && !process.HasExited) process.Kill(); } catch { }
            if (process != null) process.Dispose();
            if (reader != null) reader.Dispose();
            try { if (Directory.Exists(tempDirectory)) Directory.Delete(tempDirectory, true); } catch { }
        }
    }
}
