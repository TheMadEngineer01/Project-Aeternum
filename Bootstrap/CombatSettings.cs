using System;
using NewIEMod.Core;

namespace NewIEMod
{
    [Serializable]
    public sealed class CombatSettings
    {
        public bool DisableEngagement = false;
        public bool RemoveMovingRecoveryPenalty = false;
        public FriendlyFirePolicy FriendlyFire = FriendlyFirePolicy.Native;
        public TurnedEnemyPolicy TurnedEnemies = TurnedEnemyPolicy.Native;
        public CombatSettings Clone() { return (CombatSettings)MemberwiseClone(); }
        public void Validate() { CombatPolicy.Validate(FriendlyFire); CombatPolicy.Validate(TurnedEnemies); }
    }
}
