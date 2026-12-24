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
    internal static partial class WatcherGameplay
    {
        private static OwnedPatchSet discovery;
        private static bool inspectDiscovery;

        private static OwnedPatchSet DiscoveryHooks()
        {
            var method = typeof(GameState).GetMethod("AutoPause", All, null, new[] {
                typeof(AutoPauseOptions.PauseEvent), typeof(GameObject), typeof(GameObject), typeof(GenericAbility)
            }, null);
            if (method == null || !method.IsStatic || method.ReturnType != typeof(void) ||
                !Compatibility.IsSupportedModule(method.Module)) throw new MissingMethodException("GameState.AutoPause");
            return new OwnedPatchSet("NewIEMod.DiscoveryPause",
                new PatchBinding(method, transpiler: Hook(nameof(DiscoveryFilter))));
        }

        // Preserve native event eligibility, pause ownership, tactical restrictions,
        // camera, notification and auto-slow. Never synthesize a discovery.
        private static IEnumerable<CodeInstruction> DiscoveryFilter(IEnumerable<CodeInstruction> input)
        {
            var code = new List<CodeInstruction>(input);
            var check = typeof(AutoPauseOptions).GetMethod("IsEventSet", All, null,
                new[] { typeof(AutoPauseOptions.PauseEvent) }, null);
            int index = check == null ? -1 : code.FindIndex(x => x.Calls(check));
            if (index < 1 || index + 1 >= code.Count || check.IsStatic || check.ReturnType != typeof(bool) ||
                code.FindLastIndex(x => x.Calls(check)) != index || code[index - 1].opcode != OpCodes.Ldarg_0 ||
                (code[index + 1].opcode != OpCodes.Brfalse && code[index + 1].opcode != OpCodes.Brfalse_S))
                throw new InvalidOperationException("Unrecognized native discovery event path.");
            code.InsertRange(index + 1, new[] {
                new CodeInstruction(OpCodes.Ldarg_0), new CodeInstruction(OpCodes.Ldarg_1),
                new CodeInstruction(OpCodes.Ldarg_2), new CodeInstruction(OpCodes.Call, Hook(nameof(ShouldPause)))
            });
            return code;
        }

        internal static bool DiscoveryDecision(bool native, bool hiddenEvent, bool trap,
            bool armed, bool pauseTrap, bool pauseHidden)
        {
            return native || (hiddenEvent && (trap ? armed && pauseTrap : pauseHidden));
        }

        private static bool ShouldPause(bool native, AutoPauseOptions.PauseEvent reason, GameObject observer, GameObject target)
        {
            if (native || reason != AutoPauseOptions.PauseEvent.HiddenObjectFound ||
                (!rules.PauseTraps && !rules.PauseHidden) || !target || !target.activeInHierarchy ||
                GameState.InCombat || !Primary(observer) || !CurrentMap(target)) return native;
            var detectable = target.GetComponent<Detectable>();
            if (!detectable || detectable.Detected || target.GetComponent<AIController>()) return native;
            var trap = target.GetComponent<Trap>();
            return DiscoveryDecision(native, true, trap, trap && !trap.Disarmed && !trap.IsPlayerOwnedTrap,
                rules.PauseTraps, rules.PauseHidden);
        }

        private static void DiscoveryChoices()
        {
            inspectDiscovery = OptionsGui.Toggle(inspectDiscovery, "Discovery, stealth and travel");
            if (!inspectDiscovery) return;
            var draft = rules.Copy();
            draft.PauseTraps = OptionsGui.Toggle(rules.PauseTraps, "Pause on detecting a trap");
            draft.PauseHidden = OptionsGui.Toggle(rules.PauseHidden, "Pause on discovering other hidden objects");
            GUILayout.Label(Loc.Text("These add pauses after detection. The game's combined pause setting still takes priority."));
            draft.Cautious = OptionsGui.Toggle(rules.Cautious, "Reject toolkit walks near visible traps");
            GUILayout.Label(Loc.Text("Checks the planned path only. Hidden traps and later route changes remain dangerous."));
            if (draft.PauseTraps != rules.PauseTraps || draft.PauseHidden != rules.PauseHidden || draft.Cautious != rules.Cautious)
                Configure(draft);
            var map = GameState.Instance.CurrentMap;
            if (map != null)
            {
                if (!String.IsNullOrEmpty(map.SceneName)) GUILayout.Label(Loc.Text("Current area") + "  " + map.SceneName);
                if (!map.IsStronghold || Stronghold.Instance)
                    GUILayout.Label(Loc.Text("Map allows stash access") + "  " + Loc.Text(map.GetCanAccessStash() ? "Yes" : "No"));
            }
            var stealth = GameState.s_playerCharacter.GetComponent<Stealth>();
            if (stealth && stealth.isActiveAndEnabled)
                GUILayout.Label(Loc.Text("Highest suspicion of the Watcher") + "  " + stealth.HighestSuspicion.ToString("0.##"));
            var time = TimeController.Instance;
            if (time)
                GUILayout.Label(Loc.Text("Exploration speed") + "  " + TimeFeatures.Multiplier.ToString("0.##") + "×  " +
                    Loc.Text(time.Slow ? "Slow mode" : time.Fast ? "Fast mode" : "Normal mode"));
            GUILayout.Label(Loc.Text("Movement speed does not change travel time, turn limits, theft or lock checks."));
        }

        // Call only for a visible, unlocked, connected route. The game creates
        // missing matrix entries during lookup, so never probe arbitrary maps.
        internal static string TravelWarning(UIWorldMapManager manager, MapData origin, MapData destination)
        {
            var clock = WorldTime.Instance;
            if (!manager || !manager.MasterLinks || !clock || origin == null || destination == null ||
                destination.Visibility != MapData.VisibilityType.Unlocked || !destination.IsVisibleToUser ||
                destination.IsBeta || origin.SceneName == destination.SceneName) return String.Empty;
            var interval = manager.MasterLinks.TravelTimeBetween(origin, destination);
            if (interval == null) return String.Empty;
            var duration = TravelHours(interval.TotalSeconds(), clock.SecondsPerMinute, clock.MinutesPerHour);
            return duration == null ? String.Empty : Loc.Text("Route estimate in game hours") + "  " + duration + "\n";
        }

        internal static string TravelHours(int seconds, int secondsPerMinute, int minutesPerHour)
        {
            if (seconds < 0 || secondsPerMinute <= 0 || minutesPerHour <= 0) return null;
            var hour = (long)secondsPerMinute * minutesPerHour;
            if (hour > Int32.MaxValue) return null;
            return ((double)seconds / hour).ToString("0.##", System.Globalization.CultureInfo.CurrentCulture);
        }
    }
}
#endif
