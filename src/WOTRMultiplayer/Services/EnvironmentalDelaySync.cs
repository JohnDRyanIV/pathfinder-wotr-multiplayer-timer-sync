using System;
using System.Collections.Generic;
using Microsoft.Extensions.Logging;
using WOTRMultiplayer.Networking.Messages.Game;

namespace WOTRMultiplayer.Services
{
    // One instance per area load. Network callbacks can arrive between game ticks.
    internal sealed class EnvironmentalDelaySync(int areaSeed, Action<string, long> broadcast, ILogger logger = null)
    {
        private readonly ILogger _trace = Environment.GetEnvironmentVariable("WOTR_TRACE_DELAYS") == "1" ? logger : null;
        private readonly Dictionary<string, long> _completed = new();
        private readonly Dictionary<string, long> _received = new();

        public void Receive(NotifyEnvironmentalDelayFinished message)
        {
            if (message.AreaSeed != areaSeed || string.IsNullOrEmpty(message.DelayId))
                return;

            lock (_received)
            {
                _received.TryGetValue(message.DelayId, out var previous);
                if (message.Sequence > previous)
                {
                    _received[message.DelayId] = message.Sequence;
                    _trace?.LogInformation("Delay received {AreaSeed} {DelayId} {Sequence}", areaSeed, message.DelayId, message.Sequence);
                }
            }
        }

        public bool Tick(string id, bool locallyFinished, double timePastMaximum)
        {
            _completed.TryGetValue(id, out var completed);
            bool timedOut = false;
            if (broadcast != null)
            {
                if (!locallyFinished)
                    return false;

                broadcast(id, completed + 1);
            }
            else
            {
                // Use game time so pausing doesn't exhaust the grace period. Count a
                // timeout as consumed so a late packet can't release the next loop.
                lock (_received)
                {
                    _received.TryGetValue(id, out var released);
                    timedOut = released <= completed;
                    if (timedOut && !(locallyFinished && timePastMaximum >= 5))
                        return false;
                }
            }

            _completed[id] = completed + 1;
            _trace?.LogInformation("Delay {Event} {AreaSeed} {DelayId} {Sequence} seconds past maximum {Offset}",
                broadcast != null ? "sent" : timedOut ? "timeout" : "released", areaSeed, id, completed + 1, timePastMaximum);
            return true;
        }
    }
}
