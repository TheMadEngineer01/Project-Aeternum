using System;
using NewIEMod.Core;

namespace NewIEMod
{
    [Serializable]
    public sealed class ScoutingSettings
    {
        public ScoutingEnemyAwareness EnemyAwareness = ScoutingEnemyAwareness.Basic;
        public bool DisableNonStealthDetectionPenalty;
        public ScoutingSettings Clone() { return (ScoutingSettings)MemberwiseClone(); }
        public void Validate() { ScoutingPolicy.Validate(EnemyAwareness); }
    }
}
