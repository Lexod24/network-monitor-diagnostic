using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Threading;

namespace NetworkMonitorApp
{
    // Best effort: the dispatcher and this queue can lose events under load.
    internal sealed class UninstallJournal : IMonitorLog, IDisposable
    {
        private readonly Queue<Action> queue = new Queue<Action>();
        private readonly Thread worker;
        private readonly Action<byte[], DateTime> append;
        private readonly Func<DateTime> utc;
        private bool stopped;
        private int dropped;
        private OperationStatus previous;
        private readonly Stopwatch elapsed = new Stopwatch();

        internal int Pending { get { lock (queue) return queue.Count; } }
        internal int Dropped { get { lock (queue) return dropped; } }

        internal UninstallJournal(Action<byte[], DateTime> append = null, Func<DateTime> utc = null)
        {
            this.append = append ?? new JournalFiles().Append;
            this.utc = utc ?? (() => DateTime.UtcNow);
            worker = new Thread(Drain) { IsBackground = true };
            worker.Start();
            UninstallOperationGate.StateChanged += Changed;
        }

        public void Failed(Guid id)
        {
            Enqueue(() => Write(id, null));
        }

        private void Changed(OperationStatus item)
        {
            Enqueue(() => Write(item.OperationId, item));
        }

        private void Enqueue(Action action)
        {
            lock (queue)
            {
                if (stopped) return;
                if (queue.Count >= 128)
                {
                    dropped++;
                    return;
                }
                queue.Enqueue(action);
                Monitor.Pulse(queue);
            }
        }

        private void Drain()
        {
            while (true)
            {
                Action action;
                lock (queue)
                {
                    while (queue.Count == 0 && !stopped) Monitor.Wait(queue);
                    if (queue.Count == 0) return;
                    action = queue.Dequeue();
                }
                try { action(); }
                catch (Exception e)
                {
                    if (e is OutOfMemoryException || e is StackOverflowException ||
                        e is AccessViolationException || e is ThreadAbortException) throw;
                    Interlocked.Increment(ref dropped);
                }
            }
        }

        private static string Number(int? value)
        {
            return value.HasValue ? value.Value.ToString(CultureInfo.InvariantCulture) : "null";
        }

        private void Write(Guid id, OperationStatus item)
        {
            DateTime now = utc();
            var row = new StringBuilder("{\"OperationId\":\"").Append(id)
                .Append("\",\"Utc\":\"").Append(now.ToString("O", CultureInfo.InvariantCulture)).Append("\"");
            if (item == null) row.Append(",\"Category\":\"MonitorError\"");
            else
            {
                if (previous == null || previous.Generation != item.Generation) elapsed.Restart();
                else if (previous.Sequence + 1 == item.Sequence)
                    row.Append(",\"Previous\":\"").Append(previous.State).Append("\"");
                if (item.Kind.HasValue) row.Append(",\"Kind\":\"").Append(item.Kind.Value).Append("\"");
                row.Append(",\"Sequence\":").Append(item.Sequence.ToString(CultureInfo.InvariantCulture))
                    .Append(",\"State\":\"").Append(item.State).Append("\"")
                    .Append(",\"Category\":\"").Append(item.MonitorFailure).Append("\"")
                    .Append(",\"NativeErrorCode\":").Append(Number(item.NativeErrorCode))
                    .Append(",\"ExitCode\":").Append(Number(item.ExitCode))
                    .Append(",\"MsiInterpretation\":\"").Append(item.MsiInterpretation).Append("\"")
                    .Append(",\"ValidObservations\":").Append(Number(item.ValidObservations))
                    .Append(",\"RebootRequired\":").Append(item.RebootRequired ? "true" : "false")
                    .Append(",\"DurationMs\":").Append(elapsed.ElapsedMilliseconds.ToString(CultureInfo.InvariantCulture));
                if (item.FailureStage.HasValue)
                    row.Append(",\"FailureStage\":\"").Append(item.FailureStage.Value).Append("\"");
                previous = item;
            }
            append(Encoding.UTF8.GetBytes(row.Append("}\n").ToString()), now);
        }

        public void Dispose()
        {
            UninstallOperationGate.StateChanged -= Changed;
            lock (queue)
            {
                stopped = true;
                Monitor.Pulse(queue);
            }
            if (Thread.CurrentThread != worker) worker.Join(1000);
        }
    }
}
