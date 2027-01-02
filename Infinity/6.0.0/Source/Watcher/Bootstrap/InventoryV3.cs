using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private enum OrderMode { Single, Stash, Shared, Each }
        private enum OrderKind { Exact, Weapons, Armor, Accessories, Capes, Potions, Food, Scrolls, Traps, Drugs }
        private static readonly string[] OrderLabels = {
            "Selected item", "Weapons and shields", "Armor", "Accessories", "Capes", "Potions", "Food", "Scrolls", "Traps", "Drugs"
        };
        private static readonly string[] OrderModes = {
            "One recipient", "Shared stash", "Distribute one set", "A set per active member"
        };

        // InstanceID.Guid allocates an identity when both fields are blank. A
        // read-only preview must never create one or repair inconsistent data.
        internal static Guid PersistentId(Component part)
        {
            var key = part ? part.GetComponent<InstanceID>() : null;
            if (!key) return Guid.Empty;
            Guid saved;
            if (string.IsNullOrEmpty(key.UniqueID)) return key.m_Guid;
            if (!Guid.TryParse(key.UniqueID, out saved) || saved == Guid.Empty ||
                (key.m_Guid != Guid.Empty && key.m_Guid != saved)) return Guid.Empty;
            return saved;
        }

        private static bool UseStash()
        {
            return GameState.PlayerInventory && GameState.PlayerInventory.StashInventory &&
                GameState.Option.GetOption(GameOption.BoolOption.DONT_RESTRICT_STASH);
        }

        // Capture local object identity AND persistent identity. Never persist a Unity
        // instance ID as a save key or use a display name as an inventory lookup.
        private sealed class OrderContext
        {
            internal readonly Player Player = GameState.s_playerCharacter;
            internal readonly Guid Session = GameState.s_playerCharacter.SessionID;
            internal readonly string File = GameState.LoadedFileName;
            internal readonly int Loads = GameState.NumSceneLoads;
            internal readonly bool CanStash = UseStash();
            internal readonly List<Recipient> Active = new List<Recipient>();
            internal readonly List<StoredCharacterInfo> Reserves = new List<StoredCharacterInfo>();
            private readonly Stronghold stronghold = GameState.Stronghold;
            private readonly List<Guid> reserveIds = new List<Guid>();
            internal Recipient Stash;

            internal static OrderContext Capture()
            {
                if (!Ready() || GameState.IsClosingPartyManager || Open(UIPartyManager.Instance)) return null;
                var state = new OrderContext();
                if (state.Session == Guid.Empty) return null;
                var ids = new HashSet<Guid>();
                var bags = new HashSet<int>();
                foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
                {
                    if (!member || !member.Inventory || !bags.Add(member.Inventory.GetInstanceID())) return null;
                    var stats = member.GetComponent<CharacterStats>();
                    if (!stats || member.Inventory.gameObject != member.gameObject) return null;
                    Guid id = PersistentId(stats);
                    if (id == Guid.Empty || !ids.Add(id)) return null;
                    state.Active.Add(new Recipient {
                        Actor = stats, Bag = member.Inventory, Id = id, Valid = Eligible(stats),
                        Label = CharacterStats.Name(stats) + " [" + id.ToString("N").Substring(0, 8) + "]"
                    });
                }
                if (state.Active.Count < 1 || state.Active.Count > 12 ||
                    state.Active.Count(x => x.Bag == GameState.PlayerInventory) != 1) return null;
                if (GameState.Stronghold)
                {
                    foreach (var stored in GameState.Stronghold.GetCompanions())
                    {
                        if (!stored || stored.GUID == Guid.Empty || !ids.Add(stored.GUID)) return null;
                        state.Reserves.Add(stored);
                        state.reserveIds.Add(stored.GUID);
                    }
                }
                var stash = GameState.PlayerInventory.StashInventory;
                if (!stash || !bags.Add(stash.GetInstanceID())) return null;
                state.Stash = new Recipient { Bag = stash, Label = Loc.Text("Shared stash"), Valid = state.CanStash };
                return state;
            }

            internal bool Current()
            {
                if (!Player || Player != GameState.s_playerCharacter || Session != Player.SessionID ||
                    !WatcherSaves.SameEditFile(File) ||
                    Loads != GameState.NumSceneLoads || !ModMain.Active || !GameState.Instance ||
                    GameState.Instance.TrialOfIron || !Ready() || UseStash() != CanStash ||
                    GameState.IsClosingPartyManager || Open(UIPartyManager.Instance) ||
                    Stash.Bag != GameState.PlayerInventory.StashInventory) return false;
                var current = PartyMemberAI.OnlyPrimaryPartyMembers.ToArray();
                if (current.Length != Active.Count) return false;
                // Require a new preview after reordering. Recipient selection remains
                // pinned to the original GUID, never to the vacated portrait slot.
                for (int i = 0; i < Active.Count; i++)
                {
                    var old = Active[i];
                    var member = current[i];
                    if (!old.Actor || !member || !old.Bag || member.Inventory != old.Bag ||
                        member.gameObject != old.Actor.gameObject || old.Id != PersistentId(old.Actor) ||
                        Eligible(old.Actor) != old.Valid) return false;
                }
                if (!ReferenceEquals(stronghold, GameState.Stronghold)) return false;
                if (!GameState.Stronghold) return Reserves.Count == 0 && ReferenceEquals(stronghold, null);
                var roster = GameState.Stronghold.GetCompanions();
                if (roster.Count != Reserves.Count) return false;
                for (int i = 0; i < Reserves.Count; i++)
                {
                    var stored = Reserves[i];
                    if (!stored || stored.GUID != reserveIds[i] || !roster.Contains(stored) ||
                        stronghold.GetStoredCompanion(reserveIds[i]) != stored) return false;
                }
                return true;
            }
        }

        private sealed class Recipient
        {
            internal BaseInventory Bag;
            internal CharacterStats Actor;
            internal Guid Id;
            internal string Label;
            internal bool Valid;
        }

        // Read-only snapshot of all native slots, including unrelated items. Native
        // MaxItems is a count cap. Stash uiSlot values do not define its capacity.
        private sealed class BagView
        {
            internal readonly Recipient Owner;
            internal readonly int Limit;
            internal readonly bool Infinite;
            internal readonly InventoryV3Plan.Space Space;
            internal readonly Dictionary<string, List<SlotView>> ByPrefab =
                new Dictionary<string, List<SlotView>>(StringComparer.OrdinalIgnoreCase);
            internal readonly List<SlotView> Contents = new List<SlotView>();

            internal sealed class SlotView
            {
                internal InventoryItem Stack;
                internal Item Live;
                internal string Key;
                internal int Slot, Count;
                internal bool Original;
            }

            // InventoryItem starts at -1. Scripted unequips can leave a real stack
            // without a display slot until the inventory UI next places it.
            private static bool AcceptSlot(int slot, int limit, HashSet<int> slots, bool readOnlyPack)
            {
                if (readOnlyPack && slot == -1) return true;
                return slot >= 0 && slot < limit && slots.Add(slot);
            }

            internal BagView(Recipient owner) : this(owner, false) { }

            internal BagView(Recipient owner, bool readOnlyPack)
            {
                Owner = owner;
                var bag = Owner.Bag;
                Limit = bag.MaxItems;
                Infinite = bag.InfiniteStacking;
                if (bag.ItemList == null) throw new InvalidOperationException("Missing inventory.");
                Space = new InventoryV3Plan.Space(Limit, bag.ItemList.Count);
                var slots = new HashSet<int>();
                var instances = new HashSet<int>();
                foreach (var entry in bag.ItemList)
                {
                    if (InventoryItem.IsNullOrEmpty(entry) || entry.StackSize < 1 || !entry.BaseItem.Prefab ||
                        !instances.Add(entry.BaseItem.GetInstanceID()) ||
                        (owner.Id != Guid.Empty && !AcceptSlot(entry.uiSlot, Limit, slots, readOnlyPack)))
                        throw new InvalidOperationException("Ambiguous native stack.");
                    var row = new SlotView { Stack = entry, Live = entry.BaseItem, Slot = entry.uiSlot,
                        Count = entry.StackSize, Key = entry.BaseItem.Prefab.name, Original = entry.Original };
                    Contents.Add(row);
                    List<SlotView> stored;
                    if (!ByPrefab.TryGetValue(row.Key, out stored)) ByPrefab.Add(row.Key, stored = new List<SlotView>());
                    stored.Add(row);
                }
            }

            internal bool SameExcept(string id, InventoryItem transferred = null)
            {
                if (!Owner.Bag || Limit != Owner.Bag.MaxItems || Infinite != Owner.Bag.InfiniteStacking ||
                    Owner.Bag.ItemList == null) return false;
                bool Excluded(SlotView slot)
                {
                    return transferred != null ? ReferenceEquals(slot.Stack, transferred) :
                        id != null && string.Equals(slot.Key, id, StringComparison.OrdinalIgnoreCase);
                }
                int pos = 0;
                foreach (var stack in Owner.Bag.ItemList)
                {
                    if (InventoryItem.IsNullOrEmpty(stack)) return false;
                    if (id != null && SameId(stack.BaseItem, id)) continue;
                    while (pos < Contents.Count && Excluded(Contents[pos])) ++pos;
                    if (pos >= Contents.Count) return false;
                    var before = Contents[pos++];
                    if (before.Stack != stack || before.Live != stack.BaseItem || stack.uiSlot != before.Slot ||
                        stack.Original != before.Original || stack.StackSize != before.Count ||
                        !SameId(stack.BaseItem, before.Key)) return false;
                }
                while (pos < Contents.Count && Excluded(Contents[pos])) ++pos;
                return pos == Contents.Count;
            }

            internal int Count(string id)
            {
                List<SlotView> slots;
                return ByPrefab.TryGetValue(id, out slots) ? slots.Sum(x => x.Count) : 0;
            }

            internal bool Compatible(Item item)
            {
                // The engine compares localized string keys when merging or destroying.
                // Fail closed for an alias even if it lives in a different party bag.
                foreach (var old in Contents)
                {
                    bool same = string.Equals(old.Key, item.name, StringComparison.OrdinalIgnoreCase);
                    if (same != old.Stack.Equals(item) || (!same && InventoryItem.ItemsCanStack(old.Live, item))) return false;
                }
                return true;
            }

            internal int Fit(Item item, int quantity)
            {
                int size = item.MaxStackSize;
                if (Infinite && InventoryItem.ItemsCanStack(item, item)) size = int.MaxValue;
                List<SlotView> slots;
                long room = 0;
                if (ByPrefab.TryGetValue(item.name, out slots))
                    foreach (var old in slots)
                    {
                        if (!InventoryItem.ItemsCanStack(old.Live, item)) continue;
                        if (old.Count > size || old.Count > int.MaxValue - quantity)
                            throw new InvalidOperationException("Invalid or overflowing native stack.");
                        room += size - old.Count;
                    }
                return Space.Reserve(quantity, size, room);
            }

            internal bool Removable(Item prefab)
            {
                List<SlotView> slots;
                if (!ByPrefab.TryGetValue(prefab.name, out slots)) return true;
                // DestroyItem can choose any matching instance, so all must be safe.
                return slots.All(s => s.Live && s.Live.Location == Item.ItemLocation.Stored &&
                    s.Live.StoredInventory == Owner.Bag && !s.Live.Unique && !s.Live.IsQuestItem &&
                    !s.Live.GetComponent<EquipmentSoulbind>() && !s.Live.GetComponent<ScriptEvent>() &&
                    s.Live.CanSell() && !ChangedGear(s.Live as Equippable, prefab));
            }

            internal string RemovalLabel(string id)
            {
                return string.Join(", ", ByPrefab[id].Select(s => "#" + s.Live.GetInstanceID() + " × " + s.Count));
            }
        }
    }
}
