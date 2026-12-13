using System;
using System.Diagnostics;
using System.IO;

namespace NetworkMonitorApp
{
    internal interface IGameRuntime
    {
        DateTimeOffset Now { get; }
        void Restart();
        void Stop();
        TimeSpan Elapsed { get; }
        bool Exists(string path);
        void Launch(string path);
        bool CaptureSupported { get; }
        PresentMonCapture CreateCapture(bool benchmark);
    }

    internal sealed class GameRuntime : IGameRuntime
    {
        private readonly Stopwatch duration = new Stopwatch();
        public DateTimeOffset Now { get { return DateTimeOffset.Now; } }
        public void Restart() { duration.Restart(); }
        public void Stop() { duration.Stop(); }
        public TimeSpan Elapsed { get { return duration.Elapsed; } }
        public bool Exists(string path) { return File.Exists(path); }
        public void Launch(string path)
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(path) });
        }
        public bool CaptureSupported { get { return PresentMonCapture.IsSupported; } }
        public PresentMonCapture CreateCapture(bool benchmark) { return new PresentMonCapture(benchmark); }
    }
}
