using System;
using System.Collections.Generic;

namespace TickExperiment
{
    // A received decision never counts as a locally executed rule. Use only
    // a sealed host prefix, not the number of attacks the UI predicted.
    internal sealed class CommandFence
    {
        internal enum Result { Hold, Release, Reject, Stop }
        private readonly string id;
        private readonly int deadline;
        private readonly List<string> entered = new List<string>();
        private bool stopped, released;

        internal CommandFence(string id, int deadline)
        {
            this.id = id;
            this.deadline = deadline;
        }

        internal void Rule(string command, int index, string target)
        {
            if (command != id || released || stopped) return;
            if (entered.Count != index || string.IsNullOrEmpty(target)) stopped = true;
            else entered.Add(target);
        }

        internal Result Poll(string command, IReadOnlyList<string> required, int tick,
            bool ended, int pendingImpacts, bool explicitCancel = false)
        {
            if (command != id || released) return Result.Reject;
            if (stopped || tick > deadline || pendingImpacts < 0 || entered.Count > required.Count)
                return Stop();
            for (int i = 0; i < entered.Count; i++)
                if (entered[i] != required[i]) return Stop();
            if (ended && entered.Count != required.Count) return Stop();
            if (entered.Count < required.Count || pendingImpacts != 0 || (!explicitCancel && !ended))
                return Result.Hold;
            released = true;
            return Result.Release;
        }

        private Result Stop()
        {
            stopped = true;
            return Result.Stop;
        }
    }
}
