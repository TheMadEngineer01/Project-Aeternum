using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static class MovementFeatures
    {
        public const string Owner = "NewIEMod.Utility.Movement";
        private static OwnedPatchSet session;
        private static FieldInfo desiredSpeed;
        private static FieldInfo pathMover, pathMovementType;
        private static MethodInfo scoutingCustomSpeed, scoutingWalkSpeed;
        private static readonly Dictionary<int, int[]> nativeCallsites = new Dictionary<int, int[]>();
        private static long decisionRevision;
        private static int internalSpeedDecisions;
        private static bool walking, scouting, restoring;
        private sealed class Override { public bool WasRun, FromPartyDecision, SlowScouting; public float OwnedSpeed; }
        private static readonly Dictionary<Mover, Override> overrides = new Dictionary<Mover, Override>();
        public static bool WalkingActive { get { return session != null && session.Active && walking; } }
        public static bool ScoutingActive { get { return session != null && session.Active && scouting; } }

        public static void Initialize()
        {
            if ((session != null && session.Active) || overrides.Count != 0) throw new InvalidOperationException("Movement must be disabled and restored before initialization.");
            nativeCallsites.Clear();
            decisionRevision = 0;
            internalSpeedDecisions = 0;
            scoutingCustomSpeed = Target("UseCustomSpeed", 100676284, typeof(float));
            scoutingWalkSpeed = Target("UseWalkSpeed", 100676287);
            desiredSpeed = typeof(Mover).GetField("m_desiredSpeed", BindingFlags.Instance | BindingFlags.NonPublic);
            if (desiredSpeed == null || desiredSpeed.FieldType != typeof(float)) throw new InvalidOperationException("Unsupported movement speed field.");
            pathMover = typeof(PathingController).GetField("m_mover", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            pathMovementType = typeof(PathingController).GetField("m_currentMovementType", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (!Compatibility.IsSupportedModule(typeof(Mover).Module) || pathMover == null || pathMover.FieldType != typeof(Mover)
                || pathMovementType == null || pathMovementType.FieldType != typeof(AnimationController.MovementType))
                throw new InvalidOperationException("Unsupported native path movement contract.");
            session = new OwnedPatchSet(Owner,
                new PatchBinding(Target("UseRunSpeed", 100676281), prefix: Patch("DecisionStarting"), postfix: Patch("RunChosen")),
                new PatchBinding(Target("UseWalkSpeed", 100676287), prefix: Patch("DecisionStarting"), postfix: Patch("WalkChosen")),
                new PatchBinding(Target("UseCustomSpeed", 100676284, typeof(float)), prefix: Patch("DecisionStarting")),
                new PatchBinding(Target("SetRunSpeed", 100676283, typeof(float)), prefix: Patch("RunSpeedChanging")),
                NativeSite(100676388, "PathingController", "Init", 1, 1),
                NativeSite(100676389, "PathingController", "UpdateStealth", 1, 1),
                NativeSite(100676397, "PathingController", "Stop", 1, 0),
                NativeSite(100663594, "PartyMemberAI", "Update", 0, 0, 1),
                NativeSite(100665298, "Stealth", "ActivateStealth", 0, 1),
                NativeSite(100665299, "Stealth", "DeactivateStealth", 1, 0),
                NativeSite(100683893, "AI.Plan.Follow", "Update", 1, 1),
                NativeSite(100684094, "AI.Achievement.PathToPosition", "SetDestination", 1, 1),
                NativeSite(100684098, "AI.Achievement.PathToPosition", "set_MovementType", 1, 1),
                NativeSite(100684111, "AI.Achievement.Patrol", "Update", 1, 1),
                NativeSite(100675639, "AIController", "BeginTurn", 0, 1),
                NativeSite(100684271, "PuppetModeController+<MoveDirectlyToPoint>d__9", "MoveNext", 1, 1),
                NativeSite(100664456, "CharacterStats", "Restored", 0, 0, 0, 1),
                NativeSite(100674893, "StatusEffect", "ApplyEffectHelper", 0, 0, 0, 1),
                NativeSite(100674896, "StatusEffect", "ClearEffect", 0, 0, 0, 1),
                NativeSite(100683740, "AI.Player.Move", "Update", 0, 0, 0, 0, 1),
                NativeSite(100684092, "AI.Achievement.PathToPosition", "Update", 0, 0, 0, 0, 1));
        }
        private static MethodInfo Target(string name, int token, params Type[] parameters)
        {
            var method = typeof(Mover).GetMethod(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, parameters, null);
            if (!Compatibility.IsSupportedModule(typeof(Mover).Module) || method == null
                || method.MetadataToken != Compatibility.RuntimeToken(method.Module, token)
                || method.ReturnType != typeof(void) || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported movement method: " + name);
            return method;
        }
        private static PatchBinding NativeSite(int token, string type, string name, int run, int walk, int custom = 0, int setRun = 0, int pathStealth = 0)
        {
            var module = typeof(Mover).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (method == null || !Compatibility.IsSupportedModule(method.Module) || method.IsStatic || method.DeclaringType.FullName != type
                || method.Name != name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported native movement decision: " + type + "." + name);
            nativeCallsites.Add(token, new[] { run, walk, custom, setRun, pathStealth });
            return new PatchBinding(method, transpiler: Patch("ObserveNativeCalls"));
        }
        private static IEnumerable<CodeInstruction> ObserveNativeCalls(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            int[] expected;
            var module = __originalMethod.Module;
            if (!Compatibility.IsSupportedModule(module)
                || !nativeCallsites.TryGetValue(Compatibility.BaselineToken(module, __originalMethod.MetadataToken), out expected))
                throw new InvalidOperationException("Unknown native movement callsite.");
            var native = new[] { Target("UseRunSpeed", 100676281), Target("UseWalkSpeed", 100676287), Target("UseCustomSpeed", 100676284, typeof(float)),
                Target("SetRunSpeed", 100676283, typeof(float)), typeof(PathingController).GetMethod("UpdateStealth", BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly) };
            var adapters = new[] { Patch("NativeRunChosen"), Patch("NativeWalkChosen"), Patch("NativePartySpeedChosen"), Patch("NativeRunSpeedChanged"), Patch("NativePathStealth") };
            var code = instructions.ToList();
            for (int index = 0; index < native.Length; index++)
            {
                var calls = code.Where(item => (item.opcode == OpCodes.Call || item.opcode == OpCodes.Callvirt) && Equals(item.operand, native[index])).ToArray();
                if (native[index] == null || adapters[index] == null || calls.Length != expected[index])
                    throw new InvalidOperationException("Native movement call count differs at " + __originalMethod.DeclaringType.FullName + "." + __originalMethod.Name);
                // Static adapters take the original receiver and arguments. Preserve labels, exception blocks and all other native IL.
                foreach (var call in calls) { call.opcode = OpCodes.Call; call.operand = adapters[index]; }
            }
            return code;
        }
        private static MethodInfo Patch(string name) { return typeof(MovementFeatures).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static); }
        // Prepare once during explicit mod enable, so even the first key press
        // only asserts ownership. Never remove another plugin's colliding owner.
        internal static void Prepare()
        {
            if (session.Active) return;
            try { session.Enable(); }
            catch (Exception failure)
            {
                // A cleanly rejected optional install must not break unrelated features.
                // The first explicit request retries the normal checked transaction.
                if (session.Active || walking || scouting) throw;
                ModMain.FeatureError("movement preparation", failure);
            }
        }

        private static WatcherTuning.MotionOptions Motion { get { return ModMain.Preferences.Tuning.Motion; } }
        private static bool Running { get { return ModMain.Active && !walking && Motion.Run != 1f; } }
        internal static void RefreshTuning()
        {
            if (!session.Active) return;
            RestoreAll();
            if (walking || scouting || Running) RefreshParty();
        }
        public static void Apply(bool walk, bool fastScout)
        {
            if (session.Active || walk || fastScout) session.Enable();
            if (walking == walk && scouting == fastScout) return;
            bool oldWalk = walking, oldScout = scouting;
            try
            {
                RestoreAll();
                walking = walk; scouting = fastScout;
                if (walk || fastScout) RefreshParty();
            }
            catch (Exception transition)
            {
                walking = oldWalk; scouting = oldScout;
                try { RestoreAll(); if (oldWalk || oldScout) RefreshParty(); }
                catch (Exception rollback) { throw new AggregateException(transition, rollback); }
                throw;
            }
        }

        internal static void Shutdown()
        {
            walking = scouting = false;
            try { RestoreAll(); }
            finally { if (session != null && session.Active) session.Disable(); }
        }

        private static bool Eligible(Mover mover)
        {
            if (!mover || GameState.InCombat) return false;
            var faction = mover.GetComponent<Faction>();
            return faction && faction.isPartyMember;
        }
        private static void DecisionStarting(Mover __instance)
        {
            if (!walking && !scouting && !Running) return;
            // A later native choice supersedes ours even when it happens to choose the same numeric speed.
            if (restoring && __instance) { internalSpeedDecisions++; return; }
            if (!restoring && __instance) { decisionRevision++; overrides.Remove(__instance); }
        }
        private static void RunSpeedChanging(Mover __instance)
        {
            if (!walking && !scouting && !Running) return;
            // SetRunSpeed changes desired speed only when it currently equals the old native running speed.
            if (!restoring && __instance && ReadSpeed(__instance) == __instance.GetRunSpeed()) { decisionRevision++; overrides.Remove(__instance); }
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NativeRunChosen(Mover mover)
        {
            if (!walking && !scouting && !Running) { mover.UseRunSpeed(); return; }
            DecisionStarting(mover);
            long before = decisionRevision;
            mover.UseRunSpeed();
            // An observed setter already executes our postfix. An inlined setter needs this enclosing decision observer.
            if (decisionRevision == before) RunChosen(mover);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NativeWalkChosen(Mover mover)
        {
            if (!walking && !scouting && !Running) { mover.UseWalkSpeed(); return; }
            DecisionStarting(mover);
            long before = decisionRevision;
            mover.UseWalkSpeed();
            if (decisionRevision == before) WalkChosen(mover);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NativePartySpeedChosen(Mover mover, float requested)
        {
            if (!walking && !scouting && !Running) { mover.UseCustomSpeed(requested); return; }
            DecisionStarting(mover);
            long before = decisionRevision;
            mover.UseCustomSpeed(requested);
            // Direct controller movement also uses 2 for nearby followers. Only interpret the
            // desktop or virtual cursor decision as normal exploration (4) or scouting (2).
            // A nested later native choice supersedes this request.
            if (restoring || decisionRevision - before > 1 || !mover ||
                (GameInput.UsingGamepad && !GameInput.UsingVirtualCursor)) return;
            bool stealth = Stealth.IsInStealthMode(mover.gameObject);
            if (!stealth && requested == 4f) ApplyRunChoice(mover, true);
            else if (stealth && requested == 2f) ApplyWalkChoice(mover, true);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NativeRunSpeedChanged(Mover mover, float speed)
        {
            if (!walking && !scouting && !Running) { mover.SetRunSpeed(speed); return; }
            RunSpeedChanging(mover);
            mover.SetRunSpeed(speed);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NativePathStealth(PathingController controller)
        {
            if (!walking && !scouting && !Running) { controller.UpdateStealth(); return; }
            var mover = (Mover)pathMover.GetValue(controller);
            var beforeMode = (AnimationController.MovementType)pathMovementType.GetValue(controller);
            long before = decisionRevision;
            controller.UpdateStealth();
            if (restoring || !mover || decisionRevision != before) return;
            var afterMode = (AnimationController.MovementType)pathMovementType.GetValue(controller);
            if (afterMode == beforeMode) return; // No native speed decision occurred.
            // Observe only the exact native branch transition if this enclosing method was itself inlined.
            DecisionStarting(mover);
            if ((int)afterMode == 2) WalkChosen(mover);
            else if ((int)afterMode == 3) RunChosen(mover);
        }
        private static void RunChosen(Mover __instance)
        {
            ApplyRunChoice(__instance, false);
        }
        private static void ApplyRunChoice(Mover mover, bool fromPartyDecision)
        {
            if (restoring || (!WalkingActive && !Running) || !Eligible(mover) || Stealth.IsInStealthMode(mover.gameObject)) return;
            try
            {
                float native = fromPartyDecision ? 4f : mover.GetRunSpeed();
                if (Mathf.Abs(ReadSpeed(mover)-native)>.00001f) return;
                float expected = WalkingActive ? mover.GetWalkSpeed()*Motion.Walk : native*Motion.Run;
                if (!SetScoutingSpeed(mover,expected,WalkingActive && Motion.Walk==1)) { overrides.Remove(mover); return; }
                overrides[mover] = new Override { WasRun = true, FromPartyDecision = fromPartyDecision, OwnedSpeed = ReadSpeed(mover) };
            }
            catch (Exception error) { ModMain.FeatureError("walking", error); }
        }
        private static void WalkChosen(Mover __instance)
        {
            ApplyWalkChoice(__instance, false);
        }
        private static void ApplyWalkChoice(Mover mover, bool fromPartyDecision)
        {
            if (restoring || !ScoutingActive || !Eligible(mover) || !Stealth.IsInStealthMode(mover.gameObject)) return;
            try
            {
                float nativeSlow = fromPartyDecision ? 2f : mover.GetWalkSpeed();
                // A foreign postfix may already have superseded the native walk request.
                if (!(Mathf.Abs(ReadSpeed(mover) - nativeSlow) < .00001f)) return;
                bool fast = ScoutingFeatures.AllowFastScouting(mover);
                // Use the character's own running speed; retain its speed modifiers and game-owned animation selection.
                if (fast && !SetScoutingSpeed(mover, mover.GetRunSpeed()*Motion.Scout, false)) { overrides.Remove(mover); return; }
                // Retain the native slow decision as a lease while a visible threat blocks acceleration.
                // A later native/foreign request still supersedes this lease through DecisionStarting.
                overrides[mover] = new Override { WasRun = false, FromPartyDecision = fromPartyDecision, SlowScouting = !fast, OwnedSpeed = ReadSpeed(mover) };
            }
            catch (Exception error) { ModMain.FeatureError("fast scouting", error); }
        }
        private static float ReadSpeed(Mover mover) { return (float)desiredSpeed.GetValue(mover); }
        private static bool Matches(Mover mover, Override value) { return Mathf.Abs(ReadSpeed(mover) - value.OwnedSpeed) < 0.00001f; }
        private static bool SetScoutingSpeed(Mover mover, float expected, bool walk)
        {
            int before = internalSpeedDecisions;
            restoring = true;
            // Reach the actual wrapper, including foreign setters, even if native small setters were warmed/inlined.
            try { if (walk) scoutingWalkSpeed.Invoke(mover, null); else scoutingCustomSpeed.Invoke(mover, new object[] { expected }); }
            finally { restoring = false; }
            // Zero observations is an already-inlined native setter; one is our actual wrapper.
            // A nested later setter, including an equal-valued foreign request, owns its result.
            return internalSpeedDecisions - before <= 1 && Mathf.Abs(ReadSpeed(mover) - expected) < .00001f;
        }
        public static void RefreshScoutingPolicy()
        {
            if (restoring) return;
            foreach (var pair in overrides.ToArray())
            {
                try
                {
                    if (pair.Value.WasRun || !pair.Key || !ScoutingActive || !Eligible(pair.Key)
                        || !Stealth.IsInStealthMode(pair.Key.gameObject)) continue;
                    if (!Matches(pair.Key, pair.Value)) { overrides.Remove(pair.Key); continue; }
                    bool fast = ScoutingFeatures.AllowFastScouting(pair.Key);
                    if (pair.Value.SlowScouting != fast) continue;
                    float expected = fast ? pair.Key.GetRunSpeed()*Motion.Scout : (pair.Value.FromPartyDecision ? 2f : pair.Key.GetWalkSpeed());
                    if (!SetScoutingSpeed(pair.Key, expected, !fast && !pair.Value.FromPartyDecision)) { overrides.Remove(pair.Key); continue; }
                    pair.Value.SlowScouting = !fast; pair.Value.OwnedSpeed = ReadSpeed(pair.Key);
                }
                catch (Exception error) { ModMain.FeatureError("scouting visibility refresh", error); }
            }
        }
        public static void Tick()
        {
            if (overrides.Count == 0) return;
            foreach (var pair in overrides.ToArray())
            {
                try
                {
                    if (!pair.Key) { overrides.Remove(pair.Key); continue; }
                    bool stealth = Stealth.IsInStealthMode(pair.Key.gameObject);
                    bool remainsEligible = Eligible(pair.Key) && (pair.Value.WasRun ? (WalkingActive || Running) && !stealth : ScoutingActive && stealth);
                    if (!remainsEligible)
                    {
                        if (Matches(pair.Key, pair.Value)) Restore(pair.Key, pair.Value, stealth);
                        overrides.Remove(pair.Key);
                    }
                    else if (!Matches(pair.Key, pair.Value)) overrides.Remove(pair.Key); // Another game/mod decision superseded ours.
                }
                catch (Exception error) { ModMain.FeatureError("movement refresh", error); }
            }
        }
        private static void Restore(Mover mover, Override value, bool? currentStealth = null)
        {
            restoring = true;
            try
            {
                bool stealth = currentStealth.HasValue ? currentStealth.Value : !value.WasRun;
                // PartyMemberAI.Update chooses fixed exploration/scouting speeds, independent of the mover's base speeds.
                // Other native choices came from run/walk setters and restore their current game-owned values.
                if (value.FromPartyDecision) mover.UseCustomSpeed(stealth ? 2f : 4f);
                else if (stealth) mover.UseWalkSpeed(); else mover.UseRunSpeed();
            }
            finally { restoring = false; }
        }
        private static void RestoreAll()
        {
            foreach (var pair in overrides.ToArray()) if (pair.Key && Matches(pair.Key, pair.Value)) Restore(pair.Key, pair.Value, Stealth.IsInStealthMode(pair.Key.gameObject));
            overrides.Clear();
        }
        private static void RefreshParty()
        {
            if (PartyMemberAI.PartyMembers == null) return;
            foreach (var party in PartyMemberAI.PartyMembers)
            {
                if (!party) continue;
                var mover = party.GetComponent<Mover>();
                if (!Eligible(mover)) continue;
                bool stealth = Stealth.IsInStealthMode(mover.gameObject);
                float speed = ReadSpeed(mover);
                if ((walking || Running) && !stealth && Mathf.Abs(speed - mover.GetRunSpeed()) < 0.00001f) mover.UseRunSpeed();
                else if (scouting && stealth && Mathf.Abs(speed - mover.GetWalkSpeed()) < 0.00001f) mover.UseWalkSpeed();
            }
        }
    }
}
