using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static class GameplayToolsFeatures
    {
        public const string AIOwner = "NewIEMod.Gameplay.AutomaticAI";
        public const string SpiritshiftOwner = "NewIEMod.Gameplay.Spiritshift";
        public const string ExperienceOwner = "NewIEMod.Gameplay.BestiaryXP";
        private static OwnedPatchSet ai, spiritshift, experience;
        private static GameplayToolsSettings current = new GameplayToolsSettings();
        private static FieldInfo spiritTimer, killCounts, potentialTargets;
        private static MethodInfo abilityForInstruction, conditionValid, spiritDeactivate, spiritTurnEnd, effectDuration, addDuration;
        private static MethodInfo bestiaryIndex, killProportion, totalExperience, numUnlocks, achievedUnlocks, assignExperience;
        private static int spiritshiftConflictFrame = -1;
        private static bool spiritshiftConflict;
        private static int lastTotal,lastRepeat,lastScene=-1;
        private static bool initialized;
        [ThreadStatic] private static SelectionContext selection;
        [ThreadStatic] private static Spiritshift returningShift;

        private sealed class SelectionContext
        {
            internal CasterTargetScanner Scanner;
            internal GameObject Attacker;
            internal SpellCastData Instruction;
            internal bool Improve;
            internal SelectionContext Previous;
        }
        private sealed class KillState
        {
            internal int Index, Count, Award, Scene;
            internal readonly WatcherKillReceipt Receipt=new WatcherKillReceipt();
        }

        internal static MethodInfo VerifiedPartyAward { get { return assignExperience; } }
        public static bool AIActive { get { return ai != null && ai.Active; } }
        public static bool SpiritshiftActive { get { return spiritshift != null && spiritshift.Active; } }
        public static bool ExperienceActive { get { return experience != null && experience.Active; } }
        public static GameplayToolsSettings Current { get { return current.Clone(); } }

        public static void Initialize()
        {
            if (AIActive || SpiritshiftActive || ExperienceActive) throw new InvalidOperationException("Gameplay owners must be disabled before initialization.");
            abilityForInstruction = Method(100663462); conditionValid = Method(100663472);
            spiritDeactivate = Method(100673900); effectDuration = Method(100674971); addDuration = Method(100673927);
            spiritTurnEnd = Method(100673895);
            spiritshiftConflictFrame = -1;
            bestiaryIndex = Method(100677210); killProportion = Method(100677209); totalExperience = Method(100677213);
            numUnlocks = Method(100677188); achievedUnlocks = Method(100677189); assignExperience = Method(100663504);
            spiritTimer = Field(typeof(Spiritshift), "m_activeTimer", 67116416, typeof(float));
            killCounts = Field(typeof(BestiaryManager), "m_KillCounts", 67118899, typeof(int[]));
            potentialTargets = Field(typeof(CasterTargetScanner), "s_potentialTargets", 67108910, typeof(List<GameObject>), true);
            Method(100673991); Method(100673996); Method(100674049); Method(100673901); Method(100673905); Method(100665686);
            ai = new OwnedPatchSet(AIOwner,
                new PatchBinding(Method(100663460), prefix: Patch("InstructionBefore"), finalizer: Patch("InstructionFinished")),
                new PatchBinding(Method(100663468), prefix: Patch("PreferenceCandidates")));
            spiritshift = new OwnedPatchSet(SpiritshiftOwner,
                new PatchBinding(Method(100673896), transpiler: Patch("SuppressSpiritTimer")),
                new PatchBinding(spiritTurnEnd, transpiler: Patch("SuppressSpiritTimer")),
                new PatchBinding(Method(100673897), prefix: Patch("ManualReturn")),
                new PatchBinding(Method(100673984), prefix: Patch("ManualReturnGroupCooldown")),
                new PatchBinding(Method(100674058), postfix: Patch("ManualReturnUI")),
                new PatchBinding(Method(100674866), transpiler: Patch("SuppressSpiritEffectExpiry")));
            experience = new OwnedPatchSet(ExperienceOwner,
                new PatchBinding(Method(100677207), prefix: Patch("BeforeKill"), postfix: Patch("AfterKill")));
            current = new GameplayToolsSettings(); initialized = true;
        }

        public static void Apply(GameplayToolsSettings value, bool active)
        {
            if (!initialized) throw new InvalidOperationException("Gameplay owners have not been initialized.");
            if (value == null) throw new ArgumentNullException("value"); value.Validate();
            var previous = current; current = active ? value.Clone() : new GameplayToolsSettings();
            try { Install(current); }
            catch (Exception transition)
            {
                current = previous;
                try { Install(previous); }
                catch (Exception rollback) { throw new AggregateException("Gameplay transition and rollback failed.", transition, rollback); }
                throw;
            }
        }
        private static void Install(GameplayToolsSettings value)
        {
            if (value.ImprovedPartyAI || value.ImprovedEnemyAI) ai.Enable(); else ai.Disable();
            if (value.TimerFreeSpiritshift && !WatcherCommunity.Claimed(spiritTurnEnd, SpiritshiftOwner))
                spiritshift.Enable();
            else spiritshift.Disable();
            if (value.RepeatBestiaryXP) experience.Enable(); else experience.Disable();
        }
        public static void Disable() { if (initialized) Apply(new GameplayToolsSettings(), false); }

        private static bool AutomaticSelection(AIController actor, bool forceAttack)
        {
            if (!actor) return false;
            var party = actor as PartyMemberAI;
            bool queuedAbility = false, explicitOrder = false, queuedOrder = false, movement = false;
            if (party)
            {
                queuedAbility = party.QueuedAbility;
                var manager = party.StateManager;
                if (manager != null)
                {
                    var state = manager.CurrentState;
                    var attack = state as AI.Player.Attack;
                    explicitOrder = (attack != null && !attack.IsAutoAttack) || state is AI.Player.Ability
                        || (state != null && !ReferenceEquals(state, manager.DefaultState) && attack == null);
                    // QueuedState also exposes the bottom default state when an
                    // automatic attack is stacked above it; that is not a player order.
                    queuedOrder = manager.QueuedState != null && !ReferenceEquals(manager.QueuedState, manager.DefaultState);
                }
                movement = party.IsPlayerMoveCommandTimerActive();
            }
            var faction = actor.GetComponent<Faction>();
            return GameplayToolsPolicy.ImproveAutomaticSelection(party, !party && faction && faction.UnitHostileToPlayer,
                current.ImprovedPartyAI, current.ImprovedEnemyAI, forceAttack, queuedAbility, explicitOrder, queuedOrder, movement);
        }

        private static bool InstructionBefore(CasterTargetScanner __instance, GameObject __0, SpellCastData __2,
            AIController __3, bool __4, ref bool __result, out SelectionContext __state)
        {
            __state = new SelectionContext { Scanner = __instance, Attacker = __0, Instruction = __2,
                Improve = AutomaticSelection(__3, __4), Previous = selection };
            selection = __state;
            if (!__state.Improve || __2 == null || __2.CastInstruction != SpellCastData.Instruction.Cast) return true;
            var ability = (GenericAbility)Invoke(abilityForInstruction, __instance, __0, __3, __2);
            var party = __3 as PartyMemberAI;
            bool perRest = __2.PerRestAbility || (ability && ability.CooldownType == GenericAbility.CooldownMode.PerRest);
            if (ability && GameplayToolsPolicy.AutomaticAbilityEligible(ability.Ready, ability.Modal && ability.Activated,
                perRest, party, !party || party.UsePerRestAbilitiesInInstructionSet)) return true;
            __result = false; return false;
        }
        private static Exception InstructionFinished(Exception __exception, SelectionContext __state)
        { if (__state != null) selection = __state.Previous; return __exception; }

        private static void PreferenceCandidates(CasterTargetScanner __instance, GameObject __0, SpellCastData __1,
            ref List<GameObject> __3)
        {
            var context = selection;
            if (context == null || !context.Improve || !ReferenceEquals(context.Scanner, __instance)
                || context.Attacker != __0 || !ReferenceEquals(context.Instruction, __1) || __3 == null) return;
            // Native preference scoring receives a private filtered copy. The native
            // global candidate list, order, range and actor's preference remain intact.
            var candidates = __3.ToArray();
            var scratch = (List<GameObject>)potentialTargets.GetValue(null);
            var originalScratch = scratch == null ? null : scratch.ToArray();
            var filtered = new List<GameObject>(candidates.Length);
            try
            {
                // Count/AOE conditions themselves reuse the native global candidate
                // scratch list. Iterate a snapshot and restore this added evaluation's
                // scratch effects before the original scoring consumer continues.
                foreach (var target in candidates)
                    if (target && (bool)Invoke(conditionValid, __instance, __0, __1, target)) filtered.Add(target);
            }
            finally
            {
                if (scratch != null && ReferenceEquals(potentialTargets.GetValue(null), scratch))
                { scratch.Clear(); scratch.AddRange(originalScratch); }
            }
            __3 = filtered;
        }

        private static bool OverhaulControlsSpiritshiftTimer()
        {
            int frame = Time.frameCount;
            if (frame != spiritshiftConflictFrame)
            {
                spiritshiftConflict = WatcherCommunity.Claimed(spiritTurnEnd, SpiritshiftOwner);
                spiritshiftConflictFrame = frame;
            }
            return spiritshiftConflict;
        }

        private static bool AllowsTimerFreeSpiritshift(Spiritshift shift)
        {
            return current.TimerFreeSpiritshift && shift && shift.Activated
                && !OverhaulControlsSpiritshiftTimer();
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float ReadSpiritTimer(Spiritshift shift)
        { return AllowsTimerFreeSpiritshift(shift) ? 0f : (float)spiritTimer.GetValue(shift); }
        private static IEnumerable<CodeInstruction> SuppressSpiritTimer(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var reads = code.Where(item => item.opcode == OpCodes.Ldfld && Equals(item.operand, spiritTimer)).ToArray();
            if (reads.Length != 3) throw new InvalidOperationException("Unsupported Spiritshift timer read topology.");
            foreach (var read in reads) { read.opcode = OpCodes.Call; read.operand = Patch("ReadSpiritTimer"); }
            return code;
        }
        private static bool OwnsSpiritEffect(StatusEffect effect)
        {
            var origin = effect == null ? null : effect.AbilityOrigin as Spiritshift;
            return AllowsTimerFreeSpiritshift(origin);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float SpiritEffectDuration(StatusEffect effect)
        { return OwnsSpiritEffect(effect) ? 0f : (float)Invoke(effectDuration, effect); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float SpiritEffectAge(float age, float duration, float seconds, StatusEffect effect)
        { return OwnsSpiritEffect(effect) ? age : (float)Invoke(addDuration, null, age, duration, seconds); }
        private static IEnumerable<CodeInstruction> SuppressSpiritEffectExpiry(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList(); int durations = 0, ages = 0;
            for (int index = 0; index < code.Count; index++)
            {
                if ((code[index].opcode == OpCodes.Call || code[index].opcode == OpCodes.Callvirt) && Equals(code[index].operand, effectDuration))
                { code[index].opcode = OpCodes.Call; code[index].operand = Patch("SpiritEffectDuration"); durations++; }
                else if (code[index].opcode == OpCodes.Call && Equals(code[index].operand, addDuration))
                {
                    // Preserve any branch labels at the start of the replacement.
                    var load = new CodeInstruction(OpCodes.Ldarg_0); load.labels.AddRange(code[index].labels); code[index].labels.Clear();
                    load.blocks.AddRange(code[index].blocks); code[index].blocks.Clear();
                    code.Insert(index++, load); code[index].operand = Patch("SpiritEffectAge"); ages++;
                }
            }
            if (durations != 4 || ages != 1) throw new InvalidOperationException("Unsupported Spiritshift effect expiry topology.");
            return code;
        }
        private static bool CanManuallyReturn(Spiritshift shift)
        {
            if (!shift || !shift.Activated || !shift.Owner) return false;
            var health = shift.Owner.GetComponent<Health>();
            if (health && (health.Dead || health.Unconscious)) return false;
            var party = shift.OwnerAI;
            if (TacticalModeManager.IsInTacticalCombat())
            {
                var tactical = TacticalModeManager.Instance;
                if (!tactical || !tactical.WhoseTurn || (party && tactical.WhoseTurn != party)) return false;
                if (party && party.StateManager.CurrentState != null && party.StateManager.CurrentState.IsPerforming()
                    && !tactical.HasLongCastEvent(party)) return false;
                if (party && shift.Modal && party.WasModalGroupUsed(shift.Grouping)) return false;
            }
            // Active/already-used and recovery cannot consume another use for returning.
            // Every other native readiness reason (including incapacitation and turn
            // restrictions) remains authoritative.
            // WhyNotReady is a cached native field. Ready recalculates it so
            // changes since the last UI refresh cannot authorize this return.
            int reasons = shift.Ready ? 0 : (int)shift.WhyNotReady;
            return (reasons & ~7) == 0;
        }
        private static bool ManualReturn(Spiritshift __instance)
        {
            if (!AllowsTimerFreeSpiritshift(__instance)) return true;
            if (CanManuallyReturn(__instance))
            {
                var previous = returningShift; returningShift = __instance;
                try { Invoke(spiritDeactivate, __instance, __instance.Owner); }
                finally { returningShift = previous; }
            }
            return false;
        }
        private static bool ManualReturnGroupCooldown(GenericAbility __instance)
        {
            // Native modal deactivation normally starts another ability cooldown.
            // Returning from an already paid Spiritshift is not a new activation.
            // Keep the complete deactivation/action/recovery pipeline, suppressing
            // only this exact call's additional use spend, with no counter rewrite.
            return !ReferenceEquals(__instance, returningShift);
        }
        private static void ManualReturnUI(GenericAbility __instance, ref bool __result)
        {
            var shift = __instance as Spiritshift;
            if (AllowsTimerFreeSpiritshift(shift)) __result = CanManuallyReturn(shift);
        }

        private static void BeforeKill(BestiaryManager __instance, BestiaryReference __0, out KillState __state)
        {
            __state = null;
            if (!current.RepeatBestiaryXP || !__0 || __0.KillsToMaster <= 0 || __instance.ReferenceList == null
                || __instance.ReferenceList.DefaultReveal == null) return;
            int index = (int)Invoke(bestiaryIndex, __instance, __0);
            var counts = (int[])killCounts.GetValue(__instance);
            if (counts == null || index < 0 || index >= counts.Length || counts[index] == Int32.MaxValue) return;
            var reveal = __instance.ReferenceList.DefaultReveal;
            int unlocks = (int)Invoke(numUnlocks, reveal, __0.RevealOverrides, __0.KillsToMaster);
            float proportion = (float)Invoke(killProportion, __instance, __0);
            int achieved = (int)Invoke(achievedUnlocks, reveal, __0.RevealOverrides, proportion, __0.KillsToMaster);
            int total = (int)Invoke(totalExperience, __0);
            int award = GameplayToolsPolicy.RepeatBestiaryInstallment(true, counts[index] > 0 && unlocks > 0 && achieved >= unlocks, total, unlocks);
            lastScene=GameState.NumSceneLoads; lastTotal=total; lastRepeat=0;
            if (award > 0) __state = new KillState { Index = index, Count = counts[index], Award = award, Scene=lastScene };
        }
        private static void AfterKill(BestiaryManager __instance, KillState __state)
        {
            if (__state == null || !current.RepeatBestiaryXP) return;
            var counts = (int[])killCounts.GetValue(__instance);
            if (counts != null && __state.Index < counts.Length &&
                __state.Receipt.Claim(__state.Count,counts[__state.Index],__state.Scene,GameState.NumSceneLoads,
                    !GameState.IsLoading && GameState.IsInGameSession && ExperienceActive))
            {
                Invoke(assignExperience, null, __state.Award, true);
                lastRepeat=__state.Award;
            }
        }

        public static void DrawUI(GameplayToolsSettings value, Action<GameplayToolsSettings> configure)
        {
            if (value == null || configure == null) throw new ArgumentNullException("Gameplay settings and configure callback are required.");
            GUILayout.Label("Party AI • "+(AIActive && current.ImprovedPartyAI?"automatic choices improved":"native")+
                "   Enemy AI • "+(AIActive && current.ImprovedEnemyAI?"automatic choices improved":"native"));
            GUILayout.Label("Manual orders, queued abilities and recent movement take priority. Automatic selection resumes when they clear.");
            GUILayout.Label("Spiritshift • "+(SpiritshiftActive && current.TimerFreeSpiritshift && !OverhaulControlsSpiritshiftTimer()
                ?"timer paused during transformation":"native duration or suspended"));
            GUILayout.Label("Bestiary • native research awards run first. Only a later verified kill of a mastered entry qualifies for a repeat.");
            if (lastScene==GameState.NumSceneLoads) GUILayout.Label("Last creature • native research total "+lastTotal+" XP • extra installment "+lastRepeat+" XP before party modifiers");
            var draft = value.Clone();
            draft.ImprovedPartyAI = OptionsGui.Toggle(draft.ImprovedPartyAI, "Improve automatic party ability selection");
            draft.ImprovedEnemyAI = OptionsGui.Toggle(draft.ImprovedEnemyAI, "Improve automatic enemy ability selection");
            GUILayout.Label(Loc.Get("ui.skips-unavailable-or-already-active-modal-abilities-and-sc"));
            draft.TimerFreeSpiritshift = OptionsGui.Toggle(draft.TimerFreeSpiritshift, "Timer-free Spiritshift with manual return");
            GUILayout.Label(Loc.Get("ui.click-an-active-spiritshift-to-return-activation-costs-and"));
            if (OverhaulControlsSpiritshiftTimer())
                GUILayout.Label("Timer-free Spiritshift is suspended. Turn-Based Mode Overhaul or another mod may control turn end.");
            else if (draft.TimerFreeSpiritshift && ModMain.Active && !SpiritshiftActive)
                GUILayout.Label("Toggle timer-free Spiritshift off and on to retry after removing the conflict.");
            draft.RepeatBestiaryXP = OptionsGui.Toggle(draft.RepeatBestiaryXP, "Continue bestiary XP after full research");
            GUILayout.Label(Loc.Get("ui.each-later-recorded-kill-repeats-the-native-base-research"));
            if (draft.ImprovedPartyAI != value.ImprovedPartyAI || draft.ImprovedEnemyAI != value.ImprovedEnemyAI
                || draft.TimerFreeSpiritshift != value.TimerFreeSpiritshift || draft.RepeatBestiaryXP != value.RepeatBestiaryXP) configure(draft);
        }

        private static object Invoke(MethodInfo method, object instance, params object[] args)
        {
            try { return method.Invoke(instance, args); }
            catch (TargetInvocationException error)
            { if (error.InnerException != null) ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        private static MethodInfo Patch(string name)
        { return typeof(GameplayToolsFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        private static FieldInfo Field(Type type, string name, int token, Type valueType, bool isStatic = false)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field == null || field.MetadataToken != Compatibility.RuntimeToken(field.Module, token)
                || field.FieldType != valueType || field.IsStatic != isStatic)
                throw new InvalidOperationException("Unsupported gameplay field: " + type.FullName + "." + name);
            return field;
        }
        private sealed class Contract
        {
            internal string Type, Name, Hash;
            internal Contract(string type, string name, string hash) { Type = type; Name = name; Hash = hash; }
        }
        private static readonly Dictionary<int, Contract> contracts = new Dictionary<int, Contract> {
            {100663460,new Contract("CasterTargetScanner","SelectAttack","0104363994D3722FA6DCED0921F2B019D6DFD8CDA3886D0DD619DE9D22DA5D5D")},
            {100663462,new Contract("CasterTargetScanner","GetAbilityFromInstruction","4419D4B0AC9379CE4E8A81C8BE5106DEEEF1B39B6BF7349E679DCA9B12A94E9A")},
            {100663468,new Contract("CasterTargetScanner","GetTargetFromPreference","8D85E593291D2D68A9C621A55975D1C4FDB6BCA882997AA709C4E4CC8ABB5B7D")},
            {100663472,new Contract("CasterTargetScanner","ConditionalIsValid","DF7A91F8FE3BFA9D1029C04DCC63260C5F18AE0349958A8A642E45EF69DB7344")},
            {100663504,new Contract("PartyHelper","AssignXPToParty","A536492258747887A066EE6BE0B1B40E92ED95F3815718EE53881C5449B54AF5")},
            {100665686,new Contract("Faction","get_UnitHostileToPlayer","25642D2711D6C9CABD95A2AB4E573EA2CCDBB6C9A92467BF6878BFEBFE7C224C")},
            {100673895,new Contract("Spiritshift","OnTurnEnd","823A3363040C21E41ACFE5859375C51E06B839148A2C3A51676805EA77A4F870")},
            {100673896,new Contract("Spiritshift","Update","4F2EC23A05B96A9E8FA38E2C0C70A5C3ECA7583097AC489817F7ECDADAF7C98F")},
            {100673897,new Contract("Spiritshift","TriggerFromUI","B5E8812B842CE40F768EEB33133903280495B36574B9A37BBE9A23E3C377A7C8")},
            {100673900,new Contract("Spiritshift","Deactivate","BE313FB68FE9BC2A138D30E36D5F161B05F9342B059FD772B962AEDF1F890944")},
            {100673901,new Contract("Spiritshift","ActivateHelper","52FF91E16EE965C27D7FD16C67F9E6C612C08D47644C5755EDAD2D2C517176D8")},
            {100673905,new Contract("Spiritshift","DeactivateHelper","A3C8E158A76DF80C3AB381F4B97D554F8408D6A8FC317FF68ED2F5C76CFDDD24")},
            {100673927,new Contract("GenericAbility","AddDuration","18E011994C41B92FBD535E9F13F6A8C6A26BCBBB6FAD23363C5591F2B4214E10")},
            {100673984,new Contract("GenericAbility","ActivateGroupCooldown","F237C8AB7EC289D4B615861C82A9004423CFC0262DA99C9F9943A076772A2F92")},
            {100673991,new Contract("GenericAbility","ActivateCooldown","F4D2568E0BFA5680CD832E682DF94E9B0E206899DB540FA6D8A8FE8078F500C4")},
            {100673996,new Contract("GenericAbility","UsesLeft","9A563D560D1505F0E98AD6374551068E86D2FB043AF0A10D040057A39A0645EA")},
            {100674049,new Contract("GenericAbility","HandleGameOnResting","1A26AF423EC42116C121B8C85F28ABD0C895B7D112B2376C4B370A9F200786DD")},
            {100674058,new Contract("GenericAbility","get_ReadyForUI","0E44EC20E07AA040A64D5130BAA035177962674CC740839008216BCFB12CCBDF")},
            {100674866,new Contract("StatusEffect","UpdateHelper","0BA397F03D14ED6D462BD5DD971117D5999EDC288B9528C924E94AD109C4F43F")},
            {100674971,new Contract("StatusEffect","get_Duration","9FE79B1531800EDA48F70AAFB8C0CED07D154DA45DB84A970405623A8EAC459C")},
            {100677188,new Contract("RevealStats","GetNumUnlocks","8222622A58B5D57FFA99A4909336CD44D634883B1375D50AB284BB79B55ED16C")},
            {100677189,new Contract("RevealStats","GetNumUnlocksAchieved","88C8F32CE8D619E231133FA57E9A9997972C0F9A0D8EF8BE660139F8A79DA149")},
            {100677207,new Contract("BestiaryManager","RecordKill","060358C002FDFADD49D855199ED4E6EF99A8F791BD5C94806B532354D1509F29")},
            {100677209,new Contract("BestiaryManager","GetKillProportion","A76F6A567F634E5D795F87F8C4700E55A47C20FA29D06F1784E96F9E701FDC61")},
            {100677210,new Contract("BestiaryManager","IndexOf","5B528D3D0749C0D9B930FD96AB9737B3C66DB4EA8F9FF7253894E7CA88E30DEA")},
            {100677213,new Contract("BestiaryReference","get_TotalExperienceGained","244C8C62A03792731314B198276B9FF51B2BAD94BFDC3BCB55DC32C681FA2097")}
        };
        private static MethodInfo Method(int token)
        {
            Contract expected; if (!contracts.TryGetValue(token, out expected)) throw new InvalidOperationException("Undeclared gameplay target.");
            var module = typeof(GameState).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (!Compatibility.IsSupportedModule(module) || method == null
                || method.DeclaringType.FullName != expected.Type || method.Name != expected.Name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported gameplay target: " + expected.Type + "." + expected.Name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "") != Compatibility.RuntimeHash(method, expected.Hash))
                    throw new InvalidOperationException("Unsupported gameplay body: " + expected.Type + "." + expected.Name);
            return method;
        }
    }
}
