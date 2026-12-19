using System.Threading;

namespace NetworkMonitorApp
{
    internal static class UninstallOperationGate
    {
        private static int active;

        internal static bool TryEnter()
        {
            return Interlocked.CompareExchange(ref active, 1, 0) == 0;
        }

        internal static void Exit()
        {
            Interlocked.Exchange(ref active, 0);
        }
    }
}
