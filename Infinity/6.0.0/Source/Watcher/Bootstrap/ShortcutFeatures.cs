using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;
#if !BEPINEX
using UnityModManagerNet;
#endif

namespace NewIEMod
{
    [Serializable]
    public sealed class ShortcutSettings
    {
        public KeyBinding Walk = new KeyBinding();
        public KeyBinding FastScout = new KeyBinding();
        public KeyBinding HalfSpeed = new KeyBinding();
        public KeyBinding NormalSpeed = new KeyBinding();
        public KeyBinding OneAndHalfSpeed = new KeyBinding();
        public KeyBinding DoubleSpeed = new KeyBinding();
        public KeyBinding CycleSpeed = new KeyBinding();
#if BEPINEX
        public KeyBinding ProtectHealth = new KeyBinding();
        public KeyBinding ProtectEndurance = new KeyBinding();
        public KeyBinding SkipRecovery = new KeyBinding();
        public KeyBinding AvoidTargeting = new KeyBinding();
#endif
        public bool Feedback = true;
        public KeyBinding[] Bindings() { return new[] { Walk, FastScout, HalfSpeed, NormalSpeed, OneAndHalfSpeed, DoubleSpeed, CycleSpeed
#if BEPINEX
            , ProtectHealth, ProtectEndurance, SkipRecovery, AvoidTargeting
#endif
        }; }
        public ShortcutSettings Copy()
        {
            Validate();
            var copy = new ShortcutSettings { Feedback = Feedback };
            var source = Bindings(); var destination = copy.Bindings();
            for (int index = 0; index < source.Length; index++) destination[index].Change(source[index].keyCode, source[index].modifiers);
            return copy;
        }
        public void Validate()
        {
            foreach (var binding in Bindings())
                if (binding == null || !Enum.IsDefined(typeof(KeyCode), binding.keyCode) || binding.modifiers > 7)
                    throw new InvalidOperationException("Invalid shortcut key or modifiers.");
        }
    }

