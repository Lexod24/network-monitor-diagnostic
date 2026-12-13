using System;
using System.Threading;

namespace NetworkMonitorApp
{
    internal sealed class HardwareRefreshGate
    {
        private int inProgress;

        internal bool TryQueue(Func<WaitCallback, bool> queue, WaitCallback work)
        {
            if (Interlocked.CompareExchange(ref inProgress, 1, 0) != 0) return false;
            bool queued = false;
            try
            {
                queued = queue(work);
                return queued;
            }
            catch (NotSupportedException) { return false; }
            catch (InvalidOperationException) { return false; }
            finally
            {
                // Accepted work owns the gate until its UI callback finishes.
                if (!queued) Complete();
            }
        }

        internal void Complete()
        {
            Interlocked.Exchange(ref inProgress, 0);
        }
    }
}
