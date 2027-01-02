using System;

namespace NewIEMod
{
    [Serializable]
    public sealed class GameplayToolsSettings
    {
        public bool ImprovedPartyAI;
        public bool ImprovedEnemyAI;
        public bool TimerFreeSpiritshift;
        public bool RepeatBestiaryXP;
        public GameplayToolsSettings Clone() { return (GameplayToolsSettings)MemberwiseClone(); }
        public void Validate() { }
    }
}
