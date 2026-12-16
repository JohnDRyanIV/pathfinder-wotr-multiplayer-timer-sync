using ProtoBuf;
using WOTRMultiplayer.Logging.Attributes;

namespace WOTRMultiplayer.Networking.Messages.Game
{
    // Client request or host approval. Never automatically forward a request.
    [ProtoContract]
    [MessageType((int)MessageTypes.Game.NotifyTurnSpeedUp)]
    public class NotifyTurnSpeedUp
    {
        [ProtoMember(1), LogMe]
        public string UnitId { get; set; }

        [ProtoMember(2), LogMe]
        public int TurnSeed { get; set; }

        [ProtoMember(3), LogMe]
        public int Window { get; set; }
    }
}
