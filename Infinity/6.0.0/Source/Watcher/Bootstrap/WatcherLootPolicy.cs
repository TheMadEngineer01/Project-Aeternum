#if !INFINITY_UMM
using System;
using System.Collections.Generic;
using System.Linq;

namespace NewIEMod
{
    [Serializable]
    public sealed class LootPreferences
    {
        public bool Enabled;
        public LootRule[] Rules = new LootRule[0];
    }

    [Serializable]
    public sealed class LootRule
    {
        public string Map, ContainerId, ObjectName, ListName;
        public bool Replace, Suspended;
        internal LootRule Copy() { return (LootRule)MemberwiseClone(); }
        public LootChoice[] Drops = new LootChoice[0];
    }

    [Serializable]
    public sealed class LootChoice
    {
        public string Id, Category;
        public int Title, Description, Quantity;
        // Unique gear belongs to one-time placement reviews only.
        public bool Unique;
        internal LootChoice Copy() { return (LootChoice)MemberwiseClone(); }
    }

    // Pure policy shared by review, configuration and the first-open hook.
    internal static class WatcherLootPolicy
    {
        internal const int MaximumRules = 32, MaximumDrops = 4, MaximumCopies = 10;
        internal static LootPreferences All(LootRule[] rules,bool on)
        {
            return new LootPreferences { Enabled=on && rules.Length!=0, Rules=rules.Select(x=>{
                var copy=x.Copy(); copy.Suspended=!on; return copy;
            }).ToArray() };
        }
        internal static LootPreferences One(LootPreferences prefs,LootRule chosen,bool on)
        {
            var changed=chosen.Copy(); changed.Suspended=!on;
            var rows=prefs.Rules.Where(r=>!SameLocation(r,chosen)).Select(r=>{
                var copy=r.Copy(); copy.Suspended=!prefs.Enabled || r.Suspended; return copy;
            }).Concat(new[]{changed}).ToArray();
            return new LootPreferences { Enabled=rows.Any(x=>!x.Suspended), Rules=rows };
        }
        internal static LootPreferences Remove(LootPreferences prefs,LootRule chosen)
        {
            var rows=prefs.Rules.Where(x=>!SameLocation(x,chosen)).ToArray();
            return new LootPreferences { Enabled=prefs.Enabled && rows.Any(x=>!x.Suspended), Rules=rows };
        }
        internal static object[] Finish(object[] native,object[] retained,object[] result)
        {
            return result==null || result.Length<=retained.Length ? native : result;
        }
        internal static bool Text(string value)
        {
            return !String.IsNullOrWhiteSpace(value) && value.Length <= 160 && value.Trim() == value &&
                !value.Any(ch => Char.IsControl(ch) || ch == '<' || ch == '>');
        }
        internal static bool SameLocation(LootRule left, LootRule right)
        {
            return String.Equals(left.Map, right.Map, StringComparison.OrdinalIgnoreCase) &&
                String.Equals(left.ContainerId, right.ContainerId, StringComparison.OrdinalIgnoreCase);
        }
        internal static bool SameItem(LootChoice left, LootChoice right)
        {
            return left != null && right != null && left.Unique == right.Unique && left.Id == right.Id && left.Category == right.Category &&
                left.Title == right.Title && left.Description == right.Description;
        }
        internal static bool Valid(LootPreferences prefs)
        {
            if (prefs == null || prefs.Rules == null || prefs.Rules.Length > MaximumRules ||
                (prefs.Enabled && prefs.Rules.Length == 0)) return false;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var rule in prefs.Rules)
            {
                Guid id;
                if (rule == null || !Text(rule.Map) || !Text(rule.ObjectName) || !Text(rule.ListName) ||
                    !Guid.TryParseExact(rule.ContainerId, "D", out id) || id == Guid.Empty ||
                    !seen.Add(rule.Map + "\n" + rule.ContainerId) || rule.Drops == null ||
                    rule.Drops.Length < 1 || rule.Drops.Length > MaximumDrops) return false;
                var items = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var drop in rule.Drops)
                    if (drop == null || drop.Unique || !Text(drop.Id) || !Text(drop.Category) || !items.Add(drop.Id) ||
                        drop.Quantity < 1 || drop.Quantity > MaximumCopies ||
                        drop.Id.Any(ch => ch != '_' && ch != '-' && ch != ' ' &&
                            !(ch >= 'A' && ch <= 'Z') && !(ch >= 'a' && ch <= 'z') && !(ch >= '0' && ch <= '9')))
                        return false;
            }
            return true;
        }

        // The original result and the original table are never edited. For a
        // replacement, each guaranteed occurrence must be present by reference.
        // A single plain weighted entry must account for the entire remainder.
        internal sealed class Roll
        {
            internal object Item;
            internal int Count;
        }
        internal static object[] PreserveGuaranteed(object[] native, List<object> guaranteed, List<Roll> optional)
        {
            if (native == null || native.Length > 256 || guaranteed == null || optional == null ||
                optional.Count == 0 || guaranteed.Count >= native.Length) return null;
            var remove = new List<object>(native);
            foreach (object guaranteedItem in guaranteed)
            {
                int index = remove.FindIndex(item => ReferenceEquals(item, guaranteedItem));
                if (index < 0) return null;
                remove.RemoveAt(index);
            }
            if (!optional.Any(candidate => candidate.Count == remove.Count &&
                remove.All(item => ReferenceEquals(candidate.Item, item)))) return null;
            return guaranteed.ToArray();
        }

        // A requested quantity is a minimum at first opening. Already present
        // and guaranteed copies count. Require room even if nothing stacks.
        internal static object[] Compose(object[] preserved, object[] items, int[] requested, int[] existing, int free)
        {
            if (preserved == null || preserved.Length > 256 || items == null || requested == null || existing == null ||
                items.Length == 0 || items.Length > MaximumDrops || requested.Length != items.Length ||
                existing.Length != items.Length || free < preserved.Length) return null;
            var result = new List<object>(preserved);
            for (int index = 0; index < items.Length; ++index)
            {
                if (items[index] == null || requested[index] < 1 || requested[index] > MaximumCopies ||
                    existing[index] < 0 || items.Take(index).Any(x => ReferenceEquals(x, items[index]))) return null;
                int count = requested[index] - existing[index];
                if (count > free - result.Count) return null;
                for (int n = 0; n < count; ++n) result.Add(items[index]);
            }
            return result.ToArray();
        }
    }
}
#endif
