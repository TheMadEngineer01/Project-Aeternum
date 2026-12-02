using System;

namespace NewIEMod.Core
{
    public enum SpellResourceMode { GameDefault = 0, OriginalMasterySchedule = 1, BluesTierRecovery = 2, RewriteRefundAndRecovery = 3 }
    public enum EncounterSpellSchedule
    {
        NoChange = 0, Levels9And12 = 1, Levels6And9And12 = 2, Levels8And10And12And14 = 3,
        Levels6And9And12And14 = 4, Levels6And8And10And12And14 = 5, Levels4And6And8And10And12And14 = 6,
        BluesLevels4And8And12And16 = 7, AllPerEncounter = 8, AllPerRest = 9
    }
    public enum CipherFocusMode { GameDefault = 0, Original = 1, Rewrite = 2 }
    public enum CipherStartingFocus { Quarter = 0, Half = 1, ThreeQuarter = 2, Full = 3, None = 4 }
    public enum IntellectSpellSlotMode { GameDefault = 0, Original = 1, Rewrite = 2 }

    // Source arithmetic is kept separate from native fields and event timing.
    public static class SpellPolicy
    {
        public const int SpellTierCount = 8;
        public const int LegacyNeverBeforeLevel = 256;
        private static readonly int[][] schedules = {
            new[] { 9, 11, 13 }, new[] { 9, 12 }, new[] { 6, 9, 12 }, new[] { 8, 10, 12, 14 },
            new[] { 6, 9, 12, 14 }, new[] { 6, 8, 10, 12, 14 }, new[] { 4, 6, 8, 10, 12, 14 },
            new[] { 4, 8, 12, 16 }, new[] { 1, 1, 1, 1, 1, 1, 1, 1 }, new int[0]
        };

        public static int[] EncounterLevels(EncounterSpellSchedule schedule)
        {
            Validate(schedule);
            var result = new int[SpellTierCount];
            for (int index = 0; index < result.Length; index++) result[index] = LegacyNeverBeforeLevel;
            Array.Copy(schedules[(int)schedule], result, schedules[(int)schedule].Length);
            return result;
        }
        public static int RecoveryTierMask(EncounterSpellSchedule schedule, int characterLevel)
        {
            int[] levels = EncounterLevels(schedule); int mask = 0;
            // Blues uses raw CharacterStats.Level and breaks at the first locked tier.
            for (int index = 0; index < levels.Length && characterLevel >= levels[index]; index++) mask |= 1 << index;
            return mask;
        }
        public static int IntellectBonusSlots(int spellLevel, int intellect)
        {
            ValidateTier(spellLevel);
            long distance = (long)intellect - (14L + spellLevel);
            return distance < 0 ? 0 : checked((int)(distance / 4L + 1L));
        }
        public static int AddIntellectSlots(IntellectSpellSlotMode mode, int nativeResult, int nativeTableCapacity, int spellLevel, int intellect)
        {
            Validate(mode); ValidateTier(spellLevel);
            if (mode == IntellectSpellSlotMode.GameDefault) return nativeResult;
            int gatedValue = mode == IntellectSpellSlotMode.Original ? nativeTableCapacity : nativeResult;
            if (gatedValue <= 0 || gatedValue == int.MaxValue) return nativeResult;
            return checked(nativeResult + IntellectBonusSlots(spellLevel, intellect));
        }
        public static float OriginalBaseFocus(CipherStartingFocus selection, bool hasOwner, int scaledLevel)
        {
            Validate(selection);
            float level = hasOwner ? (float)scaledLevel * 5f + 10f : 0f;
            float multiplier;
            switch (selection)
            {
                case CipherStartingFocus.Half: multiplier = 1f; break;
                case CipherStartingFocus.ThreeQuarter: multiplier = 1.5f; break;
                case CipherStartingFocus.Full: multiplier = 2f; break;
                case CipherStartingFocus.None: multiplier = 0f; break;
                default: multiplier = .5f; break;
            }
            return level * multiplier;
        }
        public static float OriginalMaximumFocus(CipherStartingFocus selection, bool hasOwner, int rawLevel, int scaledLevel, float maximumBonus)
        {
            Validate(selection); ValidateFinite(maximumBonus);
            float result;
            switch (selection)
            {
                // Preserve the Original raw-Level calculation in these two cases.
                case CipherStartingFocus.ThreeQuarter:
                case CipherStartingFocus.None: result = (hasOwner ? (float)rawLevel * 5f + 10f : 0f) * 2f; break;
                case CipherStartingFocus.Half: result = OriginalBaseFocus(selection, hasOwner, scaledLevel) * 2f; break;
                case CipherStartingFocus.Full: result = OriginalBaseFocus(selection, hasOwner, scaledLevel); break;
                default: result = OriginalBaseFocus(selection, hasOwner, scaledLevel) * 4f; break;
            }
            return result + maximumBonus;
        }
        public static float RewriteStartingFocus(CipherStartingFocus selection, float nativeStarting, float nativeMaximum, float maximumBonus)
        {
            Validate(selection); ValidateFinite(nativeStarting); ValidateFinite(nativeMaximum); ValidateFinite(maximumBonus);
            if (selection == CipherStartingFocus.Quarter) return nativeStarting; // Rewrite Default is the native getter.
            float baseMaximum = nativeMaximum - maximumBonus;
            float result;
            switch (selection)
            {
                case CipherStartingFocus.None: result = 0f; break;
                case CipherStartingFocus.Half: result = baseMaximum / 2f; break;
                case CipherStartingFocus.ThreeQuarter: result = baseMaximum * 3f / 4f; break;
                default: result = baseMaximum; break;
            }
            return result + maximumBonus;
        }
        public static bool NativeCounterIncrementWasConsumed(int before, int after)
        { return before >= 0 && before < int.MaxValue && after == before + 1; }
        public static void Validate(SpellResourceMode value) { Defined(typeof(SpellResourceMode), value); }
        public static void Validate(EncounterSpellSchedule value) { Defined(typeof(EncounterSpellSchedule), value); }
        public static void Validate(CipherFocusMode value) { Defined(typeof(CipherFocusMode), value); }
        public static void Validate(CipherStartingFocus value) { Defined(typeof(CipherStartingFocus), value); }
        public static void Validate(IntellectSpellSlotMode value) { Defined(typeof(IntellectSpellSlotMode), value); }
        private static void Defined(Type type, object value)
        { if (!Enum.IsDefined(type, value)) throw new ArgumentOutOfRangeException("value", "Unsupported spell policy."); }
        private static void ValidateTier(int spellLevel)
        { if (spellLevel < 1 || spellLevel > SpellTierCount) throw new ArgumentOutOfRangeException("spellLevel"); }
        private static void ValidateFinite(float value)
        { if (Single.IsNaN(value) || Single.IsInfinity(value)) throw new ArgumentOutOfRangeException("value", "A finite native focus value is required."); }
    }
}