    public static class ShortcutFeatures
    {
        internal static readonly string[] Names = { "Toggle walking", "Toggle fast scouting", "Exploration 0.5×", "Exploration 1×", "Exploration 1.5×", "Exploration 2×", "Cycle exploration speed",
            "Protect party Health", "Protect party Endurance", "Skip real-time recovery", "Prevent hostile targeting" };
        private static readonly ShortcutLatch latch = new ShortcutLatch();
        private static string feedback;
        private static float feedbackUntil;
        private static string priorSignature;
        public static int AcceptedCommands { get; private set; }
        public static string LastFeedback { get { return feedback; } }
        public static void Initialize()
        {
            var keyInputAvailable = typeof(UIWindowManager).GetProperty("KeyInputAvailable")?.GetGetMethod();
            if (!Compatibility.IsSupportedModule(typeof(GameState).Module) || keyInputAvailable == null
                || keyInputAvailable.MetadataToken != Compatibility.RuntimeToken(keyInputAvailable.Module, 100668999)
#if !BEPINEX
                || typeof(KeyBinding).GetMethod("Pressed").MetadataToken != 100663405
#endif
                )
                throw new InvalidOperationException("Unsupported shortcut input contracts.");
            Reset(); AcceptedCommands = 0;
        }
        public static void Reset() { latch.Reset(); priorSignature = null; feedback = null; feedbackUntil = 0f; }
        public static bool ContextAllows(bool active)
        {
#if BEPINEX
            if (BepInExOptions.ControllerActive || WatcherShortcuts.Suppress || InfinityToolkit.Hub.Visible) return false;
#endif
            return PadContext(active);
        }
        internal static bool PadContext(bool active)
        {
            return ShortcutLatch.ContextAllows(active, Application.isFocused && GameState.ApplicationIsFocused,
                GameState.Instance && GameState.Instance.CurrentMap != null && InGameHUD.Instance,
                GameState.IsLoading, Cutscene.CutsceneActive, UIWindowManager.KeyInputAvailable,
                GameInput.BlockAllKeys || GameInput.DisableInput, UICamera.inputHasFocus || (UIInput.current && UIInput.current.selected),
#if BEPINEX
                BepInExOptions.Open);
#else
                UnityModManager.UI.Instance && UnityModManager.UI.Instance.Opened);
#endif
        }
        public static void Tick(bool active)
        {
            var preferences = ModMain.Preferences;
            if (preferences == null || preferences.Shortcuts == null) { Reset(); return; }
            try
            {
                var bindings = preferences.Shortcuts.Bindings();
                var signature = String.Join(";", bindings.Select(binding => binding == null ? "invalid" : ((int)binding.keyCode) + ":" + binding.modifiers));
                if (signature != priorSignature) { latch.Reset(); priorSignature = signature; }
                bool[] pressed = bindings.Select(binding => binding != null && binding.keyCode != KeyCode.None && binding.Pressed()).ToArray();
                int command = latch.Poll(ContextAllows(active), pressed);
                if (command >= 0 && Input.GetKeyDown(bindings[command].keyCode))
                {
                    string conflict = Conflict(bindings[command], bindings, command);
                    if (conflict != null) { Notify(Loc.Format("ui.shortcut-blocked-0", (object)DisplayConflict(conflict))); return; }
                    Execute(command);
                }
            }
            catch (Exception error) { latch.Reset(); ModMain.FeatureError("shortcuts", error); }
        }
        public static bool Execute(int command)
        {
            var preferences = ModMain.Preferences;
            if (preferences == null) return false;
            bool changed;
            switch (command)
            {
                case 0: changed = ModMain.ConfigureMovement(!preferences.WalkOutsideCombat, preferences.FastScouting); break;
                case 1: changed = ModMain.ConfigureMovement(preferences.WalkOutsideCombat, !preferences.FastScouting); break;
                case 2: changed = ModMain.ConfigureExplorationSpeed(0.5f); break;
                case 3: changed = ModMain.ConfigureExplorationSpeed(1f); break;
                case 4: changed = ModMain.ConfigureExplorationSpeed(1.5f); break;
                case 5: changed = ModMain.ConfigureExplorationSpeed(2f); break;
                case 6:
                    var speeds = new[] { 0.5f, 1f, 1.5f, 2f };
                    int index = Array.IndexOf(speeds, preferences.ExplorationSpeed);
                    changed = ModMain.ConfigureExplorationSpeed(speeds[(index + 1) % speeds.Length]); break;
#if BEPINEX
                case 7: case 8: case 9: case 10:
                    string status;
                    if (!WatcherGameplay.Shortcut(command, out status)) return false;
                    AcceptedCommands++;
                    Notify(Loc.Text(Names[command]) + "  " + status);
                    return true;
#endif
                default: return false;
            }
            if (changed)
            {
                AcceptedCommands++;
                Notify((command == 0 ? Loc.Format("ui.walking-0", (object)((preferences.WalkOutsideCombat ? "enabled" : "disabled"))) : (command == 1 ? Loc.Format("ui.fast-scouting-0", (object)((preferences.FastScouting ? "enabled" : "disabled"))) : Loc.Format("ui.exploration-speed-0", (object)(preferences.ExplorationSpeed.ToString("0.00"))))));
            }
            return changed;
        }
        private static void Notify(string value) { feedback = value; feedbackUntil = Time.realtimeSinceStartup + 3f; }
        public static void DrawFeedback()
        {
            if (ModMain.Preferences == null || ModMain.Preferences.Shortcuts == null || !ModMain.Preferences.Shortcuts.Feedback
                || String.IsNullOrEmpty(feedback) || Time.realtimeSinceStartup > feedbackUntil || !InGameHUD.Instance) return;
            GUI.Box(new Rect(Mathf.Max(0f, (Screen.width - 340f) / 2f), 24f, 340f, 28f), Loc.Text(feedback));
        }
        private static bool Same(KeyBinding first, KeyBinding second)
        { return first != null && second != null && first.keyCode != KeyCode.None && first.keyCode == second.keyCode && first.modifiers == second.modifiers; }
        public static string Conflict(KeyBinding binding, KeyBinding[] bindings, int ownIndex)
        {
#if BEPINEX
            if (WatcherExploration.Reserved(binding)) return "Exploration controls";
#endif
            return ConflictExceptExploration(binding, bindings, ownIndex);
        }

