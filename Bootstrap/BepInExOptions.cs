using System;
using NewIEMod.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NewIEMod
{
    internal sealed class BepInExOptions
    {
        private const string BuildLabel = "IE Mod " + BepInExHost.PluginVersion + "  |  Game " + Compatibility.GameVersion;
        private static int expandedChoice = -1;
        private static string expandedChoiceLabel;
        private static Action deferredChoice;
        private static string capturingBinding;
        private readonly TitleMenuFocus focus = new TitleMenuFocus();
        private readonly TitleControllerInput controller;
        private Vector2 scroll;
        private bool controllerInstalled;

        internal static bool Open { get; private set; }
        internal static bool TitleScreen { get { return SceneManager.GetActiveScene().name == "MainMenu"; } }
        internal static bool ControllerActive
        {
            get { return GameInput.Instance && GameInput.UsingGamepad; }
        }
        internal static bool CanShow { get { return TitleScreen || TitleControllerInput.InGameOptionsVisible; } }
        internal static Rect LauncherBounds { get { return new Rect(Math.Max(8, Screen.width - 222), 12, 210, 34); } }
        internal string FocusedControlLabel { get { return focus.Label; } }
        internal int FocusIndex { get { return focus.Index; } }

        internal BepInExOptions()
        {
            controller = new TitleControllerInput(() => Open, OpenMenu, Close, HandleController);
        }

        internal void InstallController()
        {
            controller.Install();
            controllerInstalled = true;
        }

        internal void Update()
        {
            if (controllerInstalled) controller.Update();
            if (Open && UIOnScreenKeyboardWindow.IsOpenThisFrame) return;
            if (!CanShow)
            {
                if (Open) Close();
                return;
            }
            bool gamepad = controllerInstalled && ControllerActive;
            if (focus.ControllerMode != gamepad)
            {
                focus.ControllerMode = gamepad;
                focus.ClearPending();
                capturingBinding = null;
            }
            if (Application.isFocused && capturingBinding == null && Input.GetKeyDown(KeyCode.F10)
                && KeyBinding.CurrentModifiers() == 1)
            {
                if (Open) Close();
                else OpenMenu();
            }
        }

        private void OpenMenu()
        {
            if (Open || !CanShow || (!TitleScreen && !controller.Available)
                || (controller.Available && !TitleControllerInput.CanOpen)) return;
            focus.Reset();
            scroll = Vector2.zero;
            Open = true;
        }

        private void HandleController(TitleMenuCommand command)
        {
            if (!Open) return;
            if (command == TitleMenuCommand.Back)
            {
                if (capturingBinding != null) capturingBinding = null;
                else if (expandedChoice >= 0)
                {
                    focus.SelectLabel(expandedChoiceLabel);
                    CollapseChoice();
                }
                else Close();
                return;
            }
            if (command == TitleMenuCommand.PreviousTab || command == TitleMenuCommand.NextTab) CollapseChoice();
            focus.ControllerMode = true;
            if (capturingBinding != null) capturingBinding = null;
            focus.Handle(command);
        }

        internal void Close()
        {
            Open = false;
            CollapseChoice();
            capturingBinding = null;
            focus.Reset();
        }

        internal void Shutdown()
        {
            Close();
            controller.Dispose();
            controllerInstalled = false;
        }

        internal void Draw(Action drawSettings)
        {
            if (Open && UIOnScreenKeyboardWindow.IsOpen) return;
            if (!Open)
            {
                var launch = LauncherBounds;
                if (!TitleScreen) InGameHUD.BlockClicksInRect(launch);
                if (GUI.Button(launch, "IE Mod options"))
                    OpenMenu();
                if (TitleScreen) GUI.Label(new Rect(launch.x, 47, 210, 21), BuildLabel);
                if (controllerInstalled && ControllerActive && TitleControllerInput.ControllerReady)
                    GUI.Label(new Rect(launch.x, TitleScreen ? 68 : 47, 210, 24), "Click right stick to open");
                return;
            }

            float width = Mathf.Min(860f, Screen.width - 24f);
            float height = Mathf.Min(760f, Screen.height - 24f);
            var bounds = new Rect((Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height);
            GUILayout.Window(0x3629167, bounds, window =>
            {
                if (Event.current.type == EventType.Layout && deferredChoice != null)
                {
                    var applyChoice = deferredChoice;
                    deferredChoice = null;
                    try { applyChoice(); }
                    catch (Exception error) { ModMain.FeatureError("controller option choice", error); }
                }
                focus.BeginPass();
                var previous = OptionsGui.Focus;
                OptionsGui.Focus = focus;
                try
                {
                    GUILayout.BeginHorizontal();
                    if (focus.ControllerMode)
                        GUILayout.Label(focus.KeyboardEntry ? "Use the keyboard to type, then apply the field."
                            : "Up/Down: focus   Left/Right: adjust   Confirm: select   Back: close   Bumpers: tabs");
                    GUILayout.FlexibleSpace();
                    bool close = OptionsGui.Button("Close", GUILayout.Width(110f));
                    GUILayout.EndHorizontal();
                    if (close) { Close(); return; }
                    scroll = GUILayout.BeginScrollView(focus.AdjustScroll(scroll));
                    try { drawSettings(); }
                    finally { GUILayout.EndScrollView(); }
                    focus.EndPass(GUILayoutUtility.GetLastRect());
                }
                finally
                {
                    if (Event.current.type == EventType.Layout) focus.ClearPending();
                    OptionsGui.Focus = previous;
                }
            }, "IE Mod options", GUILayout.Width(width), GUILayout.Height(height));
        }

        internal static void DrawChoice(string label, int selected, string[] values, Action<int> changed, int identity)
        {
            string current = selected >= 0 && selected < values.Length ? values[selected] : "Choose";
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(180f));
            if (OptionsGui.ChoiceButton(current + "  ▾", label, GUILayout.MinWidth(240f)))
            {
                if (expandedChoice == identity) CollapseChoice();
                else { expandedChoice = identity; expandedChoiceLabel = label; }
            }
            GUILayout.EndHorizontal();
            if (expandedChoice != identity) return;

            GUILayout.BeginVertical(GUI.skin.box);
            try
            {
                for (int choice = 0; choice < values.Length; choice++)
                {
                    if (!OptionsGui.ChoiceButton(choice == selected ? "✓  " + values[choice] : values[choice], label + ": " + values[choice])) continue;
                    int picked = choice;
                    if (Event.current.type == EventType.Layout)
                    {
                        // Emit this event's full group. Removing its rows during Layout
                        // would leave stale entries for the following Repaint.
                        deferredChoice = () => { CollapseChoice(); if (picked != selected) changed(picked); };
                    }
                    else
                    {
                        CollapseChoice();
                        if (picked != selected) changed(picked);
                        break;
                    }
                }
            }
            finally { GUILayout.EndVertical(); }
        }

        private static void CollapseChoice()
        {
            expandedChoice = -1;
            expandedChoiceLabel = null;
            deferredChoice = null;
        }

        internal static void DrawBinding(KeyBinding binding, string label, Action<KeyBinding> changed)
        {
            bool capturing = String.Equals(capturingBinding, label, StringComparison.Ordinal);
            if (OptionsGui.ChoiceButton(capturing ? "Press a keyboard key" : binding.ToString(), "Bind " + label))
                capturingBinding = capturing ? null : label;
            if (OptionsGui.ChoiceButton("Clear", "Clear " + label, GUILayout.Width(60f)))
            {
                capturingBinding = null;
                changed(new KeyBinding());
            }
            if (!capturing) return;
            Event input = Event.current;
            if (input.type != EventType.KeyDown || !KeyBinding.IsKeyboardKey(input.keyCode)) return;

            capturingBinding = null;
            if (input.keyCode != KeyCode.Escape)
            {
                var selected = new KeyBinding();
                selected.Change(input.keyCode, KeyBinding.CurrentModifiers());
                changed(selected);
            }
            input.Use();
        }
    }
}
