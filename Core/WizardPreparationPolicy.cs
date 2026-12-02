using System;

namespace NewIEMod.Core
{
    public static class WizardPreparationPolicy
    {
        public const int NativeSlots = 4;
        public const int MaximumHistoricalBonus = 3;

        public static int Capacity(int bonus)
        {
            if (bonus < 0 || bonus > MaximumHistoricalBonus)
                throw new ArgumentOutOfRangeException("bonus", "The Original, Blues and Rewrite preparation menus support zero through three extra slots.");
            return NativeSlots + bonus;
        }

        // Lowering an editing limit must not silently erase a spell a player prepared.
        // Keep occupied trailing entries; remove empty trailing storage when possible.
        public static T[] ResizePreserving<T>(T[] source, int bonus, Func<T, bool> occupied)
        {
            int capacity = Capacity(bonus);
            if (occupied == null) throw new ArgumentNullException("occupied");
            if (source != null)
                for (int index = source.Length - 1; index >= capacity; index--)
                    if (occupied(source[index])) { capacity = index + 1; break; }
            if (source != null && source.Length == capacity) return source;
            var result = new T[capacity];
            if (source != null) Array.Copy(source, result, Math.Min(source.Length, result.Length));
            return result;
        }

        public static bool IsFull(int preparedCount, int bonus)
        {
            if (preparedCount < 0) throw new ArgumentOutOfRangeException("preparedCount");
            return preparedCount >= Capacity(bonus);
        }
    }
}
