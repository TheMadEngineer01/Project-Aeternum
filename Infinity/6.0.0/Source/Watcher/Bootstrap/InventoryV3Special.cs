using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private enum SpecialGroup { Restricted, Artifacts, Soulbound, Other }
        private static readonly string[] SpecialGroups =
            { "Restricted equipment", "Named artifacts", "Soulbound equipment", "Other special equipment" };
        private sealed class SpecialEntry
        {
            internal readonly string Key;
            internal readonly int NativeTitle;
            internal readonly SpecialGroup Group;
            internal readonly bool ReadOnly;
            internal SpecialEntry(string key, int title, SpecialGroup group, bool readOnly = false)
            {
                Key = key;
                NativeTitle = title;
                Group = group;
                ReadOnly = readOnly;
            }
        }

        // Local root prefab name and native item string key, never a label lookup.
        // Each nonstandard template needs separate review before it can enter a set.
        private static readonly SpecialEntry[] SpecialEntries = {
            new SpecialEntry("dagger_thaos", 1162, SpecialGroup.Restricted),
            new SpecialEntry("grimoire_falanroed", 820, SpecialGroup.Restricted),
            new SpecialEntry("scale_armor_autumn_fire", 682, SpecialGroup.Restricted),
            new SpecialEntry("quest_item_weald_sword", 1322, SpecialGroup.Restricted, true),
            new SpecialEntry("sword_whispers_of_yenwood", 1873, SpecialGroup.Artifacts),
            new SpecialEntry("px1_great_sword_st_ydwens_redeemer", 1962, SpecialGroup.Soulbound),
            new SpecialEntry("px2_sword_steadfast", 2289, SpecialGroup.Soulbound),
            new SpecialEntry("sword_sheathed_in_autumn", 654, SpecialGroup.Other),
            new SpecialEntry("sword_backer_cats_claw", 949, SpecialGroup.Other)
        };

        private static bool RestrictedKey(string id)
        {
            // Special copies must use identity tracking even when a native template
            // lacks its Unique flag. The ordinary and bulk editors share this fence.
            return InfinityToolkit.PillarsReward.LimitedPrefab(id) ||
                SpecialEntries.Any(x => string.Equals(x.Key, id, StringComparison.OrdinalIgnoreCase));
        }

        private sealed class TrackedGear
        {
            internal Guid PlayerId, OwnerId, CopyId;
            internal string Key, SpellLayout;
            internal int Stage;
        }

        // No save edits, marker enchantments or inferred ownership. The ledger
        // survives a reload in this process only. Loss of proof disables removal.
        private static readonly Dictionary<Guid, TrackedGear> GearLedger = new Dictionary<Guid, TrackedGear>();

        private static string NativeSpellLayout(Item item)
        {
            var book = item.GetComponent<Grimoire>();
            if (!book) return "";
            // Falanroed is the only book in the reviewed set. Native Start pads
            // 4/4/4/4/4/3 to eight chapters of four. Only its empty tail may differ.
            if (book.PrimaryOwnerName != "" || book.Spells == null ||
                (book.Spells.Length != 6 && book.Spells.Length != 8)) return null;
            var ordered = new List<string>(23);
            for (int chapter = 0; chapter < book.Spells.Length; chapter++)
            {
                var spells = book.Spells[chapter]?.SpellData;
                int count = chapter < 5 ? 4 : chapter == 5 ? 3 : 0;
                if (spells == null || spells.Length != (book.Spells.Length == 6 ? count : 4)) return null;
                for (int slot = 0; slot < spells.Length; slot++)
                {
                    var spell = spells[slot];
                    if (slot >= count)
                    {
                        if (!ReferenceEquals(spell, null)) return null;
                        continue;
                    }
                    if (!spell || spell.SpellLevel != chapter + 1 || string.IsNullOrWhiteSpace(spell.name) ||
                        spell.name.Contains("/") || ordered.Contains(spell.name)) return null;
                    ordered.Add(spell.name);
                }
            }
            return string.Join("/", ordered);
        }

        private static bool SpecialDefinition(SpecialEntry policy, CatalogEntry row, Item item)
        {
            if (policy == null || row == null || !item || !item.IsPrefab || !ContentAvailable(row) ||
                !string.Equals(row.Id, policy.Key, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(item.name, row.Id, StringComparison.OrdinalIgnoreCase) || !ItemTitlePresent(item) ||
                item.DisplayName.StringID != policy.NativeTitle ||
                item.IsQuestItem || item.NeverDropAsLoot || item.IsRedirectIngredient ||
                item.MaxStackSize != 1 || !item.CanSell() || item.FilterType == UIInventoryFilter.ItemFilterType.QUEST ||
                item.GetComponent<ScriptEvent>() || !item.GetIconTexture()) return false;
            var gear = item as Equippable;
            if (!gear || gear.CantUnequip || gear.IsSummoned || gear.PetSlot) return false;
            var soul = item.GetComponent<EquipmentSoulbind>();
            if (policy.Group == SpecialGroup.Soulbound ? !soul || soul.IsBound : (bool)soul) return false;
            if (policy.Key == "Ring_PREORDER_Gauns_Pledge")
                return policy.NativeTitle == 1382 && !item.GetComponent<Grimoire>() &&
                    (gear.RingLeftHandSlot || gear.RingRightHandSlot) &&
                    PersistentId(item) == InfinityToolkit.PillarsReward.Lookup("AET-007").Id;
            if (policy.Key == "grimoire_falanroed")
                return item.GetComponent<Grimoire>() && !string.IsNullOrWhiteSpace(NativeSpellLayout(item)?.Trim('/', ','));
            return !item.GetComponent<Grimoire>() &&
                (policy.Key == "scale_armor_autumn_fire" ? gear.ArmorSlot : item is Weapon);
        }

        private static bool ItemTitlePresent(Item item)
        {
            return ItemTitle(item) != null && NativeLabel(item.DescriptionText) != null;
        }

        private static bool SpecialVisible(OrderContext context, Recipient target, Item item, bool remove)
        {
            string id = item.name;
            if (!target.Valid || !target.Actor || !target.Bag || !context.Active.Contains(target) ||
                Holds(context.Stash.Bag, id) || Holds(GameState.PlayerInventory.QuestInventory, id) ||
                Holds(GameState.PlayerInventory.CraftingInventory, id)) return false;
            foreach (var member in context.Active)
            {
                var equipment = member.Actor.GetComponent<Equipment>();
                if (!equipment || equipment.CurrentItems == null || equipment.IsEquipped(id) ||
                    Holds(member.Actor.GetComponent<QuickbarInventory>(), id)) return false;
                if (Holds(member.Bag, id) != (remove && member == target)) return false;
            }
            return true;
        }

        private static bool CanRemoveSpecial(BagView owner, Item prefab, out Guid identity)
        {
            identity = Guid.Empty;
            if (owner.Count(prefab.name) != 1) return false;
            var live = owner.ByPrefab[prefab.name][0].Live as Equippable;
            if (!live || live.Location != Item.ItemLocation.Stored || live.EquippedOwner ||
                live.StoredInventory != owner.Owner.Bag || live.IsQuestItem || live.GetComponent<ScriptEvent>() ||
                ChangedGear(live, prefab)) return false;
            var id = PersistentId(live);
            TrackedGear tracked;
            if (id == Guid.Empty || !GearLedger.TryGetValue(id, out tracked) ||
                id != tracked.CopyId || tracked.OwnerId != owner.Owner.Id ||
                tracked.PlayerId != PersistentId(GameState.PlayerInventory) ||
                !string.Equals(tracked.Key, prefab.name, StringComparison.OrdinalIgnoreCase) ||
                tracked.SpellLayout == null || tracked.SpellLayout != NativeSpellLayout(prefab) ||
                tracked.SpellLayout != NativeSpellLayout(live)) return false;
            var soul = live.GetComponent<EquipmentSoulbind>();
            if (soul ? soul.IsBound || soul.UnlockLevel != tracked.Stage : tracked.Stage != -1) return false;
            identity = id;
            return true;
        }

        private sealed class SpecialLine
        {
            internal SpecialEntry Policy;
            internal CatalogEntry Row;
            internal Item Item;
            internal Guid RemovalId;
        }

        private sealed class SpecialOrder
        {
            internal OrderContext Context;
            internal BagView Bag;
            internal bool Remove;
            internal readonly List<SpecialLine> Lines = new List<SpecialLine>();

            private bool CanDo(SpecialLine line, BagView state)
            {
                if (line.Policy.ReadOnly || !SpecialDefinition(line.Policy, line.Row, line.Item) ||
                    !state.Compatible(line.Item) || !SpecialVisible(Context, state.Owner, line.Item, Remove)) return false;
                Guid live;
                return Remove ? CanRemoveSpecial(state, line.Item, out live) && live == line.RemovalId :
                    state.Fit(line.Item, 1) == 1 && GearLedger.Count < 256;
            }

            internal bool Valid()
            {
                if (!Context.Current() || !Bag.SameExcept(null) || Lines.Count == 0 ||
                    (!Remove && GearLedger.Count > 256 - Lines.Count) ||
                    PersistentId(GameState.PlayerInventory) == Guid.Empty) return false;
                var ready = new BagView(Bag.Owner);
                return Lines.All(x => CanDo(x, ready));
            }

            private bool Account(BagView after, SpecialLine line)
            {
                string key = line.Item.name;
                if (Remove) return after.Count(key) == 0 && GearLedger.Remove(line.RemovalId);
                if (after.Count(key) != 1) return false;
                var copy = after.ByPrefab[key][0].Live;
                if (!copy || copy.IsPrefab || copy.StoredInventory != after.Owner.Bag || !SameId(copy, key)) return false;
                var id = PersistentId(copy);
                var soul = copy.GetComponent<EquipmentSoulbind>();
                var initial = line.Item.GetComponent<EquipmentSoulbind>();
                if (id == Guid.Empty || GearLedger.ContainsKey(id) ||
                    (initial ? !soul || soul.IsBound || soul.UnlockLevel != initial.UnlockLevel : (bool)soul) ||
                    NativeSpellLayout(copy) != NativeSpellLayout(line.Item)) return false;
                GearLedger.Add(id, new TrackedGear {
                    CopyId = id, Key = key, OwnerId = after.Owner.Id, PlayerId = PersistentId(GameState.PlayerInventory),
                    Stage = soul ? soul.UnlockLevel : -1, SpellLayout = NativeSpellLayout(copy)
                });
                return true;
            }

            internal string Apply()
            {
                int complete = 0;
                foreach (var line in Lines)
                {
                    if (!Context.Current() || !Bag.SameExcept(null) || !CanDo(line, new BagView(Bag.Owner))) break;
                    var target = Bag.Owner.Bag;
                    int remaining = Remove ? target.DestroyItem(line.Item, 1) :
                        target == GameState.PlayerInventory ? GameState.PlayerInventory.AddItemAndLog(line.Item, 1, null) :
                        target.AddItem(line.Item, 1);
                    var next = new BagView(Bag.Owner);
                    if (remaining != 0 || !Context.Current() || !Bag.SameExcept(line.Item.name) || !Account(next, line))
                        break;
                    ++complete;
                    Bag = next;
                }
                var result = string.Format(Loc.Text("Verified special equipment changes · {0} / {1}"), complete, Lines.Count);
                return complete == Lines.Count ? result : result + " " +
                    Loc.Text("Stopped. A change may be partial. Inspect the inventories or reload your earlier manual save before continuing.");
            }
        }

        internal static bool ReviewSpecial(string[] keys, Guid recipient, bool remove)
        {
            if (keys == null || keys.Length < 1 || keys.Length > SpecialEntries.Length ||
                (remove && keys.Length != 1) || Toolkit.Reviewing || recipient == Guid.Empty) return false;
            var context = OrderContext.Capture();
            if (context == null || !context.Current()) return false;
            var actor = context.Active.SingleOrDefault(x => x.Id == recipient && x.Valid);
            if (actor == null) return false;
            var order = new SpecialOrder { Context = context, Bag = new BagView(actor), Remove = remove };
            foreach (string key in keys)
            {
                var policy = SpecialEntries.SingleOrDefault(x => string.Equals(key, x.Key, StringComparison.OrdinalIgnoreCase));
                if (policy == null || policy.ReadOnly || order.Lines.Any(x => x.Policy == policy || x.Policy.Group != policy.Group))
                    return false;
                CatalogEntry row;
                var candidate = FindPrefab(key, out row);
                if (!SpecialDefinition(policy, row, candidate) || order.Lines.Any(x => x.Item.IsSameItem(candidate))) return false;
                var line = new SpecialLine { Policy = policy, Row = row, Item = candidate };
                if (remove && !CanRemoveSpecial(order.Bag, candidate, out line.RemovalId)) return false;
                order.Lines.Add(line);
            }
            if (!order.Valid()) return false;
            var detail = string.Join("\n", order.Lines.Select(x =>
                x.Item.Name + " · " + x.Row.Id + (remove ? " · " + x.RemovalId.ToString("N").Substring(0, 8) : "")));
            Toolkit.Review(remove ? Loc.Text("Remove a tracked copy") : Loc.Text("Add special equipment"),
                actor.Label, detail, remove ? Loc.Text("Destroy the selected copy") :
                    string.Format(Loc.Text("Copies to add · {0}"), order.Lines.Count),
                remove ? Loc.Text("Only the identified copy will be removed. Keep your earlier save.") :
                    Loc.Text("Native copies may duplicate original rewards or items elsewhere. No NPC equipment is taken. Save first. Copy tracking ends when the game closes."),
                order.Valid, order.Apply);
            return Toolkit.Reviewing;
        }

        private static bool specialPanel, keyPanel, keyBackup;
        private static int specialGroup, keyPage, keyIndex, keyFrame = -1;
        private static CatalogEntry[] keyRows;
        private static CatalogEntry chosenKey;
        private static string keySearch = "", restrictedId;
        private const string KeyWarning = "Adding or removing a quest item can break quests or make your save unplayable. Make a separate manual save first.";
        private static Guid specialRecipient;
        private static readonly List<SpecialLine> Choices = new List<SpecialLine>();
        private static int specialIndex, specialFrame = -1;

        private static void ResetSpecial()
        {
            specialPanel = keyPanel = keyBackup = false;
            specialIndex = specialGroup = keyPage = keyIndex = 0;
            keySearch = "";
            restrictedId = null;
            keyRows = null;
            chosenKey = null;
            specialRecipient = Guid.Empty;
            Choices.Clear();
        }

        private static bool DrawSpecialAccess()
        {
            specialPanel = OptionsGui.Toggle(specialPanel, "Inspect restricted and special equipment");
            if (specialPanel)
            {
                keyPanel = keyBackup = false;
                DrawSpecialEquipment();
                return true;
            }
            keyPanel = OptionsGui.Toggle(keyPanel, "Inspect keys and quest items");
            if (!keyPanel) { keyBackup = false; return false; }
            DrawKeyAccess();
            return true;
        }

        private static bool KeyDefinition(CatalogEntry row, Item item)
        {
            if (row == null || !item || !InventoryV3Plan.KeyRoute(row.Category, item.IsQuestItem, item.MaxStackSize) ||
                !ContentAvailable(row) ||
                !ValidId(row.Id) || DeveloperDefinition(row.Id) || row.Id.StartsWith("_", StringComparison.Ordinal) ||
                Contains(row.Id, "placeholder") || Contains(row.Id, "unused") || Contains(row.Id, "_blank") ||
                !item.IsPrefab || !string.Equals(row.Id, item.name, StringComparison.OrdinalIgnoreCase) ||
                ItemTitle(item) == null || item.DescriptionText == null ||
                item is Currency || item is CampingSupplies || item.IsRedirectIngredient ||
                item.GetComponent<EquipmentSoulbind>() || item.GetComponent<Grimoire>() ||
                item.GetComponent<ScriptEvent>() || UnsafeInitialTraits(item)) return false;
            // The Weald sword has a Quest path but no native quest flag. Keep it
            // isolated from gear grants and verify the native title before allowing it.
            if (string.Equals(row.Id, "quest_item_weald_sword", StringComparison.OrdinalIgnoreCase))
                return item is Weapon sword && sword.DisplayName.StringID == 1322 && !sword.CantUnequip &&
                    !sword.IsSummoned && !sword.PetSlot && sword.MaxStackSize == 1 && ItemTitlePresent(sword);
            var gear = item as Equippable;
            return !gear || (!gear.CantUnequip && !gear.IsSummoned && !gear.PetSlot && !gear.GrimoireSlot &&
                gear.MaxStackSize == 1 && ItemTitlePresent(gear));
        }

        private static void DrawKeyAccess()
        {
            GUILayout.Label(Loc.Text(KeyWarning));
            if (!scan.Complete || !scan.Rows.IsEmpty)
            {
                GUILayout.Label(string.Format(Loc.Text("Reading installed item IDs · {0} / {1}"), scan.Done, scan.Total));
                return;
            }
            if (keyRows == null)
                keyRows = Catalog.Where(x => InventoryV3Plan.KeyCandidate(x.Category)).ToArray();
            // Use the existing bounded, temporary metadata reader. Never retain a
            // Unity object from an unloaded bundle or resolve every asset at once.
            if (keyIndex < keyRows.Length && Event.current.type == EventType.Layout && keyFrame != Time.frameCount)
            {
                keyFrame = Time.frameCount;
                while (keyIndex < keyRows.Length)
                {
                    var next = keyRows[keyIndex++];
                    if (next.Display != null && next.KeyEligible) continue;
                    try { next.Display = ReadName(next, false); }
                    catch (Exception error) when (error is System.IO.IOException || error is System.IO.InvalidDataException ||
                        error is UnauthorizedAccessException || error is ArgumentException || error is UnityException)
                    { next.KeyEligible = false; ModMain.FeatureError("key definition", error); }
                    break;
                }
            }
            if (keyIndex < keyRows.Length)
                GUILayout.Label(string.Format(Loc.Text("Checking definitions · {0} / {1}"), keyIndex, keyRows.Length));
            GUILayout.Label(Loc.Text("Search by item name, native ID or category"));
            string query = LimitedField("keys.search", keySearch, 100);
            if (query != keySearch) { keySearch = query; keyPage = 0; chosenKey = null; keyBackup = false; }
            var matches = keyRows.Take(keyIndex).Where(x => x.KeyEligible && x.Display != null &&
                ContentAvailable(x) && x.Matches(keySearch.Trim(), false)).ToArray();
            int page = Page(matches.Length, keyPage);
            if (page != keyPage) { keyPage = page; chosenKey = null; keyBackup = false; }
            var shown = matches.Skip(keyPage * PageSize).Take(PageSize).ToArray();
            if (shown.Length == 0)
            {
                if (keyIndex == keyRows.Length)
                    GUILayout.Label(Loc.Text("No verified definitions in this group for the installed content."));
                return;
            }
            ModMain.DrawChoice("Keys and quest items", Array.IndexOf(shown, chosenKey),
                shown.Select(x => x.Display + " · " + x.Id).ToArray(),
                i => { chosenKey = shown[i]; keyBackup = false; }, 0x4A2801);
            if (chosenKey == null || !shown.Contains(chosenKey)) return;
            showSources = OptionsGui.Toggle(showSources, "Reveal acquisition sources and story spoilers");
            if (showSources) GUILayout.Label(SourceNote(chosenKey.Id));
            keyBackup = OptionsGui.Toggle(keyBackup, "I have made a separate manual save.");
            if (!keyBackup) return;
            bool add = OptionsGui.Button("Review addition");
            bool remove = OptionsGui.Button("Review removal");
            if (!add && !remove) return;
            bool acknowledged = keyBackup;
            keyBackup = false;
            if (!ReviewKey(chosenKey.Id, remove, acknowledged))
                Toolkit.Status(Loc.Text("Cannot verify this change. Check your inventory and the selected item."));
        }

        // Use the exact bag selected at review. In particular, do not call the
        // party-wide destroy routine, which could pick a different copy on an alias.
        internal static bool ReviewKey(string id, bool remove, bool backedUp)
        {
            if (!backedUp || Toolkit.Reviewing || !ValidId(id)) return false;
            var context = OrderContext.Capture();
            if (context == null || !context.Current()) return false;
            CatalogEntry row;
            Item item = FindPrefab(id, out row);
            if (!KeyDefinition(row, item)) return false;
            var player = GameState.PlayerInventory;
            var quest = player.QuestInventory;
            if (!quest) return false;
            var before = ReadStock(item);
            if (before.Conflicting) return false;
            bool questRoute = item.IsQuestItem;
            Recipient target;
            if (questRoute)
                target = new Recipient { Bag = quest, Valid = true, Label = Loc.Text("Quest inventory") };
            else if (remove && context.CanStash && Holds(context.Stash.Bag, id))
                target = context.Stash;
            else
                target = context.Active.FirstOrDefault(x => remove ? Holds(x.Bag, id) : x.Bag == player);
            if (target == null || !target.Valid || !target.Bag) return false;
            var bag = new BagView(target);
            string key = row.Id;
            int newCount = remove ? before.Total - 1 : 1;
            bool Available()
            {
                if (!context.Current() || !player || !quest || GameState.PlayerInventory != player ||
                    player.QuestInventory != quest || !KeyDefinition(row, item) || questRoute != item.IsQuestItem ||
                    !bag.SameExcept(null) || !bag.Compatible(item)) return false;
                foreach (var member in context.Active)
                {
                    var equipment = member.Actor.GetComponent<Equipment>();
                    if (!equipment || equipment.CurrentItems == null || equipment.IsEquipped(key) ||
                        Holds(member.Actor.GetComponent<QuickbarInventory>(), key)) return false;
                }
                var stock = ReadStock(item);
                if (stock.Conflicting || stock.Total != before.Total || stock.Available != before.Available ||
                    !before.Identities.SequenceEqual(stock.Identities)) return false;
                List<BagView.SlotView> matches;
                bag.ByPrefab.TryGetValue(key, out matches);
                if (!InventoryV3Plan.KeyChangeAllowed(remove, stock.Total, bag.Count(key), matches?.Count ?? 0,
                    bag.Limit - bag.Contents.Count)) return false;
                if (!remove) return true;
                var live = matches[0].Live;
                return live && !live.IsPrefab && live.Location == Item.ItemLocation.Stored &&
                    live.StoredInventory == target.Bag && live.IsQuestItem == questRoute &&
                    !live.GetComponent<ScriptEvent>() && !live.GetComponent<EquipmentSoulbind>() &&
                    !ChangedGear(live as Equippable, item);
            }
            if (!Available()) return false;
            string Apply()
            {
                int remaining = remove ? target.Bag.DestroyItem(item, 1) :
                    questRoute ? quest.AddItem(item, 1) : player.AddItemAndLog(item, 1, null);
                if (remaining == 0 && context.Current() && player.QuestInventory == quest && bag.SameExcept(key))
                {
                    var after = ReadStock(item);
                    var ready = new BagView(target);
                    if (!after.Conflicting && ready.Compatible(item) && ready.Count(key) == newCount &&
                        InventoryV3Plan.Confirmed(before.Total, after.Total, remove ? -1 : 1, remaining))
                        return string.Format(Loc.Text("{0} · inventory quantity {1}"), key, newCount);
                }
                return Loc.Text("Stopped. A change may be partial. Inspect the inventories or reload your earlier manual save before continuing.");
            }
            Toolkit.Review(remove ? Loc.Text("Review removal") : Loc.Text("Review addition"),
                target.Label + " · " + ItemTitle(item) + " · " + key,
                before.Total + (remove ? " · " + bag.RemovalLabel(key) : ""), newCount.ToString(),
                Loc.Text(KeyWarning), Available, Apply);
            return Toolkit.Reviewing;
        }

        private static void DrawSpecialEquipment()
        {
            GUILayout.Label(Loc.Text("Check the exact recipient before adding copies. Original owners keep their gear. Duplicate items may exist outside the party."));
            GUILayout.Label(Loc.Text("Removal requires an unchanged, unequipped copy in the same recipient’s bag and the original game process. Keep a manual backup."));
            var context = OrderContext.Capture();
            if (context == null || !context.Current())
            {
                GUILayout.Label(Loc.Text("Enable the mod and load a non-Trial of Iron save to edit inventories."));
                return;
            }
            foreach (var actor in context.Active.Where(x => x.Valid))
                if (OptionsGui.ChoiceButton((specialRecipient == actor.Id ? "✓ " : "") + actor.Label,
                    "special.target." + actor.Id.ToString("N"))) specialRecipient = actor.Id;
            var who = context.Active.SingleOrDefault(x => x.Valid && x.Id == specialRecipient);
            if (who == null) GUILayout.Label(Loc.Text("Select an available recipient."));
            specialGroup = OptionsGui.SelectionGrid("special.group", specialGroup, SpecialGroups, 2);
            if (specialIndex < SpecialEntries.Length && Event.current.type == EventType.Layout &&
                specialFrame != Time.frameCount)
            {
                specialFrame = Time.frameCount;
                var policy = SpecialEntries[specialIndex++];
                CatalogEntry row;
                var item = FindPrefab(policy.Key, out row);
                if (!policy.ReadOnly && SpecialDefinition(policy, row, item))
                    Choices.Add(new SpecialLine { Policy = policy, Row = row, Item = item });
            }
            if (specialIndex < SpecialEntries.Length)
            {
                GUILayout.Label(string.Format(Loc.Text("Checking definitions · {0} / {1}"), specialIndex, SpecialEntries.Length));
                return;
            }
            var group = Choices.Where(x => (int)x.Policy.Group == specialGroup && x.Item && ContentAvailable(x.Row)).ToArray();
            if (group.Length == 0) GUILayout.Label(Loc.Text("No verified definitions in this group for the installed content."));
            bool restricted = specialGroup == (int)SpecialGroup.Restricted;
            if (restricted && group.Length > 0)
                ModMain.DrawChoice("Cut and inaccessible items", Array.FindIndex(group, x => x.Policy.Key == restrictedId),
                    group.Select(x => ItemTitle(x.Item) + " · " + x.Row.Id).ToArray(),
                    i => restrictedId = group[i].Policy.Key, 0x4A2802);
            var set = new List<string>();
            foreach (var line in group)
            {
                string key = line.Policy.Key;
                if (restricted && key != restrictedId)
                {
                    if (who != null && SpecialVisible(context, who, line.Item, false)) set.Add(key);
                    continue;
                }
                if (!restricted) GUILayout.Label(ItemTitle(line.Item) + " · " + line.Row.Id);
                if (showSources) GUILayout.Label(SourceNote(key));
                if (who == null) continue;
                if (Holds(who.Bag, key))
                {
                    Guid id;
                    if (CanRemoveSpecial(new BagView(who), line.Item, out id))
                    {
                        if (OptionsGui.ChoiceButton(Loc.Text("Remove a tracked copy"), "special.remove." + key) &&
                            !ReviewSpecial(new[] { key }, who.Id, true))
                            Toolkit.Status(Loc.Text("Copy identity is ambiguous or its state has changed."));
                    }
                    else GUILayout.Label(Loc.Text("Original, changed, bound or untracked copy. Removal refused."));
                }
                else if (SpecialVisible(context, who, line.Item, false))
                {
                    set.Add(key);
                    if (OptionsGui.ChoiceButton(Loc.Text("Review addition"), "special.add." + key) &&
                        !ReviewSpecial(new[] { key }, who.Id, false))
                        Toolkit.Status(Loc.Text("Check inventory capacity, identity and available content."));
                }
                else GUILayout.Label(Loc.Text("Already held or unavailable."));
            }
            if (who != null && set.Count > 1 && OptionsGui.Button("Review this eligible set") &&
                !ReviewSpecial(set.ToArray(), who.Id, false))
                Toolkit.Status(Loc.Text("Check inventory capacity, identity and available content."));
        }
    }
}
