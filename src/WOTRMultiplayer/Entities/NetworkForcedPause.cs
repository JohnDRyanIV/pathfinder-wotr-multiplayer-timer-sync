using System;
using System.Collections.Generic;

namespace WOTRMultiplayer.Entities
{
    public class NetworkForcedPause
    {
        public NetworkForcedPauseReason Reason { get; set; }

        public HashSet<long> ReadyPlayers { get; set; } = [];

        public TimeSpan? RemovalDelay { get; set; }

        // Generic pause acknowledgments must never count as area readiness.
        internal HashSet<long> AreaReadyPlayers { get; } = [];

        public bool IsLifting { get; set; }
    }
}
