using System.Collections.Generic;
using ProtoBuf;

namespace WOTRMultiplayer.Networking.Messages.Contracts
{
    [ProtoContract]
    public class MechanicalBatch
    {
        [ProtoMember(1)] public long AreaInstance { get; set; }
        [ProtoMember(2)] public int SaveSeed { get; set; }
        [ProtoMember(3)] public int CombatSeed { get; set; }
        [ProtoMember(4)] public string TurnUnit { get; set; }
        [ProtoMember(5)] public long Boundary { get; set; }
        [ProtoMember(6)] public long Through { get; set; }
        [ProtoMember(7)] public List<MechanicalEvent> Events { get; set; } = [];
    }

    [ProtoContract]
    public class MechanicalEvent
    {
        public const int AreaRound = 1;

        [ProtoMember(1)] public long Sequence { get; set; }
        [ProtoMember(2)] public int Kind { get; set; }
        [ProtoMember(3)] public string SourceId { get; set; }
        [ProtoMember(4)] public string BlueprintId { get; set; }
        [ProtoMember(5)] public List<string> Targets { get; set; } = [];
    }
}
