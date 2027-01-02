using System;

namespace NewIEMod
{
    internal static class WatcherSaveClock
    {
        // SaveGameInfo.Save records DateTime.Now. Deserialized entries can lose
        // the Kind flag while retaining their original local clock fields.
        internal static DateTime Local(DateTime stamp)
        {
            if (stamp.Kind == DateTimeKind.Utc) return stamp.ToLocalTime();
            return stamp.Kind == DateTimeKind.Local ? stamp : DateTime.SpecifyKind(stamp, DateTimeKind.Local);
        }

        internal static DateTime Utc(DateTime stamp)
        {
            return stamp.Kind == DateTimeKind.Utc ? stamp : Local(stamp).ToUniversalTime();
        }

        internal static string Describe(DateTime stamp, DateTime nowUtc)
        {
            var elapsed = nowUtc - Utc(stamp);
            return Local(stamp).ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture)
                + "   ·   " + (elapsed.Ticks < 0 ? "Check clock" : (elapsed.Ticks / TimeSpan.TicksPerMinute) + " min ago");
        }
    }

    [Serializable]
    public sealed class WatcherSaveOptions
    {
        public int Minutes;
        public bool AfterCombat, AfterDialogue, BeforeChanges;
        internal int Interval { get { return Minutes >= 1 && Minutes <= 120 ? Minutes : 0; } }
    }

    // No event carries across a character load. Debounce only while ready and
    // combine simultaneous requests into a single native rotating autosave.
    internal sealed class WatcherSavePolicy
    {
        Guid owner;
        int load, interval;
        bool combat, talking, pendingCombat, pendingDialogue;
        float due, stable;
        internal void Clear() { owner = Guid.Empty; pendingCombat = pendingDialogue = false; }
        internal static bool AllowNative(bool historical,bool consent) { return !historical || !consent; }
        internal bool Step(WatcherSaveOptions prefs, Guid session, int generation, float now,
            bool fighting, bool conversation, bool allowed)
        {
            if (session == Guid.Empty || prefs == null) { Clear(); return false; }
            if (session != owner || generation != load || interval != prefs.Interval)
            {
                owner = session; load = generation; interval = prefs.Interval;
                due = now + interval * 60f;
                pendingCombat = pendingDialogue = false; combat = fighting; talking = conversation;
                stable = now + 3f;
            }
            pendingCombat = prefs.AfterCombat && (pendingCombat || combat && !fighting);
            pendingDialogue = prefs.AfterDialogue && (pendingDialogue || talking && !conversation);
            combat = fighting; talking = conversation;
            if (fighting || conversation || !allowed) { stable = now + 3f; return false; }
            if (now < stable || (!pendingCombat && !pendingDialogue && (interval == 0 || now < due))) return false;
            pendingCombat = pendingDialogue = false; due = now + interval * 60f; stable = now + 5f;
            return true;
        }
    }
}
