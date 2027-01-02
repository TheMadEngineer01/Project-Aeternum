using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.SceneManagement;

namespace NewIEMod
{
    public static class DetectionFeatures
    {
        private const BindingFlags Instance = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        private static OwnedPatchSet traps, area, reach;
        public static bool AutoDetectTraps { get { return traps != null && traps.Active; } }
        public static bool ExtendAreaLoot { get { return area != null && area.Active; } }
        public static bool ExtendLootReach { get { return reach != null && reach.Active; } }

        private static MethodInfo Patch(string name)
        {
            return typeof(DetectionFeatures).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new MissingMethodException(name);
        }

        private static void Set(ref OwnedPatchSet set, bool on, Type type, string method, string hook)
        {
            if (!on)
            {
                if (set != null && set.Active) set.Disable();
                return;
            }
            if (set == null)
                set = new OwnedPatchSet("NewIEMod.Exploration." + hook,
                    new PatchBinding(type.GetMethod(method, Instance), transpiler: Patch(hook)));
            set.Enable();
        }

        private static void Change(bool automatic, bool wider, bool longer)
        {
            Set(ref traps, automatic, typeof(CharacterStats), "DetectUpdate", nameof(TrapHook));
            Set(ref area, wider, typeof(Container), "FindAreaLootableContainersInRangeOfUs", nameof(AreaHook));
            Set(ref reach, longer, typeof(AI.Player.UseObject), "Update", nameof(ReachHook));
        }

        public static void Configure(bool autoDetectTraps, bool extendAreaLoot, bool extendLootReach)
        {
            bool t = AutoDetectTraps, a = ExtendAreaLoot, r = ExtendLootReach;
            try { Change(autoDetectTraps, extendAreaLoot, extendLootReach); }
            catch (Exception failure)
            {
                try { Change(t, a, r); }
                catch (Exception rollback) { throw new AggregateException(failure, rollback); }
                throw;
            }
        }

        public static void Disable()
        {
            try { if (traps != null && traps.Active) traps.Disable(); }
            finally
            {
                try { if (area != null && area.Active) area.Disable(); }
                finally { if (reach != null && reach.Active) reach.Disable(); }
            }
        }

        private static bool Exploring()
        {
            return !GameState.IsLoading && !GameState.InCombat && !GameState.IsCutsceneOrConversationRunning();
        }

        private static bool Actor(PartyMemberAI member)
        {
            return member && member.isActiveAndEnabled && member.IsControllable && !member.IsDead
                && !member.IsUnconscious && !member.IsPet && member.Faction && member.Faction.isPartyMember;
        }

        private static void Match(int count, string name)
        {
            if (count != 1) throw new InvalidOperationException("Unsupported native exploration layout for " + name);
        }

        // Keep the native observer loop, cadence, difficulty, usable geometry, sight and single detection broadcast.
        // ScoutingFeatures can replace DetectionRange with its wrapper in either transpiler order.
        private static IEnumerable<CodeInstruction> TrapHook(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var native = typeof(CharacterStats).GetMethod(nameof(CharacterStats.DetectionRange), Instance);
            var wrapper = typeof(ScoutingFeatures).GetMethod("ReadDetectionRange", BindingFlags.Static | BindingFlags.NonPublic);
            int found = 0;
            for (int i = 0; i < code.Count; ++i)
            {
                var item = code[i];
                yield return item;
                if (i < 2 || i + 1 >= code.Count || item.opcode != OpCodes.Call ||
                    (!Equals(item.operand, native) && !Equals(item.operand, wrapper)) ||
                    code[i - 2].opcode != OpCodes.Ldarg_0 || code[i - 1].opcode != OpCodes.Ldloc_2 ||
                    code[i + 1].opcode != OpCodes.Stloc_3) continue;
                ++found;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldloc_2);
                yield return new CodeInstruction(OpCodes.Call, Patch(nameof(TrapRange)));
            }
            Match(found, "traps");
        }

        private static float TrapRange(float native, CharacterStats observer, Detectable target)
        {
            try
            {
                if (!AutoDetectTraps || ScoutingFeatures.DetectionActive || !target || !target.isActiveAndEnabled ||
                    target.Detected || !observer || !observer.IsPartyMember) return native;
                var trap = target.GetComponent<Trap>();
                if (!trap || !trap.isActiveAndEnabled || trap.Disarmed || trap.Visible ||
                    !Exploring() || !Actor(observer.GetComponent<PartyMemberAI>())) return native;
                return ScoutingPolicy.DetectionRange(true, Stealth.IsInStealthMode(observer.gameObject), native);
            }
            catch (Exception error) { ModMain.FeatureError("trap detection", error); return native; }
        }

