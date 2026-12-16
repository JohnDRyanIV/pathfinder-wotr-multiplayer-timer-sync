using System.Collections.Generic;
using WOTRMultiplayer.Entities.AreaEffects;
using WOTRMultiplayer.Entities.Units;

namespace WOTRMultiplayer.Entities.Combat
{
    public class NetworkCombatState
    {
        internal List<Networking.Messages.Contracts.MechanicalEvent> Events { get; set; } = [];

        internal int RoundCombatSeed { get; set; }

        internal System.Func<bool> StillCurrent { get; set; }

        public int RoundNumber { get; set; }

        public bool HasSurpriseRound { get; set; }

        public List<NetworkUnit> Units { get; set; } = [];

        public List<NetworkAreaEffect> AreaEffects { get; set; } = [];
    }
}
