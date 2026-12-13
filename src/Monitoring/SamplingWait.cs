using System;
using System.Threading;
using System.Threading.Tasks;

namespace NetworkMonitorApp
{
    internal interface ISamplingDelay
    {
        void Sleep(int milliseconds);
        Task Delay(int milliseconds);
    }

    internal sealed class SamplingWait
    {
        private readonly ISamplingDelay delay;

        internal SamplingWait(ISamplingDelay delay) { this.delay = delay; }

        internal void BeforeReport(Func<bool> busy)
        {
            int wait = 0;
            while (busy() && wait < 12000)
            {
                delay.Sleep(100);
                wait += 100;
            }
        }

        internal async Task<bool> BeforeLoadTest(Func<bool> busy)
        {
            int wait = 0;
            while (busy() && wait < 30000)
            {
                await delay.Delay(100);
                wait += 100;
            }
            return !busy();
        }
    }

    internal sealed class SystemSamplingDelay : ISamplingDelay
    {
        public void Sleep(int milliseconds) { Thread.Sleep(milliseconds); }
        public Task Delay(int milliseconds) { return Task.Delay(milliseconds); }
    }
}
