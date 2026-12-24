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
        private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public |
            BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        private sealed partial class Rules
        {
            internal bool Health, Endurance, Recovery, Avoid;
            internal int Walk = 100, Run = 100, Scout = 100;
            internal int PartyRoll, HostileRoll, Outgoing = 100, Incoming = 100, RecoveryRate = 100;
            internal int WeaponTime = 100, SpellTime = 100, ReloadTime = 100, CooldownTime = 100, SummonTime = 100;
            internal bool RefreshEndurance, RefreshAbility, PauseTraps, PauseHidden, Cautious;
            internal Rules Copy() { return (Rules)MemberwiseClone(); }
            internal bool Changed { get { return DifficultyNeeded(this) || ModifiersNeeded || TimingNeeded || PauseTraps || PauseHidden || Cautious; } }
            internal bool TimingNeeded { get { return WeaponTime != 100 || SpellTime != 100 || ReloadTime != 100 ||
                CooldownTime != 100 || SummonTime != 100; } }
            internal bool ModifiersNeeded { get { return Health || Endurance || Recovery || Avoid || Walk != 100 || Run != 100 || Scout != 100 ||
                RefreshEndurance || RefreshAbility || PartyRoll != 0 || HostileRoll != 0 || Outgoing != 100 || Incoming != 100 || RecoveryRate != 100; } }
        }
        private static Rules rules = new Rules();
        private static OwnedPatchSet modifiers;
        private static OwnedPatchSet timing;
        private static bool subscribed;
        private static Guid session;

        private static MethodInfo Target(Type type, string name, params Type[] args)
        {
            var method = type.GetMethod(name, All, null, args, null);
            if (method == null || method.IsStatic || !Compatibility.IsSupportedModule(method.Module))
                throw new MissingMethodException(type.Name, name);
            return method;
        }
        private static MethodInfo Hook(string name) { return typeof(WatcherGameplay).GetMethod(name, All); }

        private static OwnedPatchSet Modifiers()
        {
            return new OwnedPatchSet("NewIEMod.Gameplay.Session",
                new PatchBinding(Target(typeof(Health), "DoDamage", typeof(DamageInfo), typeof(GameObject)),
                    transpiler: Hook(nameof(Protect))),
                new PatchBinding(Target(typeof(Health), "ApplyDamageDirectly", typeof(float), typeof(DamagePacket.DamageType),
                    typeof(GameObject), typeof(StatusEffect), typeof(bool)), transpiler: Hook(nameof(Protect))),
                new PatchBinding(Target(typeof(GenericAbility), "get_IsInCooldownRecovery"), postfix: Hook(nameof(Ready))),
                new PatchBinding(Target(typeof(GenericAbility), "get_IsInModalRecovery"), postfix: Hook(nameof(Ready))),
                new PatchBinding(Target(typeof(CharacterStats), "GetGrimoireCooldown"), postfix: Hook(nameof(Grimoire))),
                new PatchBinding(Target(typeof(CharacterStats), "get_RecoveryTimer"), postfix: Hook(nameof(Grimoire))),
                new PatchBinding(Target(typeof(AIController), "IsTargetable", typeof(GameObject), typeof(AttackBase)),
                    postfix: Hook(nameof(HostileTarget))),
                new PatchBinding(Target(typeof(AIController), "CanEngageEnemy", typeof(GameObject), typeof(AttackBase)),
                    postfix: Hook(nameof(HostileTarget))),
                new PatchBinding(Target(typeof(CharacterStats), "AdjustDamageDealt", typeof(GameObject), typeof(DamageInfo), typeof(bool)),
                    transpiler: Hook(nameof(ResolveAttack))),
                new PatchBinding(Target(typeof(CharacterStats), "ComputeSecondaryAttack", typeof(AttackBase),
                    typeof(GameObject), typeof(CharacterStats.DefenseType)), transpiler: Hook(nameof(ResolveAttack))),
                new PatchBinding(Target(typeof(CharacterStats), "AdjustRecoveryTime", typeof(float)),
                    postfix: Hook(nameof(AdjustRecovery))),
                new PatchBinding(Target(typeof(Mover), "UpdateMovement"), transpiler: Hook(nameof(Speed))),
                new PatchBinding(Target(typeof(Mover), "SteerAroundObstacle", typeof(Mover), typeof(float), typeof(bool)),
                    transpiler: Hook(nameof(Speed))));
        }

        private static void Reset()
        {
            ClearDifficultyDraft();
            ResetDifficulty();
            readyAtEnd = false;
            session = Guid.Empty;
            rules = new Rules();
        }

        private static bool Configure(Rules value)
        {
            if (!ValidDifficulty(value)) return false;
            if (OverlappingDifficulty(value))
            {
                Toolkit.Status(Loc.Text("Reset the matching damage or recovery setting to 100% first."));
                return false;
            }
            if (!ModMain.Active || !GameState.IsInGameSession || GameState.IsLoading || !GameState.s_playerCharacter ||
                GameState.s_playerCharacter.SessionID == Guid.Empty) return false;
            try
            {
                if (value.Changed)
                {
                    PrepareDifficulty(value);
                    if (value.TimingNeeded)
                    {
                        if (timing == null) timing = TimingHooks();
                        if (!timing.Active) timing.Enable();
                    }
                    else if (timing != null && timing.Active) timing.Disable();
                    if (value.ModifiersNeeded)
                    {
                        if (modifiers == null) modifiers = Modifiers();
                        if (!modifiers.Active) modifiers.Enable();
                    }
                    else if (modifiers != null && modifiers.Active) modifiers.Disable();
                    if (value.PauseTraps || value.PauseHidden)
                    {
                        if (discovery == null) discovery = DiscoveryHooks();
                        if (!discovery.Active) discovery.Enable();
                    }
                    else if (discovery != null && discovery.Active) discovery.Disable();
                    ConfigureDifficulty(value);
                    GameResources.OnPreloadGame -= Reset;
                    GameResources.OnPreloadGame += Reset;
                    GameState.OnCombatStart -= CombatStarted;
                    GameState.OnCombatStart += CombatStarted;
                    GameState.OnCombatEnd -= CombatEnded;
                    GameState.OnCombatEnd += CombatEnded;
                    subscribed = true;
                    session = GameState.s_playerCharacter.SessionID;
                    rules = value;
                }
                else Uninstall();
                return true;
            }
            catch (Exception error)
            {
                ModMain.FeatureError("session rules", error);
                Toolkit.Status(Loc.Text("The temporary rule could not be applied. Check the mod log."));
                return false;
            }
        }

        private static void Uninstall()
        {
            Reset();
            GameResources.OnPreloadGame -= Reset;
            GameState.OnCombatStart -= CombatStarted;
            GameState.OnCombatEnd -= CombatEnded;
            subscribed = false;
            try { if (discovery != null && discovery.Active) discovery.Disable(); }
            finally
            {
                try { if (timing != null && timing.Active) timing.Disable(); }
                finally { if (modifiers != null && modifiers.Active) modifiers.Disable(); }
            }
        }

        private static bool InRun()
        {
            return session != Guid.Empty && ModMain.Active && !GameState.IsLoading && GameState.IsInGameSession &&
                GameState.s_playerCharacter && GameState.s_playerCharacter.SessionID == session;
        }

        private static bool Primary(GameObject actor)
        {
            return InRun() && !Cutscene.CutsceneActive && !GameState.IsCutsceneOrConversationRunning() && ActiveMember(actor);
        }

        private static bool ActiveMember(GameObject actor)
        {
            if (!actor || !actor.activeInHierarchy || !GameState.s_playerCharacter) return false;
            var scene = actor.scene;
            // Travelling members can persist in Unity's cross-map scene.
            if (!CurrentMap(actor) && (!scene.IsValid() || scene.name != "DontDestroyOnLoad" ||
                scene != GameState.s_playerCharacter.gameObject.scene)) return false;
            var member = actor.GetComponent<PartyMemberAI>();
            var slots = PartyMemberAI.PartyMembers;
            return member && member.IsActiveInParty && slots != null && member.Slot >= 0 && member.Slot < slots.Length &&
                member.Slot < (PartyFeatures.Expanded ? 12 : 6) &&
                slots[member.Slot] == member && !member.Secondary;
        }

        private static bool CurrentMap(GameObject actor)
        {
            var map = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            return map.IsValid() && map.isLoaded && actor.scene == map;
        }

        // Intercept just the native subtraction sites. The game's healing,
        // scripted deaths, overrides, callbacks and status effects still run.
        private static IEnumerable<CodeInstruction> Protect(IEnumerable<CodeInstruction> input, MethodBase __originalMethod)
        {
            bool direct = __originalMethod.Name == "ApplyDamageDirectly";
            int hp = 0, endurance = 0;
            bool subtract = false;
            foreach (var op in input)
            {
                var field = op.operand as FieldInfo;
                if (subtract && op.opcode == OpCodes.Stfld && field != null && field.DeclaringType == typeof(Health) &&
                    (field.Name == "m_currentHealth" || field.Name == "m_currentStamina"))
                {
                    bool health = field.Name == "m_currentHealth";
                    if (health) hp++; else endurance++;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(direct ? OpCodes.Ldarg_3 : OpCodes.Ldarg_2);
                    yield return new CodeInstruction(health ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0);
                    yield return new CodeInstruction(OpCodes.Call, Hook(nameof(ProtectResource)));
                }
                yield return op;
                subtract = op.opcode == OpCodes.Sub;
            }
            if (hp != 2 || endurance != 1) throw new InvalidOperationException("Unrecognized party damage path.");
        }

        private static float ProtectResource(float next, Health target, GameObject source, bool health)
        {
            if (!(health ? rules.Health : rules.Endurance) || !target || !source || target.IsDeadOrUnconscious ||
                !Primary(target.gameObject) || !source.GetComponent<AIController>()) return next;
            float before = health ? target.CurrentHealth : target.CurrentStamina;
            return before > 0f && next < before ? before : next;
        }

        private static void Ready(GenericAbility __instance, ref bool __result)
        {
            if (__result && rules.Recovery && __instance && __instance.OwnerAI &&
                !TacticalModeManager.IsInTacticalCombat() && Primary(__instance.OwnerAI.gameObject)) __result = false;
        }
        private static void Grimoire(CharacterStats __instance, ref float __result)
        {
            if (__result > 0 && rules.Recovery && __instance && !TacticalModeManager.IsInTacticalCombat() &&
                Primary(__instance.gameObject)) __result = 0;
        }
        private static void HostileTarget(AIController __instance, GameObject __0, ref bool __result)
        {
            if (!__result || !rules.Avoid || !__instance || !Primary(__0)) return;
            var faction = __instance.GetComponent<Faction>();
            if (faction && !faction.isPartyMember && faction.IsHostile(__0)) __result = false;
        }

        // Change only the evaluated modifier, never the mover's saved speeds,
        // timer fields, formation order, scouting or detection state.
        private static IEnumerable<CodeInstruction> Speed(IEnumerable<CodeInstruction> input)
        {
            int count = 0;
            foreach (var op in input)
            {
                yield return op;
                var field = op.operand as FieldInfo;
                if (op.opcode != OpCodes.Ldfld || field == null || field.DeclaringType != typeof(Mover) ||
                    field.Name != "m_speedModifier" || field.FieldType != typeof(float)) continue;
                count++;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return new CodeInstruction(OpCodes.Call, Hook(nameof(ScaleMovement)));
            }
            if (count != 1) throw new InvalidOperationException("Unknown movement modifier path.");
        }

        private static float ScaleMovement(float native, Mover mover)
        {
            if (!mover || native <= 0 || GameState.InCombat || (rules.Walk == 100 && rules.Run == 100 && rules.Scout == 100) ||
                !Primary(mover.gameObject)) return native;
            var animation = mover.GetComponent<AnimationController>();
            if (!animation) return native;
            int rate = Stealth.IsInStealthMode(mover.gameObject) ? rules.Scout : animation.Walk ? rules.Walk : rules.Run;
            return rate == 100 ? native : native * (rate / 100f);
        }

        internal static bool Shortcut(int index, out string feedback)
        {
            feedback = null;
            var next = rules.Copy();
            bool active;
            switch (index)
            {
                case 7: active = next.Health = !next.Health; break;
                case 8: active = next.Endurance = !next.Endurance; break;
                case 9: active = next.Recovery = !next.Recovery; break;
                case 10: active = next.Avoid = !next.Avoid; break;
                default: return false;
            }
            feedback = Loc.Text(active ? "On" : "Off");
            return Configure(next);
        }
    }
}
#endif
