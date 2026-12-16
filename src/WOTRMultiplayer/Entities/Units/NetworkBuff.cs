using System;
using WOTRMultiplayer.Entities.Combat;

namespace WOTRMultiplayer.Entities.Units
{
    public class NetworkBuff
    {
        public string Id { get; set; }

        public string BlueprintId { get; set; }

        public string Name { get; set; }

        public bool IsPermanent { get; set; }

        public bool IsHidden { get; set; }

        public TimeSpan TimeLeft { get; set; }

        public long? OverdueTicks { get; set; }

        // TimeLeft clamps every past deadline to zero. Only a matching
        // already-due instance can reuse the host's within-round ordering.
        internal TimeSpan ExistingDuration(string localId, string caster, TimeSpan left, TimeSpan now)
        {
            if (!IsPermanent && TimeLeft == TimeSpan.Zero && left == TimeSpan.Zero &&
                !string.IsNullOrEmpty(Id) && Id == localId && !string.IsNullOrEmpty(caster) && caster == CasterId &&
                OverdueTicks is long age && age > 0 && age <= 6 * TimeSpan.TicksPerSecond && age <= now.Ticks)
                return TimeSpan.FromTicks(-age);
            return TimeLeft;
        }

        public TimeSpan NextTickTime { get; set; }

        public TimeSpan NextResourceSpendingTime { get; set; }

        public string CasterId { get; set; }

        public int Rank { get; set; }

        public string SourceAbilityCasterId { get; set; }

        public NetworkAbility SourceAbility { get; set; }

        public NetworkAbilityParams SourceAbilityParams { get; set; }
    }
}
