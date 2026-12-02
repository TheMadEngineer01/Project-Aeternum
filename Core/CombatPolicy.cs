using System;
using System.Collections.Generic;

namespace NewIEMod.Core
{
    public enum FriendlyFirePolicy { Native = 0, OriginalAndBlues = 1, Rewrite = 2 }
    public enum TurnedEnemyPolicy { Native = 0, Original = 1, Blues = 2, Rewrite = 3 }

    public static class CombatPolicy
    {
        public static void Validate(FriendlyFirePolicy value)
        { if (value < FriendlyFirePolicy.Native || value > FriendlyFirePolicy.Rewrite) throw new ArgumentOutOfRangeException("value"); }
        public static void Validate(TurnedEnemyPolicy value)
        { if (value < TurnedEnemyPolicy.Native || value > TurnedEnemyPolicy.Rewrite) throw new ArgumentOutOfRangeException("value"); }
        public static bool ReplacesTargetPredicates(TurnedEnemyPolicy value)
        { Validate(value); return value == TurnedEnemyPolicy.Original || value == TurnedEnemyPolicy.Blues; }
        public static bool Hostile(TurnedEnemyPolicy value, bool targetHostile, bool casterHostile, bool hasAI, bool originallyHostile)
        { Validate(value); return targetHostile || casterHostile || (value != TurnedEnemyPolicy.Native && hasAI && originallyHostile); }
        public static bool Friendly(TurnedEnemyPolicy value, bool targetFriendly, bool casterFriendly, bool hasAI, bool hasCasterFaction, bool originallyFriendly)
        {
            Validate(value);
            if (value != TurnedEnemyPolicy.Native && hasAI && hasCasterFaction && !originallyFriendly) return false;
            return targetFriendly || casterFriendly;
        }
        public static bool KeepAreaTarget(FriendlyFirePolicy value, bool allTargets, bool friendly, bool neutral, bool hostile, bool nativeHostileEligible)
        {
            Validate(value);
            if (!allTargets || value == FriendlyFirePolicy.Native) return true;
            return value == FriendlyFirePolicy.OriginalAndBlues ? nativeHostileEligible || !friendly : (!friendly && !neutral) || hostile;
        }
        public static bool ProtectHit(FriendlyFirePolicy value, bool friendly, bool neutral)
        { Validate(value); return value == FriendlyFirePolicy.OriginalAndBlues ? friendly : value == FriendlyFirePolicy.Rewrite && (friendly || neutral); }
        public static bool ProtectTrap(FriendlyFirePolicy value, bool playerOwned, bool victimParty, bool ownerFriendly, bool victimNeutral)
        {
            Validate(value);
            return value == FriendlyFirePolicy.OriginalAndBlues ? playerOwned && victimParty
                : value == FriendlyFirePolicy.Rewrite && (ownerFriendly || victimNeutral);
        }
        // Rewrite's two independent additions can add a hostile actor twice. Retain its membership
        // semantics while dispatching each native target once, in the original native order.
        public static List<T> FilterDistinct<T>(IEnumerable<T> values, Func<T, bool> keep)
        {
            if (values == null || keep == null) throw new ArgumentNullException(values == null ? "values" : "keep");
            var seen = new HashSet<T>(); var result = new List<T>();
            foreach (T value in values) if (keep(value) && seen.Add(value)) result.Add(value);
            return result;
        }
    }
}