        private static bool CurrentMap(Container pile)
        {
            var map = SceneManager.GetActiveScene();
            return GameState.IsInGameSession && !GameState.IsLoading && GameState.Instance &&
                GameState.Instance.CurrentMap != null && map.IsValid() && map.isLoaded &&
                map == pile.gameObject.scene &&
                string.Equals(map.name, GameState.Instance.CurrentMap.SceneName, StringComparison.OrdinalIgnoreCase);
        }

        private static bool CurrentActor(GameObject owner, Container pile)
        {
            var member = owner.GetComponent<PartyMemberAI>();
            if (!Actor(member) || !member.IsActiveInParty || PartyMemberAI.PartyMembers == null ||
                !PartyMemberAI.PartyMembers.Contains(member)) return false;
            // Travelling party actors persist across maps. Never grant reach to an actor in another map.
            var scene = owner.scene;
            return scene == pile.gameObject.scene || (scene.IsValid() && scene.name == "DontDestroyOnLoad" &&
                GameState.s_playerCharacter && scene == GameState.s_playerCharacter.gameObject.scene);
        }

        private static readonly FieldInfo Populated = typeof(Loot).GetField("m_populate", Instance);
        private static readonly FieldInfo OnBody = typeof(Loot).GetField("m_lootDroppedOnBody", Instance);

        private static bool LootFlag(FieldInfo field, Loot loot)
        {
            return field != null && field.FieldType == typeof(bool) && (bool)field.GetValue(loot);
        }

        // Admit only identified loose drops or bodies with ordinary, already materialized inventory.
        // Leave deferred loot generation, locks, scripts, ownership and hidden objects to the stock path.
        private static bool SafePile(Container pile, bool origin)
        {
            if (!pile || !pile.isActiveAndEnabled || !CurrentMap(pile) || !pile.IsUsable || pile.IsOwned ||
                pile.StealingFactionID != FactionName.None || pile.AttackThief || pile.AlliesAttackThief ||
                pile.StartingState != OCL.State.Closed || pile.Key || pile.MustHaveKey ||
                (pile.CurrentState != OCL.State.Closed && !(origin && pile.CurrentState == OCL.State.Open)) ||
                pile.InteractionObject || (pile.AdditionalInteractionObjects != null && pile.AdditionalInteractionObjects.Any(x => x)) ||
                pile.GetComponent<Trap>() || pile.GetComponent<Detectable>() || pile.GetComponent<ScriptEvent>()) return false;
            // The native manual drop prefab is not area lootable. Only individual reach can use it.
            bool drop = pile.CompareTag("DropItem");
            if (!pile.AreaLootable && (origin || !drop || !pile.DeleteMeIfEmpty ||
                !pile.GetComponent<InstanceID>() || !pile.GetComponent<Persistence>())) return false;
            var loot = pile.GetComponent<Loot>();
            if (loot && !pile.HasInteracted && !LootFlag(Populated, loot)) return false;
            // CreateLootOnBody can add Container directly to a dead creature without a DeadBody marker.
            if (!drop && !pile.GetComponent<DeadBody>())
            {
                var health = pile.GetComponent<Health>();
                if (!loot || !loot.UseBodyAsLootBag || !LootFlag(OnBody, loot) || !health || !health.Dead) return false;
            }
            var inventory = pile.GetComponent<Inventory>();
            if (!inventory || inventory.ItemList == null || inventory.ItemList.Count == 0) return false;
            foreach (var item in inventory.ItemList)
                if (item == null || !item.BaseItem || item.BaseItem.IsQuestItem) return false;
            return true;
        }

        internal static bool ReachableDrop(Container pile, int limit = 0)
        {
            if (!pile || !CurrentMap(pile) || !pile.CanAreaLootContainer) return false;
            float range = GameState.Option.AreaLootRange + (ExtendAreaLoot ? 2f : 0f);
            if (limit > 0 && limit < range) range = limit;
            return range > 0f && PartyMemberAI.OnlyPrimaryPartyMembers.Any(x => Actor(x) && x.IsActiveInParty &&
                (x.transform.position - pile.transform.position).sqrMagnitude <= range * range &&
                Accessible(x.transform.position, pile.transform.position));
        }

