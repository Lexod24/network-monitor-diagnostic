using System;
using System.Collections.Generic;

namespace NetworkMonitorApp
{
    internal interface INetworkSnapshot
    {
        string GetNetworkSnapshot(out int? signal, out WifiTelemetry telemetry, out string gateway, out string type);
        void GetTrafficCounters(string gateway, out long? received, out long? sent, out string id);
    }

    internal interface IProbeTransport
    {
        ProbeResult Ping(string address);
        ProbeResult Request(string url);
        List<ProbeResult> Resolve();
    }

    internal interface INetworkEventSource
    {
        List<string> Capture(DateTimeOffset timestamp, out List<WindowsEventObservation> markers);
        string AccessStatus();
    }
}
