#if BEPINEX
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WatcherGameplay
    {
        private static bool inspectCombat, readyAtEnd;
        private static int combatScene;
        private static readonly FieldInfo Counter = typeof(GenericAbility).GetField("m_cooldownCounter", All);

        private static void CombatChoices()
        {
            DifficultyChoices();
            inspectCombat = OptionsGui.Toggle(inspectCombat, "Combat factors and after-combat recovery");
            if (!inspectCombat) return;
            GUILayout.Label(Loc.Text("D100 adjustments apply before native hit and critical thresholds. Party and hostile combatants only. Summons, friendly attacks and dialogue are excluded."));
            Factor("Party attack roll", rules.PartyRoll, 7920, (x, n) => x.PartyRoll = n, true);
            Factor("Hostile attack roll", rules.HostileRoll, 7921, (x, n) => x.HostileRoll = n, true);
            Factor("Party damage dealt", rules.Outgoing, 7922, (x, n) => x.Outgoing = n);
            Factor("Party damage received", rules.Incoming, 7923, (x, n) => x.Incoming = n);
            Factor("Party recovery time", rules.RecoveryRate, 7924, (x, n) => x.RecoveryRate = n);
            GUILayout.Label(Loc.Text("Real-time combat only. Set 100% for normal timing. Changes apply to new actions and temporary summons. Ability charges and turn costs stay unchanged."));
            Factor("Party weapon attack time", rules.WeaponTime, 7925, (x, n) => x.WeaponTime = n);
            Factor("Party spell casting time", rules.SpellTime, 7926, (x, n) => x.SpellTime = n);
            Factor("Party firearm reload time", rules.ReloadTime, 7927, (x, n) => x.ReloadTime = n);
            Factor("Party modal and grimoire cooldowns", rules.CooldownTime, 7928, (x, n) => x.CooldownTime = n);
            Factor("Party temporary summon duration", rules.SummonTime, 7929, (x, n) => x.SummonTime = n);
            if (GameState.InCombat || GameState.Instance.TrialOfIron) return;
            GUILayout.Label(Loc.Text("After a full encounter, restore living party members once. No injury, spell, item, stronghold or rest charge changes."));
            var draft = rules.Copy();
            draft.RefreshEndurance = OptionsGui.Toggle(draft.RefreshEndurance, "Restore Endurance at combat end");
            draft.RefreshAbility = OptionsGui.Toggle(draft.RefreshAbility, "Restore one spent use of each ungrouped per-encounter ability");
            if (draft.RefreshEndurance != rules.RefreshEndurance || draft.RefreshAbility != rules.RefreshAbility)
                Configure(draft);
        }

        private static void Factor(string label, int current, int key, Action<Rules, int> assign, bool roll = false)
        {
            var snapshot = rules;
            var player = GameState.s_playerCharacter;
            int[] values = roll ? new[] { -50, -25, -10, 0, 10, 25, 50 } : new[] { 50, 75, 100, 125, 150, 175, 200 };
            ModMain.DrawChoice(label, Array.IndexOf(values, current),
                values.Select(x => roll ? x.ToString("+0;-0;0") : x + "%").ToArray(), i =>
                {
                    if (i < 0 || i >= values.Length || snapshot != rules || !player || player != GameState.s_playerCharacter) return;
                    var draft = rules.Copy();
                    assign(draft, values[i]);
                    Configure(draft);
                }, key);
        }

        // Read the duration at the point where a new timer is initialized.
        // Scaling CalculateAttackSpeed globally also affects recovery, reload
        // and initiative. Limit the speed conversion to action consumers.
        private static OwnedPatchSet TimingHooks()
        {
            var timer = Hook(nameof(TimingReads));
            return new OwnedPatchSet("NewIEMod.Gameplay.PartyTiming",
                new PatchBinding(Target(typeof(AttackBase), "Launch", typeof(GameObject), typeof(int)), transpiler: timer),
                new PatchBinding(Target(typeof(AttackBase), "Launch", typeof(Vector3), typeof(GameObject), typeof(int)), transpiler: timer),
                new PatchBinding(Target(typeof(AttackBase), "GetActionTime"), transpiler: timer),
                new PatchBinding(Target(typeof(AttackRanged), "GetLaunchTimerDuration"), transpiler: timer),
                new PatchBinding(Target(typeof(global::AI.Achievement.ReloadWeapon), "OnEnter"), transpiler: timer),
                new PatchBinding(Target(typeof(CharacterStats), "SetModalRecovery", typeof(GenericAbility.ActivationGroup)), transpiler: timer),
                new PatchBinding(Target(typeof(CharacterStats), "GetGrimoireCooldown"), postfix: Hook(nameof(AdjustGrimoireTime))),
                new PatchBinding(Target(typeof(Summon), "SummonCreature", typeof(CharacterStats), typeof(Vector3), typeof(Faction)), transpiler: timer));
        }

        private static IEnumerable<CodeInstruction> TimingReads(IEnumerable<CodeInstruction> code, MethodBase __originalMethod)
        {
            var owner = __originalMethod.DeclaringType;
            bool modal = owner == typeof(CharacterStats);
            bool summon = owner == typeof(Summon);
            bool reload = owner == typeof(global::AI.Achievement.ReloadWeapon);
            var hook = Hook(modal ? nameof(ModalTime) : summon ? nameof(SummonTime) :
                reload ? nameof(ReloadSpeed) : nameof(ActionSpeed));
            int count = 0;
            foreach (var op in code)
            {
                yield return op;
                if (modal || summon || reload)
                {
                    var field = op.operand as FieldInfo;
                    if (op.opcode != (modal ? OpCodes.Ldsfld : OpCodes.Ldfld) || field == null ||
                        field.FieldType != typeof(float) || field.DeclaringType != (summon ? typeof(Summon) : typeof(CharacterStats)) ||
                        field.Name != (modal ? "ModalRecoveryTime" : summon ? "Duration" : "ReloadSpeedMultiplier")) continue;
                }
                else
                {
                    var method = op.operand as MethodInfo;
                    if ((op.opcode != OpCodes.Call && op.opcode != OpCodes.Callvirt) || method == null ||
                        method.DeclaringType != typeof(AttackBase) || method.Name != "CalculateAttackSpeed" ||
                        method.ReturnType != typeof(float)) continue;
                }
                count++;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, hook);
            }
            if (count != (__originalMethod.Name == "Launch" ? 3 : 1))
                throw new InvalidOperationException("Unrecognized party timing path.");
        }

        private static bool PartyTiming(GameObject owner)
        {
            if (!GameState.InCombat || !Primary(owner) || TacticalModeManager.IsTacticalModeEnabled) return false;
            var member = owner.GetComponent<PartyMemberAI>();
            var health = owner.GetComponent<Health>();
            return member && member.isActiveAndEnabled && !member.IsFactionSwapped() &&
                member.SummonType == AIController.AISummonType.NotSummoned && health && !health.IsDeadOrUnconscious;
        }

        private static float TimeFactor(float native, int percent, bool speed)
        {
            if (percent == 100 || percent < 50 || percent > 200 || percent % 25 != 0 ||
                !(native > 0f) || float.IsInfinity(native)) return native;
            float result = native * (speed ? 100f / percent : percent / 100f);
            return result > 0f && !float.IsInfinity(result) ? result : native;
        }

        private static float ActionSpeed(float native, AttackBase attack)
        {
            if ((rules.WeaponTime == 100 && rules.SpellTime == 100) || !attack || attack.IsFakeAttack ||
                attack.IsDisengagementAttack || attack.ParentAttack || !PartyTiming(attack.Owner)) return native;
            if (attack.AbilityOrigin is GenericSpell || attack.GetComponent<GenericSpell>())
                return TimeFactor(native, rules.SpellTime, true);
            return attack.IsAutoAttack() && attack.WeaponOrigin ? TimeFactor(native, rules.WeaponTime, true) : native;
        }

        private static float ReloadSpeed(float native, global::AI.Achievement.ReloadWeapon reload)
        {
            return rules.ReloadTime != 100 && reload != null && PartyTiming(reload.Owner) ?
                TimeFactor(native, rules.ReloadTime, true) : native;
        }

        private static float ModalTime(float native, CharacterStats owner)
        {
            return rules.CooldownTime != 100 && owner && PartyTiming(owner.gameObject) ?
                TimeFactor(native, rules.CooldownTime, false) : native;
        }

        private static void AdjustGrimoireTime(CharacterStats __instance, ref float __result)
        {
            __result = ModalTime(__result, __instance);
        }

        private static float SummonTime(float native, Summon attack)
        {
            return rules.SummonTime != 100 && attack && attack.SummonType == AIController.AISummonType.Summoned &&
                !attack.LifetimeExternallyManaged && attack.ForceIntoOwnerGroup && !attack.SummonCopyOfSelf &&
                PartyTiming(attack.Owner) ? TimeFactor(native, rules.SummonTime, false) : native;
        }

        // Distinguish a real hostile opponent from a neutral NPC, party pet,
        // dominated unit, quest-protected actor, self hit or friendly attack.
        private static int Side(CharacterStats attacker, GameObject target)
        {
            if (!attacker || !target || !InRun() || !GameState.InCombat || !attacker.gameObject.activeInHierarchy ||
                !target.activeInHierarchy || attacker.gameObject == target) return 0;
            bool party = Primary(attacker.gameObject);
            if (party == Primary(target)) return 0;
            var opposite = party ? target : attacker.gameObject;
            if (!CurrentMap(opposite) || opposite.GetComponent<PartyMemberAI>()) return 0;
            var stats = opposite.GetComponent<CharacterStats>();
            var ai = opposite.GetComponent<AIController>();
            var health = opposite.GetComponent<Health>();
            var faction = opposite.GetComponent<Faction>();
            if (!stats || stats.DeathPrevented != 0 || !ai || ai.SummonType != AIController.AISummonType.NotSummoned || !ai.InCombat ||
                !health || !health.CanDie || health.IsDeadOrUnconscious || !health.TakesDamage ||
                !faction || faction.isPartyMember || !faction.IsHostile(party ? attacker.gameObject : target)) return 0;
            return party ? 1 : -1;
        }

        private static IEnumerable<CodeInstruction> ResolveAttack(IEnumerable<CodeInstruction> code, MethodBase __originalMethod)
        {
            bool primary = __originalMethod.Name == "AdjustDamageDealt";
            bool scale = primary;
            int rolls = 0;
            foreach (var instruction in code)
            {
                var method = instruction.operand as MethodInfo;
                if (scale && method != null && method.DeclaringType == typeof(DamageInfo) && method.Name == "DamageMult")
                {
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Call, Hook(nameof(ScaleDamage)));
                    scale = false;
                }
                yield return instruction;
                if (method == null || method.Name != "DieRoll" || method.DeclaringType.Name != "OEIRandom" ||
                    method.ReturnType != typeof(int)) continue;
                rolls++;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(primary ? OpCodes.Ldarg_1 : OpCodes.Ldarg_2);
                yield return new CodeInstruction(OpCodes.Call, Hook(nameof(Roll)));
            }
            if (rolls != 1 || scale) throw new InvalidOperationException("Unrecognized native combat roll path.");
        }

        private static float ScaleDamage(float native, CharacterStats attacker, GameObject target)
        {
            if (native <= 0 || (rules.Outgoing == 100 && rules.Incoming == 100)) return native;
            int side = Side(attacker, target);
            return side == 0 ? native : native * ((side > 0 ? rules.Outgoing : rules.Incoming) / 100f);
        }

        private static int Roll(int native, CharacterStats attacker, GameObject target)
        {
            if (rules.PartyRoll == 0 && rules.HostileRoll == 0) return native;
            int side = Side(attacker, target);
            return side == 0 ? native : AdjustRoll(native, side > 0 ? rules.PartyRoll : rules.HostileRoll);
        }

        internal static int AdjustRoll(int native, int adjustment)
        {
            return native < 1 || native > 100 || adjustment < -50 || adjustment > 50 ? native :
                Math.Max(1, Math.Min(100, native + adjustment));
        }

        private static void AdjustRecovery(CharacterStats __instance, ref float __result)
        {
            if (__result > 0 && __instance && rules.RecoveryRate != 100 && !TacticalModeManager.IsInTacticalCombat() &&
                Primary(__instance.gameObject)) __result *= rules.RecoveryRate / 100f;
        }

        private static void CombatStarted(object sender, EventArgs args)
        {
            readyAtEnd = InRun() && (rules.RefreshAbility || rules.RefreshEndurance) &&
                GameState.Instance && !GameState.Instance.TrialOfIron;
            combatScene = GameState.NumSceneLoads;
        }

        private static void CombatEnded(object sender, EventArgs args)
        {
            if (!readyAtEnd) return;
            readyAtEnd = false;
            try
            {
                if (!InRun() || GameState.InCombat || GameState.NumSceneLoads != combatScene ||
                    !GameState.Instance || GameState.Instance.TrialOfIron) return;
                foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers.Where(x => x).ToArray())
                {
                    if (!member || !Primary(member.gameObject)) continue;
                    var health = member.GetComponent<Health>();
                    if (!health || health.IsDeadOrUnconscious) continue;
                    if (rules.RefreshEndurance && health.MaxStamina > health.CurrentStamina)
                        health.AddStamina(health.MaxStamina - health.CurrentStamina, false);
                    var stats = member.GetComponent<CharacterStats>();
                    if (!rules.RefreshAbility || !stats || Counter == null || Counter.FieldType != typeof(int)) continue;
                    foreach (var ability in stats.ActiveAbilities.Where(x => x).Distinct().ToArray())
                    {
                        if (ability.GetType() != typeof(GenericAbility) || ability.OwnerAI != member ||
                            ability.CooldownType != GenericAbility.CooldownMode.PerEncounter || (int)ability.Grouping != 0 ||
                            ability.Passive || ability.Activated) continue;
                        int spent = (int)Counter.GetValue(ability);
                        if (spent < 1) continue;
                        ability.RestoreCooldown();
                        if ((int)Counter.GetValue(ability) != spent - 1)
                            throw new InvalidOperationException("Unexpected ability use count after combat.");
                    }
                }
            }
            catch (Exception error) { ModMain.FeatureError("after-combat recovery", error); }
        }
    }
}
#endif
