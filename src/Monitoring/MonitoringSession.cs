using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace NetworkMonitorApp
{
    internal sealed class MonitoringSession
    {
        private const int MaximumRetainedSessionSamples = 24 * 60 * 60 / 5;
        private const int SessionSamplePruneBatch = 256;
        private readonly object samplesGate = new object();
        private readonly List<Sample> samples = new List<Sample>();
        private bool sessionSamplesTruncated;
        private int sampling;
        private DateTimeOffset nextDnsCheck;
        private readonly List<LoadLatencySessionMarker> loadLatencyMarkers = new List<LoadLatencySessionMarker>();
        private readonly ISampleSource source;

        internal MonitoringSession(ISampleSource source)
        {
            this.source = source;
        }

        internal bool Busy { get { return Interlocked.CompareExchange(ref sampling, 0, 0) != 0; } }
        internal bool Empty { get { lock (samplesGate) return samples.Count == 0; } }

        internal void Clear()
        {
            lock (samplesGate)
            {
                samples.Clear();
                loadLatencyMarkers.Clear();
                sessionSamplesTruncated = false;
            }
        }

        internal void ResetDns() { nextDnsCheck = DateTimeOffset.MinValue; }

        internal void Begin(bool collectEvents)
        {
            source.Begin(source.Now, collectEvents);
        }

        internal void Mark(string kind, string outcome)
        {
            lock (samplesGate)
                loadLatencyMarkers.Add(new LoadLatencySessionMarker { Timestamp = source.Now, Kind = kind, Outcome = outcome });
        }

        internal List<LoadLatencySessionMarker> Markers(out bool truncated)
        {
            lock (samplesGate)
            {
                truncated = sessionSamplesTruncated;
                return new List<LoadLatencySessionMarker>(loadLatencyMarkers);
            }
        }

        internal List<Sample> Snapshot()
        {
            lock (samplesGate) return new List<Sample>(samples);
        }

        internal List<Sample> Chart()
        {
            lock (samplesGate) return samples.Skip(Math.Max(0, samples.Count - 60)).ToList();
        }

        internal Sample DnsSample(Sample sample)
        {
            if (sample.DnsStatus != "NotChecked") return sample;
            lock (samplesGate)
                return samples.LastOrDefault(delegate(Sample item) { return item.DnsStatus != "NotChecked" && item.DnsStatus != "Unavailable"; }) ?? sample;
        }

        internal Sample Capture()
        {
            if (Interlocked.Exchange(ref sampling, 1) != 0) return null;
            Sample sample = null;
            try
            {
                DateTimeOffset now = source.Now;
                bool checkDns = now >= nextDnsCheck;
                if (checkDns) nextDnsCheck = now.AddSeconds(60);

                List<Sample> previous;
                lock (samplesGate)
                    previous = samples.Skip(Math.Max(0, samples.Count - NetworkProbe.LatencySpikeHistorySamples)).ToList();
                sample = source.Capture(previous, now, checkDns);
                AppendSessionSample(sample);
                source.Write(sample);
            }
            catch
            {
                sample = new Sample();
                sample.Timestamp = source.Now;
                sample.WifiState = "Unavailable";
                sample.GatewayPingStatus = "Unavailable";
                sample.InternetPingStatus = "Unavailable";
                sample.HttpsStatus = "Unavailable";
                sample.DnsStatus = "Unavailable";
                sample.Connectivity = "Degraded";
                sample.Events = "ProbeError";
                AppendSessionSample(sample);
                try { source.Write(sample); } catch { }
            }
            finally
            {
                Interlocked.Exchange(ref sampling, 0);
            }

            return sample;
        }

        private void AppendSessionSample(Sample sample)
        {
            lock (samplesGate)
            {
                samples.Add(sample);
                if (samples.Count > MaximumRetainedSessionSamples)
                {
                    int remove = Math.Min(SessionSamplePruneBatch, samples.Count);
                    samples.RemoveRange(0, remove);
                    sessionSamplesTruncated = true;
                }
            }
        }
    }
}
