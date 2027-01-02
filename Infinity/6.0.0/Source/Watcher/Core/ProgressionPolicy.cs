using System;

namespace NewIEMod.Core
{
    public enum XpProgressionMode
    {
        GameDefault, Increase25Percent, BluesIncrease33Percent, Increase50Percent,
        OriginalSquare, RewriteDoubleThresholds
    }

    public enum AdventurerLimitPreset
    {
        GameDefault = 0, Sixteen = 16, TwentyFour = 24, ThirtyTwo = 32, OneHundredTwentyEight = 128
    }

    // Reimplemented from the retained option semantics. XP awards and character levels are not changed here.
    public static class ProgressionPolicy
    {
        public static int ExperienceForLevel(XpProgressionMode mode, int level)
        {
            Validate(mode);
            // Native and historical functions use signed 32-bit arithmetic without an overflow guard.
            // Keep that behavior for their complete input domain; native supported levels are 1 through 16.
            unchecked
            {
                if (mode == XpProgressionMode.OriginalSquare) return (level - 1) * (level - 1) * 1000;
                return (level - 1) * level * Coefficient(mode);
            }
        }
        public static int ExperienceForNextLevel(XpProgressionMode mode, int currentLevel)
        {
            Validate(mode);
            unchecked
            {
                if (mode == XpProgressionMode.OriginalSquare) return currentLevel * currentLevel * 1000;
                return currentLevel * (currentLevel + 1) * Coefficient(mode);
            }
        }
        public static int AdventurerLimit(AdventurerLimitPreset preset, int nativeLimit)
        {
            if (!Enum.IsDefined(typeof(AdventurerLimitPreset), preset)) throw new ArgumentOutOfRangeException("preset");
            return preset == AdventurerLimitPreset.GameDefault ? nativeLimit : (int)preset;
        }
        private static void Validate(XpProgressionMode mode)
        {
            if (!Enum.IsDefined(typeof(XpProgressionMode), mode)) throw new ArgumentOutOfRangeException("mode");
        }
        private static int Coefficient(XpProgressionMode mode)
        {
            switch (mode)
            {
                case XpProgressionMode.Increase25Percent: return 625;
                case XpProgressionMode.BluesIncrease33Percent: return 665;
                case XpProgressionMode.Increase50Percent: return 750;
                case XpProgressionMode.RewriteDoubleThresholds: return 1000;
                default: return 500;
            }
        }
    }
}
