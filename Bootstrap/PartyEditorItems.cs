using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private const int QuantityLimit = 99;

        private sealed class Stock
        {
            internal int Total, Available;
            internal bool Conflicting, Special;
            internal readonly List<int> Identities = new List<int>();
        }

        private static bool SameId(Item item, string id)
        {
            return item && item.Prefab && item.Prefab.NameEquals(id);
        }

        private static bool ChangedGear(Equippable live, Item prefab)
        {
            if (!live) return false;
            var original = prefab as Equippable;
            if (!original || live.IsSummoned || live.CantUnequip || live.AttachedItemMods == null) return true;
            var defaults = original.ItemMods ?? new ItemMod[0];
            var actual = live.AttachedItemMods.Select(m => m ? m.Mod : null).ToArray();
            if (actual.Length != defaults.Length || defaults.Any(m => !m || string.IsNullOrWhiteSpace(m.name)) ||
                actual.Any(m => !m || string.IsNullOrWhiteSpace(m.name))) return true;
            // Native reload can reattach one quality modifier last. Permit only
            // that move and retain the exact count, names and order of other traits.
            bool SameTrait(ItemMod a, ItemMod b)
            {
                return a.IsQualityMod == b.IsQualityMod && string.Equals(a.name, b.name, StringComparison.Ordinal);
            }
            if (actual.Zip(defaults, SameTrait).All(equal => equal)) return false;
            if (defaults.Count(m => m.IsQualityMod) != 1 || !actual.Last().IsQualityMod) return true;
            return !actual.Zip(defaults.OrderBy(m => m.IsQualityMod), SameTrait).All(equal => equal);
        }

        private static void Inspect(Stock snapshot, BaseInventory inventory, Item prefab, bool available)
        {
            if (!inventory || inventory.ItemList == null) { snapshot.Conflicting = true; return; }
            snapshot.Identities.Add(inventory.GetInstanceID());
            foreach (var stack in inventory.ItemList)
            {
                if (InventoryItem.IsNullOrEmpty(stack)) continue;
                Item item = stack.BaseItem;
                bool exact = SameId(item, prefab.name);
                // Native Equals compares display and description keys. Two different
                // prefabs can share those keys; never remove or merge those as one ID.
                if (exact != stack.Equals(prefab)) snapshot.Conflicting = true;
                if (!exact) continue;
                snapshot.Identities.Add(item.GetInstanceID());
                snapshot.Identities.Add(stack.StackSize);
                if (item.Unique || item.IsQuestItem || item.GetComponent<ScriptEvent>() ||
                    item.GetComponent<EquipmentSoulbind>() || ChangedGear(item as Equippable, prefab)) snapshot.Special = true;
                snapshot.Total = checked(snapshot.Total + stack.StackSize);
                if (available) snapshot.Available = checked(snapshot.Available + stack.StackSize);
            }
        }

        private static Stock ReadStock(Item item)
        {
            var snapshot = new Stock();
            var inventory = GameState.PlayerInventory;
            bool playerFound = false;
            foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
            {
                if (!member) continue;
                if (member.Inventory == inventory) playerFound = true;
                Inspect(snapshot, member.Inventory, item, true);
            }
            if (!playerFound) snapshot.Conflicting = true;
            Inspect(snapshot, inventory.CraftingInventory, item, true);
            Inspect(snapshot, inventory.QuestInventory, item, false);
            Inspect(snapshot, inventory.StashInventory, item, GameState.Option.GetOption(GameOption.BoolOption.DONT_RESTRICT_STASH));
            return snapshot;
        }

        private static bool EditableItem(Item item, CatalogEntry entry)
        {
            // A unique item can be on an inactive companion or in an unloaded area. Keep all
            // such items read-only rather than infer global uniqueness from the current roster.
            if (entry == null || InventoryV3Plan.KeyDirectory(entry.Category) || DeveloperDefinition(entry.Id) || RestrictedKey(entry.Id) ||
                !item || !item.IsPrefab || DeveloperDefinition(item.name) || UnsafeInitialTraits(item) ||
                ItemTitle(item) == null ||
                item.Unique || item.IsQuestItem || item.NeverDropAsLoot ||
                item is Currency || item is CampingSupplies || item.GetComponent<Grimoire>() ||
                item.GetComponent<ScriptEvent>() || item.GetComponent<EquipmentSoulbind>() ||
                item.FilterType == UIInventoryFilter.ItemFilterType.QUEST || item.MaxStackSize < 1) return false;
            if (entry.Equipment)
            {
                var gear = item as Equippable;
                return gear && !gear.CantUnequip && !gear.IsSummoned && !Contains(entry.Category, "Creature") && !Contains(entry.Category, "Summon");
            }
            switch (entry.Category.Split('/')[0].ToLowerInvariant())
            {
                case "adventure_gear": case "gems": case "ingredients": case "consumables": return true;
                default: return false;
            }
        }

        private static bool CanAdjust(Item item, CatalogEntry entry, Stock stock, int delta)
        {
            return delta != 0 && delta >= -QuantityLimit && delta <= QuantityLimit &&
                stock.Total <= int.MaxValue - Math.Max(0, delta) && delta >= -stock.Available &&
                !stock.Conflicting && (delta > 0 || !stock.Special) && EditableItem(item, entry) &&
                stock.Total == PartyHelper.PartyItemCount(item) && stock.Available == PartyHelper.PartyItemCount(item, true);
        }

        internal static int Quantity(string id)
        {
            if (!Ready()) return -1;
            CatalogEntry entry;
            var prefab = FindPrefab(id, out entry);
            if (!prefab || prefab is Currency) return -1;
            if (prefab is CampingSupplies) return GameState.PlayerInventory.CampingSuppliesTotal;
            return ReadStock(prefab).Total;
        }

        internal static bool ReviewItem(string id, int delta)
        {
            if (!Ready() || Toolkit.Reviewing || delta == 0 || delta < -QuantityLimit || delta > QuantityLimit) return false;
            CatalogEntry entry;
            var prefab = FindPrefab(id, out entry);
            if (!prefab) return false;
            Stock before = ReadStock(prefab);
            if (!CanAdjust(prefab, entry, before, delta)) return false;
            var owner = GameState.PlayerInventory;
            int expected = before.Total + delta;
            var label = prefab.Name + " · " + entry.Id;
            Toolkit.Review(delta > 0 ? Loc.Text("Add to party inventory") : Loc.Text("Remove from party inventory"),
                label, before.Total.ToString(), expected.ToString(),
                delta > 0 ? Loc.Text("The game will place items in party bags, crafting inventory or the stash. Pickup events may run.")
                    : Loc.Text("The game will destroy matching inventory items. Equipped and quick-slot items are excluded."),
                () =>
                {
                    if (!Ready() || !owner || owner != GameState.PlayerInventory || !prefab || !ContentAvailable(entry)) return false;
                    var now = ReadStock(prefab);
                    return CanAdjust(prefab, entry, now, delta) && now.Total == before.Total &&
                        now.Available == before.Available && now.Identities.SequenceEqual(before.Identities);
                },
                () =>
                {
                    int remainder = delta > 0 ? owner.AddItemAndLog(prefab, delta, null)
                        : PartyHelper.PartyDestroyItem(prefab, -delta, true);
                    Stock after = ReadStock(prefab);
                    bool matches = remainder == 0 && !after.Conflicting && after.Total == expected &&
                        after.Total == PartyHelper.PartyItemCount(prefab);
                    string readback = string.Format(Loc.Text("{0} · inventory quantity {1}"), label, after.Total);
                    if (!matches)
                        throw new InvalidOperationException("Inventory readback did not match the reviewed transaction.");
                    return readback;
                });
            return Toolkit.Reviewing;
        }

        private static void DrawItemActions()
        {
            if (selectedPrefab is Currency) { GUILayout.Label(Loc.Text("Currency uses a shared balance.")); return; }
            if (selectedPrefab is CampingSupplies)
            {
                GUILayout.Label(string.Format(Loc.Text("{0} · inventory quantity {1}"), selectedPrefab.Name,
                    GameState.PlayerInventory.CampingSuppliesTotal));
                return;
            }
            if (selected != null && (DeveloperDefinition(selected.Id) || DeveloperDefinition(selectedPrefab.name)))
            {
                GUILayout.Label(Loc.Text("Preview only. This item is marked for debugging or excluded from use."));
                return;
            }
            if (UnsafeInitialTraits(selectedPrefab))
            {
                GUILayout.Label(Loc.Text("Preview only. The game does not preserve this item's original properties."));
                return;
            }
            var stock = ReadStock(selectedPrefab);
            GUILayout.Label(string.Format(Loc.Text("Party inventory and stash · {0} total · {1} accessible for removal"), stock.Total, stock.Available));
            GUILayout.Label(Loc.Text("Excludes equipped items, quick slots and inactive companions."));
            if (!EditableItem(selectedPrefab, selected))
            {
                GUILayout.Label(selected != null && KeyDefinition(selected, selectedPrefab)
                    ? Loc.Text("Use the separate key and quest item menu to review changes.")
                    : Loc.Text("Preview only. Unique, quest, scripted and special items are protected."));
                return;
            }
            if (stock.Conflicting)
            {
                GUILayout.Label(Loc.Text("Inventory is incomplete or another item shares this identity. No changes are available."));
                return;
            }
            GUILayout.Label(Loc.Text("Quantity to add or remove (1–99)"));
            quantity = LimitedField("items.quantity", quantity, 8);
            int count;
            if (!Positive(quantity, QuantityLimit, out count))
            {
                GUILayout.Label(Loc.Text("Enter a whole number from 1 to 99."));
                return;
            }
            if (OptionsGui.Button("Review addition") && !ReviewItem(selected.Id, count))
                Toolkit.Status(Loc.Text("Cannot verify this change. Check your inventory and the selected item."));
            if (stock.Special) GUILayout.Label(Loc.Text("A matching item was modified or is protected. Removal is unavailable."));
            else if (count > stock.Available) GUILayout.Label(Loc.Text("Not enough accessible items to remove this quantity."));
            else if (OptionsGui.Button("Review removal") && !ReviewItem(selected.Id, -count))
                Toolkit.Status(Loc.Text("Cannot verify this change. Check your inventory and the selected item."));
        }

        private static bool Holds(BaseInventory inventory, string id)
        {
            return inventory && inventory.ItemList != null && inventory.ItemList.Any(stack =>
                !InventoryItem.IsNullOrEmpty(stack) && SameId(stack.BaseItem, id));
        }

        private static string[] FindSceneSources(string id)
        {
            var found = new List<string>();
            string area = GameState.ApplicationLoadedLevelName;
            foreach (var vendor in UnityEngine.Object.FindObjectsOfType<Vendor>())
            {
                if (!vendor || !Holds(vendor.GetComponent<Store>(), id)) continue;
                string shop = NativeLabel(vendor.StoreName);
                found.Add(string.Format(Loc.Text("Merchant · {0} · {1} · listed stock at inspection. Access and price depend on the store."),
                    area, string.IsNullOrEmpty(shop) ? vendor.name : shop));
            }
            foreach (var container in UnityEngine.Object.FindObjectsOfType<Container>())
            {
                if (!container || !Holds(container.GetComponent<Inventory>(), id)) continue;
                string label = NativeLabel(container.LabelName);
                found.Add(string.Format(Loc.Text("Loot · {0} · {1} · present at inspection. Locks, ownership and theft rules still apply."),
                    area, string.IsNullOrEmpty(label) ? container.name : label));
            }
            return found.Distinct().Take(20).ToArray();
        }

        internal static string AuthoredSource(string id)
        {
            if (!ValidId(id)) return null;
            // Authored GiveItem links. These are conditional routes, not promises of availability.
            switch (id.ToLowerInvariant())
            {
                case "key_simoc_dwelling":
                    return Loc.Text("Sacrificial Bloodlines · Simoc’s dwelling in Hearthsong. The quest grants the key on entering objective 1 after quest event 0.");
                case "cape_of_the_cheat":
                case "potion_of_power_l2":
                    return Loc.Text("Caed Nua · criminal visitor. The reward is granted on entering dialogue node 25 or 26.");
                case "estoc_endless_paths":
                    return Loc.Text("First Fires · Dunstan. The reward depends on exiting dialogue node 51.");
                case "amulet_soulward":
                    return Loc.Text("Copperlane · Dalton. The dialogue grants this item on entering node 23 or 108.");
            }
            return null;
        }

        private static void DrawSources()
        {
            showSources = OptionsGui.Toggle(showSources, "Reveal acquisition sources and story spoilers");
            if (!showSources) { sceneSources = null; return; }
            GUILayout.Label(SourceNote(selected.Id));
            if (OptionsGui.Button("Check merchant stock and containers in this area")) sceneSources = FindSceneSources(selected.Id);
            if (sceneSources != null)
            {
                if (sceneSources.Length == 0) GUILayout.Label(Loc.Text("No matching contents found in active shops or containers here."));
                foreach (var result in sceneSources) GUILayout.Label(result);
            }
            GUILayout.Label(Loc.Text("Partial coverage. Other sources are unknown. Unloaded locations and future random loot are not checked."));
        }
    }
}
