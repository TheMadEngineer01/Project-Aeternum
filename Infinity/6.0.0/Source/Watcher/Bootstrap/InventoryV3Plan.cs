using System;
using System.Collections.Generic;

namespace NewIEMod
{
    // Side-effect free. Each bag belongs to one preview and accounts for space
    // consumed by earlier definitions in that preview. Never edit a native stack here.
    internal static class InventoryV3Plan
    {
        // Quest directory membership is independent of the native quest flag.
        // In particular, the Sword of the Weald is stored like a normal weapon.
        internal static bool KeyDirectory(string category)
        {
            return category != null && (category.Equals("keys", StringComparison.OrdinalIgnoreCase) ||
                category.Equals("quest", StringComparison.OrdinalIgnoreCase) ||
                category.StartsWith("keys/", StringComparison.OrdinalIgnoreCase) ||
                category.StartsWith("quest/", StringComparison.OrdinalIgnoreCase));
        }

        // A few native quest tokens are authored under Miscellaneous.
        // A matching directory alone never enables a change for these items.
        internal static bool KeyCandidate(string category)
        {
            return KeyDirectory(category) || (category != null &&
                (category.Equals("miscellaneous", StringComparison.OrdinalIgnoreCase) ||
                 category.StartsWith("miscellaneous/", StringComparison.OrdinalIgnoreCase)));
        }

        internal static bool KeyRoute(string category, bool questFlag, int stackLimit)
        {
            if (!KeyCandidate(category) || stackLimit < 1) return false;
            return questFlag || (stackLimit == 1 && (category.Equals("quest", StringComparison.OrdinalIgnoreCase) ||
                category.StartsWith("quest/", StringComparison.OrdinalIgnoreCase)));
        }

        // Only one unit in one identifiable stack can change per confirmation.
        // Additions never increase an existing quest stack or spill into another bag.
        internal static bool KeyChangeAllowed(bool remove, int total, int inBag, int stacks, int space)
        {
            if (total != inBag || space < 0) return false;
            return remove ? total > 0 && stacks == 1 : total == 0 && stacks == 0 && space > 0;
        }

        internal sealed class Space
        {
            private int free;
            internal Space(int limit, int occupied)
            {
                if (limit < 0 || occupied < 0 || occupied > limit) throw new ArgumentOutOfRangeException();
                free = limit - occupied;
            }

            // room is the exact remaining capacity of existing compatible stacks.
            // Each distinct definition is planned only once, including overflow.
            internal int Reserve(int requested, int stackLimit, long room)
            {
                if (requested < 0 || stackLimit < 1 || room < 0) throw new ArgumentOutOfRangeException();
                int merged = (int)Math.Min((long)requested, room);
                int newUnits = (int)Math.Min((long)requested - merged, (long)stackLimit * free);
                if (newUnits > 0) free -= 1 + (newUnits - 1) / stackLimit;
                return checked(merged + newUnits);
            }
        }

        internal sealed class Route
        {
            internal int Requested, Remainder;
            internal int[] Quantities;
        }

        // Last cell, when present, is shared overflow and is considered only after
        // the actual recipients. In per-actor mode each receives an independent set.
        internal static Route Allocate(int quantity, bool perActor, int recipients, bool overflow,
            Func<int, int, int> accept)
        {
            if (quantity <= 0 || recipients < 1 || recipients > 12 || accept == null)
                throw new ArgumentOutOfRangeException();
            var result = new Route { Requested = checked(quantity * (perActor ? recipients : 1)),
                Quantities = new int[recipients + (overflow ? 1 : 0)] };
            int remaining = result.Requested;
            for (int i = 0; i < result.Quantities.Length && remaining != 0; ++i)
            {
                int request = i == recipients || !perActor ? remaining : quantity;
                int accepted = accept(i, request);
                if (accepted < 0 || accepted > request) throw new InvalidOperationException();
                result.Quantities[i] = accepted;
                remaining -= accepted;
            }
            result.Remainder = remaining;
            return result;
        }

        internal static bool Confirmed(int before, int after, int delta, int unprocessed)
        {
            return delta != 0 && before >= 0 && after >= 0 && unprocessed == 0 && (long)before + delta == after;
        }
    }
}
