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
    // Load is a host safeguard like the title input handler. It must run even
    // when the player forgot to turn on the party expansion before Continue.
    internal static class HostSafetyLoad
    {
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic |
            BindingFlags.Static | BindingFlags.DeclaredOnly;
        private static OwnedPatchSet guards;
        private static Action<string> report;
        private static string notice;
        private static float until;
        [ThreadStatic] private static bool refused;

        private static MethodInfo Native(string name, Type result, params Type[] args)
        {
            var method = typeof(GameResources).GetMethod(name, All, null, args, null);
            if (method == null || method.ReturnType != result || !Compatibility.IsSupportedModule(method.Module))
                throw new MissingMethodException("Unsupported save entry point " + name);
            return method;
        }

        private static MethodInfo Patch(string name) { return typeof(HostSafetyLoad).GetMethod(name, All); }

        internal static MethodInfo LoadTarget { get { return Native("LoadGame", typeof(bool), typeof(string)); } }

        internal static void Install(Action<string> warning)
        {
            if (guards != null) throw new InvalidOperationException("A party save guard is already active.");
            var pending = new OwnedPatchSet("NewIEMod.PartySaveSafety",
                new PatchBinding(LoadTarget, prefix: Patch(nameof(BeforeLoad))),
                new PatchBinding(Native("LoadLastSaveOnFadeEnd", typeof(void)), transpiler: Patch(nameof(GuardRetry))),
                new PatchBinding(Native("LoadLastGame", typeof(void), typeof(bool)), transpiler: Patch(nameof(GuardRetry))));
            pending.Enable();
            guards = pending;
            report = warning;
        }

        internal static void Shutdown()
        {
            report = null;
            notice = null;
            refused = false;
            if (guards == null) return;
            guards.Disable();
            guards = null;
        }

        private static bool BeforeLoad(string __0, ref bool __result)
        {
            refused = false;
            notice = null;
            string reason = null;
            try
            {
                int limit = PartyRosterHooks.LoadCapacity();
                if (limit == 0) return true; // Another roster owner.
                SaveGameInfo.WaitUntilSafeToSaveLoad();
                int required = HostSafetyRoster.RequiredSlots(GameResources.SaveGamePath, __0);
                if (required <= limit) return true;
                reason = "This save uses expanded party slots. Enable IE Mod and allow 12 members at the main menu, then load again.";
            }
            catch (Exception error)
            {
                reason = "IE Mod could not verify the party in this save. Keep the original file and check your backup.";
                Warn("Party save inspection failed (" + error.GetType().Name + ").");
            }
            refused = true;
            __result = false;
            notice = reason;
            until = Time.realtimeSinceStartup + 12f;
            Warn("IE Mod refused save load. " + reason);
            return false;
        }

        private static void Warn(string message)
        {
            try { if (report != null) report(message); }
            catch { /* A failing logger must never allow the refused load. */ }
        }

        internal static void DrawFeedback()
        {
            if (String.IsNullOrEmpty(notice) || Event.current.type != EventType.Repaint ||
                Time.realtimeSinceStartup > until) return;
            float width = Mathf.Min(800f, Mathf.Max(100f, Screen.width - 48f));
            var style = new GUIStyle(GUI.skin.box) { wordWrap = true, richText = false, alignment = TextAnchor.MiddleLeft };
            var text = new GUIContent(Loc.Text(notice));
            GUI.Box(new Rect((Screen.width - width) * 0.5f, 56f, width, style.CalcHeight(text, width) + 12f), text, style);
        }

        private static bool WasRefused()
        {
            bool value = refused;
            refused = false;
            return value;
        }

        // Both native Continue paths can retry the very same cached file on
        // false. Branch once to the existing failure/fade handling only for an
        // explicitly refused attempt. Keep the ordinary loop entry untouched.
        private static IEnumerable<CodeInstruction> GuardRetry(IEnumerable<CodeInstruction> instructions)
        {
            var code = new List<CodeInstruction>(instructions);
            var load = Native("LoadGame", typeof(bool), typeof(string));
            int at = code.FindIndex(item => item.Calls(load));
            if (at < 1 || at + 5 >= code.Count || code.FindLastIndex(item => item.Calls(load)) != at ||
                (code[at + 1].opcode != OpCodes.Stloc_0 && code[at + 1].opcode != OpCodes.Pop) ||
                code[at + 2].opcode != OpCodes.Ldloc_0 ||
                (code[at + 3].opcode != OpCodes.Brfalse_S && code[at + 3].opcode != OpCodes.Brfalse) ||
                code[at + 4].opcode != OpCodes.Ldloc_0 || code[at + 4].labels.Count == 0 ||
                (code[at + 5].opcode != OpCodes.Brtrue_S && code[at + 5].opcode != OpCodes.Brtrue))
                throw new InvalidOperationException("Unrecognized native load retry path.");
            // The non-fading overload discards the load result. Leave it
            // untouched and never claim a refused load succeeded.
            code.Insert(at + 2, new CodeInstruction(OpCodes.Brtrue, code[at + 4].labels[0]));
            code.Insert(at + 2, new CodeInstruction(OpCodes.Call, Patch(nameof(WasRefused))));
            return code;
        }
    }
}
#endif
