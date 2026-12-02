using System;

namespace NewIEMod
{
    [Serializable]
    public sealed class AbilityUseSettings
    {
        public bool AllowCombatOnlyAbilitiesOutsideCombat;
        public AbilityUseSettings Clone() { return (AbilityUseSettings)MemberwiseClone(); }
        public void Validate() { /* The sole setting is a Boolean; both values are supported. */ }
    }
}
