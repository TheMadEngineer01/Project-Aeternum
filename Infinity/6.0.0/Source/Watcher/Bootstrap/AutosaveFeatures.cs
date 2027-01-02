using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;

namespace NewIEMod
{
    public static class AutosaveFeatures
    {
        public const string Owner = "NewIEMod.Utility.TransitionAutosave";
        private static OwnedPatchSet session;
        private static TransitionAutosavePolicy policy;
        private static string pendingScene, expectedSave;
        private static bool recordingSave, captureSucceeded, confirmedBefore, cooldownSkippedBefore;
        private static Guid? pendingSession, cooldownSession;
        private static readonly TransitionAutosaveCooldown cooldown = new TransitionAutosaveCooldown();
        public static bool Active { get { return session != null && session.Active; } }
        public static TransitionAutosavePolicy Policy { get { return policy; } }
        public static DateTime? LastConfirmedTransitionSaveUtc { get { return cooldown.LastConfirmedUtc; } }
        public static int SuppressedTransitionCalls { get; private set; }
        public static int BeforeSaveAttempts { get; private set; }
        public static int ConfirmedBeforeSaves { get; private set; }
        public static int FallbackTransitionSaves { get; private set; }
        public static int AfterSaveAttempts { get; private set; }
        public static int ConfirmedAfterSaves { get; private set; }
        public static int CooldownSuppressedTransitions { get; private set; }
        public static int SuppressedAutosaveCalls { get; private set; }

        internal static MethodInfo SaveTarget
        {
            get { return Target(typeof(GameResources), "SaveGame", 100679112, true, typeof(bool),
                "5DA41AF31D53D7D4E030C87519F6F3DCCC7C6BA43E3A0AD140B9C61D267DD0EF", typeof(string), typeof(string)); }
        }

