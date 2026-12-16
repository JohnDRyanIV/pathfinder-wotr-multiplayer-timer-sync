using ProtoBuf;

namespace WOTRMultiplayer.Networking.Messages.Game
{
    [ProtoContract]
    [MessageType((int)MessageTypes.Game.NotifyCombatTurnEnded)]
    public class NotifyCombatTurnEnded
    {
        [ProtoMember(1)]
        public string TurnStamp { get; set; }
    }
}