        private static bool Accessible(Vector3 from, Vector3 to)
        {
            var fog = FogOfWar.Instance;
            NavMeshHit start, end, wall;
            return Mathf.Abs(from.y - to.y) <= .75f && fog &&
                fog.FogValue(from) < ScoutingPolicy.VisibleFogThreshold &&
                fog.FogValue(to) < ScoutingPolicy.VisibleFogThreshold &&
                GameUtilities.LineofSight(from, to, 1f, false) &&
                NavMesh.SamplePosition(from, out start, .5f, NavMesh.AllAreas) &&
                NavMesh.SamplePosition(to, out end, .5f, NavMesh.AllAreas) &&
                !NavMesh.Raycast(start.position, end.position, out wall, NavMesh.AllAreas);
        }

        private static bool ExtraBand(float distanceSquared, float nativeSquared, float extra)
        {
            if (!(nativeSquared > 0f && distanceSquared > nativeSquared)) return false;
            float limit = Mathf.Sqrt(nativeSquared) + extra;
            return !float.IsInfinity(limit) && distanceSquared <= limit * limit;
        }

        // Keep the original HashSet query and AreaLootable predicate. Inspect only the additional annulus.
        private static IEnumerable<CodeInstruction> AreaHook(IEnumerable<CodeInstruction> instructions)
        {
            int found = 0;
            var code = instructions.ToList();
            var distance = typeof(GameUtilities).GetMethod(nameof(GameUtilities.V3SqrDistance2D),
                new[] { typeof(Vector3), typeof(Vector3) });
            for (int i = 0; i < code.Count; ++i)
            {
                yield return code[i];
                if (i + 2 >= code.Count || code[i].opcode != OpCodes.Call || !Equals(code[i].operand, distance)
                    || code[i + 1].opcode != OpCodes.Ldloc_0 ||
                    (code[i + 2].opcode != OpCodes.Bgt_S && code[i + 2].opcode != OpCodes.Bgt)) continue;
                ++found;
                yield return new CodeInstruction(OpCodes.Ldloc_0);
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldloc_3);
                yield return new CodeInstruction(OpCodes.Call, Patch(nameof(AreaDistance)));
            }
            Match(found, "area loot");
        }

        private static float AreaDistance(float distance, float nativeSquared, Container origin, Container other)
        {
            try
            {
                if (ExtendAreaLoot && ExtraBand(distance, nativeSquared, 2f) && Exploring() &&
                    origin && other && origin.AreaLootable && other.AreaLootable &&
                    SafePile(origin, true) && SafePile(other, false) &&
                    Accessible(origin.transform.position, other.transform.position)) return nativeSquared;
            }
            catch (Exception error) { ModMain.FeatureError("area loot", error); }
            return distance;
        }

        // Only widen the first immediate-use comparison, ahead of the native sight branch. Never write the
        // cached radius or change pathing, arrival distance, traps, conversations, doors or transition logic.
        private static IEnumerable<CodeInstruction> ReachHook(IEnumerable<CodeInstruction> instructions)
        {
            int found = 0;
            var code = instructions.ToList();
            var radius = typeof(AI.Player.UseObject).GetField("m_usableRadius", Instance);
            for (int i = 0; i < code.Count; ++i)
            {
                yield return code[i];
                if (i < 5 || i + 1 >= code.Count || code[i].opcode != OpCodes.Mul ||
                    code[i - 5].opcode != OpCodes.Ldloc_0 ||
                    !Equals(code[i - 3].operand, radius) || !Equals(code[i - 1].operand, radius) ||
                    (code[i + 1].opcode != OpCodes.Bgt_S && code[i + 1].opcode != OpCodes.Bgt)) continue;
                ++found;
                yield return new CodeInstruction(OpCodes.Ldloc_0);
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, Patch(nameof(ReachLimit)));
            }
            Match(found, "loot interaction");
        }

        private static float ReachLimit(float nativeSquared, float distance, AI.Player.UseObject action)
        {
            try
            {
                if (!ExtendLootReach || !ExtraBand(distance, nativeSquared, 1f)) return nativeSquared;
                var pile = action.UsableObject as Container;
                var owner = action.Owner;
                if (pile && owner && Exploring() && SafePile(pile, false) && CurrentActor(owner, pile) &&
                    Accessible(owner.transform.position, pile.transform.position)) return distance;
            }
            catch (Exception error) { ModMain.FeatureError("loot interaction", error); }
            return nativeSquared;
        }
    }
}
