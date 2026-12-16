using System;
using System.Collections.Generic;
using WOTRMultiplayer.Networking.Messages.Contracts;

namespace WOTRMultiplayer.Entities.Combat
{
    // Main thread only. Compare elapsed mechanical time, never absolute clocks
    // from different machines. Waiting leaves ordinary controllers running.
    internal sealed class ExitTimeline
    {
        private readonly string receipt;
        private readonly long origin;
        private readonly Func<bool> current;
        private readonly Func<long> ticks;
        private readonly Func<long> milliseconds;
        private readonly Queue<(ExitCommandTime stamp, Action execute, long start)> pending = new();
        private long sequence, last;
        private bool stopped, polling;

        internal ExitTimeline(string receipt, Func<bool> current, Func<long> ticks, Func<long> milliseconds)
        {
            this.receipt = receipt;
            this.current = current;
            this.ticks = ticks;
            this.milliseconds = milliseconds;
            origin = ticks();
        }

        internal ExitCommandTime Stamp()
        {
            if (!current()) return null;
            var elapsed = ticks() - origin;
            if (elapsed < last) return null;
            last = elapsed;
            return new ExitCommandTime { Receipt = receipt, Sequence = ++sequence, ElapsedTicks = elapsed };
        }

        internal void Admit(ExitCommandTime stamp, Action execute, Action<Action> post, Action<string> trace)
        {
            void Stop(string reason)
            {
                stopped = true;
                pending.Clear();
                trace($"stopped {receipt} {reason}. Reload shared state");
            }

            void Poll()
            {
                while (pending.Count != 0)
                {
                    var item = pending.Peek();
                    long elapsed = ticks() - origin;
                    long wait = milliseconds() - item.start;
                    if (!current() || elapsed < 0 || wait >= 5000)
                    {
                        Stop($"stale or timeout seq={item.stamp.Sequence} waitMs={wait}");
                        return;
                    }
                    if (elapsed < item.stamp.ElapsedTicks)
                    {
                        post(Poll);
                        return;
                    }
                    pending.Dequeue();
                    trace($"issued {receipt} seq={item.stamp.Sequence} due={item.stamp.ElapsedTicks} elapsed={elapsed} waitMs={wait}");
                    try { item.execute(); }
                    catch { Stop("command failed"); throw; }
                }
                polling = false;
            }

            if (stopped || stamp.Receipt != receipt || !current() || stamp.Sequence <= sequence)
            {
                trace($"rejected stale or duplicate {stamp.Receipt} seq={stamp.Sequence}");
                return;
            }
            if (stamp.Sequence != sequence + 1 || stamp.ElapsedTicks < last || pending.Count >= 32)
            {
                Stop($"gap, backwards time or overflow seq={stamp.Sequence}");
                return;
            }
            sequence = stamp.Sequence;
            last = stamp.ElapsedTicks;
            pending.Enqueue((stamp, execute, milliseconds()));
            if (polling) return;
            polling = true;
            Poll();
        }
    }
}
