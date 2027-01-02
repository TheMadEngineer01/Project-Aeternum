using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    // Only a completed sale is eligible. Do not sweep a merchant's old inventory.
    internal static class WatcherTrades
    {
        private sealed class Sale
        {
            internal Store Shop;
            internal PlayerInventory Customer;
            internal Inventory Queue;
            internal InventoryItem[] Lines;
            internal Item[] Identity;
            internal Dictionary<int, int> Original = new Dictionary<int, int>();
            internal bool Keep;
            internal float Balance, Bank;
            internal Guid Session;
        }

        private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Static;
        private static OwnedPatchSet hooks;
        private static bool faulted;
        private static string last;

        internal static void Configure(bool enabled)
        {
            if (enabled && !faulted)
            {
                if (hooks == null) hooks = new OwnedPatchSet("NewIEMod.TradeCleanup",
                    new PatchBinding(typeof(UIStoreStorePage).GetMethod("FinalizeTransaction", Type.EmptyTypes),
                        typeof(WatcherTrades).GetMethod("Before", Private), typeof(WatcherTrades).GetMethod("After", Private)));
                if (!hooks.Active) hooks.Enable();
            }
            else if (hooks != null && hooks.Active) hooks.Disable();
        }

        internal static void Draw()
        {
            var settings = ModMain.Preferences;
            if (!String.IsNullOrEmpty(last)) GUILayout.Label(last);
            if (faulted) { GUILayout.Label(Loc.Text("Sale cleanup stopped. Check the last trade before saving.")); return; }
            bool enabled = OptionsGui.Toggle(settings.CleanSales, "Remove eligible gear after selling");
            bool keep = OptionsGui.Toggle(settings.KeepUniques, "Keep Uniques");
            if (enabled == settings.CleanSales && keep == settings.KeepUniques) return;
            if (!enabled && keep)
            {
                Configure(false);
                settings.CleanSales = false;
                settings.KeepUniques = true;
                return;
            }
            bool old = settings.CleanSales, prior = settings.KeepUniques;
            Toolkit.Preference("Merchant sale cleanup", "Keep Uniques", State(old, prior), State(enabled, keep),
                "Removed gear cannot be bought back. Turning off Keep Uniques also allows unique gear to be lost. Mixed purchases and ambiguous sales stay in stock.",
                () => !faulted && settings == ModMain.Preferences && settings.CleanSales == old && settings.KeepUniques == prior,
                () => { Configure(enabled); settings.CleanSales = enabled; settings.KeepUniques = keep; return State(enabled, keep); });
        }

        private static string State(bool enabled, bool keep)
        {
            return Loc.Text("Merchant sale cleanup") + " " + Loc.Text(enabled ? "On" : "Off") +
                " · " + Loc.Text("Keep Uniques") + " " + Loc.Text(keep ? "On" : "Off");
        }

        private static bool Live()
        {
            return !faulted && ModMain.Active && ModMain.Preferences.CleanSales && GameState.Instance &&
                GameState.s_playerCharacter && GameState.IsInGameSession && !GameState.Instance.TrialOfIron &&
                !GameState.IsLoading && !GameState.InCombat && !GameState.IsCutsceneOrConversationRunning();
        }

        private static bool Eligible(InventoryItem row, Item item, bool keep)
        {
            if (!item || item.IsPrefab || !item.Prefab || row.Original || row.StackSize != 1 || item.MaxStackSize > 1 ||
                !(item is Weapon || item.GetComponent<Armor>() || item.GetComponent<Shield>()) || item.GetComponent<EquipmentSoulbind>() ||
                item.GetComponent<ScriptEvent>() || item.IsQuestItem || item.Prefab.IsQuestItem ||
                item.NeverDropAsLoot || !item.CanSell() || (keep && (item.Unique || item.Prefab.Unique))) return false;
            var gear = item as Equippable;
            return gear && !gear.EquippedOwner && gear.DisplayName != null && gear.DisplayName.IsValidString;
        }

        private static void Before(UIStoreStorePage __instance, Store ___m_Store,
            PlayerInventory ___m_PlayerInventory, Inventory ___ToBuyItems, Inventory ___ToSellItems, out Sale __state)
        {
            __state = null;
            try
            {
                if (!Live() || !___m_Store || !___m_PlayerInventory || !___ToSellItems ||
                    !___ToBuyItems || ___ToBuyItems.ItemList.Any(x => !InventoryItem.IsNullOrEmpty(x))) return;
                var lines = ___ToSellItems.ItemList.Where(x => !InventoryItem.IsNullOrEmpty(x)).Reverse().ToArray();
                if (lines.Length == 0) return;
                var sale = new Sale { Shop = ___m_Store, Customer = ___m_PlayerInventory, Lines = lines,
                    Identity = lines.Select(x => x.BaseItem).ToArray(), Queue = ___ToSellItems,
                    Keep = ModMain.Preferences.KeepUniques, Session = GameState.s_playerCharacter.SessionID,
                    Balance = ___m_PlayerInventory.currencyTotalValue.v, Bank = ___m_Store.currencyStoreBank.v };
                foreach (var entry in sale.Shop.ItemList)
                {
                    if (InventoryItem.IsNullOrEmpty(entry)) continue;
                    var id = entry.BaseItem.GetInstanceID();
                    if (sale.Original.ContainsKey(id)) return;
                    sale.Original.Add(id, entry.StackSize);
                }
                var distinct = new HashSet<int>();
                foreach (var entry in lines)
                {
                    int id = entry.BaseItem.GetInstanceID();
                    if (sale.Original.ContainsKey(id) || !distinct.Add(id) || entry.StackSize != 1) return;
                    float price = entry.GetSellValue(sale.Shop);
                    if (!(price > 0) || float.IsInfinity(price) || sale.Balance + price <= sale.Balance || sale.Bank - price >= sale.Bank) return;
                    sale.Balance += price;
                    sale.Bank -= price;
                }
                if (sale.Bank >= 0 && !float.IsInfinity(sale.Balance)) __state = sale;
            }
            catch (Exception error) { ModMain.FeatureError("sale snapshot", error); }
        }

        private static void After(UIStoreStorePage __instance, Store ___m_Store, PlayerInventory ___m_PlayerInventory, Inventory ___ToSellItems, Sale __state)
        {
            var sale = __state;
            if (sale == null) return;
            try
            {
                if (!Live() || !sale.Shop || !sale.Customer || !sale.Queue || sale.Shop != ___m_Store ||
                    sale.Customer != ___m_PlayerInventory || sale.Queue != ___ToSellItems ||
                    GameState.s_playerCharacter.SessionID != sale.Session || ModMain.Preferences.KeepUniques != sale.Keep ||
                    sale.Queue.ItemList.Any(x => !InventoryItem.IsNullOrEmpty(x)) ||
                    sale.Customer.currencyTotalValue.v != sale.Balance || sale.Shop.currencyStoreBank.v != sale.Bank) return;
                var stock = sale.Shop.ItemList;
                int added = 0;
                foreach (var line in stock)
                {
                    if (InventoryItem.IsNullOrEmpty(line)) continue;
                    int id = line.BaseItem.GetInstanceID(), count;
                    if (!sale.Original.TryGetValue(id, out count)) { added++; continue; }
                    if (count != line.StackSize) return;
                    sale.Original.Remove(id);
                }
                if (added != sale.Lines.Length || sale.Original.Count != 0) return;
                for (int i = 0; i < sale.Lines.Length; i++)
                    if (!sale.Identity[i] || sale.Lines[i].BaseItem != sale.Identity[i] ||
                        stock.Count(x => ReferenceEquals(x, sale.Lines[i])) != 1) return;

                int removed = 0;
                for (int i = 0; i < sale.Lines.Length; i++)
                {
                    var row = sale.Lines[i];
                    var item = sale.Identity[i];
                    // TakeItem uses List.Remove and can remove an equal but unrelated item.
                    int index = stock.IndexOf(row);
                    if (index < 0 || !ReferenceEquals(stock[index], row) || !Eligible(row, item, sale.Keep)) continue;
                    if (!Live() || row.BaseItem != item || sale.Shop.ItemList != stock ||
                        sale.Customer.currencyTotalValue.v != sale.Balance || sale.Shop.currencyStoreBank.v != sale.Bank) break;
                    if (!ReferenceEquals(sale.Shop.TakeItem(row), row) || stock.Any(x => ReferenceEquals(x, row)))
                        throw new InvalidOperationException("Merchant transfer did not settle.");
                    var persistence = item.GetComponent<Persistence>();
                    if (persistence) persistence.SetForDestroy();
                    GameUtilities.Destroy(item.gameObject);
                    removed++;
                }
                if (removed > 0) __instance.StoreGrid.Reload();
                last = Loc.Text("Sold gear removed") + " " + removed + "/" + sale.Lines.Length;
            }
            catch (Exception error) { faulted = true; ModMain.FeatureError("sale reconciliation", error); }
        }
    }
}
