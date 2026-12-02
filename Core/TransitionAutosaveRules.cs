using System;

namespace NewIEMod
{
    // Preserve the three shipped XML names and values. Historical blanket disable is a separate opt-in.
    public enum TransitionAutosavePolicy
    {
        Original = 0,
        BeforeTransition = 1,
        Disabled = 2,
        AfterTransition15Minutes = 3,
        AfterTransition30Minutes = 4,
        BeforeTransition15Minutes = 5,
        BeforeTransition30Minutes = 6,
        LegacyDisableAutosave = 7
    }
}

namespace NewIEMod.Core
{
    public enum TransitionAutosaveAction { Native, Save, Suppress, Fallback }

    // Pure policy decisions: the adapter supplies native Iron state, durable confirmation, and elapsed time.
    public static class TransitionAutosaveRules
    {
        public static int MinimumIntervalMinutes(TransitionAutosavePolicy policy)
        {
            switch (policy)
            {
                case TransitionAutosavePolicy.Original:
                case TransitionAutosavePolicy.BeforeTransition: return 0;
                case TransitionAutosavePolicy.AfterTransition15Minutes:
                case TransitionAutosavePolicy.BeforeTransition15Minutes: return 15;
                case TransitionAutosavePolicy.AfterTransition30Minutes:
                case TransitionAutosavePolicy.BeforeTransition30Minutes: return 30;
                case TransitionAutosavePolicy.Disabled:
                case TransitionAutosavePolicy.LegacyDisableAutosave: return -1;
                default: throw new ArgumentOutOfRangeException("policy");
            }
        }

        public static bool SavesBeforeTransition(TransitionAutosavePolicy policy)
        {
            MinimumIntervalMinutes(policy);
            return policy == TransitionAutosavePolicy.BeforeTransition || policy == TransitionAutosavePolicy.BeforeTransition15Minutes
                || policy == TransitionAutosavePolicy.BeforeTransition30Minutes;
        }

        public static TransitionAutosaveAction AfterTransition(TransitionAutosavePolicy policy, bool trialOfIron,
            bool confirmedBeforeAtDestination, bool cooldownSkippedBeforeAtDestination, bool cooldownDue)
        {
            MinimumIntervalMinutes(policy);
            if (policy == TransitionAutosavePolicy.LegacyDisableAutosave) return TransitionAutosaveAction.Suppress;
            if (trialOfIron || policy == TransitionAutosavePolicy.Original) return TransitionAutosaveAction.Native;
            if (policy == TransitionAutosavePolicy.Disabled) return TransitionAutosaveAction.Suppress;
            if (SavesBeforeTransition(policy))
                return confirmedBeforeAtDestination || cooldownSkippedBeforeAtDestination ? TransitionAutosaveAction.Suppress : TransitionAutosaveAction.Fallback;
            return cooldownDue ? TransitionAutosaveAction.Save : TransitionAutosaveAction.Suppress;
        }
    }

    // A session starts eligible. Failed captures/writes do not consume the interval. UTC avoids DST jumps;
    // a clock moving backwards cannot make a timed save eligible until the confirmed timestamp is reached.
    public sealed class TransitionAutosaveCooldown
    {
        public DateTime? LastConfirmedUtc { get; private set; }

        public bool IsDue(int intervalMinutes, DateTime utcNow)
        {
            RequireUtc(utcNow);
            if (intervalMinutes < -1) throw new ArgumentOutOfRangeException("intervalMinutes");
            if (intervalMinutes < 0) return false;
            if (intervalMinutes == 0 || !LastConfirmedUtc.HasValue) return true;
            return utcNow >= LastConfirmedUtc.Value && (utcNow - LastConfirmedUtc.Value).TotalMinutes >= intervalMinutes;
        }

        public void RecordSaveResult(DateTime utcNow, bool durablyConfirmed)
        {
            RequireUtc(utcNow);
            if (durablyConfirmed) LastConfirmedUtc = utcNow;
        }

        public void Reset() { LastConfirmedUtc = null; }

        private static void RequireUtc(DateTime value)
        {
            if (value.Kind != DateTimeKind.Utc) throw new ArgumentException("A UTC wall-clock timestamp is required.", "utcNow");
        }
    }
}
