namespace NewIEMod
{
    // A quote belongs to one request. Cancellation, replay, a price change or
    // an unexpected callback retires it. The game owns the actual time debit.
    internal sealed class WatcherTravelBudget
    {
        private enum Phase { Prepared, Quoted, Accepted, Closed }
        private Phase phase;
        internal readonly int Seconds, Adjusted;
        internal bool Quoted { get { return phase == Phase.Quoted; } }
        internal bool Closed { get { return phase == Phase.Closed; } }
        private WatcherTravelBudget(int seconds, int adjusted)
        {
            Seconds = seconds;
            Adjusted = adjusted;
        }

        internal static WatcherTravelBudget Prepare(int seconds, int percent)
        {
            if (seconds <= 0 || percent == 100 || percent < 50 || percent > 200 || percent % 25 != 0) return null;
            long scaled = ((long)seconds * percent + 50L) / 100L;
            return scaled <= 0 || scaled > int.MaxValue || scaled == seconds ? null :
                new WatcherTravelBudget(seconds, (int)scaled);
        }

        internal bool Quote(bool matches, int seconds)
        {
            phase = phase == Phase.Prepared && matches && seconds == Seconds ? Phase.Quoted : Phase.Closed;
            return Quoted;
        }

        internal void Confirm(bool accepted)
        {
            phase = Quoted && accepted ? Phase.Accepted : Phase.Closed;
        }

        internal bool Spend(bool matches, int seconds)
        {
            bool valid = phase == Phase.Accepted && matches && seconds == Seconds;
            phase = Phase.Closed;
            return valid;
        }
    }
}
