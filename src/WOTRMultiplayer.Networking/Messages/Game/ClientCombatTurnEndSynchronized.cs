using ProtoBuf;
using WOTRMultiplayer.Logging.Attributes;

namespace WOTRMultiplayer.Networking.Messages.Game
{
    [ProtoContract]
    [MessageType((int)MessageTypes.Game.ClientCombatTurnEndSynchronized)]
    public class ClientCombatTurnEndSynchronized
    {
        [ProtoMember(1)]
        [LogMe]
        public string UnitId { get; set; }

        [ProtoMember(2)]
        [LogMe]
        public long PlayerId { get; set; }
        [ProtoMember(3)]
        public string TurnStamp { get; set; }
    }
}
