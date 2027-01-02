using System;
using System.Collections.Generic;
using System.Text;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static partial class AbilityFeatures
    {
        static readonly Dictionary<int,string> Figurines = new Dictionary<int,string>
        {
            { 711,"Figurine_Ashwood_Cameo" }, { 2368,"Figurine_Blighted_Coals" },
            { 691,"Figurine_Bronze_Horn" }, { 708,"Figurine_Ebony_Spider" },
            { 707,"Figurine_Iridescent_Scarab" }, { 709,"Figurine_Ivory_Wurm" },
            { 710,"Figurine_Oaken_Scarab" }, { 712,"Figurine_Obsidian_Lamp" },
            { 2255,"Figurine_The_Nautlius_of_Or-Grammon" }
        };
        static string usagePreview;
        static void UsagePanel(AbilitySettings draft, Action<AbilitySettings> configure)
        {
            GUILayout.Label("Arcane Veil changes only known party abilities. Choose a mode at the title screen before loading a disposable save.");
            ModMain.DrawChoice("Arcane Veil", draft.InfinityVeil,
                new [] { "Native", "Per encounter", "Modal" }, choice =>
                {
                    if (!BepInExOptions.TitleScreen || GameState.IsLoading || GameState.IsInGameSession)
                    { notice = "Return to the title screen to change Arcane Veil."; return; }
                    var value = ModMain.Preferences.Abilities.Clone();
                    value.InfinityVeil = choice;
                    configure(value);
                }, 6114);
            if (!String.IsNullOrEmpty(notice) && notice.StartsWith("Return to the title")) GUILayout.Label(notice);
        }

        static void InspectFigurines()
        {
            if (OptionsGui.Button("Inspect party figurines"))
            {
                try { usagePreview = ReadQuickSlots(); }
                catch (Exception) { usagePreview = "The party inventory is unavailable."; }
            }
            if (GameState.IsLoading || !GameState.IsInGameSession) usagePreview = null;
            if (usagePreview != null) GUILayout.Label(usagePreview);
        }

        static string ReadQuickSlots()
        {
            if (GameState.IsLoading || !GameState.IsInGameSession || GameState.InCombat)
                return "Check quick slots outside combat.";
            var summary = new StringBuilder();
            var seen = new HashSet<Consumable>();
            foreach (var actor in LoadedActors(null))
            {
                if (!actor || (!actor.IsPartyMember && !actor.GetComponent<Player>())) continue;
                var bar = actor.GetComponent<QuickbarInventory>();
                if (!bar || bar.ItemList == null) continue;
                foreach (var cell in bar.ItemList)
                {
                    if (InventoryItem.IsNullOrEmpty(cell) || cell.uiSlot < 0 || cell.uiSlot >= bar.MaxItems || cell.StackSize != 1) continue;
                    var item = cell.BaseItem as Consumable;
                    if (!item || !item.Prefab || item.DisplayName == null || item.DisplayName.Package != 0 ||
                        (int)item.DisplayName.StringTable != 5 || !item.Ability) continue;
                    string key;
                    if (!Figurines.TryGetValue(item.DisplayName.StringID, out key) ||
                        !String.Equals(item.Prefab.name,key,StringComparison.OrdinalIgnoreCase) || !seen.Add(item)) continue;
                    summary.Append(actor.Name()).Append("   /   Slot ").Append(cell.uiSlot + 1).Append("   /   Item ").Append(item.DisplayName.StringID).Append("   ").Append(item.DisplayName.GetText())
                        .Append("   ").Append(WatcherMagicRules.Balance(item.UsesRemaining,item.UsageCount))
                        .Append("   ").Append(item.UsageType).Append("   ").AppendLine(SummonTime(item));
                }
            }
            return seen.Count == 0 ? "No verified figurine in loaded party quick slots." :
                "Quick-slot snapshot. Refresh after a swap, fight or rest.\n" + summary.ToString();
        }

        // Reuse the existing per-instance ownership plan, rollback and rebind logic. No prefab edits.
        static void PlanVeil(Plan plan, List<GenericAbility> abilities, int mode)
        {
            foreach (var ability in abilities)
            {
                if (!ability || !ability.gameObject.scene.IsValid()) continue;
                var id = ability.DisplayName;
                if (id == null || id.Package != 0 || (int)id.StringTable != 6 || id.StringID != 26) continue;
                string prefab = ability.gameObject.name;
                if (prefab != "Arcane_Veil" && prefab != "Arcane_Veil(Clone)") continue;
                ApplyAbility(plan, ability, new AbilityModEntry {
                    Name = "Arcane Veil", Modal = mode == 2, UseType = mode == 1 ? "PERENCOUNTER" : null
                });
            }
        }
    }
}
