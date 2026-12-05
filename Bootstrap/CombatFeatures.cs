using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static class CombatFeatures
    {
        public const string Owner = "NewIEMod.Combat";
        private static OwnedPatchSet patches;
        private static CombatSettings current = new CombatSettings();
        private static PatchBinding[] bindings;
        private static bool initialized;
        private static readonly Dictionary<Renderer, bool> renderers = new Dictionary<Renderer, bool>();
        private sealed class RendererChange { internal bool Before, Applied; }
        private static Dictionary<Renderer, RendererChange> transitionWrites;
        private static FieldInfo targetedRenderer, engagedRenderer;
        private static MethodInfo nativeMoving;
        public static bool Activated { get { return patches != null && patches.Active; } }
        public static CombatSettings Current { get { return current.Clone(); } }
        public static int OwnedRendererCount { get { PruneDestroyedReferences(); return renderers.Count; } }
        public static int PatchCount { get { return bindings == null ? 0 : bindings.Sum(binding => {
            var info = Harmony.GetPatchInfo(binding.Target); return info == null ? 0 : info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers).Count(patch => patch.owner == Owner);
        }); } }

        public static void Initialize()
        {
            if (Activated || renderers.Count != 0) throw new InvalidOperationException("Combat ownership must be removed before initialization.");
            foreach (var token in contracts.Keys) Native(token);
            nativeMoving = Native(100664783);
            targetedRenderer = typeof(SelectionCircle).GetField("m_TargetedEngageRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
            engagedRenderer = typeof(SelectionCircle).GetField("m_EngageRenderer", BindingFlags.Instance | BindingFlags.NonPublic);
            if (targetedRenderer == null || engagedRenderer == null || !typeof(Renderer).IsAssignableFrom(targetedRenderer.FieldType)
                || !typeof(Renderer).IsAssignableFrom(engagedRenderer.FieldType)) throw new InvalidOperationException("Unsupported engagement renderer fields.");
            bindings = new[] {
                new PatchBinding(Native(100675747), transpiler: Patch("EngagementLog")),
                new PatchBinding(Native(100675748), transpiler: Patch("DisengagementAttack")),
                new PatchBinding(Native(100666085), transpiler: Patch("IndicatorVisibility")),
                new PatchBinding(Native(100665248), transpiler: Patch("CircleVisibility")),
                new PatchBinding(Native(100664588), transpiler: Patch("MovingRecovery")),
                new PatchBinding(Native(100675782), transpiler: Patch("OriginalTeam")),
                new PatchBinding(Native(100663900), transpiler: Patch("TargetPredicates")),
                new PatchBinding(Native(100663753), postfix: Patch("AreaTargets")),
                new PatchBinding(Native(100664636), transpiler: Patch("OriginalHitConsumer")),
                new PatchBinding(Native(100664641), prefix: Patch("RewriteHit")),
                new PatchBinding(Native(100678891), postfix: Patch("TrapActivation"))
            };
            patches = new OwnedPatchSet(Owner, bindings); current = new CombatSettings(); initialized = true;
        }
        public static void Configure(CombatSettings value)
        {
            if (!initialized) throw new InvalidOperationException("Combat features are not initialized.");
            if (value == null) throw new ArgumentNullException("value"); value.Validate();
            PruneDestroyedReferences();
            if (transitionWrites != null) throw new InvalidOperationException("Combat configuration is already in progress.");
            var prior = current; var oldLeases = renderers.ToDictionary(pair => pair.Key, pair => pair.Value);
            transitionWrites = new Dictionary<Renderer, RendererChange>();
            current = value.Clone();
            try { Install(); }
            catch (Exception transition)
            {
                current = prior; var errors = new List<Exception> { transition };
                var journal = transitionWrites; transitionWrites = null;
                foreach (var pair in journal) Attempt(() => { if (pair.Key && pair.Key.enabled == pair.Value.Applied) pair.Key.enabled = pair.Value.Before; }, errors);
                renderers.Clear(); foreach (var pair in oldLeases) if (pair.Key && !pair.Key.enabled) renderers.Add(pair.Key, pair.Value);
                Attempt(patches.Disable, errors);
                Attempt(() => Install(false), errors);
                if (errors.Count > 1) throw new AggregateException("Combat transition and recovery failed.", errors);
                throw;
            }
            finally { transitionWrites = null; }
        }
        public static void Disable() { if (initialized) Configure(new CombatSettings()); }
        public static void PruneDestroyedReferences()
        { foreach (var renderer in renderers.Keys.Where(renderer => !renderer).ToArray()) renderers.Remove(renderer); }
        private static void Install(bool acquireRenderers = true)
        {
            if (!current.DisableEngagement) RestoreRenderers();
            bool any = current.DisableEngagement || current.RemoveMovingRecoveryPenalty || current.FriendlyFire != FriendlyFirePolicy.Native || current.TurnedEnemies != TurnedEnemyPolicy.Native;
            if (any) patches.Enable(); else patches.Disable();
            if (acquireRenderers && current.DisableEngagement) foreach (var renderer in LiveRenderers())
                if (!renderers.ContainsKey(renderer) || renderer.enabled) WriteEngagementRenderer(renderer, renderer.enabled);
        }
        private static void Attempt(Action action, List<Exception> errors) { try { action(); } catch (Exception error) { errors.Add(error); } }
        private static IEnumerable<Renderer> LiveRenderers()
        {
            foreach (var circle in Resources.FindObjectsOfTypeAll<SelectionCircle>())
                if (circle && circle.gameObject.scene.IsValid())
                {
                    var first = targetedRenderer.GetValue(circle) as Renderer; var second = engagedRenderer.GetValue(circle) as Renderer;
                    if (first) yield return first; if (second) yield return second;
                }
            foreach (var indicator in Resources.FindObjectsOfTypeAll<HudEngagementIndicator>())
                if (indicator && indicator.gameObject.scene.IsValid() && indicator.LineRenderer)
                { var renderer = indicator.LineRenderer.GetComponent<Renderer>(); if (renderer) yield return renderer; }
        }
        private static void RestoreRenderers()
        {
            var errors = new List<Exception>();
            foreach (var pair in renderers.ToArray())
            {
                // A foreign true write relinquishes our false lease. Same-value writes are not distinguishable in a native bool.
                Attempt(() => { if (pair.Key && !pair.Key.enabled) AssignRenderer(pair.Key, pair.Value); renderers.Remove(pair.Key); }, errors);
            }
            if (errors.Count != 0) throw new AggregateException("Engagement renderer recovery failed.", errors);
        }
        private static void WriteEngagementRenderer(Renderer renderer, bool nativeVisible)
        {
            if (!renderer) return;
            if (current.DisableEngagement)
            { renderers[renderer] = nativeVisible; AssignRenderer(renderer, false); }
            else { AssignRenderer(renderer, nativeVisible); renderers.Remove(renderer); }
        }
        private static void AssignRenderer(Renderer renderer, bool value)
        {
            RendererChange change = null;
            if (transitionWrites != null && !transitionWrites.TryGetValue(renderer, out change))
            { change = new RendererChange { Before = renderer.enabled, Applied = renderer.enabled }; transitionWrites.Add(renderer, change); }
            renderer.enabled = value;
            if (change != null) change.Applied = value;
        }
        private static bool PermitEngagementLog(bool visible) { return visible && !current.DisableEngagement; }
        private static bool SuppressDisengagementAttack() { return current.DisableEngagement; }
        private static bool IsMovingForRecovery(CharacterStats actor)
        {
            // The pinned getter is private. Reflection invokes its actual native/owned wrapper,
            // retaining Mover.HasGoal semantics and any independent getter patch owner.
            try { return (bool)nativeMoving.Invoke(actor, null) && !current.RemoveMovingRecoveryPenalty; }
            catch (TargetInvocationException error)
            { if (error.InnerException != null) ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        private static bool ReplacesPredicates() { return CombatPolicy.ReplacesTargetPredicates(current.TurnedEnemies); }

        private static bool Hostile(GameObject target, GameObject caster)
        {
            var targetFaction = target ? target.GetComponent<Faction>() : null; var casterFaction = caster ? caster.GetComponent<Faction>() : null;
            bool targetHostile = targetFaction && targetFaction.IsHostile(caster), casterHostile = casterFaction && casterFaction.IsHostile(target);
            if (targetHostile || casterHostile) return true;
            var ai = target ? GameUtilities.FindActiveAIController(target) : null;
            var original = ai && current.TurnedEnemies != TurnedEnemyPolicy.Native ? ai.GetOriginalTeam() : null;
            return CombatPolicy.Hostile(current.TurnedEnemies, false, false, ai, original && original.GetRelationship(casterFaction ? casterFaction.CurrentTeam : null) == Faction.Relationship.Hostile);
        }
        private static bool Friendly(GameObject target, GameObject caster)
        {
            var targetFaction = target ? target.GetComponent<Faction>() : null; var casterFaction = caster ? caster.GetComponent<Faction>() : null;
            var ai = target ? GameUtilities.FindActiveAIController(target) : null;
            var original = ai && casterFaction && current.TurnedEnemies != TurnedEnemyPolicy.Native ? ai.GetOriginalTeam() : null;
            return CombatPolicy.Friendly(current.TurnedEnemies, targetFaction && targetFaction.IsFriendly(caster), casterFaction && casterFaction.IsFriendly(target), ai, casterFaction,
                original && original.GetRelationship(casterFaction.CurrentTeam) == Faction.Relationship.Friendly);
        }
        private static bool Neutral(GameObject target, GameObject caster)
        {
            var targetFaction = target ? target.GetComponent<Faction>() : null; var casterFaction = caster ? caster.GetComponent<Faction>() : null;
            return targetFaction && casterFaction && targetFaction.CurrentTeam && casterFaction.CurrentTeam
                && targetFaction.CurrentTeam.GetRelationship(casterFaction.CurrentTeam) == Faction.Relationship.Neutral;
        }
        private static bool HostileTargetPredicate(Faction faction, GameObject other, GameObject target, GameObject caster)
        { return ReplacesPredicates() ? Hostile(target, caster) : faction.IsHostile(other); }
        private static StatusEffect FindOriginalSwap(CharacterStats actor, StatusEffect.ModifiedStat stat)
        {
            if (current.TurnedEnemies != TurnedEnemyPolicy.Original) return actor.FindFirstStatusEffectOfType(stat);
            return actor.ActiveStatusEffects.FirstOrDefault(effect => effect != null && effect.Applied
                && (effect.AfflictionOrigin == AfflictionData.Charmed || effect.AfflictionOrigin == AfflictionData.Dominated)
                && effect.Params.AffectsStat == StatusEffect.ModifiedStat.SwapFaction);
        }
        private static void AreaTargets(AttackAOE __instance, GameObject __0, ref List<GameObject> __result)
        {
            if (current.FriendlyFire == FriendlyFirePolicy.Native || __instance.ValidTargets != AttackBase.TargetType.All || __result == null) return;
            Func<GameObject, bool> keep = target => CombatPolicy.KeepAreaTarget(current.FriendlyFire, true, Friendly(target, __0), Neutral(target, __0),
                Hostile(target, __0), __instance.IsValidTarget(target, __0, AttackBase.TargetType.Hostile));
            __result = current.FriendlyFire == FriendlyFirePolicy.Rewrite ? CombatPolicy.FilterDistinct(__result, keep) : __result.Where(keep).ToList();
        }
        private static void MarkMiss(DamageInfo damage)
        {
            damage.IsCriticalHit = false; damage.Interrupts = false; damage.IsGraze = false; damage.IsKillingBlow = false; damage.IsMiss = true;
        }
        private static void OriginalPostHit(CharacterStats actor, GameObject target, DamageInfo damage)
        { if (current.FriendlyFire == FriendlyFirePolicy.OriginalAndBlues && Friendly(target, actor.gameObject)) MarkMiss(damage); }
        private static bool RewriteHit(CharacterStats __instance, CharacterStats __1, DamageInfo __2)
        {
            if (current.FriendlyFire != FriendlyFirePolicy.Rewrite || !__1
                || !CombatPolicy.ProtectHit(current.FriendlyFire, Friendly(__1.gameObject, __instance.gameObject), Neutral(__1.gameObject, __instance.gameObject))) return true;
            MarkMiss(__2); __2.DamageMult(0f); return false;
        }
        private static void TrapActivation(Trap __instance, GameObject __0, ref bool __result)
        {
            if (!__result || current.FriendlyFire == FriendlyFirePolicy.Native) return;
            var victimFaction = __0 ? __0.GetComponent<Faction>() : null;
            var owner = __instance.Owner; var ownerFaction = owner ? owner.GetComponent<Faction>() : null;
            if (CombatPolicy.ProtectTrap(current.FriendlyFire, __instance.IsPlayerOwnedTrap, victimFaction && victimFaction.isPartyMember,
                ownerFaction && ownerFaction.IsFriendly(__0), Neutral(__0, owner))) __result = false;
        }

        private static bool Calls(CodeInstruction instruction, Type type, string name)
        { var method = instruction.operand as MethodInfo; return (instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt) && method != null && method.DeclaringType == type && method.Name == name; }
        private static IEnumerable<CodeInstruction> EngagementLog(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList(); int count = 0;
            for (int index = code.Count - 1; index >= 0; index--) if (Calls(code[index], typeof(FogOfWar), "PointVisible"))
            { code.Insert(index + 1, new CodeInstruction(OpCodes.Call, Patch("PermitEngagementLog"))); count++; }
            if (count != 1) throw new InvalidOperationException("Native engagement log consumer differs."); return code;
        }
        private static IEnumerable<CodeInstruction> DisengagementAttack(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList(); int setter = code.FindIndex(value => Calls(value, typeof(AttackBase), "set_IsDisengagementAttack"));
            if (setter < 2 || code[setter - 2].opcode != OpCodes.Ldarg_2 || code[setter - 1].opcode != OpCodes.Ldc_I4_1)
                throw new InvalidOperationException("Native disengagement attack boundary differs.");
            int boundary = setter - 2;
            if (code[boundary - 1].opcode != OpCodes.Brtrue && code[boundary - 1].opcode != OpCodes.Brtrue_S)
                throw new InvalidOperationException("Native disengagement immunity branch differs.");
            var target = code[boundary - 1].operand;
            var first = new CodeInstruction(OpCodes.Call, Patch("SuppressDisengagementAttack")); first.labels.AddRange(code[boundary].labels); code[boundary].labels.Clear();
            code.InsertRange(boundary, new[] { first, new CodeInstruction(OpCodes.Brtrue, target) }); return code;
        }
        private static IEnumerable<CodeInstruction> IndicatorVisibility(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList(); var indices = Enumerable.Range(0, code.Count).Where(index => Calls(code[index], typeof(Renderer), "set_enabled")).ToArray();
            if (indices.Length != 2) throw new InvalidOperationException("Native engagement indicator visibility differs.");
            code[indices[1]].opcode = OpCodes.Call; code[indices[1]].operand = Patch("WriteEngagementRenderer"); return code;
        }
        private static IEnumerable<CodeInstruction> CircleVisibility(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList(); int count = 0;
            for (int index = 0; index < code.Count; index++)
                if (Calls(code[index], typeof(Renderer), "set_enabled"))
                {
                    int field = code.FindLastIndex(index - 1, value => value.opcode == OpCodes.Ldfld);
                    if (field >= 0 && (Equals(code[field].operand, targetedRenderer) || Equals(code[field].operand, engagedRenderer)))
                    { code[index].opcode = OpCodes.Call; code[index].operand = Patch("WriteEngagementRenderer"); count++; }
                }
            if (count != 2) throw new InvalidOperationException("Native engagement circle fields differ."); return code;
        }
        private static IEnumerable<CodeInstruction> MovingRecovery(IEnumerable<CodeInstruction> instructions)
        { return ReplaceCall(instructions, typeof(CharacterStats), "get_IsMoving", "IsMovingForRecovery", 1); }
        private static IEnumerable<CodeInstruction> OriginalTeam(IEnumerable<CodeInstruction> instructions)
        { return ReplaceCall(instructions, typeof(CharacterStats), "FindFirstStatusEffectOfType", "FindOriginalSwap", 1); }
        private static IEnumerable<CodeInstruction> ReplaceCall(IEnumerable<CodeInstruction> instructions, Type type, string name, string replacement, int expected)
        {
            var code = instructions.ToList(); int count = 0;
            foreach (var instruction in code) if (Calls(instruction, type, name)) { instruction.opcode = OpCodes.Call; instruction.operand = Patch(replacement); count++; }
            if (count != expected) throw new InvalidOperationException("Native combat consumer differs: " + type.Name + "." + name); return code;
        }
        private static IEnumerable<CodeInstruction> OriginalHitConsumer(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList(); int index = code.FindIndex(value => Calls(value, typeof(CharacterStats), "ComputeHitAdjustment"));
            if (index < 0 || code.Count(value => Calls(value, typeof(CharacterStats), "ComputeHitAdjustment")) != 1) throw new InvalidOperationException("Native defended hit consumer differs.");
            code.InsertRange(index + 1, new[] { new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_2), new CodeInstruction(OpCodes.Call, Patch("OriginalPostHit")) }); return code;
        }
        private static IEnumerable<CodeInstruction> TargetPredicates(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
        {
            var code = instructions.ToList(); var dispatch = code.Single(value => value.opcode == OpCodes.Switch); var cases = dispatch.operand as Label[];
            if (cases == null || cases.Length != 23) throw new InvalidOperationException("Native target-kind dispatch differs.");
            var falseReturn = code[code.Count - 2];
            if (falseReturn.opcode != OpCodes.Ldc_I4_0 || code[code.Count - 1].opcode != OpCodes.Ret) throw new InvalidOperationException("Native target refusal tail differs.");
            var falseLabel = generator.DefineLabel(); falseReturn.labels.Add(falseLabel);
            foreach (int kind in new[] { 1, 5, 6, 7, 2 })
            {
                int entry = code.FindIndex(value => value.labels.Contains(cases[kind]));
                if (entry < 0) throw new InvalidOperationException("Native target case label differs.");
                var originalLabel = generator.DefineLabel(); var header = new List<CodeInstruction> {
                    new CodeInstruction(OpCodes.Call, Patch("ReplacesPredicates")), new CodeInstruction(OpCodes.Brfalse, originalLabel),
                    new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_2), new CodeInstruction(OpCodes.Call, Patch(kind == 2 ? "Friendly" : "Hostile")) };
                if (kind == 2) header.Add(new CodeInstruction(OpCodes.Ret));
                else
                {
                    int predicate = code.FindIndex(entry, value => Calls(value, typeof(Faction), "IsHostile"));
                    if (predicate < 0 || (code[predicate + 1].opcode != OpCodes.Brtrue && code[predicate + 1].opcode != OpCodes.Brtrue_S)) throw new InvalidOperationException("Native hostile eligibility boundary differs.");
                    header.Add(new CodeInstruction(OpCodes.Brfalse, falseLabel)); header.Add(new CodeInstruction(OpCodes.Br, code[predicate + 1].operand));
                }
                header[0].labels.AddRange(code[entry].labels); code[entry].labels.Clear(); code[entry].labels.Add(originalLabel); code.InsertRange(entry, header);
            }
            int replaced = 0;
            foreach (int kind in new[] { 15, 17 })
            {
                int entry = code.FindIndex(value => value.labels.Contains(cases[kind]));
                int next = code.FindIndex(entry + 1, value => value.labels.Any(label => cases.Contains(label)));
                if (next < 0) next = code.Count;
                for (int index = next - 1; index >= entry; index--) if (Calls(code[index], typeof(Faction), "IsHostile"))
                {
                    code[index].opcode = OpCodes.Call; code[index].operand = Patch("HostileTargetPredicate");
                    code.InsertRange(index, new[] { new CodeInstruction(OpCodes.Ldarg_1), new CodeInstruction(OpCodes.Ldarg_2) }); replaced++;
                }
            }
            if (replaced != 3) throw new InvalidOperationException("Native negative friendly predicates differ."); return code;
        }

        public static void DrawUI(Action<CombatSettings> configure)
        {
            var draft = ModMain.Preferences.Combat;
            bool disabled = OptionsGui.Toggle(draft.DisableEngagement, "Suppress disengagement attacks, engagement logs and indicators");
            if (disabled != draft.DisableEngagement) { var value = ModMain.Preferences.Combat.Clone(); value.DisableEngagement = disabled; configure(value); }
            bool recovery = OptionsGui.Toggle(draft.RemoveMovingRecoveryPenalty, "Remove movement recovery penalty (including ranged movement adjustment)");
            if (recovery != draft.RemoveMovingRecoveryPenalty) { var value = ModMain.Preferences.Combat.Clone(); value.RemoveMovingRecoveryPenalty = recovery; configure(value); }
            ModMain.DrawChoice("Friendly-fire protection", (int)draft.FriendlyFire,
                new[] { "Game default", "Original / Blues: friendly actors", "Rewrite: friendly and neutral actors" }, choice => {
                    var value = ModMain.Preferences.Combat.Clone(); value.FriendlyFire = (FriendlyFirePolicy)choice; configure(value);
                }, 2301);
            ModMain.DrawChoice("Turned enemy targeting", (int)draft.TurnedEnemies,
                new[] { "Game default", "Original faction recovery", "Blues native faction recovery", "Rewrite protection helpers" }, choice => {
                    var value = ModMain.Preferences.Combat.Clone(); value.TurnedEnemies = (TurnedEnemyPolicy)choice; configure(value);
                }, 2302);
            GUILayout.Label("Engagement relationships and AI events remain native. Suppression removes disengagement attack dispatch and notices, engagement logs and the two engagement circle/line indicators.");
            GUILayout.Label("Original / Blues protects friendly actors after defended hit rolls and inside All-target areas; player-owned traps protect party members. Defenseless hits remain native.");
            GUILayout.Label("Rewrite protects friendly and neutral hit rolls and All-target areas; traps use the owner's friendly/neutral relationship. Area membership retains the source hostile exception, with each native target returned once.");
            GUILayout.Label("Original and Blues change native hostile/friendly target predicates. Original recovers only applied Charm/Dominate swaps; Blues uses native broad swap recovery. Both preserve confusion recovery and modern eligibility gates.");
            GUILayout.Label("Rewrite turned targeting affects protection helpers; it does not change ordinary target permissions. Current hostile relationships still take precedence. These options do not write factions or saved statistics.");
        }
        private static MethodInfo Patch(string name) { return typeof(CombatFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        private sealed class NativeContract
        {
            internal readonly string Type, Name, Hash;
            internal NativeContract(string type, string name, string hash) { Type = type; Name = name; Hash = hash; }
        }
        private static readonly Dictionary<int, NativeContract> contracts = new Dictionary<int, NativeContract> {
            {100675747, new NativeContract("AIController", "EngageEnemy", "ED15364607F0E8664F1DF296F713EE37ED6E10D6F7B4C5BF2C56F6327D76D1C7")},
            {100675748, new NativeContract("AIController", "DisengageEnemy", "F01B9A2DD0F94A133DCAAD26FB34FE237F7384C7EAF4B66B05E99197161BBB14")},
            {100675782, new NativeContract("AIController", "GetOriginalTeam", "1CA56E794341EC65BE7E36FC64802A9645E2C2A173867AC3B4767220DF1A3703")},
            {100664588, new NativeContract("CharacterStats", "Update", "14879AB76324E3B904FC117EE4245D393929EB6E0BAF49A330C0B8BEE055C66A")},
            {100663900, new NativeContract("AttackBase", "IsValidTarget", "1612FE9B58671A7B98CA02750BCDF6E56E3D9E3AD850368146E10B20CBF5BC23")},
            {100663753, new NativeContract("AttackAOE", "FindAoeTargets", "D201B16C85056921C8E01052C8AFA170673A91F923354F54ABAC92A683FCD4EC")},
            {100664636, new NativeContract("CharacterStats", "AdjustDamageDealt", "53AF3F22CD7BAED5E3387B22F0C0BD89149E32D2C290F67E4DBD78D0D556F1E8")},
            {100664641, new NativeContract("CharacterStats", "ComputeHitAdjustment", "0A84E9A722E01DD4D66EEE570E0FBCD52BF0E653095AD287BB7990CEF5CE6454")},
            {100678891, new NativeContract("Trap", "CanActivate", "0845ABB1CC562159A66BFA9A4D3221DFFE9BDEF3B7EF20ECD88ECD1BD267D031")},
            {100665248, new NativeContract("SelectionCircle", "UpdateVisibility", "BFEE2B8447D8ADFA96F6EB2E50AB9BBAE58F0E768975248DB243D3958684AB9F")},
            {100666085, new NativeContract("HudEngagementIndicator", "Update", "2D875DED8C6D294CA040D5BB6298D157AE6EDE300BAC97CA00E0C0226DDB3B76")},
            {100664783, new NativeContract("CharacterStats", "get_IsMoving", "795FE55972D8D39E4E1A29053502BE6339D19835B5E319983E9D51F1574DE629")},
            {100672234, new NativeContract("GameUtilities", "FindActiveAIController", "DCB14225147365414DD86EF98348112B30DFCCBB8414E36B2E07DE440BAC597A")},
            {100673646, new NativeContract("Team", "GetRelationship", "7399A95E0104D695438A03E6A45702B10DADF5AEA5D218FBD6E43225F748C9FD")},
            {100675023, new NativeContract("StatusEffect", "GetCachedTeam", "960C78D79114C5A5050265E4F2EDEB8D508408E6EC71DA1D92FAC52806D70948")},
            {100678905, new NativeContract("Trap", "get_IsPlayerOwnedTrap", "06D756C40FD7A56DFA1AF53516988DE2320D492F314D116D5343D7D333B099B8")}
        };
        private static MethodInfo Native(int token)
        {
            var expected = contracts[token];
            var module = typeof(GameState).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (!Compatibility.IsSupportedModule(module) || method == null || method.DeclaringType.FullName != expected.Type || method.Name != expected.Name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported native combat target: " + expected.Type + "." + expected.Name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "")
                    != Compatibility.RuntimeHash(method, expected.Hash))
                    throw new InvalidOperationException("Unsupported native combat body: " + expected.Type + "." + expected.Name);
            return method;
        }
    }
}