        // Movement checks its own five rows (excluding the edited row) before this call.
        internal static string ConflictExceptExploration(KeyBinding binding, KeyBinding[] bindings, int ownIndex)
        {
            if (binding == null || binding.keyCode == KeyCode.None) return null;
            for (int index = 0; index < bindings.Length; index++) if (index != ownIndex && Same(binding, bindings[index])) return Names[index];
#if BEPINEX
            string additional = WatcherShortcuts.Reserved(binding);
            if (additional != null) return additional;
            if (WatcherMenu.Reserved(binding)) return "IE Mod options shortcut";
            var prefs = ModMain.Preferences;
            if (bindings.Length > 1 && prefs != null && prefs.Console != null && prefs.Console.CheatKeys != null &&
                prefs.Console.CheatKeys.Bindings().Any(value => Same(binding, value))) return "IE Mod cheat shortcut";
            if (Compatibility.UsesUmmCoexistence && binding.keyCode == KeyCode.F10 && binding.modifiers == 1)
                return "mod manager shortcut";
#else
            if (Same(binding, UnityModManager.Param.DefaultHotkey)) return "mod manager shortcut";
#endif
            if (GameState.Controls != null && GameState.Controls.Controls != null)
                for (int index = 0; index < GameState.Controls.Controls.Length; index++)
                {
                    var controls = GameState.Controls.Controls[index];
                    if (controls == null) continue;
                    foreach (var control in controls)
                        if (control.KeyCode == binding.keyCode && control.CtrlKey == ((binding.modifiers & 1) != 0)
                            && control.ShiftKey == ((binding.modifiers & 2) != 0) && control.AltKey == ((binding.modifiers & 4) != 0))
                            return "game control " + ((MappedControl)index);
                }
#if !BEPINEX
            var parametersProperty = typeof(UnityModManager).GetProperty("Params", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var parameters = parametersProperty == null ? null : parametersProperty.GetValue(null, null);
            if (parameters != null)
            {
                var hotkeyField = parameters.GetType().GetField("Hotkey", BindingFlags.Public | BindingFlags.Instance);
                if (hotkeyField != null && Same(binding, hotkeyField.GetValue(parameters) as KeyBinding)) return "mod manager shortcut";
            }
            foreach (var mod in UnityModManager.modEntries)
                if (mod.Active && Same(binding, mod.Hotkey)) return "settings shortcut for " + mod.Info.DisplayName;
#endif
            return null;
        }
        // Keep the original conflict identity for all input and settings logic.
        internal static string DisplayConflict(string conflict)
        {
            const string prefix = "game control ";
            if (conflict == "IE Mod options shortcut") return Loc.Get("ui.ie-mod-options");
            if (conflict != null && conflict.StartsWith(prefix, StringComparison.Ordinal))
                return Loc.Format("ui.game-control-0", (object)conflict.Substring(prefix.Length));
            return Loc.Text(conflict);
        }

        public static bool DrawSettings(ShortcutSettings draft)
        {
#if BEPINEX
            WatcherMenu.Draw();
#endif
            bool changed = false;
            GUILayout.Label(Loc.Get("ui.assign-keys-here-shortcuts-act-in-the-loaded-world-and-res"));
            var displayBindings = draft.Bindings();
            for (int index = 0; index < displayBindings.Length; index++)
            {
                int capturedIndex = index;
                GUILayout.BeginHorizontal();
                GUILayout.Label(Loc.Text(Names[index]), GUILayout.Width(230f));
                DrawBinding(displayBindings[index], Names[index], value => ModMain.ConfigureBinding(capturedIndex, value));
                GUILayout.EndHorizontal();
            }
            bool feedbackEnabled = OptionsGui.Toggle(draft.Feedback, "Show brief shortcut feedback");
            if (feedbackEnabled != draft.Feedback) { draft.Feedback = feedbackEnabled; changed = true; }
            var bindings = draft.Bindings();
            for (int index = 0; index < bindings.Length; index++)
            {
                string conflict = Conflict(bindings[index], bindings, index);
                if (conflict != null) GUILayout.Label(Loc.Format("ui.0-conflicts-with-1-choose-another-key", (object)Loc.Text(Names[index]), (object)DisplayConflict(conflict)));
            }
            return changed;
        }

        internal static void DrawBinding(KeyBinding binding, string label, Action<KeyBinding> changed)
        {
#if BEPINEX
            BepInExOptions.DrawBinding(binding, label, changed);
#else
            UnityModManager.UI.DrawKeybindingSmart(binding, label, changed, null);
#endif
        }
    }
}
