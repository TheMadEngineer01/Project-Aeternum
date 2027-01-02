using System;
using NewIEMod.Core;

namespace NewIEMod
{
    [Serializable]
    public sealed class WizardSettings
    {
        public int BonusPreparationSlots = 0;
        public WizardSettings Clone() { return (WizardSettings)MemberwiseClone(); }
        public void Validate() { WizardPreparationPolicy.Capacity(BonusPreparationSlots); }
    }
}
