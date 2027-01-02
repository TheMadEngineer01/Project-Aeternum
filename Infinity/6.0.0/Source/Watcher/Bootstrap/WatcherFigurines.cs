using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Mode = Consumable.UsageMode;

namespace NewIEMod
{
    public static partial class AbilityFeatures
    {
        private sealed class FigurineLease
        {
            internal Consumable Item;
            internal QuickbarInventory Bar;
            internal int Id, Limit = 1;
            internal Mode Recovery = Mode.PerRest;
            internal bool Unlimited;
            internal Summon Summon;
            internal float Before, Applied;
            internal bool DurationConflict;
        }

        private static readonly Dictionary<Consumable,FigurineLease> figurineLeases =
            new Dictionary<Consumable,FigurineLease>();
        private static readonly int[] FigurineAbilities = { 976,977,977,978,979,980,981,982,1799 };
        private static bool figurineMaster;
        private static float nextFigurineScan;
        private static FigurinePreferences figurineRules;
        private static string figurineStatus = "Enable IE Mod to apply figurine rules.";

        // The two audited versions use these private handlers in Start/OnDestroy.
        // Inspect only. Do not assign the static backing fields or call Start twice.
        private static class NativeFigurines
        {
            private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
            private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic;
            internal static readonly FieldInfo End = typeof(GameState).GetField("OnCombatEnd", Static);
            internal static readonly FieldInfo Rest = typeof(GameState).GetField("OnResting", Static);
            internal static readonly MethodInfo AfterEnd = typeof(Consumable).GetMethod("HandleGameUtilitiesOnCombatEnd", Instance);
            internal static readonly MethodInfo AfterRest = typeof(Consumable).GetMethod("HandleGameOnResting", Instance);
            internal static int Count(FieldInfo field, MethodInfo method, Consumable item)
            {
                var handlers = (EventHandler)field.GetValue(null);
                int count = 0;
                if (handlers != null)
                    foreach (var d in handlers.GetInvocationList())
                        if (ReferenceEquals(d.Target, item) && d.Method == method) ++count;
                return count;
            }
            internal static bool Matches(Consumable item, Mode mode)
            {
                return Count(End, AfterEnd, item) == (mode == Mode.PerEncounter ? 1 : 0) &&
                       Count(Rest, AfterRest, item) == (mode == Mode.PerRest ? 1 : 0);
            }
            internal static void Change(Consumable item, Mode mode, bool add)
            {
                var method = mode == Mode.PerRest ? AfterRest : AfterEnd;
                var handler = (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), item, method);
                if (mode == Mode.PerRest)
                {
                    if (add) GameState.OnResting += handler;
                    else GameState.OnResting -= handler;
                }
                else
                {
                    if (add) GameState.OnCombatEnd += handler;
                    else GameState.OnCombatEnd -= handler;
                }
            }
            internal static bool Move(Consumable item, Mode target)
            {
                Mode old = item.UsageType;
                if ((old != Mode.PerRest && old != Mode.PerEncounter) || !Matches(item, old)) return false;
                if (old == target) return true;
                bool added = false, removed = false, committed = false;
                try
                {
                    Change(item, target, true); added = true;
                    Change(item, old, false); removed = true;
                    if (!Matches(item, target)) return false;
                    item.UsageType = target;
                    committed = true;
                    return true;
                }
                finally
                {
                    if (!committed)
                    {
                        if (removed) Change(item, old, true);
                        if (added) Change(item, target, false);
                    }
                }
            }
        }

        private static bool FigurineWorld()
        {
            return GameState.Instance && GameState.IsInGameSession && !GameState.IsLoading &&
                !GameState.Instance.TrialOfIron && GameState.s_playerCharacter && GameState.PlayerInventory &&
                !GameState.CurrentSceneIsTransitionScene() && PartyMemberAI.PartyMembers != null;
        }

