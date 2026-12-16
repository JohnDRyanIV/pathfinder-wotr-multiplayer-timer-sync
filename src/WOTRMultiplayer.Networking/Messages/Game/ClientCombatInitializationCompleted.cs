using ProtoBuf;

namespace WOTRMultiplayer.Networking.Messages.Game
{
    [ProtoContract]
    [MessageType((int)MessageTypes.Game.ClientCombatInitializationCompleted)]
    public class ClientCombatInitializationCompleted
    {
        [ProtoMember(1)]
        public string MechanicalStamp { get; set; }

        [ProtoMember(2)]
        public bool FullAttackDecisions { get; set; }

        [ProtoMember(3)]
        public bool CombatExitRounds { get; set; }
    }
}
