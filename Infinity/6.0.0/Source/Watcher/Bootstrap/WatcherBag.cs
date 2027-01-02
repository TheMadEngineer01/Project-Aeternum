using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Slot=Equippable.EquipmentSlot;
namespace NewIEMod
{
    public static partial class InventoryFeatures
    {
        [ThreadStatic] static bool inspecting;
        static string protection;
        static InventorySettings last;
        static LootPreferences lastRules;
        static bool persisted, preview, drop, pendingDrop;
        internal static Action ReturnToGame;
        static int scene;
        static GameObject owner;
        internal static void Remember(Settings s,bool written)
        {
            last=s.Inventory==null?null:s.Inventory.Copy(); lastRules=s.ContainerLoot; persisted=written;
            protection=null;
        }
        static bool Lost(InventorySettings from,InventorySettings to)
        {
            return from.Quick && !to.Quick || from.Sets && !to.Sets || from.Head && !to.Head ||
                from.Pet && !to.Pet || from.Other && !to.Other;
        }
        static int NativeMax()
        {
            capacityReadDepth++;
            try { return ItemMod.MaximumModValue; }
            finally { capacityReadDepth--; }
        }
        internal static bool Protect(InventorySettings next)
        {
            protection=null;
            if (!Lost(current,next) || !GameState.IsInGameSession) return true;
            if (GameState.IsLoading || !GameState.s_playerCharacter || GameState.InCombat)
            { protection="Wait until the party is safely exploring to reduce access."; return false; }
            try
            {
                var conflicts=CheckParty(next,false);
                if (conflicts.Count==0) return true;
                protection="Move these items using the normal inventory first.\n"+String.Join("\n",conflicts.ToArray());
            }
            catch { protection="Slot access could not be verified. Keep the current layout."; }
            return false;
        }
        static List<string> CheckParty(InventorySettings next,bool display)
        {
            var rows=new List<string>();
            bool any=false;
            foreach(var a in PartyMemberAI.OnlyPrimaryPartyMembers)
            {
                if (!a || !a.IsActiveInParty) continue;
                any=true;
                var stats=a.GetComponent<CharacterStats>(); var equip=a.GetComponent<Equipment>(); var q=a.GetComponent<QuickbarInventory>();
                if (!stats || !equip || equip.CurrentItems==null || !q || q.ItemList==null)
                { rows.Add("One party member's equipment is unavailable."); continue; }
                string name=stats.Name();
                int quick,sets;
                var gear=equip.CurrentItems;
                try
                {
                    inspecting=true;
                    quick=stats.MaxQuickSlots; sets=stats.MaxWeaponSets;
                    if (display) GUILayout.Label(name+"   •   Native → available\nQuick slots  "+quick+" → "+(next.Quick?Math.Max(quick,6):quick)+
                        "   •   Weapon sets  "+sets+" → "+(next.Sets?Math.Max(sets,4):sets));
                    if (!next.Quick && current.Quick)
                        foreach (var cell in q.ItemList.Where(c=>!InventoryItem.IsNullOrEmpty(c) && c.uiSlot>=quick))
                            rows.Add(name+" / Quick "+(cell.uiSlot+1)+" / "+cell.BaseItem.name);
                    if (!next.Sets && current.Sets)
                    {
                        if (gear.AlternateWeaponSets==null) rows.Add(name+" / Cannot confirm weapon sets");
                        else for(int i=sets;i<gear.AlternateWeaponSets.Length;i++)
                        {
                            var pair=gear.AlternateWeaponSets[i];
                            if (pair==null) continue;
                            foreach(var item in new[]{pair.PrimaryWeapon,pair.SecondaryWeapon})
                                if (item) rows.Add(name+" / Set "+(i+1)+" / "+item.name);
                        }
                        if (gear.SelectedWeaponSet>=sets) rows.Add(name+" / Switch to a native weapon set");
                    }
                    foreach (Slot slot in Enum.GetValues(typeof(Slot)))
                    {
                        if (!SupportedSlot(slot)) continue;
                        bool native=equip.HasEquipmentSlot(slot);
                        if (display && (slot==Slot.Head || slot==Slot.Pet || !native))
                            GUILayout.Label(slot+"   "+(native?"Native":Access(next,slot)?"Expanded":"Locked"));
                        if (!native && Access(current,slot) && !Access(next,slot))
                        {
                            var item=gear.GetItemInSlot(slot);
                            if (item) rows.Add(name+" / "+slot+" / "+item.name);
                        }
                    }
                    if (display)
                    {
                        int cap=NativeMax()+next.ExtraEnchantmentCapacity;
                        foreach(var item in gear.Where(x=>x).Distinct())
                        {
                            int used=item.TotalItemModValue();
                            if (used>0) GUILayout.Label(item.name+"   "+used+" / "+cap+"   "+
                                (used>cap?"Over cap. Existing upgrades stay intact.":(cap-used)+" remaining"));
                        }
                    }
                }
                finally { inspecting=false; }
            }
            if (!any) rows.Add("Party equipment could not be verified.");
            return rows;
        }
        static bool SupportedSlot(Slot slot)
        {
            switch (slot)
            {
                case Slot.Head: case Slot.Neck: case Slot.Armor: case Slot.RightRing: case Slot.LeftRing:
                case Slot.Hands: case Slot.Feet: case Slot.Waist: case Slot.Grimoire: case Slot.Pet: return true;
                default: return false;
            }
        }
        static bool Access(InventorySettings s,Slot slot)
        { return s!=null && SupportedSlot(slot) && (slot==Slot.Head ? s.Head : slot==Slot.Pet ? s.Pet : s.Other); }
        static void SlotsUI(InventorySettings d)
        {
            bool q=OptionsGui.Toggle(d.Quick,"Expand quick slots to at least six");
            bool w=OptionsGui.Toggle(d.Sets,"Expand weapon sets to at least four");
            bool h=OptionsGui.Toggle(d.Head,"Unlock headgear");
            bool p=OptionsGui.Toggle(d.Pet,"Unlock companion pets");
            bool o=OptionsGui.Toggle(d.Other,"Unlock remaining equipment slots");
            if (q!=d.Quick || w!=d.Sets || h!=d.Head || p!=d.Pet || o!=d.Other)
            {
                d.Split=true; d.QuickOnly=q; d.WeaponOnly=w; d.HeadOnly=h; d.PetOnly=p; d.OtherOnly=o;
                d.AllInventorySlots=q && w && h && p && o; d.UnlockEquipmentSlots=h && p;
            }
        }
        static int requestedBonus=-1, previousBonus, bonusArea;
        static GameObject bonusOwner;
        static bool PendingReduction(int from,int to,int original,int area,int observedArea,bool sameActor)
        {
            return sameActor && area==observedArea && from==original && to>=0 && to<from;
        }
        static void EnchantmentSlider(InventorySettings d)
        {
            bool live=GameState.IsInGameSession && !GameState.IsLoading && GameState.s_playerCharacter;
            int before=d.ExtraEnchantmentCapacity;
            if (!PendingReduction(before,requestedBonus,previousBonus,bonusArea,GameState.NumSceneLoads,
                live && bonusOwner && bonusOwner==GameState.s_playerCharacter.gameObject))
            { requestedBonus=-1; bonusOwner=null; }
            int shown=requestedBonus<0 ? before : requestedBonus;
            int next=Mathf.RoundToInt(OptionsGui.HorizontalSlider("Extra enchantment capacity",shown,0,50));
            if (!live || next>=before)
            { d.ExtraEnchantmentCapacity=next; requestedBonus=-1; bonusOwner=null; return; }
            previousBonus=before; requestedBonus=next; bonusArea=GameState.NumSceneLoads;
            bonusOwner=GameState.s_playerCharacter.gameObject;
            GUILayout.Label("Proposed bonus   "+next+"   •   Check equipped items below. Existing upgrades stay intact.");
            var proposed=d.Copy(); proposed.ExtraEnchantmentCapacity=next;
            bool ready=false;
            try
            {
                var warnings=CheckParty(proposed,true);
                foreach (var row in warnings) GUILayout.Label(row);
                ready=warnings.Count==0;
            }
            catch (InvalidOperationException) { GUILayout.Label("Wait for a stable party to review this change."); }
            if (ready && OptionsGui.Button("Apply lower enchantment limit"))
            { d.ExtraEnchantmentCapacity=next; requestedBonus=-1; bonusOwner=null; GUI.changed=true; }
            if (OptionsGui.Button("Keep current enchantment limit")) { requestedBonus=-1; bonusOwner=null; }
        }
        static void Limits(InventorySettings d)
        {
            if (!GameState.IsInGameSession || GameState.IsLoading || !GameState.s_playerCharacter) return;
            int cap=d.CampingSupplyLimit>0 ? d.CampingSupplyLimit : d.NoCampingSuppliesConsumed ? 99 : NativeSupplies();
            GUILayout.Label("Effective camping limit   "+cap);
            if (GameState.PlayerInventory && GameState.PlayerInventory.CampingSuppliesTotal>cap)
                GUILayout.Label("You carry more supplies than this limit. Use the excess before reducing capacity.");
            GUILayout.Label("Native enchantment limit   "+NativeMax()+"   •   Bonus   "+d.ExtraEnchantmentCapacity+
                ". The game still checks materials, eligibility and soulbinding.");
            preview=OptionsGui.Toggle(preview,"Inspect party slots and equipped enchantments");
            if (preview && requestedBonus<0) foreach(var warning in CheckParty(d,true)) GUILayout.Label(warning);
        }
        static int NativeSupplies()
        {
            inspecting=true;
            try { return CampingSupplies.StackMaximum; }
            finally { inspecting=false; }
        }
        static bool CanDrop()
        {
            return ModMain.Active && DropItemsFeatures.Active && GameState.IsInGameSession && GameState.s_playerCharacter &&
                !GameState.InCombat && !GameState.IsLoading && !GameState.Instance.TrialOfIron && !Cutscene.CutsceneActive &&
                !GameState.IsCutsceneOrConversationRunning() && !Toolkit.Reviewing && !GameState.CurrentSceneIsTransitionScene();
        }
        static void Ground()
        {
            if (!CanDrop()) { drop=false; return; }
            if (!drop)
            {
                if (OptionsGui.Button("Drop Items • review ground container"))
                { drop=true; scene=GameState.NumSceneLoads; owner=GameState.s_playerCharacter.gameObject; }
                return;
            }
            GUILayout.Label("Open an empty ground container and choose quantities in the native inventory. Pick items back up from the ground. Cancel before moving any items to leave inventory unchanged.");
            if (OptionsGui.Button("Cancel ground container")) drop=false;
            else if (OptionsGui.Button("Open ground container")) { drop=false; pendingDrop=true; }
        }
        internal static void GroundTick()
        {
            if (!BepInExOptions.Open || ModMain.SettingsTab!=3) drop=pendingDrop=false;
            if (!pendingDrop) return;
            pendingDrop=false;
            try
            {
                if (!CanDrop() || GameState.NumSceneLoads!=scene || !owner || owner!=GameState.s_playerCharacter.gameObject ||
                    !DropItemsFeatures.TryOpenDropContainer())
                { protection="No container opened. Check the selected character and close other inventory windows first."; return; }
            }
            catch { protection="Native ground container unavailable. Check the inventory before continuing."; return; }
            if (ReturnToGame!=null) ReturnToGame();
        }
        internal static void Footer()
        {
            var s=ModMain.Preferences;
            bool edited=last==null || s.Inventory==null || !s.Inventory.Same(last) || s.ContainerLoot!=lastRules;
            GUILayout.Label(edited?"Inventory preferences changed. Save preferences to keep them.":persisted?"Inventory preferences saved.":"Using default Inventory preferences.");
            if (protection!=null) GUILayout.Label(protection);
            GUILayout.Label("Restoring preferences leaves loot, equipment and upgrades already in the save intact.");
            if (edited && last!=null && OptionsGui.Button("Revert inventory options and rules"))
            {
                if (ModMain.ConfigureInventory(last)) WatcherLoot.Rollback(lastRules);
            }
            if (OptionsGui.Button("Reset Inventory options • keep configured rules")) ModMain.ConfigureInventory(new InventorySettings());
            if (OptionsGui.Button("Items • orders, area loot, trade and crafting")) BepInExOptions.RequestCategory("Items");
            if (OptionsGui.Button("Abilities • recovery")) BepInExOptions.RequestCategory("Abilities");
            if (OptionsGui.Button("Interface • icon sizing")) BepInExOptions.RequestCategory("Interface");
        }
    }
}
