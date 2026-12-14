using ProtoBuf;
using WOTRMultiplayer.Logging.Attributes;

namespace WOTRMultiplayer.Networking.Messages.Game
{
    [ProtoContract]
    [MessageType((int)MessageTypes.Game.NotifyAreaLoadingCompleted)]
    public class NotifyAreaLoadingCompleted
    {
        [ProtoMember(1)]
        [LogMe]
        public int AreaSeed { get; set; }

        [ProtoMember(2)]
        public long AreaInstance { get; set; }

        [ProtoMember(3)]
        public int LoadedSaveSeed { get; set; }

        [ProtoMember(4)]
        public string AreaId { get; set; }
    }
}
