using ProtoBuf;
using WOTRMultiplayer.Logging.Attributes;

namespace WOTRMultiplayer.Networking.Messages.Game
{
    [ProtoContract]
    [MessageType((int)MessageTypes.Game.NotifyCombatTurnStarted)]
    public class NotifyCombatTurnStarted
    {
        [ProtoMember(1)]
        [LogMe]
        public string UnitId { get; set; }

        [ProtoMember(4)]
        public string MechanicalStamp { get; set; }

        [ProtoMember(5)]
        public bool FullAttackDecisions { get; set; }

        [ProtoMember(2)]
        [LogMe]
        public int Round { get; set; }

        [ProtoMember(3)]
        [LogMe]
        public int Seed { get; set; }
    }
}
