using ProtoBuf;
using WOTRMultiplayer.Logging.Attributes;

namespace WOTRMultiplayer.Networking.Messages.Game
{
    [ProtoContract]
    [MessageType((int)MessageTypes.Game.NotifyEnvironmentalDelayFinished)]
    public class NotifyEnvironmentalDelayFinished
    {
        [ProtoMember(1)]
        public int AreaSeed { get; set; }

        [ProtoMember(2)]
        public string DelayId { get; set; }

        [ProtoMember(3)]
        public long Sequence { get; set; }

        [ProtoMember(4)]
        public long AreaInstance { get; set; }
    }
}
