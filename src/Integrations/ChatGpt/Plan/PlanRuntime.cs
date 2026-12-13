using System;
using System.Collections.Generic;
using System.Threading;

namespace NetworkMonitorApp
{
    internal interface IPlanRuntime
    {
        DateTime UtcNow { get; }
        IPlanRefreshLock RefreshLock();
        Dictionary<string, object> Validate(string idToken, string keys, string clientId, string nonce, DateTime now);
    }

    internal interface IPlanRefreshLock : IDisposable
    {
        bool WaitOne(int timeout);
        void ReleaseMutex();
    }

    internal sealed class PlanRuntime : IPlanRuntime
    {
        public DateTime UtcNow { get { return DateTime.UtcNow; } }
        public IPlanRefreshLock RefreshLock() { return new RefreshMutex(); }
        public Dictionary<string, object> Validate(string idToken, string keys, string clientId, string nonce, DateTime now)
        {
            return OidcTokenValidator.Validate(idToken, keys, clientId, nonce, now);
        }

        private sealed class RefreshMutex : IPlanRefreshLock
        {
            private readonly Mutex mutex = new Mutex(false, "Local\\NetworkMonitorChatGptRefresh");
            public bool WaitOne(int timeout) { return mutex.WaitOne(timeout); }
            public void ReleaseMutex() { mutex.ReleaseMutex(); }
            public void Dispose() { mutex.Dispose(); }
        }
    }
}
