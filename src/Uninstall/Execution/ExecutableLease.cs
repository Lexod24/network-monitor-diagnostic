using System;
using System.Threading;

namespace NetworkMonitorApp
{
    internal sealed class ExecutableLease : IDisposable
    {
        internal readonly string Path;
        internal readonly ExecutableIdentity Identity;
        private Action release;

        internal ExecutableLease(string path, ExecutableIdentity identity, Action release)
        {
            Path = path;
            Identity = identity;
            this.release = release;
        }

        internal bool IsOpen { get { return Volatile.Read(ref release) != null; } }

        public void Dispose()
        {
            var close = Interlocked.Exchange(ref release, null);
            if (close != null) close();
        }
    }
}
