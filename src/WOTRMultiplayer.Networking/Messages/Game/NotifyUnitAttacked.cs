using ProtoBuf;
using WOTRMultiplayer.Logging.Attributes;
using WOTRMultiplayer.Networking.Messages.Contracts;

namespace WOTRMultiplayer.Networking.Messages.Game
{
    [ProtoContract]
    [MessageType((int)MessageTypes.Game.NotifyUnitAttacked)]
    public class NotifyUnitAttacked : IForwardableMessage
    {
        [ProtoMember(2)]
        public ExitCommandTime Timing { get; set; }

        [ProtoMember(1)]
        [LogMe]
        public NetworkUnitAttack Attack { get; set; }
    }
}
