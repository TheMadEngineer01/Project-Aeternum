using System;
using System.Linq;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        // Mirrors SendQuantity: live nonstacking item, prefab for fungible stacks.
        // The native AddItem result is the remainder, not the credited amount.
        internal static int MoveLoot(Inventory source, InventoryItem row, Item item, Item prefab, int amount, bool overflow, bool direct)
        {
            var player = GameState.PlayerInventory;
            if (!source || !player || !item || !prefab || item.Prefab != prefab || item.IsPrefab ||
                source == player || row.BaseItem != item || amount != row.StackSize || amount < 1 ||
                item.MaxStackSize < 1 || (item.MaxStackSize == 1 && amount != 1)) return 0;
            int index = source.ItemList.IndexOf(row);
            if (index < 0 || !ReferenceEquals(source.ItemList[index], row)) return 0;
            bool money = item is Currency;
            bool stacked = item.MaxStackSize > 1;
            int request = amount;
            float balance = player.currencyTotalValue.v;
            float price = money ? item.GetValue() : 0f;
            if (money)
            {
                double total = (double)balance + (double)price * amount;
                if (!(price > 0f) || !(balance >= 0) || !(total <= 16777215) || (float)total != total) return 0;
            }
            int before = 0, stashBefore = 0;
            var stash = player.StashInventory;
            bool toStash = direct && item.OccupiesStashInventorySlot();
            bool allowStash = (overflow || toStash) && UseStash();
            if (toStash && !allowStash) return 0;
            if (!money)
            {
                int remainder = amount;
                foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
                {
                    if (!member || !member.Inventory || member.Inventory == source) return 0;
                    // A direct stash transfer reads packs only for identity and alias checks.
                    // Leave the loot in place if a possible destination has unassigned slots.
                    if (!toStash && member.Inventory.ItemList != null &&
                        member.Inventory.ItemList.Any(r => !InventoryItem.IsNullOrEmpty(r) && r.uiSlot == -1)) return 0;
                    var bag = new BagView(new Recipient { Bag = member.Inventory, Id = PersistentId(member) },
                        readOnlyPack: toStash);
                    if (!bag.Compatible(prefab) || bag.Contents.Any(x => x.Live == item)) return 0;
                    if (!toStash) remainder -= bag.Fit(prefab, remainder);
                }
                if (stash)
                {
                    var view = new BagView(new Recipient { Bag = stash });
                    if (!view.Compatible(prefab) || view.Contents.Any(x => x.Live == item)) return 0;
                    stashBefore = view.Count(prefab.name);
                    if (allowStash) remainder -= view.Fit(prefab, remainder);
                }
                request -= remainder;
                if (request < 1) return 0;
                before = PartyHelper.PartyItemCount(prefab);
                if (before < 0 || before > int.MaxValue - request) return 0;
            }
            BaseInventory destination = toStash ? (BaseInventory)stash : player;
            if (toStash && (!UseStash() || stash != player.StashInventory)) return 0;
            int remaining = destination.AddItem(stacked ? prefab : item, request);
            if (remaining < 0 || remaining > request) throw new InvalidOperationException("Invalid native loot remainder.");
            int moved = request - remaining;
            if (moved == 0) return 0;
            if (!source || row.BaseItem != item || !ReferenceEquals(source.ItemList.ElementAtOrDefault(index), row) ||
                row.StackSize != amount || source.ItemList.IndexOf(row) != index)
                throw new InvalidOperationException("The source changed during transfer.");
            if (amount == moved)
            {
                if (!ReferenceEquals(source.TakeItem(row), row) || source.ItemList.Any(x => ReferenceEquals(x,row)))
                    throw new InvalidOperationException("The source did not release the claimed item.");
                if (stacked || money)
                {
                    var persistence = item.GetComponent<Persistence>();
                    if (persistence) persistence.SetForDestroy();
                    GameUtilities.Destroy(item.gameObject);
                }
            }
            else
            {
                if (!stacked || money) throw new InvalidOperationException("Unexpected partial transfer.");
                row.SetStackSize(amount - moved);
                if (row.StackSize != amount - moved) throw new InvalidOperationException("Source stack readback failed.");
            }
            if (money ? player.currencyTotalValue.v != balance + price * moved :
                PartyHelper.PartyItemCount(prefab) != before + moved || player.currencyTotalValue.v != balance ||
                ((toStash || !allowStash) && stash &&
                    new BagView(new Recipient { Bag = stash }).Count(prefab.name) != stashBefore + (toStash ? moved : 0)))
                throw new InvalidOperationException("Loot receipt did not reconcile.");
            return moved;
        }
    }
}
