using UnityEngine;
namespace NewIEMod
{
    public static partial class AbilityFeatures
    {
        private static readonly string[] DurationOptions = {"Native","10 s","20 s","30 s","45 s","60 s","90 s","120 s"};
        private static readonly string[] LocalDurationOptions = {"Use global","Native","10 s","20 s","30 s","45 s","60 s","90 s","120 s"};

        // The nine audited item bundles use a same-object Summon.Duration of 20,
        // distinct from GenericAbility.DurationOverride (120). The game reads this
        // field in both SummonCreature and GetDurationString. Existing timers stay intact.
        private static bool TryDuration(FigurineLease lease, int seconds)
        {
            if (lease.DurationConflict) return false;
            var summon = lease.Item.GetComponent<Summon>();
            if (!summon || summon.LifetimeExternallyManaged || (int)summon.SummonType != 2 ||
                (lease.Summon ? (lease.Summon != summon || summon.Duration != lease.Applied) : summon.Duration != 20f))
            {
                lease.DurationConflict = true;
                return false;
            }
            if (lease.Summon) return true;
            lease.Summon = summon;
            lease.Before = summon.Duration;
            lease.Applied = seconds;
            summon.Duration = seconds;
            return true;
        }

        private static string SummonTime(Consumable item)
        {
            var summon = item.GetComponent<Summon>();
            return summon && !summon.LifetimeExternallyManaged && summon.Duration > 0f ?
                "Summon " + summon.Duration.ToString("0.#") + " s" : "Duration unavailable";
        }
    }
}