        private static bool KnownFigurine(Consumable item, QuickbarInventory bar, int id)
        {
            string key;
            if (!item || !bar || item.GetType() != typeof(Consumable) || item.Type != Consumable.ConsumableType.Figurine ||
                item.m_originalItem || item.IsPrefab || item.MaxStackSize != 1 || item.StoredInventory != bar || !item.gameObject.scene.IsValid() ||
                !item.Prefab || item.Prefab == item || !Figurines.TryGetValue(id, out key) ||
                !String.Equals(item.Prefab.name, key, StringComparison.OrdinalIgnoreCase)) return false;
            var name = item.DisplayName;
            if (name == null || name.Package != 0 || (int)name.StringTable != 5 || name.StringID != id) return false;
            var ability = item.Ability;
            if (!ability || ability.gameObject != item.gameObject || ability.DisplayName == null ||
                ability.DisplayName.Package != 0 || (int)ability.DisplayName.StringTable != 6) return false;
            int i = Array.IndexOf(FigurinePreferences.Ids, id);
            return i >= 0 && ability.DisplayName.StringID == FigurineAbilities[i];
        }

        // A consumable's temporary cast clone has m_originalItem set. Only lease
        // the original reference stored in exactly one eligible quick slot.
        private static Dictionary<Consumable,QuickbarInventory> EquippedFigurines()
        {
            var slots = new Dictionary<Consumable,QuickbarInventory>();
            foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
            {
                if (!member || !member.IsActiveInParty || !member.gameObject.scene.IsValid()) continue;
                var bar = member.GetComponent<QuickbarInventory>();
                if (!bar || bar.ItemList == null) continue;
                var occupied = new Dictionary<int,Consumable>();
                foreach (var cell in bar.ItemList)
                {
                    if (InventoryItem.IsNullOrEmpty(cell)) continue;
                    var item = cell.BaseItem as Consumable;
                    Consumable other;
                    bool duplicate = occupied.TryGetValue(cell.uiSlot, out other);
                    if (duplicate && other && slots.ContainsKey(other)) slots[other] = null;
                    if (!duplicate) occupied.Add(cell.uiSlot, item);
                    if (!item || item.Type != Consumable.ConsumableType.Figurine) continue;
                    if (duplicate || slots.ContainsKey(item) || cell.uiSlot < 0 || cell.uiSlot >= bar.MaxItems ||
                        cell.StackSize != 1 || item.DisplayName == null || !KnownFigurine(item, bar, item.DisplayName.StringID))
                        slots[item] = null;
                    else slots.Add(item, bar);
                }
            }
            return slots;
        }

        private static bool ReleaseFigurine(FigurineLease lease)
        {
            var item = lease.Item;
            lease.Unlimited = false;
            if (lease.Summon && lease.Summon.Duration == lease.Applied) lease.Summon.Duration = lease.Before;
            lease.Summon = null;
            if (!item) return true; // OnDestroy removed the currently selected native handler.
            bool ok = true;
            if (lease.Recovery != Mode.PerRest && item.UsageType == lease.Recovery)
                ok = NativeFigurines.Move(item, Mode.PerRest);
            if (lease.Limit != 1 && item.UsageCount == lease.Limit) item.UsageCount = 1;
            return ok;
        }

        private static int ReleaseFigurines()
        {
            int conflicts = 0;
            foreach (var lease in figurineLeases.Values)
                if (!ReleaseFigurine(lease)) ++conflicts;
            figurineLeases.Clear();
            return conflicts;
        }

