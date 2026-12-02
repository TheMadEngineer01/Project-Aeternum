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
    public static class ScoutingFeatures
    {
        public const string Owner = "NewIEMod.Utility.ScoutingDetection";
        public const int PatchCount = 2;
        private static readonly Guid GameMvid = new Guid("a01ba40c-d517-4473-909a-3840be61dbce");
        private static OwnedPatchSet detection;
        private static ScoutingSettings current = new ScoutingSettings();
        private static bool configured;
        private static MethodInfo nativeDetection, nativeControllable, nativeHostile, nativeInvisible, nativeDead, nativeUnconscious, nativePet;
        public static ScoutingSettings Current { get { return current.Clone(); } }
        public static bool DetectionActive { get { return detection != null && detection.Active; } }
        public static bool AwarenessActive { get { return configured && current.EnemyAwareness != ScoutingEnemyAwareness.Basic; } }
        public static bool IsApplied { get { return DetectionActive || (AwarenessActive && MovementFeatures.ScoutingActive); } }

        public static void Initialize()
        {
            if (DetectionActive || configured) throw new InvalidOperationException("Disable scouting before initialization.");
            nativeDetection = Native(100664617);
            nativeControllable = Native(100663563); nativeHostile = Native(100665695);
            nativeInvisible = Native(100675677); nativeDead = Native(100675678);
            nativeUnconscious = Native(100675679); nativePet = Native(100675797);
            // These are the native predicate whose semantics are reproduced without its autopause/state writes.
            Native(100663675); Native(100672234); Native(100672200); Native(100676514);
            detection = new OwnedPatchSet(Owner,
                new PatchBinding(nativeDetection, postfix: Patch("DetectionCalculated")),
                new PatchBinding(Native(100664616), transpiler: Patch("DetectionConsumer")));
        }
        public static void Configure(ScoutingSettings settings)
        {
            if (detection == null) throw new InvalidOperationException("Scouting features have not been initialized.");
            if (settings == null) throw new ArgumentNullException("settings");
            settings.Validate(); var next = settings.Clone(); var before = current; bool wasConfigured = configured, wasDetection = DetectionActive;
            try
            {
                if (next.DisableNonStealthDetectionPenalty) detection.Enable(); else detection.Disable();
                current = next; configured = true;
                MovementFeatures.RefreshScoutingPolicy();
            }
            catch (Exception transition)
            {
                current = before; configured = wasConfigured;
                try
                {
                    // Failed wrapper reconstruction may leave either zero owners or a partial target set.
                    // Retire any surviving own fragments before rebuilding the prior complete contract.
                    detection.Disable();
                    if (wasDetection) detection.Enable();
                    MovementFeatures.RefreshScoutingPolicy();
                }
                catch (Exception rollback) { throw new AggregateException("Scouting change and rollback failed.", transition, rollback); }
                throw;
            }
        }
        public static void Disable()
        {
            if (detection != null) detection.Disable();
            configured = false; current = new ScoutingSettings();
            MovementFeatures.RefreshScoutingPolicy();
        }
        public static void Tick()
        {
            if (AwarenessActive && MovementFeatures.ScoutingActive) MovementFeatures.RefreshScoutingPolicy();
        }
        public static bool AllowFastScouting(Mover mover)
        {
            if (!AwarenessActive) return true;
            try
            {
                if (!mover || GameState.InCombat || GameState.IsLoading) return false;
                var observer = mover.GetComponent<PartyMemberAI>();
                if (!ObserverEligible(observer)) return false;
                if (current.EnemyAwareness == ScoutingEnemyAwareness.IndividualLineOfSight) return !SeesThreat(observer);
                var party = PartyMemberAI.PartyMembers;
                if (party == null) return false;
                foreach (var member in party)
                    if (ObserverEligible(member) && SeesThreat(member)) return false;
                return true;
            }
            catch (Exception error)
            {
                // Missing or malformed world visibility is conservative: retain native scouting speed.
                ModMain.FeatureError("enemy-aware scouting", error); return false;
            }
        }
        private static bool ObserverEligible(PartyMemberAI member)
        {
            if (!member || !member.enabled || !ReadBool(nativeControllable, member)) return false;
            var faction = member.GetComponent<Faction>();
            return faction && faction.isPartyMember;
        }
        private static bool SeesThreat(PartyMemberAI observer)
        {
            var observerFaction = observer.GetComponent<Faction>();
            var candidates = Faction.ActiveFactionComponents;
            var fog = FogOfWar.Instance;
            if (!observerFaction || candidates == null || !fog) throw new InvalidOperationException("Native faction or fog visibility is unavailable.");
            Vector3 origin = observer.transform.position;
            foreach (var target in candidates)
            {
                if (!target || !target.enabled || target == observerFaction || !ReadBool(nativeHostile, target, observerFaction)) continue;
                var enemy = GameUtilities.FindActiveAIController(target.gameObject);
                if (!enemy) continue;
                float distance = GameUtilities.V3SqrDistance2D(origin, target.transform.position);
                if (!ScoutingPolicy.ThreatCandidate(true, true, ReadBool(nativePet, enemy), ReadBool(nativeInvisible, enemy),
                    ReadBool(nativeDead, enemy), ReadBool(nativeUnconscious, enemy), distance)) continue;
                float visibility = fog.FogValue(target.transform.position);
                if (!(visibility < ScoutingPolicy.VisibleFogThreshold)) continue;
                if (GameUtilities.LineofSight(origin, enemy.gameObject, 1f)) return true;
            }
            return false;
        }
        private static bool ReadBool(MethodInfo method, object receiver, params object[] args)
        { return (bool)InvokeNative(method, receiver, args); }
        private static object InvokeNative(MethodInfo method, object receiver, object[] args)
        {
            try { return method.Invoke(receiver, args); }
            catch (TargetInvocationException error)
            { if (error.InnerException != null) ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        private static void DetectionCalculated(CharacterStats __instance, ref float __result)
        {
            try
            {
                if (!DetectionActive || !current.DisableNonStealthDetectionPenalty || !__instance) return;
                __result = ScoutingPolicy.DetectionRange(true, Stealth.IsInStealthMode(__instance.gameObject), __result);
            }
            catch (Exception error) { ModMain.FeatureError("non-stealth detection penalty", error); }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static float ReadDetectionRange(CharacterStats stats, Detectable target)
        {
            if (ReferenceEquals(stats, null)) throw new NullReferenceException();
            // Reflection reaches the real native/foreign wrapper after warm Mono callers have inlined the small getter.
            return (float)InvokeNative(nativeDetection, stats, new object[] { target });
        }
        private static IEnumerable<CodeInstruction> DetectionConsumer(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList(); int count = 0;
            foreach (var item in code)
                if ((item.opcode == OpCodes.Call || item.opcode == OpCodes.Callvirt) && Equals(item.operand, nativeDetection))
                { item.opcode = OpCodes.Call; item.operand = Patch("ReadDetectionRange"); count++; }
            if (count != 1) throw new InvalidOperationException("Native detectable range consumer differs.");
            return code;
        }
        private static MethodInfo Patch(string name)
        { return typeof(ScoutingFeatures).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static); }
        private sealed class Contract
        {
            internal string Type, Name, Hash;
            internal Contract(string type, string name, string hash) { Type = type; Name = name; Hash = hash; }
        }
        private static readonly Dictionary<int, Contract> contracts = new Dictionary<int, Contract> {
            {100664617, new Contract("CharacterStats", "DetectionRange", "FBC2802E96EC62A6590F50C46172B747FF9E1ECEDF0DE4ED0404B59565D355C9")},
            {100664616, new Contract("CharacterStats", "DetectUpdate", "D634B9EAA03E4528149D9A0EB09DB9FD306BAAABC7DC708E574F9981E7F20D1B")},
            {100663675, new Contract("PartyMemberAI", "UpdateEnemySpotted", "E147D2D599F36557144B36CC0B4E1B5AF1483F9E718FC672DE826FA1EB9BE376")},
            {100663563, new Contract("PartyMemberAI", "get_IsControllable", "9723371F297C48CEC29218531114F8299326DC892AD4990D3EE8CCB024F90384")},
            {100665695, new Contract("Faction", "IsHostile", "6B3797E394DFB91BA60D57989A41CD5A913CE1F5F3579C53B84AD1D464DECA38")},
            {100672234, new Contract("GameUtilities", "FindActiveAIController", "DCB14225147365414DD86EF98348112B30DFCCBB8414E36B2E07DE440BAC597A")},
            {100672200, new Contract("GameUtilities", "LineofSight", "B38164B3F8BEAA469EFB6515955B62CA2495E93F5E8B798D29FCB63130801808")},
            {100676514, new Contract("FogOfWar", "FogValue", "FE333C27C55DEFEEDFA509D9833B223EEF134B98982D4F290DDB8F65D8BF542A")},
            {100675677, new Contract("AIController", "get_IsInvisible", "251EED7E717CA5E2906D61D850EC89388C51062D9744BA70DBD46651A5FEB705")},
            {100675678, new Contract("AIController", "get_IsDead", "B252DC05321FF89B9976F96F959526F80D6B27649181C1EF33106F31352BA86A")},
            {100675679, new Contract("AIController", "get_IsUnconscious", "402A400641CA77E24E3EFD23227E1F8F492C2E601D1E73B3B8534AE45647C617")},
            {100675797, new Contract("AIController", "get_IsPet", "84A0936FF1FBA6D2811D094757231685673447AED2170738872305076026A316")}
        };
        private static MethodInfo Native(int token)
        {
            var module = typeof(CharacterStats).Module; Contract contract;
            var method = module.ResolveMethod(token) as MethodInfo;
            if (module.ModuleVersionId != GameMvid || !contracts.TryGetValue(token, out contract) || method == null
                || method.DeclaringType.FullName != contract.Type || method.Name != contract.Name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported scouting native contract: " + token);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "") != contract.Hash)
                    throw new InvalidOperationException("Native scouting body differs: " + method.DeclaringType.FullName + "." + method.Name);
            return method;
        }
        public static void DrawUI(Action<ScoutingSettings> configure)
        {
            if (configure == null || ModMain.Preferences == null) return;
            var draft = ModMain.Preferences.Scouting.Clone();
            ModMain.DrawChoice("Fast scouting enemy awareness", (int)draft.EnemyAwareness,
                new[] { "Basic / unconditional", "Party line of sight", "Individual line of sight" }, choice => {
                    var next = ModMain.Preferences.Scouting.Clone(); next.EnemyAwareness = (ScoutingEnemyAwareness)choice; configure(next);
                }, 2303);
            bool penalty = OptionsGui.Toggle(draft.DisableNonStealthDetectionPenalty, "Remove non-stealth detection penalty");
            if (penalty != draft.DisableNonStealthDetectionPenalty)
            { var next = ModMain.Preferences.Scouting.Clone(); next.DisableNonStealthDetectionPenalty = penalty; configure(next); }
            GUILayout.Label("Enemy awareness applies while Fast scouting is enabled. Party mode slows every scout when any controllable party member sees a hostile threat; individual mode slows only that scout. Fresh native faction, fog, 19 m distance and wall/door line-of-sight checks do not depend on enemy-spotted autopause.");
            GUILayout.Label("Basic keeps the existing unconditional fast-scout behavior. Detection removal adds back the native four-point non-stealth penalty without changing target difficulty, stealth detection or other native guards. Revealed objects remain gameplay history after disabling.");
        }
    }
}
