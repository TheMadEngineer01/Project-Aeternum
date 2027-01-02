using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private static OrderKind Classify(CatalogEntry row)
        {
            if (row == null) return OrderKind.Exact;
            var path = row.Category.ToLowerInvariant().Split('/');
            switch (path[0])
            {
                case "weapons_shields": return OrderKind.Weapons;
                case "armor": return OrderKind.Armor;
                case "neck": case "rings": case "feet": case "hand": case "head": case "waist":
                    return OrderKind.Accessories;
                case "cape": return OrderKind.Capes;
                case "consumables":
                    switch (path.Last())
                    {
                        case "potions": return OrderKind.Potions;
                        case "food": return OrderKind.Food;
                        case "scrolls": return OrderKind.Scrolls;
                        case "traps": return OrderKind.Traps;
                        case "drugs": return OrderKind.Drugs;
                    }
                    break;
            }
            return OrderKind.Exact;
        }

        // Match marker words on native ID boundaries. Display names are localized
        // and cannot be used to decide whether a definition is safe to grant.
        private static bool DeveloperDefinition(string id)
        {
            if (String.IsNullOrWhiteSpace(id)) return true;
            string words = "_" + String.Join("_", id.ToLowerInvariant()
                .Split(new[] { '_', '-', ' ' }, StringSplitOptions.RemoveEmptyEntries)) + "_";
            return words.Contains("_debug_") || words.Contains("_do_not_use_") ||
                words.Contains("_donotuse_") || words.Contains("_do_notuse_") || words.Contains("_donot_use_");
        }

        private static bool UnsafeInitialTraits(Item item)
        {
            var gear = item as Equippable;
            // A missing modifier record is distinct from a valid item with no modifiers.
            // The native Sigil copy also loses a nonquality spellbind when instantiated.
            return gear && (String.Equals(item.name, "Sigil_of_the_Arcane", StringComparison.OrdinalIgnoreCase) ||
                (gear.ItemMods != null && gear.ItemMods.Any(m => !m)));
        }

        private static bool ProtectedDefinition(CatalogEntry row)
        {
            var id = row.Id.ToLowerInvariant();
            string path = "/" + row.Category.ToLowerInvariant() + "/";
            return InventoryV3Plan.KeyDirectory(row.Category) ||
                path.Contains("/creature/") || path.Contains("/npc_equipment/") || path.Contains("/spell_weapons/") ||
                path.Contains("/monk_fists/") || path.Contains("/summon") || path.Contains("/abilities_spells/") ||
                path.Contains("/broom/") || path.Contains("/cup/") || path.Contains("/parchment/") ||
                id.StartsWith("_", StringComparison.Ordinal) || id.StartsWith("quest_", StringComparison.Ordinal) ||
                id.EndsWith("_pd", StringComparison.Ordinal) || id.Contains("summon") || id.Contains("unused") ||
                id.Contains("placeholder") || id.Contains("_blank") || id.Contains("_cre_") || id.Contains("animated_") ||
                id.Contains("ymyran") || DeveloperDefinition(id) || RestrictedKey(id) ||
                AuthoredSource(id) != null;
        }

        private static bool OrderEligible(CatalogEntry row, Item item, bool unique, string quality)
        {
            if (row == null || !ContentAvailable(row) || ProtectedDefinition(row) || !item || !item.IsPrefab ||
                UnsafeInitialTraits(item) ||
                !string.Equals(row.Id, item.name, StringComparison.OrdinalIgnoreCase) ||
                ItemTitle(item) == null || item.IsQuestItem || item.NeverDropAsLoot || !item.CanSell() ||
                item.FilterType == UIInventoryFilter.ItemFilterType.QUEST || item.IsRedirectIngredient ||
                item is Currency || item is CampingSupplies || item.MaxStackSize < 1 ||
                item.Unique != unique || item.GetComponent<Grimoire>() || item.GetComponent<ScriptEvent>() ||
                item.GetComponent<EquipmentSoulbind>()) return false;
            if (!unique && !EditableItem(item, row)) return false;
            var gear = item as Equippable;
            if (!gear) return !unique && !row.Equipment && quality == "";
            if (!row.Equipment || gear.IsSummoned || gear.CantUnequip || gear.PetSlot ||
                gear.GrimoireSlot || gear.MaxStackSize != 1) return false;
            if (quality == "") return true;
            // Only native, unmodified sibling definitions can provide a chosen tier.
            // An ID suffix without a native quality mod does not establish a tier.
            return item.name.EndsWith(quality, StringComparison.OrdinalIgnoreCase) &&
                gear.ItemMods != null && gear.ItemMods.Any(m => m && m.IsQualityMod);
        }

        private static bool EligibleUnique(OrderContext context, Item item, Store[] stores)
        {
            // Require a live, original merchant listing as positive availability
            // evidence. A sold copy, a loose asset or an absent reference is insufficient.
            if (!stores.Any(s => s && s.ItemList != null &&
                s.ItemList.Any(x => !InventoryItem.IsNullOrEmpty(x) && x.Original && SameId(x.BaseItem, item.name)))) return false;
            foreach (var member in context.Active)
            {
                var equipment = member.Actor.GetComponent<Equipment>();
                if (!equipment || equipment.CurrentItems == null || equipment.IsEquipped(item.name) ||
                    Holds(member.Bag, item.name) || Holds(member.Actor.GetComponent<QuickbarInventory>(), item.name)) return false;
            }
            return !Holds(context.Stash.Bag, item.name);
        }

        private sealed class EditLine
        {
            internal int Destination;
            internal Item Definition;
            internal CatalogEntry Entry;
            internal int Delta;
        }

        private sealed class InventoryOrder
        {
            internal OrderContext Context;
            internal CatalogEntry[] Candidates;
            internal Store[] Sources;
            internal bool Remove, Unique, PerMember;
            internal OrderKind Kind;
            internal string Quality;
            internal int Requested, Planned, Skipped, Rejected, Index, Amount, RecipientCount, LastFrame = -1;
            internal readonly List<EditLine> Lines = new List<EditLine>();
            internal BagView[] Bags;
            internal int[] Totals;
            internal bool Spill;
            private readonly HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly List<Item> definitions = new List<Item>();

            internal void Visit(CatalogEntry row)
            {
                CatalogEntry current;
                var item = FindPrefab(row.Id, out current);
                if (!item || current == null || current.Category != row.Category ||
                    !OrderEligible(current, item, Unique, Quality) ||
                    (Unique && !EligibleUnique(Context, item, Sources)) ||
                    !seen.Add(row.Id) || Bags.Any(x => !x.Compatible(item)) ||
                    definitions.Any(x => x.IsSameItem(item)))
                {
                    ++Skipped;
                    return;
                }
                definitions.Add(item);
                int start = Lines.Count;
                if (Remove)
                {
                    for (int index = 0; index < RecipientCount; ++index)
                    {
                        var bag = Bags[index];
                        int count = bag.Count(row.Id);
                        if (count < 1) continue;
                        int request = Kind == OrderKind.Exact ? Amount : count;
                        Requested = checked(Requested + request);
                        if (count < request || !bag.Removable(item))
                            Rejected = checked(Rejected + request);
                        else AddLine(index, item, row, -request);
                    }
                }
                else
                {
                    var route = InventoryV3Plan.Allocate(Amount, PerMember, RecipientCount, Spill,
                        (index, count) => Bags[index].Fit(item, count));
                    Requested = checked(Requested + route.Requested);
                    Rejected = checked(Rejected + route.Remainder);
                    for (int index = 0; index < route.Quantities.Length; ++index)
                        if (route.Quantities[index] > 0) AddLine(index, item, row, route.Quantities[index]);
                }
                if (Lines.Count == start) ++Skipped;
            }

            private void AddLine(int index, Item item, CatalogEntry row, int delta)
            {
                Totals[index] = checked(Totals[index] + Math.Abs(delta));
                Planned = checked(Planned + Math.Abs(delta));
                Lines.Add(new EditLine { Destination = index, Definition = item, Entry = row, Delta = delta });
            }

            internal bool Matching()
            {
                if (Index != Candidates.Length || !Context.Current() || Lines.Count == 0 ||
                    Bags.Any(b => !b.SameExcept(null))) return false;
                foreach (var line in Lines)
                    if (!ValidLine(line)) return false;
                return true;
            }

            private bool ValidLine(EditLine line)
            {
                var item = line.Definition;
                var bag = Bags[line.Destination];
                if (!OrderEligible(line.Entry, item, Unique, Quality) || !bag.Owner.Valid || !bag.Owner.Bag ||
                    (Unique && !EligibleUnique(Context, item, Sources)) || !bag.Compatible(item))
                    return false;
                if (Remove)
                    return bag.Removable(item) && bag.Count(item.name) >= -line.Delta;
                // Never let PlayerInventory's implicit cross-party spill handle
                // an explicit destination. Recalculate space immediately before use.
                var fresh = new BagView(bag.Owner);
                return fresh.Fit(item, line.Delta) == line.Delta;
            }

            internal string Summary()
            {
                return string.Format(Loc.Text("Requested {0} · planned {1} · refused {2} · skipped definitions {3}"),
                    Requested, Planned, Rejected, Skipped);
            }

            internal string Detail(EditLine line)
            {
                var bag = Bags[line.Destination];
                int initial = bag.Count(line.Entry.Id);
                return bag.Owner.Label + " · " + line.Entry.Id + " · " + initial + " → " + (initial + line.Delta) +
                    (Remove ? " · " + bag.RemovalLabel(line.Entry.Id) : "");
            }

            internal void Review()
            {
                var review = new List<string>();
                for (int i = 0; i < Bags.Length; ++i)
                    review.Add(Bags[i].Owner.Label + " · " + Totals[i]);
                if (Remove) review.AddRange(Lines.Select(Detail));
                string scope = Loc.Text(OrderLabels[(int)Kind]) +
                    (Kind == OrderKind.Exact ? " · " + Lines[0].Entry.Id : "") + " " + Quality;
                string effects = Remove ? Loc.Text("The game will destroy matching inventory items. Equipped and quick-slot items are excluded.") :
                    Loc.Text("The listed inventory destinations will receive the approved quantities. Pickup events may run.");
                if (Unique) effects += " " + Loc.Text("A unique copy may already exist elsewhere. This can create duplicates.");
                Toolkit.Review(Remove ? Loc.Text("Review removal") : Loc.Text("Review addition"),
                    scope, Summary(), string.Join("\n", review), effects, Matching, Apply);
            }

            private string Apply()
            {
                generation=GameState.NumSceneLoads; recipient=GameState.s_playerCharacter;
                checkpoint=WatcherSaves.EditBackup; resultPage=0;
                report=Lines.Select(line=>"Untouched   "+Detail(line)).ToArray();
                uncertain=true;
                int verified = 0, index=0;
                string interrupted = "";
                try
                {
                    foreach (var line in Lines)
                    {
                        interrupted = line.Entry.Id;
                        var detail=Detail(line);
                        report[index]="Stopped before transfer   "+detail;
                        var before = Bags[line.Destination];
                        if (!Context.Current() || !before.SameExcept(null) || !ValidLine(line)) break;
                        Item item = line.Definition;
                        var bag = before.Owner.Bag;
                        int remaining;
                        report[index]="Unverified   "+detail;
                        if (Remove)
                            remaining = bag.DestroyItem(item, -line.Delta);
                        else if (bag == GameState.PlayerInventory)
                            remaining = GameState.PlayerInventory.AddItemAndLog(item, line.Delta, null);
                        else
                            remaining = bag.AddItem(item, line.Delta);
                        var after = new BagView(before.Owner);
                        if (!Context.Current() || !before.SameExcept(line.Entry.Id) ||
                            !InventoryV3Plan.Confirmed(before.Count(line.Entry.Id), after.Count(line.Entry.Id), line.Delta, remaining))
                            break;
                        report[index++]="Verified   "+detail;
                        Bags[line.Destination] = after;
                        verified = checked(verified + Math.Abs(line.Delta));
                        interrupted = "";
                    }
                    if (Bags.Any(b => !b.SameExcept(null)) || !Context.Current())
                        interrupted = Loc.Text("Inventory changed during the operation.");
                }
                catch (Exception error)
                {
                    ModMain.FeatureError("inventory operation", error);
                    if (interrupted.Length == 0) interrupted = Loc.Text("Inventory changed during the operation.");
                }
                string summary = string.Format(Loc.Text("Requested {0} · verified {1} · refused {2} · unverified {3} · skipped definitions {4}"),
                    Requested, verified, Rejected, Planned - verified, Skipped);
                if (interrupted.Length > 0 || verified != Planned)
                    return summary + "\n" + interrupted + " · " +
                        Loc.Text("Stopped. A change may be partial. Inspect the inventories or reload your earlier manual save before continuing.");
                uncertain=false;
                return summary+(checkpoint==null?"":"   Checkpoint "+checkpoint);
            }
        }
    }
}
