#if !INFINITY_UMM
using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NewIEMod
{
    internal static partial class WatcherLoot
    {
        // A placement is deliberately separate from a saved first-opening rule.
        // Its only durable artifacts are the native checkpoint and any game save
        // the player later chooses to make. Nothing replays on a load.
        static Placement placement, queued;
        sealed class Stack
        {
            internal InventoryItem Cell;
            internal Item Item;
            internal int Slot, Count;
            internal bool Original;
            internal Stack(InventoryItem cell)
            {
                Cell = cell;
                Item = cell.BaseItem;
                Slot = cell.uiSlot;
                Count = cell.StackSize;
                Original = cell.Original;
            }
            internal bool Same(InventoryItem cell)
            {
                return ReferenceEquals(Cell, cell) && Item && Item == cell.BaseItem && cell.uiSlot == Slot &&
                    cell.StackSize == Count && cell.Original == Original;
            }
        }
        sealed class Placement
        {
            internal Location Site;
            internal Inventory Bag;
            internal int Capacity, Difficulty;
            internal bool Interacted, Populated, Owned, Caught, Armed;
            internal FactionName Faction;
            internal OCL.State State;
            internal Trap Trap;
            internal LootRule Wanted;
            internal Item[] Prefabs;
            internal readonly List<Stack> Contents = new List<Stack>();
            internal bool Consistent()
            {
                if (!ReferenceEquals(Site, selected) || !CurrentChest(Site) || !ModMain.Active ||
                    !BepInExOptions.Open || !BepInExOptions.CanShow || !Application.isFocused ||
                    !PartyEditor.ReadyToRestore() || !Bag || Bag.MaxItems != Capacity ||
                    Site.Pile.GetComponent<Inventory>() != Bag || Bag.ItemList.Count != Contents.Count ||
                    !Contents.Select((row, index) => row.Same(Bag.ItemList[index])).All(x => x)) return false;
                var pile = Site.Pile;
                return pile.HasInteracted == Interacted && IsPopulated(Site.Source) == Populated &&
                    pile.CurrentState == State && pile.LockDifficulty == Difficulty &&
                    pile.IsOwned == Owned && pile.StealingFactionID == Faction &&
                    pile.PlayerHasBeenCaughtStealingFrom == Caught && pile.GetComponent<Trap>() == Trap &&
                    (!Trap || (!Trap.Disarmed) == Armed);
            }
        }

        static bool IsPopulated(Loot source)
        {
            return source && (bool)populated.GetValue(source);
        }
        static bool Candidate(Container pile)
        {
            if (!pile || !pile.isActiveAndEnabled || pile.gameObject.scene != SceneManager.GetActiveScene() ||
                !WatcherLootPolicy.Text(pile.name) || pile.CompareTag("DropItem") || pile.GetComponent<DeadBody>() ||
                pile.GetComponent<Health>() || pile.GetComponent<CharacterStats>() || pile.GetComponent<PartyMemberAI>() ||
                pile.GetComponent<Store>() || pile.CurrentState == OCL.State.Sealed || pile.CurrentState == OCL.State.SealedOpen)
                return false;
            var script = pile.GetComponent<ScriptEvent>();
            var hidden = pile.GetComponent<Detectable>();
            var inv = pile.GetComponent<Inventory>();
            return (!script || script.Scripts == null || script.Scripts.Count == 0) && (!hidden || hidden.Detected) &&
                inv && inv.GetType() == typeof(Inventory) && inv.ItemList != null &&
                (pile.HasInteracted || pile.IsVisible);
        }
        static bool CurrentChest(Location site)
        {
            return site != null && SameSession() && Candidate(site.Pile) && site.Pile.name == site.Stamp.ObjectName &&
                Identity(site.Pile).ToString("D") == site.Stamp.ContainerId && site.Pile.GetComponent<Loot>() == site.Source &&
                (site.Source && site.Source.LootList ? site.Source.LootList.name : "") == site.Stamp.ListName;
        }

        // Leave space for every possible guaranteed drop and the largest weighted
        // branch. No roll, recursion through an unbounded graph or prefab edit.
        static int Reserve(LootList list, int depth, ref int budget)
        {
            if (!list || list.items == null || depth > 10 || list.items.Length > budget) return -1;
            budget -= list.items.Length;
            int fixedCount = 0, possible = 0;
            foreach (var row in list.items)
            {
                if (row == null || row.Count < 0 || row.Count > 4096) return -1;
                if (!row.Item || row.Count == 0) continue;
                var child = row.Item as LootList;
                int units = child ? Reserve(child, depth + 1, ref budget) : 1;
                if (units < 0 || units > 4096) return -1;
                int cost = units * row.Count;
                if (row.Always) fixedCount = checked(fixedCount + cost);
                else possible = Math.Max(possible, cost);
                if (fixedCount > 4096 || possible > 4096) return -1;
            }
            return fixedCount + possible;
        }
        static bool Room(Placement plan)
        {
            int slots = 0;
            for (int i = 0; i < plan.Prefabs.Length; ++i)
            {
                var stack = plan.Prefabs[i].MaxStackSize;
                if (stack < 1) return false;
                slots += 1 + (plan.Wanted.Drops[i].Quantity - 1) / stack;
            }
            var source = plan.Site.Source;
            if (!plan.Interacted && !plan.Populated && source && source.LootList)
            {
                int budget = 2048;
                int reserved = Reserve(source.LootList, 0, ref budget);
                if (reserved < 0) return false;
                slots += reserved;
                if (active && Preferences.Rules.Any(x => WatcherLootPolicy.SameLocation(x, plan.Site.Stamp))) return false;
            }
            return plan.Bag.GetFreeSpace() >= slots && plan.Bag.FirstFreeSlot() >= 0;
        }
        static bool ValidPlan(Placement plan)
        {
            if (!plan.Consistent() || GameState.CannotSaveBecauseInCombat) return false;
            var owners = Harmony.GetPatchInfo(InventoryContracts.Method(100677683));
            if (owners != null && owners.Owners.Count != 0) return false;
            var items = Resolve(plan.Wanted, true);
            return items != null && items.SequenceEqual(plan.Prefabs) && Room(plan);
        }
        static void ReviewPlacement()
        {
            if (!CurrentChest(selected) || choices.Count < 1 || choices.Count > WatcherLootPolicy.MaximumDrops ||
                choices.Any(x => x.Quantity < 1 || x.Quantity > WatcherLootPolicy.MaximumCopies)) return;
            var pile = selected.Pile;
            var trap = pile.GetComponent<Trap>();
            var plan = new Placement {
                Site = selected, Interacted = pile.HasInteracted, Populated = IsPopulated(selected.Source),
                Bag = pile.GetComponent<Inventory>(), Difficulty = pile.LockDifficulty, State = pile.CurrentState,
                Owned = pile.IsOwned, Faction = pile.StealingFactionID, Caught = pile.PlayerHasBeenCaughtStealingFrom,
                Trap = trap, Armed = trap && !trap.Disarmed, Wanted = new LootRule { Drops = choices.ToArray() }
            };
            plan.Capacity = plan.Bag.MaxItems;
            plan.Prefabs = Resolve(plan.Wanted, true);
            foreach (var cell in plan.Bag.ItemList)
            {
                if (InventoryItem.IsNullOrEmpty(cell) || cell.StackSize < 1)
                { status = "The container has an unresolved entry. Close and reopen it before retrying."; return; }
                plan.Contents.Add(new Stack(cell));
            }
            if (plan.Prefabs == null || !ValidPlan(plan))
            {
                status = "Cannot verify this chest, items or free slots. Finish other reviews, check for a first-opening rule or retry after opening.";
                return;
            }
            placement = plan;
            status = "Preview only. No items placed.";
        }
        static void DrawPlacement()
        {
            if (queued != null) { GUILayout.Label("Waiting for the pre-placement checkpoint."); return; }
            var plan = placement;
            GUILayout.Label("One-time placement   /   " + plan.Contents.Count + " occupied slots   /   " + plan.State +
                (plan.Owned || plan.Faction != FactionName.None ? "   Owned" : "") +
                (plan.Armed ? "   Armed trap" : ""));
            for (int i = 0; i < plan.Wanted.Drops.Length; ++i)
                GUILayout.Label("Add " + plan.Wanted.Drops[i].Quantity + " × " + labels[i]);
            GUILayout.Label("Creates a new pre-placement save. Adds extra copies in free slots once, preserving existing items. Locks, traps, ownership and unopened rolls still apply.");
            bool unique = plan.Wanted.Drops.Any(x => x.Unique);
            if (unique) GUILayout.Label("Unique gear may already exist in another inventory or area. Confirm only if duplicate copies are acceptable.");
            if (OptionsGui.Button(unique ? "Accept duplicate risk, checkpoint and place now" : "Confirm checkpoint and place now"))
            {
                if (!ValidPlan(plan)) { ClearEditor(); status = "Selection changed. No items placed."; return; }
                queued = plan;
            }
            else if (OptionsGui.Button("Back to item selection")) placement = null;
        }

        // Called by the host's Update. Consume the queued request before a save
        // can raise callbacks. No GUI repaint or repeated input can commit it twice.
        internal static void Tick()
        {
            var plan = queued;
            queued = null;
            if (plan == null) return;
            string title = null;
            bool checkpoint = false;
            try
            {
                status = "No placement. The selection or pre-placement save could not be verified.";
                if (!ReferenceEquals(plan, placement) || !ValidPlan(plan) || !PartyEditor.ChestCheckpoint(out title)) return;
                checkpoint = true;
                recovery="Delivery is uncertain. Inspect the chest and reload "+title+" to reverse this operation and all later changes. Placement stays locked across area changes.";
                save = GameState.LoadedFileName;
                status = "Placement stopped. Check the chest or load the pre-placement save " + title + ".";
                if (!ValidPlan(plan)) return;
                int total = 0;
                for (int i = 0; i < plan.Prefabs.Length; ++i)
                {
                    var prefab = plan.Prefabs[i];
                    int remaining = plan.Wanted.Drops[i].Quantity;
                    while (remaining > 0)
                    {
                        if (!plan.Consistent() || !prefab || !prefab.IsPrefab || prefab.MaxStackSize < 1) return;
                        int slot = plan.Bag.FirstFreeSlot();
                        int copies = Math.Min(remaining, prefab.MaxStackSize);
                        // Force a new free slot. Native stacking cannot merge into
                        // a player's pre-existing copy or a same-name quest item.
                        if (slot < 0 || slot >= plan.Capacity || plan.Contents.Any(x => x.Slot == slot) ||
                            plan.Bag.AddItem(prefab, copies, slot, true) != 0 ||
                            plan.Bag.ItemList.Count != plan.Contents.Count + 1) return;
                        var cell = plan.Bag.ItemList[plan.Contents.Count];
                        if (InventoryItem.IsNullOrEmpty(cell) || cell.uiSlot != slot || cell.StackSize != copies ||
                            !cell.Original || cell.BaseItem.IsPrefab || cell.BaseItem.Prefab != prefab ||
                            cell.BaseItem.StoredInventory != plan.Bag || plan.Contents.Any(x => x.Item == cell.BaseItem)) return;
                        plan.Contents.Add(new Stack(cell));
                        if (!plan.Consistent()) return;
                        total += copies;
                        remaining -= copies;
                    }
                }
                recovery=null;
                status = "Placed " + total + " extra item(s) in " + plan.Site.Pile.name +
                    ". Keep a new save to retain them. Undo by loading " + title + ".";
            }
            catch (Exception error)
            {
                status = checkpoint ? "Placement could not be verified. Reload " + title + "." :
                    "No placement. Could not verify the pre-placement save.";
                ModMain.FeatureError("chest placement", error);
            }
            finally { ClearEditor(); }
        }
    }
}
#endif