        public static void Initialize()
        {
            session = new OwnedPatchSet(Owner,
                new PatchBinding(Target(typeof(GameState), "FinalizeLevelLoad", 100672170, false, typeof(void),
                    "15211DD67F4FD3A3C9A269375847EADB14001C8D2F58D59E395E42AB20EA3D94"),
                    prefix: Patch("ResetRestoredSession"), transpiler: Patch("TransitionSaveCall")),
                new PatchBinding(Target(typeof(GameState), "ChangeLevel", 100672164, true, typeof(void),
                    "14F019B51FA1781CC45451B1CAAF4E6F34DBE9BC140EA832BF721C13C7726895", typeof(MapData)), prefix: Patch("BeforeTransition")),
                new PatchBinding(SaveTarget, postfix: Patch("SaveCompleted")),
                new PatchBinding(Target(typeof(GameState), "Autosave", 100672124, true, typeof(void),
                    "28BB5894AFA7635539BC9DE7A266B2AB247901F1DF9BB4AFC12432A2DE49D123"), prefix: Patch("AutosaveAllowed")));
            Target(typeof(SaveGameInfo), "WaitUntilSafeToSaveLoad", 100677153, true, typeof(void),
                "CC9A59EF1B022375E8E4DFDDBDA7901D8CE4ABE4E4E7111F12FDAE8F31E5CE91");
            Target(typeof(SaveGameInfo), "GetAutosaveFileName", 100677175, true, typeof(string),
                "EA592C71D67BCFE23DEBFE86A15EC4ECE77D09689790E56715972E9614E54220");
            ClearState();
        }
        private static MethodInfo Target(Type type, string name, int token, bool isStatic, Type result, string bodyHash, params Type[] parameters)
        {
            var method = type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly, null, parameters, null);
            if (!Compatibility.IsSupportedModule(type.Module) || method == null || method.MetadataToken != Compatibility.RuntimeToken(method.Module, token)
                || method.IsStatic != isStatic || method.ReturnType != result || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported autosave target: " + type.Name + "." + name);
            using (var hash = SHA256.Create())
            {
                string actual = BitConverter.ToString(hash.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "");
                if (actual != Compatibility.RuntimeHash(method, bodyHash)) throw new InvalidOperationException("Unsupported autosave body: " + type.Name + "." + name + "; actual SHA256=" + actual);
            }
            return method;
        }
        private static MethodInfo Patch(string name) { return typeof(AutosaveFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        public static void Apply(TransitionAutosavePolicy requested)
        {
            if (!Enum.IsDefined(typeof(TransitionAutosavePolicy), requested)) throw new ArgumentOutOfRangeException("requested");
            if (requested == policy)
            {
                if (requested == TransitionAutosavePolicy.Original) { session.Disable(); ClearState(); }
                else session.Enable();
                return;
            }
            var previous = policy;
            try
            {
                if (requested == TransitionAutosavePolicy.Original) session.Disable(); else session.Enable();
                policy = requested;
                if (requested == TransitionAutosavePolicy.Original) ClearState(); else ClearPending();
            }
            catch (Exception transition)
            {
                try { if (previous == TransitionAutosavePolicy.Original) session.Disable(); else session.Enable(); policy = previous; }
                catch (Exception rollback) { throw new AggregateException(transition, rollback); }
                throw;
            }
        }
        private static IEnumerable<CodeInstruction> TransitionSaveCall(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var original = typeof(GameState).GetMethod("Autosave", BindingFlags.Static | BindingFlags.Public);
            var calls = code.Where(item => item.opcode == OpCodes.Call && Equals(item.operand, original)).ToArray();
            if (calls.Length != 1) throw new InvalidOperationException("Expected exactly one transition autosave call in the verified level finalizer.");
            // Keep the original call's stack shape, labels, and exception blocks. Decide using current policy at call time.
            calls[0].operand = Patch("AfterTransition");
            return code;
        }
        private static bool IronMode() { return GameState.Option != null && GameState.Option.TrialOfIron; }
        private static void ClearPending()
        {
            pendingScene = expectedSave = null; pendingSession = null;
            recordingSave = captureSucceeded = confirmedBefore = cooldownSkippedBefore = false;
        }
        private static void ClearState() { ClearPending(); cooldown.Reset(); cooldownSession = null; }
        private static void ResetRestoredSession()
        {
            // The verified finalizer still has both flags on entry; it clears NewGame later.
            if (GameState.LoadedGame || GameState.NewGame) ClearState();
        }
        private static void EnsureSession()
        {
            var player = GameState.s_playerCharacter;
            if (!player) return;
            if (cooldownSession.HasValue && cooldownSession.Value != player.SessionID) ClearState();
            cooldownSession = player.SessionID;
        }
        private static bool AutosaveAllowed()
        {
            // Retained BluesKutya blanket behavior affects this entrypoint, including its Iron branch.
            // Explicit TrialOfIronSave calls, manual saves and quicksaves retain their native paths.
            if (WatcherSavePolicy.AllowNative(policy == TransitionAutosavePolicy.LegacyDisableAutosave, WatcherSaves.LegacyAllowed)) return true;
            SuppressedAutosaveCalls++;
            return false;
        }
        private static void BeforeTransition(MapData __0)
        {
            ClearPending();
            if (!TransitionAutosaveRules.SavesBeforeTransition(policy) || __0 == null || IronMode() || !GameState.Instance
                || GameState.Instance.CurrentMap == null || GameState.IsLoading || GameState.InCombat || !GameState.s_playerCharacter) return;
            EnsureSession();
            pendingScene = __0.SceneName;
            pendingSession = GameState.s_playerCharacter.SessionID;
            if (!cooldown.IsDue(TransitionAutosaveRules.MinimumIntervalMinutes(policy), DateTime.UtcNow))
            {
                cooldownSkippedBefore = true;
                return;
            }
            confirmedBefore = TryTransitionAutosave(true);
        }
        private static bool TryTransitionAutosave(bool beforeTransition)
        {
            bool confirmed = false;
            try
            {
                SaveGameInfo.WaitUntilSafeToSaveLoad();
                string scene = GameState.ApplicationLoadedLevelName;
                var mode = GameState.Instance.TacticalMode;
                var player = GameState.s_playerCharacter;
                if (!player) return false;
                var sessionId = player.SessionID;
                var before = SaveGameInfo.CachedSaveGameInfo.ToArray();
                expectedSave = SaveGameInfo.GetAutosaveFileName();
                if (beforeTransition) BeforeSaveAttempts++; else AfterSaveAttempts++;
                captureSucceeded = false;
                recordingSave = true;
                GameState.Autosave();
                recordingSave = false;
                // Capture success alone is not disk completion. Use the native writer barrier and its new completed record.
                SaveGameInfo.WaitUntilSafeToSaveLoad();
                confirmed = captureSucceeded && File.Exists(Path.Combine(GameResources.SaveGamePath, expectedSave)) &&
                    SaveGameInfo.CachedSaveGameInfo.Any(info => !before.Any(prior => ReferenceEquals(prior, info)) &&
                        info.FileName == expectedSave && info.MapName == scene && info.SessionID == sessionId && info.TacticalMode == mode && !info.TrialOfIron);
                cooldown.RecordSaveResult(DateTime.UtcNow, confirmed);
                if (confirmed) { if (beforeTransition) ConfirmedBeforeSaves++; else ConfirmedAfterSaves++; }
            }
            catch (Exception failure)
            {
                ModMain.FeatureError(beforeTransition ? "pre-transition autosave; normal transition save retained" : "post-transition autosave", failure);
            }
            finally { recordingSave = false; captureSucceeded = false; expectedSave = null; }
            return confirmed;
        }
        private static void SaveCompleted(string __0, bool __result)
        {
            if (recordingSave && __0 == expectedSave && __result) captureSucceeded = true;
        }
        internal static bool Scheduled()
        {
            if (IronMode() || GameState.Instance.TrialOfIron || GameState.IsLoading || GameState.InCombat ||
                GameState.IsCutsceneOrConversationRunning() || !GameState.s_playerCharacter || recordingSave) return false;
            SaveGameInfo.WaitUntilSafeToSaveLoad();
            var owner = GameState.s_playerCharacter;
            var old = SaveGameInfo.CachedSaveGameInfo.ToArray();
            if (!owner || IronMode() || GameState.Instance.TrialOfIron || GameState.IsLoading) return false;
            GameState.Autosave();
            SaveGameInfo.WaitUntilSafeToSaveLoad();
            return owner && GameState.s_playerCharacter == owner && SaveGameInfo.CachedSaveGameInfo.Any(
                s => s != null && s.IsAutoSave() && !s.TrialOfIron && s.SessionID == owner.SessionID &&
                !old.Any(prior => ReferenceEquals(prior,s)) && s.FileName == Path.GetFileName(s.FileName) &&
                File.Exists(Path.Combine(GameResources.SaveGamePath,s.FileName)));
        }

        private static void AfterTransition()
        {
            try
            {
                EnsureSession();
                bool matchingDestination = pendingSession.HasValue && GameState.s_playerCharacter
                    && GameState.s_playerCharacter.SessionID == pendingSession.Value && GameState.Instance
                    && GameState.Instance.CurrentMap != null && GameState.Instance.CurrentMap.SceneName == pendingScene;
                bool due = cooldown.IsDue(TransitionAutosaveRules.MinimumIntervalMinutes(policy), DateTime.UtcNow);
                var action = TransitionAutosaveRules.AfterTransition(policy, IronMode(), confirmedBefore && matchingDestination,
                    cooldownSkippedBefore && matchingDestination, due);
                if (action == TransitionAutosaveAction.Native) { GameState.Autosave(); return; }
                if (action == TransitionAutosaveAction.Suppress)
                {
                    SuppressedTransitionCalls++;
                    if (policy == TransitionAutosavePolicy.LegacyDisableAutosave) GameState.Autosave();
                    else if (TransitionAutosaveRules.MinimumIntervalMinutes(policy) > 0 && !confirmedBefore) CooldownSuppressedTransitions++;
                    return;
                }
                if (action == TransitionAutosaveAction.Fallback) FallbackTransitionSaves++;
                TryTransitionAutosave(false);
            }
            finally { ClearPending(); }
        }
    }
}
