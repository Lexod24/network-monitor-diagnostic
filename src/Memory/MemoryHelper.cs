using System;

namespace NetworkMonitorApp
{
    internal interface IMemoryHelper : IDisposable
    {
        bool IsConnected { get; }
        void Start();
        MemoryAdminTrimResult Trim(int current, int foreground, bool fullScreen, MemoryProcessSnapshot[] candidates);
    }

    internal sealed class MemoryHelper : IMemoryHelper
    {
        private readonly MemoryAdminHelperClient client = new MemoryAdminHelperClient();
        public bool IsConnected { get { return client.IsConnected; } }
        public void Start() { client.Start(); }
        public void Dispose() { client.Dispose(); }
        public MemoryAdminTrimResult Trim(int current, int foreground, bool fullScreen, MemoryProcessSnapshot[] candidates)
        {
            return client.Trim(current, foreground, fullScreen, candidates);
        }
    }
}
