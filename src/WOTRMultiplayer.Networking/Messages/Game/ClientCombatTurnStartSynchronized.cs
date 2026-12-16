using ProtoBuf;
using WOTRMultiplayer.Logging.Attributes;

namespace WOTRMultiplayer.Networking.Messages.Game
{
    [ProtoContract]
    [MessageType((int)MessageTypes.Game.ClientCombatTurnStartSynchronized)]
    public class ClientCombatTurnStartSynchronized
    {
        [ProtoMember(1)]
        [LogMe]
        public string UnitId { get; set; }

        [ProtoMember(3)]
        public string MechanicalStamp { get; set; }
    }
}
