using System;
using System.Collections.Generic;
using NewIEMod.Core;

namespace NewIEMod
{
    // Presentation and risk checks only. These never consume or restore a charge.
    internal static class WatcherMagicRules
    {
        internal static string Balance(int remaining, int max)
        {
            if (max == int.MaxValue) return "Unlimited";
            if (max <= 0) return "No uses";
            return remaining <= 0 ? "Exhausted (0/" + max + ")" : remaining + "/" + max;
        }

        internal static string Recovery(SpellResourceMode mode, EncounterSpellSchedule schedule, int tier, int level)
        {
            int threshold = SpellPolicy.EncounterLevels(schedule)[tier - 1];
            if (mode == SpellResourceMode.RewriteRefundAndRecovery) return "After combat, refund outside combat";
            if (mode == SpellResourceMode.BluesTierRecovery && threshold < SpellPolicy.LegacyNeverBeforeLevel)
                return level >= threshold ? "After combat" : "Rest until level " + threshold;
            if (mode == SpellResourceMode.OriginalMasterySchedule && schedule != EncounterSpellSchedule.NoChange)
                return threshold >= SpellPolicy.LegacyNeverBeforeLevel ? "Rest, no new mastery" :
                    "Rest, individual mastery from level " + Math.Max(9,threshold) + " if a slot is free";
            return "Rest, except native mastery";
        }

        // The tier maximum already includes our patch. Subtract only this policy's
        // contribution and re-evaluate the same gate for the base-Intellect comparison.
        internal static string Intellect(IntellectSpellSlotMode rule, int tier, int effective, int baseScore, int table, int max)
        {
            if (rule == IntellectSpellSlotMode.GameDefault || max <= 0 || max == int.MaxValue) return "";
            int bonus = SpellPolicy.IntellectBonusSlots(tier,effective);
            int raw = max - bonus;
            if (rule == IntellectSpellSlotMode.Original ? table <= 0 || table == int.MaxValue : raw <= 0)
                return "No bonus under this rule";
            int atBase = SpellPolicy.AddIntellectSlots(rule,raw,table,tier,baseScore);
            return "+" + bonus + " from INT, next at " + (14L + tier + 4L * bonus) +
                (baseScore == effective ? "" : ", maximum at base INT " + atBase);
        }

        internal static List<int> Excess<T>(T[] items, int limit, Func<T,bool> occupied)
        {
            if (limit < 0) throw new ArgumentOutOfRangeException("limit");
            var result = new List<int>();
            if (items != null)
                for (int i=limit; i<items.Length; ++i) if (occupied(items[i])) result.Add(i);
            return result;
        }

        // One explicitly selected change. Never compact anything else or modify the
        // live array during review. A negative destination means unprepare the source.
        internal static T[] PrepareChange<T>(T[] spells, int limit, int source, int destination) where T : class
        {
            if (spells == null || limit < 4 || limit > 6 || source < limit || source >= spells.Length ||
                destination < -1 || destination >= limit || spells[source] == null)
                throw new ArgumentException("Select an occupied extra preparation and a valid destination.");
            var next = (T[])spells.Clone();
            if (destination >= 0) next[destination] = next[source];
            next[source] = null;
            return next;
        }

        internal static bool SameChapter<T>(T[] current, T[] expected) where T : class
        {
            if (current == null || expected == null || current.Length != expected.Length) return false;
            for (int i=0; i<current.Length; ++i)
                if (!ReferenceEquals(current[i],expected[i])) return false;
            return true;
        }

        internal static bool CanReduce(int books, int overflow, int unreadable, bool title, bool loading, bool inGame, bool inCombat)
        {
            return !loading && !inCombat && overflow == 0 && unreadable == 0 &&
                ((title && !inGame) || (!title && inGame && books > 0));
        }

        internal static string ReviewContext(Guid owner, int loads, bool title, bool enabled, int capacity)
        {
            // Only compare captured contexts. A live property evaluated twice can
            // make both sides of a review appear to belong to a new save.
            return owner.ToString("N")+"|"+loads+"|"+title+"|"+enabled+"|"+capacity;
        }
    }
}
