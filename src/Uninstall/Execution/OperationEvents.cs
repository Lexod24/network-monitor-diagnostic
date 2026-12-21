using System;
using System.Collections.Generic;
using System.Threading;

namespace NetworkMonitorApp
{
    internal sealed partial class UninstallOperationGate
    {
        private static readonly Queue<Action> pending = new Queue<Action>();
        private static Action<OperationStatus> listeners;
        private static Thread dispatcher;

        internal static event Action<OperationStatus> StateChanged
        {
            add
            {
                lock (Sync)
                {
                    if (closingGate) return;
                    if (dispatcher == null)
                    {
                        dispatcher = new Thread(Dispatch) { IsBackground = true };
                        dispatcher.Start();
                    }
                    listeners += value;
                }
            }
            remove { lock (Sync) listeners -= value; }
        }

        private static void Notify(OperationStatus item)
        {
            if (!Monitor.IsEntered(Sync)) throw new SynchronizationLockException();
            var subscribers = listeners;
            if (subscribers == null) return;
            if (pending.Count == 128) pending.Dequeue();
            pending.Enqueue(() =>
            {
                foreach (Action<OperationStatus> subscriber in subscribers.GetInvocationList())
                {
                    lock (Sync) if (dispatcher != Thread.CurrentThread) return;
                    try { subscriber(item); }
                    catch (Exception e)
                    {
                        if (e is OutOfMemoryException || e is StackOverflowException ||
                            e is AccessViolationException || e is ThreadAbortException) throw;
                    }
                }
            });
            Monitor.Pulse(Sync);
        }

        private static void Dispatch()
        {
            while (true)
            {
                Action deliver;
                lock (Sync)
                {
                    while (pending.Count == 0 && dispatcher == Thread.CurrentThread) Monitor.Wait(Sync);
                    if (dispatcher != Thread.CurrentThread) return;
                    deliver = pending.Dequeue();
                }
                deliver();
            }
        }
    }
}
