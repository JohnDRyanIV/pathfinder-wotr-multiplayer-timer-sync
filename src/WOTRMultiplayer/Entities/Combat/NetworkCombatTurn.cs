using System.Collections.Generic;

namespace WOTRMultiplayer.Entities.Combat
{
    public class NetworkCombatTurn : NetworkCombatTurnBase
    {
        public int? Seed { get; set; }

        internal FullAttackSync Attacks { get; set; }

        internal string SnapshotStamp { get; set; }

        internal string EndStamp => SnapshotStamp == null || !Seed.HasValue ? null :
            System.FormattableString.Invariant($"{SnapshotStamp}/{Seed.Value}/{UnitId?.ToUpperInvariant()}");

        // Previous builds omit the optional end stamp.
        internal bool MatchesEndStamp(string stamp) => stamp == null || stamp == EndStamp;

        // StopSpeedup closes the current command even if a request is in flight.
        internal int SpeedWindow { get; set; }
        internal volatile bool SpeedUp;

        public string UnitId { get; set; }

        public bool IsAI { get; set; }

        public bool IsLocalPlayer { get; set; }

        public bool IsActingInSurpriseRound { get; set; }

        public NetworkCombatTurnStage Stage { get; set; }

        public List<NetworkAIAction> AIActions { get; set; } = [];

        internal HashSet<long> PendingOrderCorrections { get; } = [];

        public HashSet<long> PlayersEndTurnInitialization { get; set; } = [];

        public HashSet<long> PlayersEndTurnSynchronization { get; set; } = [];
    }
}
