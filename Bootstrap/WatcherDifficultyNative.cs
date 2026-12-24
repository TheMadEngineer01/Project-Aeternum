#if BEPINEX
using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WatcherGameplay
    {
        // All settings are offsets or factors on the current difficulty. Do not
        // change GameState.Difficulty or a character's stored level, XP or stats.
        private const string DifficultyOwner = "NewIEMod.Gameplay.CustomDifficulty";
        private static OwnedPatchSet nativeDifficulty;
        private static readonly Dictionary<CharacterStats, DifficultyPool> difficultyPools =
            new Dictionary<CharacterStats, DifficultyPool>();

        private static bool DifficultyNeeded(Rules x)
        {
            return x.EnemyStats != 0 || x.PartyStats != 0 || x.EnemyHealth != 100 || x.PartyHealth != 100 ||
                x.EnemyLevel != 100 || x.PartyLevel != 100 || x.EnemyRecovery != 100 || x.PartyRecovery != 100 ||
                x.EnemyDamage != 100 || x.PartyDamage != 100 || x.EnemyDisengage != 0 || x.PartyDisengage != 0 ||
                x.EnemyCrit != 0 || x.PartyCrit != 0;
        }

        private static MethodInfo DifficultyTarget(Type type, string name, params Type[] parameters)
        {
            var method = Target(type, name, parameters);
            var existing = Harmony.GetPatchInfo(method);
            if (existing != null)
                foreach (string owner in existing.Owners)
                    if (owner != DifficultyOwner)
                        throw new InvalidOperationException("Another mod changes " + type.Name + "." + name);
            return method;
        }

        // Reject foreign owners or an unknown native layout before another
        // session feature is enabled or removed by the same request.
        private static void PrepareDifficulty(Rules next)
        {
            if (!DifficultyNeeded(next)) return;
            var stats = typeof(CharacterStats);
            // Also check the original multiplier methods that our call sites consume.
            DifficultyTarget(stats, "get_DifficultyLevelMult");
            DifficultyTarget(stats, "get_DifficultyHitToCritBonusChance");
            DifficultyTarget(stats, "GetDifficultyDamageMultiplier", typeof(Health));
            var level = Hook(nameof(DifficultyLevelReads));
            var crit = Hook(nameof(DifficultyCritReads));
            var bindings = new[] {
                new PatchBinding(DifficultyTarget(stats, "get_DifficultyStatBonus"), postfix: Hook(nameof(DifficultyStats))),
                new PatchBinding(DifficultyTarget(stats, "get_DifficultyDisengagementAccuracyBonus"), postfix: Hook(nameof(DifficultyDisengage))),
                new PatchBinding(DifficultyTarget(stats, "get_DifficultyRecoveryTimeMult"), postfix: Hook(nameof(DifficultyRecovery))),
                new PatchBinding(DifficultyTarget(stats, "get_DifficultyHealthStaminaMult"), postfix: Hook(nameof(DifficultyHealth))),
                new PatchBinding(DifficultyTarget(typeof(Health), "Update"), prefix: Hook(nameof(DifficultyUpdate))),
                new PatchBinding(DifficultyTarget(stats, "CalculateDamageTaken", typeof(DamageInfo), typeof(GameObject)),
                    transpiler: Hook(nameof(DifficultyDamageReads))),
                new PatchBinding(DifficultyTarget(stats, "get_AccuracyBonusFromLevel"), transpiler: level),
                new PatchBinding(DifficultyTarget(stats, "get_DefenseBonusFromLevel"), transpiler: level),
                new PatchBinding(DifficultyTarget(stats, "CalculateAccuracy", typeof(AttackBase), typeof(GameObject)), transpiler: level),
                new PatchBinding(DifficultyTarget(typeof(AttackBase), "GetAccuracyBonus"), transpiler: level),
                new PatchBinding(DifficultyTarget(typeof(DamagePacket), "GetMinimum", stats), transpiler: level),
                new PatchBinding(DifficultyTarget(typeof(DamagePacket), "GetMaximum", stats), transpiler: level),
                new PatchBinding(DifficultyTarget(stats, "ComputeHitAdjustment", typeof(int), stats, typeof(DamageInfo)), transpiler: crit),
                new PatchBinding(DifficultyTarget(stats, "GetHitTypeChangeDescription", stats, typeof(HitType), typeof(HitType)), transpiler: crit)
            };
            DifficultyPool.Verify();
            if (nativeDifficulty == null) nativeDifficulty = new OwnedPatchSet(DifficultyOwner, bindings);
        }

        private static void ConfigureDifficulty(Rules next)
        {
            if (!DifficultyNeeded(next)) { ResetDifficulty(); return; }
            if (!nativeDifficulty.Active) nativeDifficulty.Enable();
            GameResources.OnPreSaveGame -= ReleaseDifficultyPools;
            GameResources.OnPreSaveGame += ReleaseDifficultyPools;
            GameState.OnCombatEnd -= EndDifficultyCombat;
            GameState.OnCombatEnd += EndDifficultyCombat;
            if (rules.EnemyHealth != next.EnemyHealth || rules.PartyHealth != next.PartyHealth)
                ReleaseDifficultyPools();
        }

        private static void ResetDifficulty()
        {
            if (nativeDifficulty == null) return;
            GameResources.OnPreSaveGame -= ReleaseDifficultyPools;
            GameState.OnCombatEnd -= EndDifficultyCombat;
            ReleaseDifficultyPools();
            try { if (nativeDifficulty.Active) nativeDifficulty.Disable(); }
            catch (Exception error) { ModMain.FeatureError("custom difficulty cleanup", error); }
        }

        private static int DifficultySide(CharacterStats stats)
        {
            if (!stats || !InRun() || !GameState.InCombat || Cutscene.CutsceneActive ||
                GameState.IsCutsceneOrConversationRunning() || stats.DeathPrevented != 0 ||
                !stats.gameObject.activeInHierarchy || stats.HasFactionSwapEffect()) return 0;
            var health = stats.GetComponent<Health>();
            var ai = stats.GetComponent<AIController>();
            if (!health || !health.TakesDamage || !health.CanDie || health.IsDeadOrUnconscious ||
                !ai || ai.SummonType != AIController.AISummonType.NotSummoned || ai.Summoner) return 0;
            if (ActiveMember(stats.gameObject)) return 1;
            if (!CurrentMap(stats.gameObject) || stats.IsPartyMember || stats.GetComponent<PartyMemberAI>() || !ai.InCombat)
                return 0;
            var faction = stats.GetComponent<Faction>();
            return faction && !faction.isPartyMember && faction.IsHostile(GameState.s_playerCharacter.gameObject) &&
                !ProtectedActor(ai) ? -1 : 0;
        }

        private static int DifficultyPair(CharacterStats attacker, CharacterStats target)
        {
            int side = DifficultySide(attacker);
            return side != 0 && DifficultySide(target) == -side ? side : 0;
        }

        private static int SideValue(int side, int party, int enemy, int neutral)
        {
            return side > 0 ? party : side < 0 ? enemy : neutral;
        }

        private static void DifficultyStats(CharacterStats __instance, ref float __result)
        {
            if (rules.PartyStats != 0 || rules.EnemyStats != 0)
                __result += SideValue(DifficultySide(__instance), rules.PartyStats, rules.EnemyStats, 0);
        }

        private static void DifficultyDisengage(CharacterStats __instance, ref int __result)
        {
            if (rules.PartyDisengage != 0 || rules.EnemyDisengage != 0)
                __result += SideValue(DifficultySide(__instance), rules.PartyDisengage, rules.EnemyDisengage, 0);
        }

        private static void DifficultyRecovery(CharacterStats __instance, ref float __result)
        {
            if ((rules.PartyRecovery != 100 || rules.EnemyRecovery != 100) && !TacticalModeManager.IsInTacticalCombat())
                __result *= SideValue(DifficultySide(__instance), rules.PartyRecovery, rules.EnemyRecovery, 100) / 100f;
        }

        // ScaledLevel is shared with XP, ability requirements, hiring, the
        // stronghold and spell caps. Only touch the six combat formula reads.
        private static IEnumerable<CodeInstruction> DifficultyLevelReads(IEnumerable<CodeInstruction> input)
        {
            MethodInfo expected = Target(typeof(CharacterStats), "get_ScaledLevel");
            int sites = 0;
            foreach (var op in input)
            {
                if (op.Calls(expected))
                {
                    op.opcode = OpCodes.Call;
                    op.operand = Hook(nameof(DifficultyLevel));
                    sites++;
                }
                yield return op;
            }
            if (sites != 1) throw new InvalidOperationException("Unexpected combat level formula.");
        }

        private static int DifficultyLevel(CharacterStats stats)
        {
            int level = stats.ScaledLevel;
            if (rules.PartyLevel == 100 && rules.EnemyLevel == 100) return level;
            int rate = SideValue(DifficultySide(stats), rules.PartyLevel, rules.EnemyLevel, 100);
            return rate == 100 ? level : Math.Max(1, (int)Math.Floor(level * (double)rate / 100));
        }

        // The original getter is also used for healing and direct scripted
        // changes. Only adjust damage during a real attack at its post-DT step.
        private static IEnumerable<CodeInstruction> DifficultyDamageReads(IEnumerable<CodeInstruction> input)
        {
            var expected = Target(typeof(CharacterStats), "GetDifficultyDamageMultiplier", typeof(Health));
            int sites = 0;
            foreach (var op in input)
            {
                yield return op;
                if (!op.Calls(expected)) continue;
                sites++;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Ldarg_2);
                yield return new CodeInstruction(OpCodes.Call, Hook(nameof(DifficultyDamage)));
            }
            if (sites != 1) throw new InvalidOperationException("Unexpected combat damage formula.");
        }

        private static float DifficultyDamage(float native, CharacterStats target, DamageInfo hit, GameObject attacker)
        {
            if ((rules.PartyDamage == 100 && rules.EnemyDamage == 100) || !attacker || !target || hit == null ||
                hit.IsMiss || hit.AttackAbsorbed || !hit.Attack || hit.Attack.Owner != attacker ||
                (hit.Target && hit.Target != target.gameObject)) return native;
            int side = DifficultyPair(attacker.GetComponent<CharacterStats>(), target);
            return native * (SideValue(side, rules.PartyDamage, rules.EnemyDamage, 100) / 100f);
        }

        // Native Story Time supplies the target's vulnerability here. Add the
        // attacker's adjustment in both the conversion and its description.
        private static IEnumerable<CodeInstruction> DifficultyCritReads(IEnumerable<CodeInstruction> input, MethodBase __originalMethod)
        {
            var expected = Target(typeof(CharacterStats), "get_DifficultyHitToCritBonusChance");
            bool roll = __originalMethod.Name == "ComputeHitAdjustment";
            int sites = 0;
            foreach (var op in input)
            {
                yield return op;
                if (!op.Calls(expected)) continue;
                sites++;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(roll ? OpCodes.Ldarg_2 : OpCodes.Ldarg_1);
                yield return new CodeInstruction(OpCodes.Call, Hook(nameof(DifficultyCrit)));
            }
            if (sites != 1) throw new InvalidOperationException("Unexpected critical conversion formula.");
        }

        private static float DifficultyCrit(float native, CharacterStats attacker, CharacterStats target)
        {
            if (rules.PartyCrit == 0 && rules.EnemyCrit == 0) return native;
            int bonus = SideValue(DifficultyPair(attacker, target), rules.PartyCrit, rules.EnemyCrit, 0);
            return bonus == 0 ? native : Math.Max(0f, Math.Min(1f, native + bonus / 100f));
        }

        // The game tracks previous base maxima. Increasing a multiplier without
        // rebasing those caches would award the increase twice. Decreases are
        // otherwise just clamped and a wounded actor could become fully healed.
        private sealed class DifficultyPool
        {
            private static readonly FieldInfo LastHealth = typeof(Health).GetField("m_lastBaseMaxHealth", All);
            private static readonly FieldInfo LastStamina = typeof(Health).GetField("m_lastBaseMaxStamina", All);
            private static readonly FieldInfo ForcedHealth = typeof(Health).GetField("m_maxHealthOverride", All);
            private static readonly FieldInfo ForcedStamina = typeof(Health).GetField("m_maxStaminaOverride", All);
            private static readonly FieldInfo NeedsValues = typeof(Health).GetField("m_needs_current_values", All);

            internal static void Verify()
            {
                foreach (var f in new[] { LastHealth, LastStamina, ForcedHealth, ForcedStamina, NeedsValues })
                    if (f == null || f.IsStatic || f.IsInitOnly || f.FieldType != (f == NeedsValues ? typeof(bool) : typeof(float)))
                        throw new MissingFieldException("Unknown native Health pool layout.");
            }

            internal static bool Eligible(Health health)
            {
                return !(bool)NeedsValues.GetValue(health) && (float)ForcedHealth.GetValue(health) <= 0f &&
                    (float)ForcedStamina.GetValue(health) <= 0f && health.CurrentHealth > 0f && health.CurrentStamina > 0f;
            }

            internal readonly Health Actor;
            internal readonly int Rate;
            internal DifficultyPool(Health actor, int rate) { Actor = actor; Rate = rate; }

            // Positive numbers stay positive, zero stays zero. Read the current
            // fraction at each transition, never restore an old pre-fight value.
            internal static float Rebase(float current, float before, float after)
            {
                if (!(current > 0f) || !(before > 0f) || !(after > 0f) ||
                    float.IsInfinity(current) || float.IsInfinity(before) || float.IsInfinity(after)) return current;
                float value = (float)((double)Math.Min(current, before) * after / before);
                return value > 0f ? value : Math.Min(current, after);
            }

            internal void Change(CharacterStats stats, bool apply)
            {
                if (!Actor || !stats) { difficultyPools.Remove(stats); return; }
                float oldH = stats.Health, oldE = stats.Stamina;
                float hp = Actor.CurrentHealth, endurance = Actor.CurrentStamina;
                if (apply) difficultyPools.Add(stats, this);
                else difficultyPools.Remove(stats);
                try
                {
                    float maxH = stats.Health, maxE = stats.Stamina;
                    float nextH = Rebase(hp, oldH, maxH);
                    float nextE = Rebase(endurance, oldE, maxE);
                    if (apply && (!(maxH > 0f) || !(maxE > 0f) || !(oldH > 0f) || !(oldE > 0f) ||
                        float.IsInfinity(maxH) || float.IsInfinity(maxE) || !(nextH > 0f) || !(nextE > 0f)))
                    {
                        difficultyPools.Remove(stats);
                        return;
                    }
                    LastHealth.SetValue(Actor, stats.BaseMaxHealthWithoutStat);
                    LastStamina.SetValue(Actor, stats.BaseMaxStaminaWithoutStat);
                    if (hp > 0f && hp != nextH) Actor.CurrentHealth = nextH;
                    if (hp > 0f && endurance > 0f && endurance != nextE) Actor.CurrentStamina = Math.Min(nextE, nextH);
                }
                catch
                {
                    if (apply) difficultyPools.Remove(stats);
                    throw;
                }
            }
        }

        private static void DifficultyHealth(CharacterStats __instance, ref float __result)
        {
            DifficultyPool pool;
            if (difficultyPools.Count != 0 && __instance && difficultyPools.TryGetValue(__instance, out pool))
                __result *= pool.Rate / 100f;
        }

        private static void DifficultyUpdate(Health __instance)
        {
            bool enabled = (rules.EnemyHealth != 100 || rules.PartyHealth != 100) && GameState.InCombat && InRun();
            if ((!enabled && difficultyPools.Count == 0) || !__instance) return;
            var stats = __instance.GetComponent<CharacterStats>();
            if (!stats) return;
            DifficultyPool previous;
            difficultyPools.TryGetValue(stats, out previous);
            int rate = enabled ? SideValue(DifficultySide(stats), rules.PartyHealth, rules.EnemyHealth, 100) : 100;
            if (rate != 100 && !DifficultyPool.Eligible(__instance)) rate = 100;
            if (previous != null)
            {
                if (previous.Rate == rate && previous.Actor == __instance) return;
                previous.Change(stats, false);
            }
            if (rate != 100) new DifficultyPool(__instance, rate).Change(stats, true);
        }

        private static void EndDifficultyCombat(object sender, EventArgs args) { ReleaseDifficultyPools(); }

        private static void ReleaseDifficultyPools()
        {
            if (difficultyPools.Count == 0) return;
            foreach (var entry in new List<KeyValuePair<CharacterStats, DifficultyPool>>(difficultyPools))
            {
                try { entry.Value.Change(entry.Key, false); }
                catch (Exception error) { ModMain.FeatureError("combat resource reset", error); }
            }
            difficultyPools.Clear();
        }
    }
}
#endif

