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
    public static class UtilityFeatures
    {
        private static OwnedPatchSet circles, audio;
        public const string CirclesOwner = "NewIEMod.Utility.AlwaysShowCircles";
        public const string AudioOwner = "NewIEMod.Utility.BackgroundAudio";
        public static bool CirclesActive { get { return circles != null && circles.Active; } }
        public static bool AudioActive { get { return audio != null && audio.Active; } }

        public static void Initialize()
        {
            circles = new OwnedPatchSet(CirclesOwner, new PatchBinding(Target(typeof(Faction), "ShowSelectionCircle", 100665676, typeof(bool), typeof(bool)), postfix: Patch("CirclePostfix")));
            audio = new OwnedPatchSet(AudioOwner,
                new PatchBinding(Target(typeof(VolumeAsCategory), "UpdateVolume", 100675480, typeof(void)), postfix: Patch("AudioPostfix")),
                new PatchBinding(Target(typeof(MusicManager), "GetFinalVolume", 100675425, typeof(float), typeof(MusicManager.SoundCategory)), transpiler: Patch("AudioFocusGate")));
            RequireField(typeof(Faction), "healthComponent", typeof(Health));
            RequireField(typeof(VolumeAsCategory), "m_hasFocus", typeof(bool));
        }
        private static IEnumerable<CodeInstruction> AudioFocusGate(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var focus = typeof(GameState).GetField("ApplicationIsFocused", BindingFlags.Public | BindingFlags.Static);
            if (focus == null || code.Count < 5 || !code[0].LoadsField(focus) || (code[1].opcode != OpCodes.Brtrue && code[1].opcode != OpCodes.Brtrue_S)
                || code[2].opcode != OpCodes.Ldc_R4 || !(code[2].operand is float) || (float)code[2].operand != 0f || code[3].opcode != OpCodes.Ret
                || code.Count(instruction => instruction.LoadsField(focus)) != 1)
                throw new InvalidOperationException("The exact background audio focus gate differs from the verified baseline.");
            // Preserve all labels and exception blocks; change only this method's focus test, never global focus state.
            code[0].opcode = OpCodes.Ldc_I4_1;
            code[0].operand = null;
            return code;
        }
        public static void Apply(bool showCircles, bool backgroundAudio, bool blueCircles = false, bool hideCapes = false, bool walk = false, bool fastScout = false,
            bool suppressShake = false, bool extendedZoom = false, TransitionAutosavePolicy autosave = TransitionAutosavePolicy.Original, float explorationSpeed = 1f, LegacyUtilitySettings legacy = null)
        {
            var requested = legacy == null ? new LegacyUtilitySettings { CirclePalette = blueCircles ? CirclePaletteMode.ModernBlue : CirclePaletteMode.Native } : legacy.Clone();
            var wasCircles = CirclesActive;
            var wasAudio = AudioActive;
            var wasLegacy = new LegacyUtilitySettings { CirclePalette = AppearanceFeatures.PaletteMode, FriendlyColor = AppearanceFeatures.FriendlyColor,
                ZoomReset = CameraFeatures.ResetActive ? ResetZoomMode.Custom : ResetZoomMode.Native, ResetZoom = CameraFeatures.ResetZoom,
                GameSpeed = TimeFeatures.HistoricalMode, CustomCircleWidth = CircleWidthFeatures.Active,
                CircleWidth = CircleWidthFeatures.Width };
            var wasCapes = AppearanceFeatures.CapesActive;
            var wasWalk = MovementFeatures.WalkingActive;
            var wasScout = MovementFeatures.ScoutingActive;
            var wasShake = CameraFeatures.ShakeActive;
            var wasZoom = CameraFeatures.ZoomActive;
            var wasSave = AutosaveFeatures.Policy;
            var wasSpeed = TimeFeatures.Multiplier;
            var rates = legacy == null ? default(WatcherTuning.SpeedOptions) : ModMain.Preferences.Tuning.Speed;
            var beforeRates = TimeFeatures.Speeds;
            try { Set(circles, showCircles); Set(audio, backgroundAudio); AppearanceFeatures.Apply(requested.CirclePalette, requested.FriendlyColor, hideCapes); MovementFeatures.Apply(walk, fastScout); CameraFeatures.Apply(suppressShake, extendedZoom, requested.ZoomReset, requested.ResetZoom); AutosaveFeatures.Apply(autosave); TimeFeatures.Apply(explorationSpeed, requested.GameSpeed, rates); CircleWidthFeatures.Apply(requested, true); }
            catch (Exception transition)
            {
                try { Set(circles, wasCircles); Set(audio, wasAudio); AppearanceFeatures.Apply(wasLegacy.CirclePalette, wasLegacy.FriendlyColor, wasCapes); MovementFeatures.Apply(wasWalk, wasScout); CameraFeatures.Apply(wasShake, wasZoom, wasLegacy.ZoomReset, wasLegacy.ResetZoom); AutosaveFeatures.Apply(wasSave); TimeFeatures.Apply(wasSpeed, wasLegacy.GameSpeed, beforeRates); CircleWidthFeatures.Apply(wasLegacy, true); }
                catch (Exception rollback) { throw new AggregateException("Feature transition and rollback failed.", transition, rollback); }
                throw;
            }
            if (wasAudio != AudioActive) RefreshAudio();
        }
        private static void Set(OwnedPatchSet feature, bool enabled) { if (enabled) feature.Enable(); else feature.Disable(); }
        private static MethodInfo Patch(string name) { return typeof(UtilityFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        private static MethodInfo Target(Type type, string name, int token, Type result, params Type[] parameters)
        {
            var method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, parameters, null);
            if (method == null || method.MetadataToken != Compatibility.RuntimeToken(method.Module, token)
                || method.ReturnType != result || method.IsStatic || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported feature target: " + type.Name + "." + name);
            return method;
        }
        private static void RequireField(Type type, string name, Type fieldType)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field == null || field.FieldType != fieldType) throw new InvalidOperationException("Unsupported feature field: " + type.Name + "." + name);
        }
        private static void CirclePostfix(Faction __instance, Health ___healthComponent, ref bool __result)
        {
            // The 3.10 controller path owns fog and radial ability-target circle eligibility.
            if (__result || !__instance || GameInput.UsingGamepad) return;
            try
            {
                var hud = InGameHUD.Instance;
                __result = CircleVisibility.AlwaysVisible(false, hud, hud && hud.ShowHUD, __instance.DrawSelectionCircle,
                    __instance.isFowVisible, ___healthComponent, ___healthComponent && ___healthComponent.ShowDead, GameInput.SelectDead);
            }
            catch (Exception error) { ModMain.FeatureError("circle visibility", error); }
        }
        private static void AudioPostfix(VolumeAsCategory __instance, bool ___m_hasFocus)
        {
            // Keep the focused path and its game-owned volume calculation intact.
            if (___m_hasFocus || !__instance) return;
            try
            {
                if (__instance.enabled && __instance.gameObject.activeInHierarchy && __instance.Source && MusicManager.Instance)
                    __instance.Source.volume = MusicManager.Instance.GetFinalVolume(__instance.Category) * __instance.ExternalVolume * WatcherWorldControls.Background(__instance.Category);
            }
            catch (Exception error) { ModMain.FeatureError("background audio", error); }
        }
        internal static void RefreshAudio()
        {
            foreach (var category in UnityEngine.Object.FindObjectsOfType<VolumeAsCategory>())
                try { if (category) category.UpdateVolume(); }
                catch (Exception error) { ModMain.FeatureError("audio refresh", error); }
        }
    }
}
