using System;
using NewIEMod.Core;

namespace NewIEMod
{
    [Serializable]
    public sealed class ProgressionSettings
    {
        public XpProgressionMode ExperienceMode = XpProgressionMode.GameDefault;
        public AdventurerLimitPreset AdventurerLimit = AdventurerLimitPreset.GameDefault;
        public ProgressionSettings Clone() { return (ProgressionSettings)MemberwiseClone(); }
        public void Validate()
        {
            if (!Enum.IsDefined(typeof(XpProgressionMode), ExperienceMode)
                || !Enum.IsDefined(typeof(AdventurerLimitPreset), AdventurerLimit))
                throw new ArgumentOutOfRangeException("Unsupported progression preset.");
        }
    }
}
