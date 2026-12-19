using System;
using System.Diagnostics;

namespace NetworkMonitorApp
{
    internal sealed class StopwatchClock : IClock
    {
        private readonly Stopwatch timer = Stopwatch.StartNew();
        public TimeSpan Now { get { return timer.Elapsed; } }
    }
}
