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
    // Fresh implementation against the retained game's camera contracts. No GameMode fields are modified.
    public static class CameraFeatures
    {
        public const string ShakeOwner = "NewIEMod.Utility.SuppressCameraShake";
        public const string ZoomOwner = "NewIEMod.Utility.ExtendedCameraZoom";
        public const string ResetOwner = "NewIEMod.Utility.CustomResetZoom";
        public const float ExtendedMinimum = 0.5f, ExtendedMaximum = 2f;
        private static OwnedPatchSet shake, zoom, reset;
        private static float resetZoom = 1f;
        private static FieldInfo globalZoom;
        private sealed class ZoomRequest { public float Before; public int ExpansionDirection; public bool ContextEntered; }
        [ThreadStatic] private static int deltaDepth;
        private sealed class ZoomOverride { public float Original, Owned; }
        private static ZoomOverride ownedZoom;
        public static bool ShakeActive { get { return shake != null && shake.Active; } }
        public static bool ZoomActive { get { return zoom != null && zoom.Active; } }
        public static bool ResetActive { get { return reset != null && reset.Active; } }
        public static ResetZoomMode ResetMode { get { return ResetActive ? ResetZoomMode.Custom : ResetZoomMode.Native; } }
        public static float ResetValue { get { return resetZoom; } }
        public static float ResetZoom { get { return resetZoom; } }
        public static int OwnedZoomCount { get { return ownedZoom == null ? 0 : 1; } }

        public static void Initialize()
        {
            if (ShakeActive || ZoomActive || ResetActive || ownedZoom != null) throw new InvalidOperationException("Camera features must be disabled before initialization.");
            var shakeTarget = Target(typeof(CameraControl), "ScreenShake", 100675525, typeof(void),
                "4B19268C7B3A4F3B0F856C6FA3E825680DAF86441AB0DD12B47A2F285236A947", typeof(float), typeof(float));
            var zoomTarget = Target(typeof(SyncCameraOrthoSettings), "SetZoomLevelDelta", 100675571, typeof(void),
                "DF2C482DF194C31543B82607A543B36CD1C95555BC91959A23ECA8A22C76EE8F", typeof(float));
            Target(typeof(SyncCameraOrthoSettings), "GetZoomLevel", 100675572, typeof(float),
                "9198F9260926E44ACB0333E3FB4FCB73A88B33A4580EE6B4247A83E731C7A8B3");
            var directZoom = Target(typeof(SyncCameraOrthoSettings), "SetZoomLevel", 100675574, typeof(void),
                "5B004C089FE8E7AEA6801E10991AC3C3B48A2C3E3EF6BA15C27B22D3A64DB750", typeof(float), typeof(bool));
            Field(typeof(GameMode), "MinZoom", 67115315);
            Field(typeof(GameMode), "MaxZoom", 67115316);
            globalZoom = typeof(SyncCameraOrthoSettings).GetField("m_zoomLevel", BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly);
            if (globalZoom == null || globalZoom.MetadataToken != Compatibility.RuntimeToken(globalZoom.Module, 67117366)
                || globalZoom.FieldType != typeof(float) || !globalZoom.IsStatic)
                throw new InvalidOperationException("Unsupported global camera zoom field.");
            shake = new OwnedPatchSet(ShakeOwner, new PatchBinding(shakeTarget, prefix: Patch("SuppressShake")));
            zoom = new OwnedPatchSet(ZoomOwner,
                new PatchBinding(zoomTarget, prefix: Patch("ZoomBefore"), postfix: Patch("ZoomAfter"), transpiler: Patch("ExtendClamp"), finalizer: Patch("ZoomFinished")),
                new PatchBinding(directZoom, prefix: Patch("DirectZoomChosen")));
            var resetTarget = Target(typeof(CameraControl), "DoUpdate", 100675508, typeof(void),
                "841B5763FCCEEE1295253A8B5DFDC6301A7AA88F0793B74626C58C754E2EE9ED");
            resetZoom = 1f;
            reset = new OwnedPatchSet(ResetOwner, new PatchBinding(resetTarget, transpiler: Patch("CustomResetRequest")));
        }

        private static MethodInfo Target(Type type, string name, int token, Type result, string bodyHash, params Type[] arguments)
        {
            var method = type.GetMethod(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, arguments, null);
            if (!Compatibility.IsSupportedModule(type.Module) || method == null || method.IsStatic || method.MetadataToken != Compatibility.RuntimeToken(method.Module, token)
                || method.ReturnType != result || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported camera target: " + type.Name + "." + name);
            using (var hash = SHA256.Create())
            {
                string actual = BitConverter.ToString(hash.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "");
                if (actual != Compatibility.RuntimeHash(method, bodyHash))
                    throw new InvalidOperationException("Unsupported camera method body: " + type.Name + "." + name + "; actual SHA256=" + actual);
            }
            return method;
        }
        private static void Field(Type type, string name, int token)
        {
            var field = type.GetField(name, BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (!Compatibility.IsSupportedModule(type.Module) || field == null || field.IsStatic || field.MetadataToken != Compatibility.RuntimeToken(field.Module, token)
                || field.FieldType != typeof(float))
                throw new InvalidOperationException("Unsupported camera limit field: " + type.Name + "." + name);
        }
        private static MethodInfo Patch(string name) { return typeof(CameraFeatures).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static); }
        private static void Set(OwnedPatchSet feature, bool enabled) { if (enabled) feature.Enable(); else feature.Disable(); }
        public static void Apply(bool suppressShake = false, bool extendedZoom = false)
        { Apply(suppressShake, extendedZoom, ResetZoomMode.Native, 1f); }

        public static void Apply(bool suppressShake, bool extendedZoom, ResetZoomMode resetMode, float resetValue)
        {
            if (shake == null || zoom == null || reset == null) throw new InvalidOperationException("Camera features have not been initialized.");
            if (!Enum.IsDefined(typeof(ResetZoomMode), resetMode)) throw new ArgumentOutOfRangeException("resetMode");
            if (!IsValidResetZoom(resetValue)) throw new ArgumentOutOfRangeException("resetValue", "Reset zoom must be between 0.5 and 2.");
            bool previousShake = ShakeActive, previousZoom = ZoomActive, previousReset = ResetActive;
            float previousResetValue = resetZoom;
            try
            {
                resetZoom = resetValue;
                Set(shake, suppressShake);
                Set(zoom, extendedZoom);
                Set(reset, resetMode == ResetZoomMode.Custom);
                if (!extendedZoom) RestoreZoom();
            }
            catch (Exception transition)
            {
                try { resetZoom = previousResetValue; Set(shake, previousShake); Set(zoom, previousZoom); Set(reset, previousReset); }
                catch (Exception rollback) { throw new AggregateException("Camera feature transition and rollback failed.", transition, rollback); }
                throw;
            }
        }

        // Only future requests are suppressed. Existing shake timers finish naturally, and no timer state needs restoring.
        private static bool SuppressShake() { return false; }

        private static bool Finite(float value) { return !Single.IsNaN(value) && !Single.IsInfinity(value); }
        public static bool IsValidResetZoom(float value) { return Finite(value) && value >= ExtendedMinimum && value <= ExtendedMaximum; }
        private static bool ValidLimits(float minimum, float maximum) { return Finite(minimum) && Finite(maximum) && minimum > 0f && minimum <= maximum; }
        private static bool Same(float left, float right) { return left == right; }

        // Zoom level multiplies the scene's orthographic size: smaller is closer, larger is farther away.
        // Preserve already wider game limits, and leave invalid values to the original game's clamp behavior.
        public static float ExtendedZoomValue(float requested, float minimum, float maximum)
        {
            if (!Finite(requested) || !ValidLimits(minimum, maximum)) return Mathf.Clamp(requested, minimum, maximum);
            return Mathf.Clamp(requested, Math.Min(minimum, ExtendedMinimum), Math.Max(maximum, ExtendedMaximum));
        }
        private static float ConfiguredResetZoom() { return ResetActive ? resetZoom : 1f; }
        private static IEnumerable<CodeInstruction> CustomResetRequest(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var setter = typeof(SyncCameraOrthoSettings).GetMethod("SetZoomLevel", new[] { typeof(float), typeof(bool) });
            var ortho = typeof(CameraControl).GetProperty("OrthoSettings").GetGetMethod();
            var control = typeof(GameInput).GetMethod("GetControlUp", new[] { typeof(MappedControl), typeof(bool), typeof(bool) });
            var windows = typeof(UIWindowManager).GetProperty("Instance").GetGetMethod();
            var windowsOpen = typeof(UIWindowManager).GetMethod("IsAnyWindowOpen",
                new[] { typeof(UIHudWindow[]), typeof(UIWindowManager.NonnHUDWindow[]) });
            var objectExists = typeof(UnityEngine.Object).GetMethod("op_Implicit", new[] { typeof(UnityEngine.Object) });
            var resetEdges = typeof(CameraControl).GetMethod("ResetAtEdges",
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, Type.EmptyTypes, null);
            var calls = code.Select((item, index) => new { item, index })
                .Where(item => item.item.opcode == OpCodes.Callvirt && Equals(item.item.operand, setter)).ToArray();
            if (calls.Length != 1 || control == null || windowsOpen == null || objectExists == null || resetEdges == null)
                throw new InvalidOperationException("Native reset zoom setter or input contract changed.");
            int at = calls[0].index;
            if (at < 17 || at + 3 >= code.Count || code[at - 1].opcode != OpCodes.Ldc_I4_0
                || code[at - 2].opcode != OpCodes.Ldc_R4 || !Equals(code[at - 2].operand, 1f)
                || code[at - 3].opcode != OpCodes.Call || !Equals(code[at - 3].operand, ortho)
                || code[at - 4].opcode != OpCodes.Ldarg_0
                || !BranchesTo(code[at - 5], true, code[at + 3])
                || code[at - 6].opcode != OpCodes.Callvirt || !Equals(code[at - 6].operand, windowsOpen)
                || code[at - 7].opcode != OpCodes.Ldnull || code[at - 8].opcode != OpCodes.Ldnull
                || code[at - 9].opcode != OpCodes.Call || !Equals(code[at - 9].operand, windows)
                || !BranchesTo(code[at - 10], false, code[at - 4])
                || code[at - 11].opcode != OpCodes.Call || !Equals(code[at - 11].operand, objectExists)
                || code[at - 12].opcode != OpCodes.Call || !Equals(code[at - 12].operand, windows)
                || !BranchesTo(code[at - 13], false, code[at + 3])
                || code[at - 14].opcode != OpCodes.Call || !Equals(code[at - 14].operand, control)
                || code[at - 15].opcode != OpCodes.Ldc_I4_0 || code[at - 16].opcode != OpCodes.Ldc_I4_0
                || code[at - 17].opcode != OpCodes.Ldc_I4_S || Convert.ToInt32(code[at - 17].operand) != (int)MappedControl.RESET_ZOOM
                || code[at + 1].opcode != OpCodes.Ldarg_0
                || code[at + 2].opcode != OpCodes.Call || !Equals(code[at + 2].operand, resetEdges))
                throw new InvalidOperationException("Native reset zoom input and argument sequence changed.");
            // Only the native reset-key request changes. Its input gates and the scene's camera-size cap remain native.
            code[at - 2].opcode = OpCodes.Call;
            code[at - 2].operand = Patch("ConfiguredResetZoom");
            return code;
        }
        private static bool BranchesTo(CodeInstruction branch, bool whenTrue, CodeInstruction destination)
        {
            // HarmonyX widens short branches when reading CIL. Their labels still establish the native topology.
            bool conditionMatches = whenTrue
                ? branch.opcode == OpCodes.Brtrue || branch.opcode == OpCodes.Brtrue_S
                : branch.opcode == OpCodes.Brfalse || branch.opcode == OpCodes.Brfalse_S;
            return conditionMatches && branch.operand is Label && destination.labels.Contains((Label)branch.operand);
        }
        private static IEnumerable<CodeInstruction> ExtendClamp(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var vanilla = typeof(Mathf).GetMethod("Clamp", BindingFlags.Public | BindingFlags.Static, null,
                new[] { typeof(float), typeof(float), typeof(float) }, null);
            var replacement = typeof(CameraFeatures).GetMethod("ExtendedZoomValue", BindingFlags.Public | BindingFlags.Static);
            var matches = code.Where(item => item.opcode == OpCodes.Call && Equals(item.operand, vanilla)).ToArray();
            if (matches.Length != 1 || replacement == null)
                throw new InvalidOperationException("The verified camera delta clamp differs from its contract.");
            // Keep original arguments, control flow, labels, exceptions, and SetZoomLevel's scene-background cap.
            matches[0].operand = replacement;
            return code;
        }
        private static void ZoomBefore(SyncCameraOrthoSettings __instance, float __0, out ZoomRequest __state)
        {
            __state = null;
            try
            {
                if (!__instance) return;
                var mode = GameState.Option;
                if (mode == null || !ValidLimits(mode.MinZoom, mode.MaxZoom)) return;
                float before = __instance.GetZoomLevel(), requested = before - __0;
                if (!Finite(before) || !Finite(requested)) return;
                float difference = ExtendedZoomValue(requested, mode.MinZoom, mode.MaxZoom) - Mathf.Clamp(requested, mode.MinZoom, mode.MaxZoom);
                __state = new ZoomRequest { Before = before, ExpansionDirection = Math.Sign(difference), ContextEntered = true };
                deltaDepth++;
            }
            catch (Exception error) { ModMain.FeatureError("camera zoom request", error); }
        }
        private static void ZoomFinished(ZoomRequest __state)
        {
            if (__state != null && __state.ContextEntered) { deltaDepth--; __state.ContextEntered = false; }
        }
        private static void DirectZoomChosen()
        {
            // Even an equal-valued later native request supersedes our prior choice. Delta's own nested setter is guarded.
            if (deltaDepth == 0) ownedZoom = null;
        }
        private static void ZoomAfter(SyncCameraOrthoSettings __instance, ZoomRequest __state)
        {
            try
            {
                if (!__instance || __state == null) return;
                float after = __instance.GetZoomLevel();
                if (!Finite(after) || Same(after, __state.Before)) return;
                var mode = GameState.Option;
                if (mode == null || !ValidLimits(mode.MinZoom, mode.MaxZoom)) return;
                bool broadened = (__state.ExpansionDirection < 0 && after < mode.MinZoom)
                    || (__state.ExpansionDirection > 0 && after > mode.MaxZoom);
                if (!broadened) { ownedZoom = null; return; }
                float original = ownedZoom != null && Same(__state.Before, ownedZoom.Owned) ? ownedZoom.Original : __state.Before;
                ownedZoom = new ZoomOverride { Original = original, Owned = after };
            }
            catch (Exception error) { ModMain.FeatureError("camera zoom ownership", error); }
        }
        private static void RestoreZoom()
        {
            if (ownedZoom == null) return;
            var owned = ownedZoom;
            var current = SyncCameraOrthoSettings.Instance;
            // Zoom is game-global. A new scene may cap it, or another mod/user may replace it; never overwrite those choices.
            if (Same((float)globalZoom.GetValue(null), owned.Owned))
            {
                if (current && LevelInfo.Instance) current.SetZoomLevel(owned.Original, false);
                else globalZoom.SetValue(null, owned.Original); // No active world camera to refresh; the next scene reads the restored level.
            }
            ownedZoom = null;
        }
    }
}
