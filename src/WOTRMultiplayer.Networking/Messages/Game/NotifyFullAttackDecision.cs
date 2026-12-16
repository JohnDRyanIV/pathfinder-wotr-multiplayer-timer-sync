using ProtoBuf;
using WOTRMultiplayer.Logging.Attributes;

namespace WOTRMultiplayer.Networking.Messages.Game
{
    // Only the host publishes committed targets. Never forward a client packet.
    [ProtoContract]
    [MessageType((int)MessageTypes.Game.NotifyFullAttackDecision)]
    public class NotifyFullAttackDecision
    {
        [ProtoMember(1)] public string Stamp { get; set; }
        [ProtoMember(2)] public int Seed { get; set; }
        [ProtoMember(3), LogMe] public string UnitId { get; set; }
        [ProtoMember(4), LogMe] public int Command { get; set; }
        [ProtoMember(5)] public string InitialTarget { get; set; }
        [ProtoMember(6)] public int Count { get; set; }
        [ProtoMember(7), LogMe] public int Index { get; set; }
        [ProtoMember(8), LogMe] public string TargetId { get; set; }
        [ProtoMember(9), LogMe] public bool Stop { get; set; }
        [ProtoMember(10)] public bool PreviousDead { get; set; }
        [ProtoMember(11)] public string PreviousTarget { get; set; }
    }
}
