using System.Collections.Generic;

namespace WOTRMultiplayer.Entities.Combat
{
    public class NetworkUnitAttack
    {
        internal System.Action<System.Action> Schedule { get; set; }

        internal System.Func<bool> StillCurrent { get; set; }

        public string InitiatorUnitId { get; set; }

        public string TargetUnitId { get; set; }

        public bool IsFullAttack { get; set; }

        public bool IsSingleAttack { get; set; }

        public bool IsCharge { get; set; }

        public List<NetworkVector3> VectorPath { get; set; }

        public string MovementLimit { get; set; }
    }
}
