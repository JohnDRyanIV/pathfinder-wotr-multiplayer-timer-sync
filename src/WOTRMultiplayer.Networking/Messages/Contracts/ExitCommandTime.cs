using ProtoBuf;

namespace WOTRMultiplayer.Networking.Messages.Contracts
{
    [ProtoContract]
    public sealed class ExitCommandTime
    {
        [ProtoMember(1)] public string Receipt { get; set; }
        [ProtoMember(2)] public long ElapsedTicks { get; set; }
        [ProtoMember(3)] public long Sequence { get; set; }
    }
}
