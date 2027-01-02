using System;

namespace NewIEMod
{
    internal static class WatcherSpeedPolicy
    {
        // Entry zero delegates to the game. The old exploration profile remains a
        // multiplier when no override is selected for a native slow or fast mode.
        internal static readonly float[] Fast = { 0f, 1f, 1.5f, 2f, 3f, 4f, 5f, 6f, 8f, 10f };
        internal static readonly float[] Slow = { 0f, .1f, .16f, .25f, .5f, .75f, 1f };
        internal static readonly float[] Combat = { 0f, .25f, .5f, .75f, 1f, 1.25f, 1.5f, 1.75f, 2f };
        internal static readonly float[] Explore = { .25f, .5f, .75f, 1f, 1.5f, 2f, 3f, 4f, 5f };

        internal static int Index(int choice, float[] values)
        { return choice >= 0 && choice < values.Length ? choice : 0; }

        internal static float CombatRate(float rate, float normal, int choice, bool protectedClock)
        {
            if (protectedClock || !(rate > 0) || rate != normal || Single.IsInfinity(rate)) return rate;
            float selected = Combat[Index(choice,Combat)];
            return selected > 0 ? selected : rate;
        }

        internal static float TravelRate(float rate, float normal, float fast, float slow, float multiplier,
            int fastChoice, int slowChoice, bool protectedClock)
        {
            if (protectedClock || !(rate > 0) || Single.IsInfinity(rate) || !(normal > 0) ||
                !(multiplier >= .25f && multiplier <= 5f)) return rate;
            if (rate == fast && fast > normal)
            {
                float selected = Fast[Index(fastChoice,Fast)];
                return selected > 0 ? selected : Math.Min(10f,rate * multiplier);
            }
            if (rate == slow && slow < normal)
            {
                float selected = Slow[Index(slowChoice,Slow)];
                return selected > 0 ? selected : Math.Max(.1f,rate * multiplier);
            }
            // A custom native speed (including another mod's selection) is not a preset.
            return rate == normal ? Math.Min(5f,rate * multiplier) : rate;
        }
    }
}
