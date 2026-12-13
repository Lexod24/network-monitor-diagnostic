using System;

namespace NetworkMonitorApp
{
    internal interface IDiagnosticEventContext
    {
        string AccessKey();
        DateTimeOffset LocalTime(DateTimeOffset timestamp);
    }

    internal sealed class WindowsDiagnosticEventContext : IDiagnosticEventContext
    {
        public string AccessKey()
        {
            return WindowsNetworkEvents.AccessStatusKey(WindowsNetworkEvents.EnabledThisSession,
                WindowsNetworkEvents.AccessDeniedThisSession, WindowsNetworkEvents.ReadableThisSession);
        }

        public DateTimeOffset LocalTime(DateTimeOffset timestamp)
        {
            return timestamp.ToLocalTime();
        }
    }
}
