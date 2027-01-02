using System;
using NewIEMod.Core;

namespace NewIEMod
{
    [Serializable]
    public sealed class SpellSettings
    {
        public SpellResourceMode ResourceMode = SpellResourceMode.GameDefault;
        public EncounterSpellSchedule EncounterSchedule = EncounterSpellSchedule.NoChange;
        public CipherFocusMode FocusMode = CipherFocusMode.GameDefault;
        public CipherStartingFocus StartingFocus = CipherStartingFocus.Quarter;
        public IntellectSpellSlotMode IntellectSlots = IntellectSpellSlotMode.GameDefault;
        public SpellSettings Clone() { return (SpellSettings)MemberwiseClone(); }
        public void Validate()
        {
            SpellPolicy.Validate(ResourceMode); SpellPolicy.Validate(EncounterSchedule);
            SpellPolicy.Validate(FocusMode); SpellPolicy.Validate(StartingFocus); SpellPolicy.Validate(IntellectSlots);
        }
    }
}