        private static void RefreshFigurines()
        {
            if (figurinePatch != null && figurinePatch.Active && ForeignFigurinePatch())
                throw new InvalidOperationException("Another mod edits consumable costs.");
            if (!FigurineWorld())
            {
                if (ReleaseFigurines() != 0) figurineFeedback = "A recovery handler changed. Reload before using figurines.";
                figurineStatus = "Waiting for an active party in a regular save. Trial of Iron is excluded.";
                return;
            }
            var slots = EquippedFigurines();
            int skipped = 0;
            foreach (var pair in new List<KeyValuePair<Consumable,FigurineLease>>(figurineLeases))
            {
                QuickbarInventory bar;
                var item = pair.Key;
                if (item && slots.TryGetValue(item, out bar) && bar && bar == pair.Value.Bar &&
                    item.DisplayName.StringID == pair.Value.Id) continue;
                if (!ReleaseFigurine(pair.Value)) ++skipped;
                figurineLeases.Remove(item);
            }
            foreach (var pair in slots)
            {
                var item = pair.Key;
                if (!pair.Value) { ++skipped; continue; }
                int id = item.DisplayName.StringID, recovery, charges;
                figurineRules.Resolve(id, out recovery, out charges);
                var mode = recovery == 2 ? Mode.PerEncounter : Mode.PerRest;
                bool unlimited = charges == FigurinePreferences.Unlimited;
                int duration = figurineRules.SecondsFor(id);
                if (mode == Mode.PerRest && charges <= 1 && duration == 0) continue;
                FigurineLease lease;
                if (!figurineLeases.TryGetValue(item, out lease))
                    lease = new FigurineLease { Item=item, Id=id, Bar=pair.Value };
                int spent = item.UsageCount - item.UsesRemaining;
                // An unstarted item has no subscriber. Never add one preemptively.
                if (spent < 0 || spent > 9 || item.UsageCount != lease.Limit || item.UsageType != lease.Recovery ||
                    !NativeFigurines.Move(item, mode))
                {
                    if (figurineLeases.Remove(item)) ReleaseFigurine(lease);
                    ++skipped;
                    continue;
                }
                lease.Recovery = mode;
                lease.Limit = unlimited ? spent + 1 : Math.Max(1, charges);
                lease.Unlimited = unlimited;
                item.UsageCount = lease.Limit;
                figurineLeases[item] = lease;
                if (duration != 0 && !TryDuration(lease,duration)) ++skipped;
            }
            figurineStatus = "Quick-slot copies with changes: " + figurineLeases.Count +
                ". Waiting for initialization or skipped due to a conflict: " + skipped + ".";
        }

        internal static void ConfigureFigurines(bool enabled)
        {
            figurineMaster = enabled;
            figurineRules = null;
            int conflicts = ReleaseFigurines();
            if (conflicts != 0) figurineFeedback = "A recovery handler changed. Reload before using figurines.";
            var options = ModMain.Preferences;
            var prefs = !enabled || options == null || options.FigurineRules == null ? null : options.FigurineRules.Validated();
            if (prefs == null || !prefs.Enabled)
            {
                SetUnlimitedPatch(false);
                figurineStatus = !enabled ? "Enable IE Mod to apply figurine rules." : "Figurine rules are off.";
                return;
            }
            try
            {
                bool unlimited = false;
                foreach (int id in FigurinePreferences.Ids)
                {
                    int recovery, charges;
                    prefs.Resolve(id, out recovery, out charges);
                    if (charges == FigurinePreferences.Unlimited) unlimited = true;
                }
                SetUnlimitedPatch(unlimited);
                figurineRules = prefs;
                figurineStatus = "Waiting for the first inventory check.";
                nextFigurineScan = 0;
            }
            catch (Exception error)
            {
                figurineStatus = "Figurine rules suspended. Check compatibility and reset or choose a finite count.";
                ModMain.FeatureError("figurine rules", error);
            }
        }

        internal static void TickFigurines()
        {
            if (figurineRules == null || !ModMain.Active) return;
            if (!GameState.IsLoading && Time.realtimeSinceStartup < nextFigurineScan) return;
            nextFigurineScan = Time.realtimeSinceStartup + .25f;
            try { RefreshFigurines(); }
            catch (Exception error)
            {
                figurineRules = null;
                figurineStatus = "Figurine rules suspended. Reset and reload before retrying.";
                ModMain.FeatureError("figurine inventory", error);
                ReleaseFigurines();
                SetUnlimitedPatch(false);
            }
        }
    }
}
