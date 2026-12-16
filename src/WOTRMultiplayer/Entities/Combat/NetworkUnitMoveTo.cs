using System.Collections.Generic;

namespace WOTRMultiplayer.Entities.Combat
{
    public class NetworkUnitMoveTo
    {
        internal System.Action<System.Action> Schedule { get; set; }

        internal System.Func<bool> StillCurrent { get; set; }

        public string InitiatorUnitId { get; set; }

        public NetworkVector3 Position { get; set; }

        public List<NetworkVector3> VectorPath { get; set; } = [];

        public NetworkVector3 Destination { get; set; }

        public string MovementLimit { get; set; }

        public float? Orientation { get; set; }

        public float MovementDelay { get; set; }

        public string AttackMode { get; set; }

        public float? SpeedLimit { get; set; }

        public bool ApplySpeedLimitInCombat { get; set; }
    }
}
