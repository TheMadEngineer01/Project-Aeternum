using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Slot = Equippable.EquipmentSlot;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private sealed class GearSlot
        {
            internal Slot Location;
            internal int Set, Quick;
            internal string Key;
            internal Guid ItemId;
            internal int Amount;
            internal string Code
            {
                get { return string.Format(CultureInfo.InvariantCulture, "{0},{1},{2}", (int)Location, Set, Quick); }
            }

            internal string Label
            {
                get
                {
                    if (Quick >= 0) return Loc.Text("Quick slot") + " " + (Quick + 1);
                    if (Set >= 0) return Loc.Text("Weapon set") + " " + (Set + 1) + " · " +
                        (Location == Slot.PrimaryWeapon ? Loc.Text("Primary weapon") : Loc.Text("Secondary weapon"));
                    if (Location == Slot.RightRing) return Loc.Text("Right ring");
                    if (Location == Slot.LeftRing) return Loc.Text("Left ring");
                    return Loc.Text(Location.ToString());
                }
            }

            internal Item Held(Equipment native, QuickbarInventory bar)
            {
                if (Quick >= 0)
                {
                    if (!bar || bar.ItemList == null || Quick >= bar.MaxItems) return null;
                    var line = bar.ItemList.FirstOrDefault(t => !InventoryItem.IsNullOrEmpty(t) && t.uiSlot == Quick);
                    return line == null ? null : line.BaseItem;
                }
                if (!native || native.CurrentItems == null) return null;
                if (Set < 0) return native.CurrentItems.GetItemInSlot(Location);
                if (Set >= native.NumWeaponSets || native.CurrentItems.AlternateWeaponSets == null ||
                    Set >= native.CurrentItems.AlternateWeaponSets.Length ||
                    native.CurrentItems.AlternateWeaponSets[Set] == null) return null;
                return native.CurrentItems.GetWeaponInSlot(Location, Set);
            }

            internal bool ValidSlot()
            {
                if (Quick != -1) return Quick >= 0 && Quick < 64 && Set == -1 && Location == Slot.None;
                if (Set != -1) return Set >= 0 && Set < EquipmentSet.MAX_WEAPON_SETS &&
                    (Location == Slot.PrimaryWeapon || Location == Slot.SecondaryWeapon);
                return Location >= Slot.Head && Location <= Slot.Pet && Location != Slot.Cape_DEPRECATED;
            }
        }

        private sealed class Loadout
        {
            internal Guid Owner;
            internal string Name;
            internal readonly List<GearSlot> Items = new List<GearSlot>();

            internal static Loadout Capture(CharacterStats owner, string label)
            {
                var result = new Loadout { Owner = PersistentId(owner), Name = label };
                var equipped = owner.GetComponent<Equipment>();
                var quick = owner.GetComponent<QuickbarInventory>();
                if (result.Owner == Guid.Empty || !equipped || equipped.CurrentItems == null ||
                    equipped.HasSummonedWeapon) return null;
                var options = new List<GearSlot>();
                for (Slot slot = Slot.Head; slot <= Slot.Pet; ++slot)
                    if (slot != Slot.Cape_DEPRECATED) options.Add(new GearSlot { Location = slot, Set = -1, Quick = -1 });
                for (int i = 0; i < Math.Min(equipped.NumWeaponSets, EquipmentSet.MAX_WEAPON_SETS); ++i)
                    foreach (var weapon in new[] { Slot.PrimaryWeapon, Slot.SecondaryWeapon })
                        options.Add(new GearSlot { Location = weapon, Set = i, Quick = -1 });
                if (quick && quick.ItemList != null)
                    foreach (var cell in quick.ItemList)
                        if (!InventoryItem.IsNullOrEmpty(cell) && cell.uiSlot >= 0 && cell.uiSlot < quick.MaxItems)
                            options.Add(new GearSlot { Location = Slot.None, Set = -1, Quick = cell.uiSlot, Amount = cell.StackSize });
                foreach (var slot in options)
                {
                    var item = slot.Held(equipped, quick);
                    if (!item || !item.Prefab || !ValidId(item.Prefab.name) || !slot.ValidSlot()) continue;
                    slot.Key = item.Prefab.name;
                    slot.ItemId = PersistentId(item);
                    if (slot.Quick < 0) slot.Amount = 1;
                    if (slot.ItemId == Guid.Empty || slot.Amount < 1 || slot.Amount > item.MaxStackSize ||
                        result.Items.Any(x => x.ItemId == slot.ItemId || x.Code == slot.Code)) continue;
                    result.Items.Add(slot);
                }
                return result.Items.Count == 0 ? null : result;
            }

            // Data-only transfer. No paths, executable instructions, auto-equips,
            // actor names, external object references, or implicit item creation.
            internal string Encode()
            {
                return "AET5|" + Owner.ToString("N") + "|" + Name + "|" + string.Join("|", Items.Select(x =>
                    x.Code + "," + x.ItemId.ToString("N") + "," + x.Amount.ToString(CultureInfo.InvariantCulture) + "," + x.Key));
            }

            internal static Loadout Decode(string input, Guid owner)
            {
                if (owner == Guid.Empty || string.IsNullOrEmpty(input) || input.Length > 8192) return null;
                var parts = input.Split('|');
                if (parts.Length < 4 || parts.Length > 43 || parts[0] != "AET5" || parts[1] != owner.ToString("N") ||
                    !ValidId(parts[2]) || parts[2].Length > 32) return null;
                var value = new Loadout { Name = parts[2], Owner = owner };
                foreach (string encoded in parts.Skip(3))
                {
                    var fields = encoded.Split(',');
                    var slot = new GearSlot();
                    int index;
                    if (fields.Length != 6 || !int.TryParse(fields[0], NumberStyles.None, CultureInfo.InvariantCulture, out index) ||
                        !int.TryParse(fields[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out slot.Set) ||
                        !int.TryParse(fields[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out slot.Quick) ||
                        !Guid.TryParseExact(fields[3], "N", out slot.ItemId) || slot.ItemId == Guid.Empty ||
                        !int.TryParse(fields[4], NumberStyles.None, CultureInfo.InvariantCulture, out slot.Amount) ||
                        slot.Amount < 1 || !ValidId(fields[5])) return null;
                    slot.Location = (Slot)index;
                    slot.Key = fields[5];
                    if (!slot.ValidSlot() || (slot.Quick == -1 && slot.Amount != 1) ||
                        value.Items.Any(x => x.Code == slot.Code || x.ItemId == slot.ItemId)) return null;
                    value.Items.Add(slot);
                }
                return input == value.Encode() ? value : null;
            }
        }

        private static bool showOutfits;
        private static string outfitName = "", transferCode = "";
        private static Loadout chosenOutfit;
        private static readonly List<Loadout> Outfits = new List<Loadout>();

        private static bool SaveOutfit(Loadout outfit)
        {
            if (outfit == null || !ValidId(outfit.Name) || outfit.Name.Length > 32 ||
                outfit.Items.Count > 40 || outfit.Encode().Length > 8192 || Outfits.Count >= 24 ||
                Outfits.Any(x => x.Owner == outfit.Owner && x.Name == outfit.Name)) return false;
            Outfits.Add(outfit);
            chosenOutfit = outfit;
            return true;
        }

        private static void DrawOutfits()
        {
            showOutfits = OptionsGui.Toggle(showOutfits, "Named equipment loadouts");
            if (!showOutfits) return;
            Guid id = PersistentId(actor);
            if (id == Guid.Empty) { GUILayout.Label(Loc.Text("Unavailable")); return; }
            GUILayout.Label(Loc.Text("Profiles last until shutdown. Export the text to keep a profile. Only items with an existing identity are recorded. No items are created."));
            GUILayout.Label(Loc.Text("Profile name · up to 32 letters, digits, spaces, underscores or hyphens"));
            outfitName = LimitedField("party.loadout.name", outfitName, 32);
            if (OptionsGui.Button("Capture equipped items and quick slots") &&
                !SaveOutfit(Loadout.Capture(actor, outfitName)))
                Toolkit.Status(Loc.Text("Check the profile name, profile limit and owned item identities."));
            foreach (var profile in Outfits.Where(x => x.Owner == id))
                if (OptionsGui.ChoiceButton((chosenOutfit == profile ? "✓ " : "") + profile.Name,
                    "party.loadout." + profile.Name)) chosenOutfit = profile;
            transferCode = LimitedField("party.loadout.transfer", transferCode, 8192);
            if (OptionsGui.Button("Import profile text") && !SaveOutfit(Loadout.Decode(transferCode, id)))
                Toolkit.Status(Loc.Text("Invalid, duplicate, full or wrong-character profile."));
            if (chosenOutfit == null || chosenOutfit.Owner != id) return;
            if (OptionsGui.Button("Export selected profile to the text field")) transferCode = chosenOutfit.Encode();
            if (OptionsGui.Button("Forget selected profile"))
            {
                Outfits.Remove(chosenOutfit);
                chosenOutfit = null;
                return;
            }
            GUILayout.Label(Loc.Text("Restore one vacant slot at a time. Occupied, incompatible, scripted and protected items are left alone. Review any missing items before continuing."));
            var context = OrderContext.Capture();
            if (context == null || !context.Current()) return;
            var recipient = context.Active.SingleOrDefault(x => x.Id == id && x.Valid);
            if (recipient == null) return;
            var equipped = actor.GetComponent<Equipment>();
            var quick = actor.GetComponent<QuickbarInventory>();
            foreach (var slot in chosenOutfit.Items)
            {
                string label = slot.Label + " · " + slot.Key + " × " + slot.Amount;
                var held = slot.Held(equipped, quick);
                if (held)
                {
                    bool same = PersistentId(held) == slot.ItemId && SameId(held, slot.Key);
                    if (same && slot.Quick >= 0)
                        same = quick.ItemList.Any(x => !InventoryItem.IsNullOrEmpty(x) && x.BaseItem == held && x.StackSize == slot.Amount);
                    GUILayout.Label(label + " · " + (same ? Loc.Text("In place") : Loc.Text("Occupied or quantity changed")));
                    continue;
                }
                var move = EquipmentMove.Resolve(context, recipient, slot);
                if (move == null) { GUILayout.Label(label + " · " + Loc.Text("Missing or incompatible")); continue; }
                if (OptionsGui.ChoiceButton(Loc.Text("Review restoration") + " · " + label, "loadout.restore." + slot.Code))
                    move.Review();
            }
        }

        private sealed class EquipmentMove
        {
            internal OrderContext Context;
            internal Recipient Owner, Source;
            internal GearSlot SlotInfo;
            internal Equipment Gear;
            internal QuickbarInventory Quick;
            internal InventoryItem Stack;
            internal Item Item;
            internal int OriginalSlot;
            internal BagView Before;

            internal static EquipmentMove Resolve(OrderContext context, Recipient owner, GearSlot slot)
            {
                if (!owner.Valid || !owner.Actor || !owner.Bag || !slot.ValidSlot()) return null;
                var gear = owner.Actor.GetComponent<Equipment>();
                var bar = owner.Actor.GetComponent<QuickbarInventory>();
                if (!gear || gear.CurrentItems == null || gear.HasSummonedWeapon || slot.Held(gear, bar)) return null;
                EquipmentMove move = null;
                foreach (var bag in context.Active.Concat(new[] { context.Stash }))
                {
                    if (!bag.Bag || bag.Bag.ItemList == null) return null;
                    foreach (var cell in bag.Bag.ItemList)
                    {
                        if (InventoryItem.IsNullOrEmpty(cell)) return null;
                        var item = cell.BaseItem;
                        if (PersistentId(item) != slot.ItemId) continue;
                        if (move != null || !bag.Valid || (bag != owner && bag != context.Stash) ||
                            !SameId(item, slot.Key) || cell.StackSize != slot.Amount || item.IsPrefab ||
                            item.Location != Item.ItemLocation.Stored || item.StoredInventory != bag.Bag ||
                            item.IsQuestItem || item.IsRedirectIngredient || item.GetComponent<ScriptEvent>() ||
                            item.GetComponent<EquipmentSoulbind>() || item is Currency || item is CampingSupplies ||
                            item.FilterType == UIInventoryFilter.ItemFilterType.QUEST || item.MaxStackSize < slot.Amount) return null;
                        if (slot.Quick >= 0)
                        {
                            var consumable = item as Consumable;
                            if (!consumable || consumable.Type != Consumable.ConsumableType.Potion ||
                                !bar || bar.ItemList == null || bar.InfiniteStacking || bar.MaxItems <= slot.Quick ||
                                bar.ItemList.Count >= bar.MaxItems || bar.ItemList.Any(t => InventoryItem.IsNullOrEmpty(t) ||
                                    t.uiSlot == slot.Quick || t.BaseItem == item) ||
                                (bag.Bag.InfiniteStacking && bag.Bag.ItemList.Any(t => t != cell &&
                                    !InventoryItem.IsNullOrEmpty(t) && InventoryItem.ItemsCanStack(t.BaseItem, item)))) return null;
                        }
                        else
                        {
                            var equipment = item as Equippable;
                            if (!equipment || equipment.EquippedOwner || equipment.CantUnequip ||
                                equipment.IsSummoned || equipment.PetSlot || equipment.GrimoireSlot ||
                                !gear.HasEquipmentSlot(slot.Location) || gear.IsSlotLocked(slot.Location) ||
                                !equipment.CanUseSlot(slot.Location) || !equipment.CanEquip(owner.Actor.gameObject)) return null;
                            if (slot.Set >= 0)
                            {
                                if (gear.WeaponSlotLocked() || slot.Set >= gear.NumWeaponSets ||
                                    gear.CurrentItems.AlternateWeaponSets == null ||
                                    gear.CurrentItems.AlternateWeaponSets.Length <= slot.Set ||
                                    gear.CurrentItems.AlternateWeaponSets[slot.Set] == null) return null;
                                var adjacent = gear.CurrentItems.GetWeaponInSlot(slot.Location == Slot.PrimaryWeapon ?
                                    Slot.SecondaryWeapon : Slot.PrimaryWeapon, slot.Set);
                                if (adjacent && (adjacent.BothPrimaryAndSecondarySlot || equipment.BothPrimaryAndSecondarySlot))
                                    return null;
                            }
                        }
                        move = new EquipmentMove { Context = context, Owner = owner, Source = bag, SlotInfo = slot,
                            Gear = gear, Quick = bar, Stack = cell, Item = item, OriginalSlot = cell.uiSlot };
                    }
                }
                // Native one-argument insertion can leave a bag slot at -1. Do
                // not offer a move that cannot be snapshotted for restoration.
                // Stash rows are not constrained to actor bag slots.
                if (move != null && move.Source.Id != Guid.Empty)
                {
                    var slots = new HashSet<int>();
                    foreach (var cell in move.Source.Bag.ItemList)
                        if (cell.uiSlot < 0 || cell.uiSlot >= move.Source.Bag.MaxItems || !slots.Add(cell.uiSlot))
                            return null;
                }
                return move;
            }

            private bool Valid()
            {
                if (!Context.Current() || !Before.SameExcept(null) || actor != Owner.Actor ||
                    chosenOutfit == null || chosenOutfit.Owner != Owner.Id || !chosenOutfit.Items.Contains(SlotInfo)) return false;
                var found = Resolve(Context, Owner, SlotInfo);
                return found != null && found.Source == Source && found.Stack == Stack && found.Item == Item &&
                    found.Gear == Gear && found.Quick == Quick && found.OriginalSlot == OriginalSlot;
            }

            internal void Review()
            {
                Before = new BagView(Source);
                if (!Valid()) return;
                Toolkit.Review(Loc.Text("Review restoration"), Owner.Label,
                    Source.Label + " · " + SlotInfo.Key + " × " + SlotInfo.Amount + " · " + SlotInfo.ItemId.ToString("N").Substring(0, 8),
                    SlotInfo.Label, Loc.Text("Move this owned item to the empty slot. Keep a manual save in case native equipment effects interrupt the move."),
                    Valid, Apply);
            }

            private bool RestoreSource()
            {
                if (!Context.Current() || !Source.Bag || !Item || Stack.BaseItem != Item ||
                    PersistentId(Item) != SlotInfo.ItemId || Stack.StackSize != SlotInfo.Amount) return false;
                var target = SlotInfo.Held(Gear, Quick);
                if (target && target != Item) return false;
                if (target == Item)
                {
                    if (SlotInfo.Quick >= 0)
                    {
                        if (!Quick.ItemList.Contains(Stack) || Quick.TakeItem(Stack) != Stack) return false;
                    }
                    else
                    {
                        var undo = SlotInfo.Set >= 0 ? Gear.UnEquipWeapon((Equippable)Item, SlotInfo.Location, SlotInfo.Set) :
                            Gear.UnEquip((Equippable)Item, SlotInfo.Location);
                        if (undo != Item) return false;
                    }
                }
                if (SlotInfo.Held(Gear, Quick) || !Context.Current()) return false;
                var items = Source.Bag.ItemList;
                if (!items.Contains(Stack))
                {
                    if (items.Count >= Source.Bag.MaxItems || items.Any(x => InventoryItem.IsNullOrEmpty(x) ||
                        x.BaseItem == Item || (Source == Owner && x.uiSlot == OriginalSlot) ||
                        (Source.Bag.InfiniteStacking && InventoryItem.ItemsCanStack(x.BaseItem, Item)))) return false;
                    if (!Source.Bag.PutItem(Stack, OriginalSlot)) return false;
                }
                return items.Count == Before.Contents.Count && items.Contains(Stack) && Stack.BaseItem == Item &&
                    Stack.StackSize == SlotInfo.Amount && Item.StoredInventory == Source.Bag && Stack.uiSlot == OriginalSlot &&
                    Before.SameExcept(null);
            }

            private string Apply()
            {
                bool restored = false;
                try
                {
                    var taken = Source.Bag.TakeItem(Stack);
                    if (taken == Stack && !Source.Bag.ItemList.Contains(Stack) && !SlotInfo.Held(Gear, Quick) &&
                        Context.Current() && Source.Bag.ItemList.Count + 1 == Before.Contents.Count &&
                        Before.SameExcept(null, Stack))
                    {
                        bool moved;
                        if (SlotInfo.Quick >= 0) moved = Quick.PutItem(Stack, SlotInfo.Quick);
                        else if (SlotInfo.Set >= 0)
                            moved = !Gear.EquipWeapon((Equippable)Item, SlotInfo.Location, SlotInfo.Set);
                        else moved = !Gear.Equip((Equippable)Item, SlotInfo.Location, false);
                        if (moved && Context.Current() && SlotInfo.Held(Gear, Quick) == Item &&
                            PersistentId(Item) == SlotInfo.ItemId && Stack.StackSize == SlotInfo.Amount &&
                            !Source.Bag.ItemList.Contains(Stack) && Before.SameExcept(null, Stack))
                            return Loc.Text("Owned item restored.") + " · " + SlotInfo.Label;
                    }
                }
                catch (Exception error) { ModMain.FeatureError("loadout move", error); }
                try { restored = RestoreSource(); }
                catch (Exception error) { ModMain.FeatureError("loadout recovery", error); }
                return restored ? Loc.Text("Move interrupted. Verified the original item in its source.") :
                    Loc.Text("Recovery could not be confirmed. Do not save. Reload the manual backup.");
            }
        }
    }
}
