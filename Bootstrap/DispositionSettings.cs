using System;

namespace NewIEMod
{
    public enum NPCDispositionScope { Native, PartyMembers, HistoricalAllNPCs }
    public enum PalleginaDispositionRules { Native, Custom }

    [Serializable]
    public sealed class DispositionSettings
    {
        public NPCDispositionScope NPCBonuses = NPCDispositionScope.Native;
        public PalleginaDispositionRules PalleginaRules = PalleginaDispositionRules.Native;
        // Dormant selections preserve the original options' zero-valued defaults.
        // They have no effect while PalleginaRules is Native.
        public Disposition.Axis Favored1 = Disposition.Axis.Benevolent;
        public Disposition.Axis Favored2 = Disposition.Axis.Benevolent;
        public Disposition.Axis Disfavored1 = Disposition.Axis.Benevolent;
        public Disposition.Axis Disfavored2 = Disposition.Axis.Benevolent;

        public void Validate()
        {
            if (!Enum.IsDefined(typeof(NPCDispositionScope), NPCBonuses)
                || !Enum.IsDefined(typeof(PalleginaDispositionRules), PalleginaRules)
                || !Enum.IsDefined(typeof(Disposition.Axis), Favored1)
                || !Enum.IsDefined(typeof(Disposition.Axis), Favored2)
                || !Enum.IsDefined(typeof(Disposition.Axis), Disfavored1)
                || !Enum.IsDefined(typeof(Disposition.Axis), Disfavored2))
                throw new InvalidOperationException("Invalid disposition scope, order rule or personality axis.");
        }

        public DispositionSettings Clone()
        {
            Validate();
            return new DispositionSettings { NPCBonuses = NPCBonuses, PalleginaRules = PalleginaRules,
                Favored1 = Favored1, Favored2 = Favored2, Disfavored1 = Disfavored1, Disfavored2 = Disfavored2 };
        }
    }
}
