#if !INFINITY_UMM
using System;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static class WatcherCommunity
    {
        const string Owner = "NewIEMod.Infinity.MindWavePreview";
        const string Busy = "Another mod owns the casting preview. Mind Wave is unchanged.";
        static MethodInfo target;
        static OwnedPatchSet preview;
        static bool armed;
        static string status;

        // No references to a third-party assembly. An unfamiliar prefix, postfix,
        // transpiler or IL hook on the same method is also a reason to stand aside.
        internal static bool Claimed(MethodInfo method, string own)
        {
            if (method == null) return true;
            try
            {
                var info = Harmony.GetPatchInfo(method);
                if (info != null)
                    foreach (string id in info.Owners)
                        if (!String.Equals(id, own, StringComparison.Ordinal)) return true;
                return false;
            }
            catch (Exception) { return true; }
        }

        static MethodInfo FindPreview()
        {
            Type vector = typeof(Vector3).MakeByRefType(), scalar = typeof(float).MakeByRefType();
            var method = typeof(GUICastingManager).GetMethod("GetCastAoeData",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly,
                null, new[] { typeof(AttackBase), typeof(Vector3), typeof(bool), vector, vector, scalar, scalar, scalar }, null);
            if (method == null || method.ReturnType != typeof(void) || method.MetadataToken != 0x06000B57 ||
                !Compatibility.IsSupportedModule(method.Module) || method.GetMethodBody() == null) return null;
            using (var sha = SHA256.Create())
            {
                var hash = BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "");
                if (hash != "9E5B361E820A3F09866F0153E606BA669A9268CCFD62EB84AC20FAE45D6AB331" &&
                    hash != "D1A9FC063057A2B4B179E4C348CBB49DB3ACC193F1FE4B88DFCB55C393AB029B") return null;
            }
            return method;
        }

        internal static void Configure(bool enabled)
        {
            armed = false;
            status = null;
            if (!enabled)
            {
                if (preview != null && preview.Active) preview.Disable();
                return;
            }
            try
            {
                if (target == null) target = FindPreview();
                if (target == null) { status = "Unrecognized casting preview. Mind Wave is unchanged."; return; }
                if (Claimed(target, Owner)) { status = Busy; return; }
                if (preview == null)
                    preview = new OwnedPatchSet(Owner, new PatchBinding(target, postfix:
                        typeof(WatcherCommunity).GetMethod("Preview", BindingFlags.NonPublic | BindingFlags.Static)));
                preview.Enable();
                armed = true;
            }
            catch (Exception)
            {
                status = "Could not enable the Mind Wave preview. Turn it off and check your other targeting mods.";
            }
        }

        internal static string Status
        {
            get
            {
                if (armed && Claimed(target, Owner)) return Busy;
                return status ?? (armed ? "Preview correction active. Damage and spell resolution stay native." :
                    "Enable IE Mod to apply this preview. Save preferences to remember the choice.");
            }
        }

        static bool Finite(Vector3 position)
        {
            return !(float.IsNaN(position.x) || float.IsInfinity(position.x) ||
                float.IsNaN(position.y) || float.IsInfinity(position.y) ||
                float.IsNaN(position.z) || float.IsInfinity(position.z));
        }

        // The retail preview sets the character position, then overwrites it with
        // the caster for every cone. Change only that final origin for Mind Wave.
        static void Preview(AttackBase __0, ref Vector3 __3)
        {
            if (!armed) return;
            try
            {
                var attack = __0 as AttackAOE;
                if (!attack || !attack.RequiresHitObject || !attack.ExcludeTarget ||
                    attack.DamageAngleDegrees != 120f || attack.BlastRadius != 3.5f) return;
                string name = attack.name;
                if (!String.Equals(name, "Mind_Wave_AOE", StringComparison.OrdinalIgnoreCase) &&
                    !String.Equals(name, "Mind_Wave_AOE(Clone)", StringComparison.OrdinalIgnoreCase)) return;
                var caster = attack.Owner;
                if (!caster || !Finite(__3) || !__3.Equals(caster.transform.position) || Claimed(target, Owner)) return;
                var character = GameCursor.CharacterUnderCursor;
                var forced = attack.ForcedTarget;
                if (!character || character == caster || (forced && forced != character)) return;
                var destination = character.transform.position;
                if (!Finite(destination) || (destination.x == __3.x && destination.z == __3.z)) return;
                __3 = destination;
            }
            catch (Exception)
            {
                armed = false;
                status = "Mind Wave preview stopped. Toggle the option to retry.";
            }
        }

        internal static UISettings ResetHud(UISettings original)
        {
            var next = original.Clone();
            next.EnableCustomUI = true;
            next.PositionOffsets = new Vector2[10];
            next.VerticalPartyBar = next.HorizontalHud = next.BuffsSideLeft = false;
            next.HideHudTexture = next.LogButtonsLeft = next.HideButtonBackgrounds = false;
            next.DisablePortraitHighlights = next.TooltipOffset = next.UseCustomButtonTexture = false;
            next.FramePath = next.ButtonTexturePath = "";
            next.CustomButtonLayout = ButtonTextureLayout.Native;
            return next;
        }

        // Nudge in the native HUD's coordinates, including the Customize button.
        // Use the editor's normal Apply / Cancel / Save path for every change.
        internal static UISettings Nudge(UISettings original, int element, int dx, int dy)
        {
            if (original == null || !original.EnableCustomUI || element < 0 || element >= 10 ||
                Math.Abs((long)dx) + Math.Abs((long)dy) != 1) return null;
            original.Validate();
            var next = original.Clone();
            var value = next.PositionOffsets[element];
            value.x = Math.Max(-10000f, Math.Min(10000f, value.x + dx));
            value.y = Math.Max(-10000f, Math.Min(10000f, value.y + dy));
            next.PositionOffsets[element] = value;
            next.Validate();
            return next;
        }
    }
}
#endif
