using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    // Exploration scaling and separately owned historical Ctrl speed requests use the game's native time decisions.
    public static partial class TimeFeatures
    {
        public const string Owner = "NewIEMod.Utility.ExplorationSpeed";
        public const string HistoricalOwner = "NewIEMod.Utility.HistoricalGameSpeed";
        public const float MinimumMultiplier = .25f, MaximumMultiplier = 5f;
        public const float HistoricalFast = 5f, HistoricalSlow = 0.16f;
        private static OwnedPatchSet session, historicalSession;
        private static FieldInfo nativeDebugFactor, resumeTime;
        private static MethodInfo nativeTimeGetter, nativeTimeSetter;
        private static float multiplier = 1f;
        [ThreadStatic] private static int ownedWriteDepth;
        private sealed class HistoricalChoice
        {
            public TimeController Controller;
            public float OriginalTime, OriginalResume, OwnedTime, OwnedResume;
            public bool OwnsTime, OwnsResume;
            public HistoricalChoice Copy() { return (HistoricalChoice)MemberwiseClone(); }
        }
        private static HistoricalChoice historicalChoice;
        public static bool Active { get { return session != null && session.Active; } }
        public static float Multiplier { get { return multiplier; } }
        public static bool HistoricalActive { get { return historicalSession != null && historicalSession.Active; } }
        public static HistoricalSpeedMode HistoricalMode { get { return HistoricalActive ? HistoricalSpeedMode.ControlExtreme : HistoricalSpeedMode.Native; } }
        public static int OwnedHistoricalCount { get { return historicalChoice == null ? 0 : 1; } }

        public static void Initialize()
        {
            if (Active || HistoricalActive || historicalChoice != null) throw new InvalidOperationException("Time features must be disabled and restored before initialization.");
            var target = Target(typeof(TimeController), "UpdateTimeScale", false, 100676432, typeof(void),
                "8D39DE3515188577925A7D7A477DAB0D1EADA6774D6D6A638B44004DBFF58C00");
            Target(typeof(GameState), "get_IsLoading", true, 100672085, typeof(bool),
                "2466D757B451ED309268EC1D547A36B1A813BDD4666C3E12E9E7230DF5240203");
            Target(typeof(GameState), "get_InCombat", true, 100672137, typeof(bool),
                "F5BBE2CBC9700A45E32DA813A4A8DB26A01258403543ED2E7C313EC364E596E5");
            Target(typeof(Cutscene), "get_CutsceneActive", true, 100678490, typeof(bool),
                "25A608D77804C81FE1681BF4AC6CBE5E438BD6257F50D70143FC8B5276D232E4");
            nativeDebugFactor = typeof(TimeController).GetField("DebugTimeScaleMod", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (nativeDebugFactor == null || nativeDebugFactor.MetadataToken != Compatibility.RuntimeToken(nativeDebugFactor.Module, 67118192)
                || nativeDebugFactor.FieldType != typeof(float) || nativeDebugFactor.IsStatic)
                throw new InvalidOperationException("Unsupported native exploration factor field.");
            multiplier = 1f;
            session = new OwnedPatchSet(Owner, new PatchBinding(target, transpiler:
                typeof(TimeFeatures).GetMethod("ExplorationExit", BindingFlags.NonPublic | BindingFlags.Static)));
            var update = Target(typeof(TimeController), "Update", false, 100676414, typeof(void),
                "57C1092952DFEB4BBD0AF9A851115F2A24FEA5267E92FECCF10D136916F28B33");
            var slow = Target(typeof(TimeController), "ToggleSlow", false, 100676420, typeof(void),
                "45829419704512AEABDCB2E5A944F01C85ED34FAF71254C46CF94B022DE7EE55");
            var fast = Target(typeof(TimeController), "ToggleFast", false, 100676421, typeof(void),
                "5301717F3B86844DC3F6282A9FCAFFD6F8F970F2A39F24DE510A763A8533FF22");
            nativeTimeGetter = Target(typeof(TimeController), "get_TimeScale", false, 100676405, typeof(float),
                "251D5E248E8EBFA8D536E455CC1C4C393E92EEA9DDE4D86202C22866247D871F");
            nativeTimeSetter = Target(typeof(TimeController), "set_TimeScale", false, 100676406, typeof(void),
                "7EEF1F5227DF5392E3C5E284226B2D7546363F943D299963B800F9880F314A6F", typeof(float));
            var combatEnd = Target(typeof(TimeController), "OnCombatEnd", false, 100676413, typeof(void),
                "02ED42818FA5C146BEABC66E0196C0AF07961EB398942CF67A48D0E5D1CE7BEA", typeof(object), typeof(EventArgs));
            Target(typeof(GameInput), "GetControlkey", true, 100676112, typeof(bool),
                "61C2E7EC8DB863A946E40E758F6E7D96AB1A149FDAD0C634A3C23A6756DE99B9");
            resumeTime = typeof(TimeController).GetField("m_resumeTime", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (resumeTime == null || resumeTime.MetadataToken != Compatibility.RuntimeToken(resumeTime.Module, 67118198)
                || resumeTime.IsStatic || resumeTime.FieldType != typeof(float))
                throw new InvalidOperationException("Unsupported native resume-speed field.");
            historicalSession = new OwnedPatchSet(HistoricalOwner,
                new PatchBinding(slow, prefix: Patch("HistoricalSlowRequest")),
                new PatchBinding(fast, prefix: Patch("HistoricalFastRequest")),
                new PatchBinding(update, prefix: Patch("HistoricalCombatGuard")),
                new PatchBinding(nativeTimeSetter, prefix: Patch("NativeTimeChosen")),
                new PatchBinding(combatEnd, prefix: Patch("CombatResumeBefore"), finalizer: Patch("CombatResumeFinished")));
        }

        private static MethodInfo Patch(string name) { return typeof(TimeFeatures).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static); }
        private static float NativeTime(TimeController clock) { return (float)nativeTimeGetter.Invoke(clock, null); }
        private static void ChooseNativeTime(TimeController clock, float value) { nativeTimeSetter.Invoke(clock, new object[] { value }); }
        private static MethodInfo Target(Type type, string name, bool isStatic, int token, Type result, string expectedHash, params Type[] parameters)
        {
            var method = type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly, null, parameters, null);
            if (!Compatibility.IsSupportedModule(type.Module) || method == null || method.IsStatic != isStatic
                || method.MetadataToken != Compatibility.RuntimeToken(type.Module, token)
                || method.ReturnType != result || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported exploration speed contract: " + type.Name + "." + name);
            using (var hash = SHA256.Create())
            {
                var actual = BitConverter.ToString(hash.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "");
                if (actual != Compatibility.RuntimeHash(method, expectedHash)) throw new InvalidOperationException("Unsupported exploration speed body: " + type.Name + "." + name + "; actual SHA256=" + actual);
            }
            return method;
        }
        private static bool Finite(float value) { return !Single.IsNaN(value) && !Single.IsInfinity(value); }
        public static bool IsValidMultiplier(float value) { return Finite(value) && value >= MinimumMultiplier && value <= MaximumMultiplier; }

        public static float CalculateExplorationFactor(float nativeFactor, float requestedMultiplier, bool loading, bool combat, bool cutscene)
        {
            if (!IsValidMultiplier(requestedMultiplier)) throw new ArgumentOutOfRangeException("requestedMultiplier", "Exploration speed must be between 0.25 and 5.");
            if (loading || combat || cutscene || !Finite(nativeFactor)) return nativeFactor;
            float result = nativeFactor * requestedMultiplier;
            return Finite(result) ? result : nativeFactor;
        }

        public static void Apply(float explorationMultiplier = 1f)
        { Apply(explorationMultiplier, HistoricalSpeedMode.Native); }

        public static void Apply(float explorationMultiplier, HistoricalSpeedMode speedMode)
        { Apply(explorationMultiplier, speedMode, default(WatcherTuning.SpeedOptions)); }

        internal static void Apply(float explorationMultiplier, HistoricalSpeedMode speedMode, WatcherTuning.SpeedOptions rates)
        {
            if (session == null || historicalSession == null) throw new InvalidOperationException("Time features have not been initialized.");
            if (!IsValidMultiplier(explorationMultiplier)) throw new ArgumentOutOfRangeException("explorationMultiplier", "Exploration speed must be between 0.25 and 5.");
            if (!Enum.IsDefined(typeof(HistoricalSpeedMode), speedMode)) throw new ArgumentOutOfRangeException("speedMode");
            bool wasActive = Active, wasHistorical = HistoricalActive;
            float previous = multiplier;
            var previousRates = Speeds;
            var previousChoice = historicalChoice == null ? null : historicalChoice.Copy();
            var clock = previousChoice == null ? null : previousChoice.Controller;
            float previousTime = clock ? NativeTime(clock) : 0f;
            float previousResume = clock ? (float)resumeTime.GetValue(clock) : 0f;
            try
            {
                multiplier = explorationMultiplier;
                Speeds = rates;
                if (explorationMultiplier == 1f && !rates.Any) session.Disable(); else session.Enable();
                if (speedMode == HistoricalSpeedMode.ControlExtreme) historicalSession.Enable();
                else { RestoreHistoricalChoice(); historicalSession.Disable(); }
                RefreshNativeDecision();
            }
            catch (Exception transition)
            {
                try
                {
                    multiplier = previous;
                    Speeds = previousRates;
                    if (wasActive) session.Enable(); else session.Disable();
                    if (wasHistorical) historicalSession.Enable(); else historicalSession.Disable();
                    historicalChoice = previousChoice;
                    if (clock)
                    {
                        ownedWriteDepth++;
                        try { ChooseNativeTime(clock, previousTime); resumeTime.SetValue(clock, previousResume); }
                        finally { ownedWriteDepth--; }
                    }
                    RefreshNativeDecision();
                }
                catch (Exception rollback) { throw new AggregateException("Time feature transition and rollback failed.", transition, rollback); }
                throw;
            }
        }
        private static void RefreshNativeDecision()
        {
            // Loading owns its timing; after it finishes the ordinary native Update recomputes this decision.
            var current = TimeController.Instance;
            if (current && !GameState.IsLoading) current.UpdateTimeScale();
        }
        public static float CalculateHistoricalToggle(float current, float normal, bool fast, bool combat)
        {
            if (!Finite(current) || !Finite(normal) || normal <= 0f) throw new ArgumentOutOfRangeException("current", "Native speed values must be finite and normal speed positive.");
            float extreme = fast ? HistoricalFast : HistoricalSlow;
            if (current == extreme) return normal;
            return fast && combat ? current : extreme;
        }
        public static bool ToggleHistorical(bool fast)
        {
            var clock = TimeController.Instance;
            if (!HistoricalActive || !clock || !GameState.Instance || GameState.Instance.CurrentMap == null || !InGameHUD.Instance
                || GameState.IsLoading || Cutscene.CutsceneActive || GameState.IsCutsceneOrConversationRunning()
                || GameState.CurrentSceneIsTransitionScene()) return false;
            float current = NativeTime(clock);
            float choice = CalculateHistoricalToggle(current, clock.NormalTime, fast, GameState.InCombat);
            if (choice == current) return false;
            bool normal = choice == clock.NormalTime;
            WriteHistoricalChoice(clock, choice);
            if (normal)
            {
                historicalChoice.OwnsTime = false; // The user has explicitly requested native normal speed.
                if (!GameState.InCombat) historicalChoice.OwnsResume = false;
                RetireEmptyChoice();
                RefreshNativeDecision();
            }
            return true;
        }
        private static bool HistoricalFastRequest()
        {
            if (!GameInput.GetControlkey()) return true;
            try { ToggleHistorical(true); }
            catch (Exception failure) { ModMain.FeatureError("historical fast speed", failure); }
            return false;
        }
        private static bool HistoricalSlowRequest()
        {
            if (!GameInput.GetControlkey()) return true;
            try { ToggleHistorical(false); }
            catch (Exception failure) { ModMain.FeatureError("historical slow speed", failure); }
            return false;
        }
        private static bool IsOwnedExtreme(TimeController clock)
        {
            return clock && historicalChoice != null && historicalChoice.Controller == clock && historicalChoice.OwnsTime
                && NativeTime(clock) == historicalChoice.OwnedTime
                && (historicalChoice.OwnedTime == HistoricalFast || historicalChoice.OwnedTime == HistoricalSlow);
        }
        private static void WriteHistoricalChoice(TimeController clock, float value)
        {
            var prior = historicalChoice;
            float current = NativeTime(clock), currentResume = (float)resumeTime.GetValue(clock);
            bool same = prior != null && prior.Controller == clock;
            var next = new HistoricalChoice {
                Controller = clock,
                OriginalTime = same && prior.OwnsTime && current == prior.OwnedTime ? prior.OriginalTime : current,
                OriginalResume = same && prior.OwnsResume && currentResume == prior.OwnedResume ? prior.OriginalResume : currentResume,
                OwnedTime = value, OwnedResume = GameState.InCombat ? currentResume : value,
                OwnsTime = true, OwnsResume = !GameState.InCombat || (same && prior.OwnsResume && currentResume == prior.OwnedResume)
            };
            historicalChoice = next;
            ownedWriteDepth++;
            try { ChooseNativeTime(clock, value); }
            catch (Exception transition)
            {
                historicalChoice = prior;
                try { ChooseNativeTime(clock, current); resumeTime.SetValue(clock, currentResume); }
                catch (Exception rollback) { throw new AggregateException("Historical speed request and rollback failed.", transition, rollback); }
                throw;
            }
            finally { ownedWriteDepth--; }
        }
        private static void NativeTimeChosen(TimeController __instance)
        {
            if (ownedWriteDepth != 0 || historicalChoice == null || historicalChoice.Controller != __instance) return;
            // A later native request supersedes our current speed even if it requests the same numerical value.
            historicalChoice.OwnsTime = false;
            if (!GameState.InCombat) historicalChoice.OwnsResume = false;
            RetireEmptyChoice();
        }
        private static void RetireEmptyChoice()
        {
            if (historicalChoice != null && (!historicalChoice.Controller || (!historicalChoice.OwnsTime && !historicalChoice.OwnsResume)))
                historicalChoice = null;
        }
        private static void HistoricalCombatGuard(TimeController __instance)
        {
            try
            {
                RetireEmptyChoice();
                if (GameState.InCombat && IsOwnedExtreme(__instance) && NativeTime(__instance) > __instance.NormalTime)
                    WriteHistoricalChoice(__instance, __instance.NormalTime);
            }
            catch (Exception failure) { ModMain.FeatureError("historical speed combat guard", failure); }
        }
        private static void CombatResumeBefore(TimeController __instance, out bool __state)
        {
            __state = historicalChoice != null && historicalChoice.Controller == __instance && historicalChoice.OwnsResume
                && (float)resumeTime.GetValue(__instance) == historicalChoice.OwnedResume;
            if (__state)
            {
                historicalChoice.OwnedTime = historicalChoice.OwnedResume;
                historicalChoice.OwnsTime = true;
                ownedWriteDepth++;
            }
        }
        private static void CombatResumeFinished(TimeController __instance, bool __state)
        {
            if (!__state) return;
            ownedWriteDepth--;
            if (historicalChoice == null || historicalChoice.Controller != __instance) return;
            historicalChoice.OwnedTime = NativeTime(__instance);
            historicalChoice.OwnsTime = true;
            historicalChoice.OwnsResume = (float)resumeTime.GetValue(__instance) == historicalChoice.OwnedResume;
        }
        private static void RestoreHistoricalChoice()
        {
            var owned = historicalChoice;
            if (owned == null) return;
            if (!owned.Controller) { historicalChoice = null; return; }
            bool restoreTime = owned.OwnsTime && NativeTime(owned.Controller) == owned.OwnedTime;
            bool restoreResume = owned.OwnsResume && (float)resumeTime.GetValue(owned.Controller) == owned.OwnedResume;
            ownedWriteDepth++;
            try
            {
                if (restoreTime) ChooseNativeTime(owned.Controller, owned.OriginalTime);
                if (restoreResume) resumeTime.SetValue(owned.Controller, owned.OriginalResume);
                historicalChoice = null;
            }
            finally { ownedWriteDepth--; }
        }
        private static IEnumerable<CodeInstruction> ExplorationExit(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setter = typeof(Time).GetProperty("timeScale", BindingFlags.Public | BindingFlags.Static).GetSetMethod();
            var reads = code.Select((instruction, index) => new { instruction, index })
                .Where(item => item.instruction.opcode == OpCodes.Ldfld && Equals(item.instruction.operand, nativeDebugFactor)).ToArray();
            if (reads.Length != 1) throw new InvalidOperationException("The exact native exploration factor read differs from its contract.");
            int at = reads[0].index;
            if (at + 4 != code.Count || code[at + 1].opcode != OpCodes.Mul || code[at + 1].labels.Count != 0
                || code[at + 1].blocks.Count != 0 || code[at + 2].opcode != OpCodes.Call || !Equals(code[at + 2].operand, setter)
                || code[at + 3].opcode != OpCodes.Ret)
                throw new InvalidOperationException("The native exploration exit differs from its verified multiply/set/return sequence.");
            // Two native getter sites. The tactical branch calls GameMode.CombatSpeed
            // directly and bypasses both calls. Native override, pause and cutscene
            // exits return earlier. Preserve the game's debug factor and all setters.
            var sites = code.Select((op,i) => new { op, i })
                .Where(v => v.op.opcode == OpCodes.Call && Equals(v.op.operand,nativeTimeGetter)).Select(v => v.i).ToArray();
            if (sites.Length != 2 || sites[1]+2 != at || code[at-1].opcode != OpCodes.Ldarg_0 ||
                (code[sites[0]+1].opcode != OpCodes.Br_S && code[sites[0]+1].opcode != OpCodes.Br))
                throw new InvalidOperationException("The native real-time and exploration branches changed.");
            code.Insert(sites[1]+1,new CodeInstruction(OpCodes.Call,Patch("TravelRate")));
            code.Insert(sites[0]+1,new CodeInstruction(OpCodes.Call,Patch("CombatRate")));
            return code;
        }
    }
}
