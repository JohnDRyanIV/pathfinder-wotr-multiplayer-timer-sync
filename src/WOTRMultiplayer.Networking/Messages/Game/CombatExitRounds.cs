using ProtoBuf;
using WOTRMultiplayer.Networking.Messages.Contracts;

namespace WOTRMultiplayer.Networking.Messages.Game
{
    [ProtoContract]
    [MessageType((int)MessageTypes.Game.NotifyCombatExitRounds)]
    public class NotifyCombatExitRounds
    {
        [ProtoMember(1)] public MechanicalBatch Batch { get; set; }
        [ProtoMember(2)] public string Receipt { get; set; }
    }

    [ProtoContract]
    [MessageType((int)MessageTypes.Game.ClientCombatExitRoundsProcessed)]
    public class ClientCombatExitRoundsProcessed
    {
        [ProtoMember(1)] public string Receipt { get; set; }
        [ProtoMember(2)] public bool Completed { get; set; }
    }
}
