#if !INFINITY_UMM
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NewIEMod
{
    internal static partial class WatcherLoot
    {
        const string Owner = "NewIEMod.Infinity.ContainerLoot";
        const BindingFlags Hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        static readonly FieldInfo populated = typeof(Loot).GetField("m_populate", Hidden);
        static readonly FieldInfo user = typeof(Container).GetField("m_user", Hidden);
        static MethodInfo populate, evaluate, open;
        static OwnedPatchSet hook;
        static bool active;
        static string status;
        static LootPreferences Preferences { get { return ModMain.Preferences.ContainerLoot; } }

        internal static void Configure(bool enabled)
        {
            active = false;
            if (!enabled)
            {
                ClearEditor();
                expanded = false;
                if (hook != null && hook.Active) hook.Disable();
                return;
            }
            ApplyPreferences(Preferences);
        }

        static void ApplyPreferences(LootPreferences prefs)
        {
            active = false;
            if (!WatcherLootPolicy.Valid(prefs) || !prefs.Enabled)
            {
                if (hook != null && hook.Active) hook.Disable();
                return;
            }
            try
            {
                if (hook == null)
                {
                    populate = InventoryContracts.Method(100665045);
                    evaluate = typeof(LootList).GetMethod("Evaluate", Type.EmptyTypes);
                    open = typeof(Container).GetMethod("Open", new[] { typeof(GameObject), typeof(bool) });
                    if (!Verified(evaluate, 0x060038D2, "B624BCE5685C6C9E3633DC1FE4D012F4E04A26065F11A3D014C732D972D7C9A9",
                        "2E353D2FCA44C1A0AB1641555AD28C895F7F709DFD81F8AE8F74B8352E43F54B") ||
                        !Verified(open, 0x06003C4E, "5C2097B56A5AC67817898DBD4BE2F2F307AF1C82882E8C998E02CCBBCB657C2A",
                        "056E0F463F060CD9B43FA44C86826ED8AF839F8FFA9054222A05A3ED96871DA9") ||
                        populated == null || populated.FieldType != typeof(bool) || user == null || user.FieldType != typeof(GameObject))
                        throw new InvalidOperationException("Unrecognized container contract.");
                    hook = new OwnedPatchSet(Owner, new PatchBinding(populate,
                        transpiler: Method("InsertRule")));
                }
                if (!Compatible()) { status = "Another mod controls container loot. Rules are suspended."; return; }
                hook.Enable();
                active = true;
            }
            catch (Exception error)
            {
                status = "Container loot unavailable. Native drops remain in effect.";
                ModMain.FeatureError("container loot", error);
            }
        }

        static bool Verified(MethodInfo method, int token, string a, string b)
        {
            if (method == null || !Compatibility.IsSupportedModule(method.Module) ||
                method.MetadataToken != token || method.GetMethodBody() == null) return false;
            using (var sha = SHA256.Create())
            {
                string body = BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "");
                return body == a || body == b;
            }
        }
        static bool Compatible()
        {
            foreach (var method in new[] { populate, open, evaluate })
            {
                var patches = Harmony.GetPatchInfo(method);
                if (patches != null && patches.Owners.Any(id =>
                    method != populate || (id != Owner && id != InventoryFeatures.LootOwner))) return false;
            }
            return true;
        }
        static MethodInfo Method(string name)
        {
            return typeof(WatcherLoot).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        // Change the evaluated local array only. Preserve the native one-shot guard,
        // seed/reset sequence, inventory insertion loop, ownership and save code.
        static IEnumerable<CodeInstruction> InsertRule(IEnumerable<CodeInstruction> input)
        {
            var code = input.ToList();
            var reset = typeof(Loot).GetMethod("ResetSeed", Hidden);
            int index = code.FindIndex(x => x.opcode == OpCodes.Call && Equals(x.operand, reset));
            if (reset == null || index < 3 || index + 1 >= code.Count ||
                code[index - 3].opcode != OpCodes.Callvirt || !Equals(code[index - 3].operand, evaluate) ||
                code[index - 2].opcode != OpCodes.Stloc_0 || code[index - 1].opcode != OpCodes.Ldarg_0 ||
                code[index + 1].opcode != OpCodes.Ldloc_0 || code.Count(x => Equals(x.operand, reset)) != 1)
                throw new InvalidOperationException("Unrecognized first-open loot sequence.");
            code.InsertRange(index + 1, new[] {
                new CodeInstruction(OpCodes.Ldloc_0), new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, Method("Apply")), new CodeInstruction(OpCodes.Stloc_0)
            });
            return code;
        }

        static bool Live()
        {
            if (!ModMain.Active || !GameState.IsInGameSession || GameState.IsLoading || GameState.InCombat ||
                Cutscene.CutsceneActive || !GameState.Instance || GameState.Instance.TrialOfIron ||
                !GameState.s_playerCharacter || GameState.s_playerCharacter.SessionID == Guid.Empty ||
                GameState.Instance.CurrentMap == null) return false;
            var scene = SceneManager.GetActiveScene();
            return scene.IsValid() && scene.isLoaded && WatcherLootPolicy.Text(scene.name) &&
                String.Equals(GameState.Instance.CurrentMap.SceneName, scene.name, StringComparison.OrdinalIgnoreCase);
        }

        static Guid Identity(Container pile)
        {
            return pile && pile.gameObject.scene == SceneManager.GetActiveScene() ?
                PartyEditor.PersistentId(pile) : Guid.Empty;
        }
        static bool Unique(Container pile, Guid id)
        {
            if (id == Guid.Empty || Identity(pile) != id) return false;
            var candidates = UnityEngine.Object.FindObjectsOfType<Container>().Where(p => Identity(p) == id).Take(2).ToArray();
            return candidates.Length == 1 && candidates[0] == pile;
        }
        static bool Safe(Container pile, Loot source, bool opening)
        {
            if (!pile || !pile.isActiveAndEnabled || !source || !source.LootList ||
                source.gameObject != pile.gameObject || pile.GetComponent<Loot>() != source ||
                !WatcherLootPolicy.Text(pile.name) || !WatcherLootPolicy.Text(source.LootList.name) ||
                pile.HasInteracted || pile.PlayerHasBeenCaughtStealingFrom || pile.IsOwned ||
                pile.StealingFactionID != FactionName.None || pile.AttackThief || pile.AlliesAttackThief ||
                pile.StartingState != OCL.State.Closed || pile.CurrentState != (opening ? OCL.State.Open : OCL.State.Closed) ||
                pile.MustHaveKey || pile.Key || pile.InteractionObject || pile.CompareTag("DropItem") ||
                (pile.AdditionalInteractionObjects != null && pile.AdditionalInteractionObjects.Any(x => x)) ||
                pile.GetComponent<Health>() || pile.GetComponent<DeadBody>() || pile.GetComponent<ScriptEvent>() ||
                pile.GetComponent<Trap>() || pile.GetComponent<PartyMemberAI>() ||
                populated == null || (bool)populated.GetValue(source) != opening) return false;
            var hidden = pile.GetComponent<Detectable>();
            var bag = pile.GetComponent<Inventory>();
            if ((hidden && !hidden.Detected) || !bag || bag.ItemList == null || bag.GetFreeSpace() < 1) return false;
            if (opening)
            {
                var opener = user.GetValue(pile) as GameObject;
                var member = opener ? opener.GetComponent<PartyMemberAI>() : null;
                return member && member.IsActiveInParty && PartyMemberAI.OnlyPrimaryPartyMembers.Contains(member);
            }
            return pile.IsUsable && pile.IsVisible;
        }

        static bool Matches(LootRule rule, Container pile, Loot source)
        {
            return rule.Map == SceneManager.GetActiveScene().name && rule.ObjectName == pile.name &&
                rule.ListName == source.LootList.name && Unique(pile, Guid.Parse(rule.ContainerId));
        }

        // A replacement requires an ordinary direct weighted pool. A nested list,
        // special item or unidentified branch can still be used in keep-all mode.
        static bool DirectPool(LootList list, out List<object> always, out List<WatcherLootPolicy.Roll> pool)
        {
            always = new List<object>();
            pool = new List<WatcherLootPolicy.Roll>();
            if (!list || list.items == null || list.items.Length > 128) return false;
            foreach (var row in list.items)
            {
                if (row == null || row.Count < 1 || row.Count > 128) return false;
                var prefab = row.Item as GameObject;
                var item = prefab ? prefab.GetComponent<Item>() : null;
                if (!item || !item.IsPrefab) return false;
                if (row.Always)
                {
                    if (always.Count + row.Count > 256) return false;
                    for (int i = 0; i < row.Count; ++i) always.Add(prefab);
                }
                else
                {
                    LootChoice id;
                    if (row.Weight < 1 || PartyEditor.LootDefinition(item.name, out id) != item) return false;
                    pool.Add(new WatcherLootPolicy.Roll { Item = prefab, Count = row.Count });
                }
            }
            return pool.Count > 0;
        }
        static Item[] Resolve(LootRule rule, bool placementOnly = false)
        {
            var result = new List<Item>();
            foreach (var choice in rule.Drops)
            {
                LootChoice fresh;
                var item = PartyEditor.LootDefinition(choice.Id, out fresh, placementOnly);
                if (!item || !WatcherLootPolicy.SameItem(fresh, choice) || result.Any(existing => existing.IsSameItem(item)))
                    return null;
                result.Add(item);
            }
            return result.ToArray();
        }

        static int Existing(Item requested, Inventory inventory, object[] retained)
        {
            int count = 0;
            foreach (var cell in inventory.ItemList)
            {
                if (InventoryItem.IsNullOrEmpty(cell)) continue;
                var instance = cell.BaseItem;
                if (cell.StackSize < 1 || !instance || !instance.Prefab) return -1;
                bool same = instance.Prefab == requested;
                if (same != instance.IsSameItem(requested)) return -1;
                if (same) count = checked(count + cell.StackSize);
            }
            foreach (object value in retained)
            {
                var prefab = value as GameObject;
                var item = prefab ? prefab.GetComponent<Item>() : null;
                if (!item || (item == requested) != item.IsSameItem(requested)) return -1;
                if (item == requested) count = checked(count + 1);
            }
            return count;
        }

        static object[] Apply(object[] native, Loot source)
        {
            if (!active || native == null || native.Length > 256 || !source) return native;
            try
            {
                var prefs = Preferences;
                if (!Live() || !WatcherLootPolicy.Valid(prefs) || !prefs.Enabled) return native;
                var pile = source.GetComponent<Container>();
                if (!pile || !Safe(pile, source, true)) return native;
                string map = SceneManager.GetActiveScene().name;
                string id = Identity(pile).ToString("D");
                var rule = prefs.Rules.FirstOrDefault(x => x.Map == map && String.Equals(x.ContainerId, id, StringComparison.OrdinalIgnoreCase));
                if (rule == null || rule.Suspended || !Matches(rule, pile, source) || !Compatible()) return native;
                status = "The rule was skipped. The first opening kept the native drop.";
                var state = UnityEngine.Random.state;
                try
                {
                    var items = Resolve(rule);
                    if (items == null) return native;
                    object[] retained = native;
                    if (rule.Replace)
                    {
                        List<object> always;
                        List<WatcherLootPolicy.Roll> pool;
                        if (!DirectPool(source.LootList, out always, out pool)) return native;
                        retained = WatcherLootPolicy.PreserveGuaranteed(native, always, pool);
                        if (retained == null) return native;
                    }
                    var bag = pile.GetComponent<Inventory>();
                    var result = WatcherLootPolicy.Compose(retained, items.Select(x => (object)x.gameObject).ToArray(),
                        rule.Drops.Select(x => x.Quantity).ToArray(), items.Select(x => Existing(x, bag, retained)).ToArray(),
                        bag.GetFreeSpace());
                    if (result == null || !active || !Live() || !Safe(pile, source, true) ||
                        !Matches(rule, pile, source) || !ReferenceEquals(Preferences, prefs)) return native;
                    if (ReferenceEquals(WatcherLootPolicy.Finish(native,retained,result),native))
                    { status="Minimums met. Retained every native drop."; return native; }
                    status = "First opening of " + pile.name + " used the confirmed rule. Added " +
                        (result.Length - retained.Length) + " copies to the roll.";
                    return result;
                }
                finally { UnityEngine.Random.state = state; }
            }
            catch (Exception)
            {
                status = "Container check failed. Kept native loot.";
                return native;
            }
        }
    }
}
#endif
