using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using InControl;
using NewIEMod.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NewIEMod
{
    internal sealed class TitleControllerInput : IDisposable
    {
        internal const string Owner = "NewIEMod.Input.TitleOptions";
        private const InputControlType OpenButton = InputControlType.RightStickButton;
        private const float StickThreshold = 0.55f;
        private const float StickNeutral = 0.30f;
        private const float InitialRepeat = 0.37f;
        private const float RepeatPeriod = 0.11f;

        private static readonly MappedControl[] TitleBindings = {
            MappedControl.UI_SELECT, MappedControl.UI_CONFIRM, MappedControl.UI_CHANGE_USER,
            MappedControl.UI_BACK, MappedControl.UI_BACK_TO_MAIN_MENU, MappedControl.UI_CLOSE,
            MappedControl.UI_NAV, MappedControl.UI_NAV_UP_DOWN, MappedControl.UI_NAV_LEFT_RIGHT,
            MappedControl.UI_DPAD_NAV_UP, MappedControl.UI_DPAD_NAV_DOWN,
            MappedControl.UI_DPAD_NAV_LEFT, MappedControl.UI_DPAD_NAV_RIGHT, MappedControl.AREAMAP,
            MappedControl.PREVIOUS_COMPANION
        };

        private static readonly MappedControl[] InGameOptionsBindings = {
            MappedControl.OPTIONS, MappedControl.CLOSE_WINDOW, MappedControl.UI_PREVIOUS, MappedControl.UI_NEXT,
            MappedControl.MENU_CYCLE_LEFT, MappedControl.MENU_CYCLE_RIGHT, MappedControl.MOVEMENT_CURSOR
        };

        private readonly Func<bool> isOpen;
        private readonly Action open;
        private readonly Action forceClose;
        private readonly Action<TitleMenuCommand> command;
        private readonly List<UIIsButton> ownedContext = new List<UIIsButton>();
        private static TitleControllerInput instance;
        private OwnedPatchSet patches;
        private FieldInfo contextsField;
        private FieldInfo elementsField;
        private FieldInfo settingControlField;
        private InputStack stack;
        private UIOptionsManager capturedGameOptions;
        private InputDevice device;
        private Buttons previous;
        private TitleMenuCommand direction;
        private float repeatAfter;
        private int quietFrame = -1;
        private bool openArmed;
        private bool commandsArmed;
        private bool subscribed;
        private bool failed;

        private struct Buttons
        {
            internal bool Open, Accept, Back, PreviousTab, NextTab, Up, Down, Left, Right, NativeChord;
            internal bool AcceptReleased, BackReleased, PreviousTabReleased, NextTabReleased;
            internal float StickX, StickY;

            internal bool Neutral
            {
                get
                {
                    return !Open && !Accept && !Back && !PreviousTab && !NextTab && !Up && !Down && !Left && !Right
                        && !NativeChord && Mathf.Abs(StickX) <= StickNeutral && Mathf.Abs(StickY) <= StickNeutral;
                }
            }

            internal bool OpenAlone
            {
                get
                {
                    return Open && !Accept && !Back && !PreviousTab && !NextTab && !Up && !Down && !Left && !Right
                        && !NativeChord && Mathf.Abs(StickX) <= StickNeutral && Mathf.Abs(StickY) <= StickNeutral;
                }
            }
        }

        private readonly Func<InputDevice,TitleMenuCommand,bool> editorPad;
        internal TitleControllerInput(Func<bool> isOpen, Action open, Action forceClose,
            Action<TitleMenuCommand> command)
        {
            this.isOpen = isOpen ?? throw new ArgumentNullException(nameof(isOpen));
            this.open = open ?? throw new ArgumentNullException(nameof(open));
            this.forceClose = forceClose ?? throw new ArgumentNullException(nameof(forceClose));
            this.command = command ?? throw new ArgumentNullException(nameof(command));
            editorPad = UIFeatures.EditorPad;
        }

        internal static bool CanOpen
        {
            get
            {
                return instance != null && !instance.failed &&
                    (instance.IsCaptured || TryGetMenuContext(GameInput.Instance, out _));
            }
        }

        internal static bool InGameOptionsVisible { get { return instance != null && instance.GameOptionsWindow(); } }

        internal static bool ControllerReady
        {
            get
            {
                InputDevice active = ActiveController();
                return CanOpen && active != null && !UIOnScreenKeyboardWindow.IsOpenThisFrame && CanUseOpeningButton(active);
            }
        }

        internal bool Available { get { return instance == this && !failed; } }

        internal bool IsCaptured
        {
            get { return stack != null && ReferenceEquals(stack.CurrentContext(), ownedContext); }
        }

        internal void Install()
        {
            if (instance != null || patches != null)
                throw new InvalidOperationException("The title input gateway is already installed.");

            var inputAssembly = typeof(InputDevice).Assembly;
            var inputPath = Path.Combine(Application.dataPath, "Managed", "InControl.dll");
            Compatibility.VerifyInControl(typeof(GameState).Module, inputAssembly, inputPath);

            Verify(typeof(InputStack), "PushContext", 100676141,
                "B4792CC8232F625EAAAAB2A23BBE32514E9B0D78D6DF06EBA3E586DEF7063F1D", typeof(void), false,
                typeof(List<UIIsButton>), typeof(UIIsButton));
            Verify(typeof(InputStack), "PopContext", 100676142,
                "EEC70FB00DADA72406D4D96C181322A8056B957044157C1AAAD7FFAB0F3D5EA9", typeof(List<UIIsButton>), false);
            Verify(typeof(InputStack), "CurrentContext", 100676143,
                "700DBA62B5B075142AA679C7B529B69655A4CE241071EC1DF30F88FD712C232D", typeof(List<UIIsButton>), false);
            Verify(typeof(GameInput), "HandleAllKeys", 100676116,
                "EB96804DA21E9F4C3484C1DE1B8F6D37A16F62DD2610B0123AEDAA091E1C5522", typeof(void), true);
            Verify(typeof(GameInput), "HandleAllClicks", 100676122,
                "B8DFE998DD9A8479DC862F6211C89D8D5973A8E9C59E632076A3498009B6D195", typeof(void), true);
            contextsField = typeof(InputStack).GetField("m_UIContexts", BindingFlags.Instance | BindingFlags.NonPublic);
            if (contextsField == null || contextsField.MetadataToken != Compatibility.RuntimeToken(contextsField.Module, 67117823)
                || contextsField.FieldType != typeof(Stack<List<UIIsButton>>))
                throw new InvalidOperationException("The native title focus stack differs from the verified build.");
            elementsField = typeof(InputStack).GetField("m_UIElements", BindingFlags.Instance | BindingFlags.NonPublic);
            if (elementsField == null || elementsField.MetadataToken != Compatibility.RuntimeToken(elementsField.Module, 67117824)
                || elementsField.FieldType != typeof(Stack<UIIsButton>))
                throw new InvalidOperationException("The native focused elements differ from the verified build.");
            settingControlField = typeof(UIOptionsManager).GetField("m_SettingControl", BindingFlags.Instance | BindingFlags.NonPublic);
            if (settingControlField == null || settingControlField.MetadataToken != Compatibility.RuntimeToken(settingControlField.Module, 67114420)
                || settingControlField.FieldType != typeof(MappedControl))
                throw new InvalidOperationException("The native Controls binding state differs from the verified build.");

            patches = new OwnedPatchSet(Owner,
                new PatchBinding(Verify(typeof(GameInput), "Update", 100676039,
                    "C793A7D97783D82790A7717F8F615B86F61A5DAC80B38511D5B9319BF707675D", typeof(void), false),
                    prefix: Prefix(nameof(BeforeInputUpdate))),
                new PatchBinding(Verify(typeof(GameInput), "HandleMenuNavigation", 100676032,
                    "51BD6E1508C102194E7B37F92EFFEF6EEEA140D24C943C9D4A7A1B36479B0EE0", typeof(void), false),
                    prefix: Prefix(nameof(BeforeMenuNavigation))),
                new PatchBinding(Verify(typeof(UIMainMenuClickHandler), "OnClick", 100665928,
                    "E943753B72DA5FB29EB3C45D697B2AFCB5EF4FAE9F2DB617751F4E4EB938077D", typeof(void), false),
                    prefix: Prefix(nameof(BeforeTitleClick))),
                new PatchBinding(Verify(typeof(UIOptionsManager), "HandleInput", 100670787,
                    "2C47F94A15C94A6A10AE0E9237F8BA285898F0C82FF3F35D1A016F9AF87D7FBE", typeof(bool), false),
                    prefix: Prefix(nameof(BeforeGameOptionsInput))),
                new PatchBinding(Verify(typeof(UIOptionsManager), "HandleVisibilityInput1", 100670789,
                    "83F7995DC46CB83743AC3E4A002A1FCDC941086F4099D03DC6C841BA5610D373", typeof(void), false),
                    prefix: Prefix(nameof(BeforeGameOptionsVisibilityInput))),
                new PatchBinding(Verify(typeof(UIOptionsManager), "Hide", 100670803,
                    "4AF8B19A131DE65D2EB335C58A8CF426CAD02C27679C68D5AA3636B7A25A90C8", typeof(bool), false, typeof(bool)),
                    prefix: Prefix(nameof(BeforeGameOptionsHide))),
                new PatchBinding(Verify(typeof(UICamera), "ProcessMouse", 100680244,
                    "6CC71CC0FAD1266BBFF2FD38B647F7025350783E8F21C8A0653C67FC2FB484E5", typeof(void), false),
                    prefix: Prefix(nameof(BeforeNativeMouse))));
            patches.Enable();
            try
            {
                GameInput.OnInputTypeChanged.Subscribe(OnInputTypeChanged);
                subscribed = true;
                instance = this;
            }
            catch
            {
                patches.Disable();
                throw;
            }
        }

        internal void Update()
        {
            if (failed || instance != this) return;
            try { Synchronize(GameInput.Instance); }
            catch (Exception error) { Fail(error); }
        }

        public void Dispose()
        {
            if (instance == this) instance = null;
            try
            {
                if (subscribed)
                {
                    GameInput.OnInputTypeChanged.Unsubscribe(OnInputTypeChanged);
                    subscribed = false;
                }
            }
            finally
            {
                try { RemoveOwnedContext(allowCovered: true); }
                finally
                {
                    patches?.Disable();
                    patches = null;
                }
            }
        }

        // The game's update resets handled edges in LateUpdate. Mark them before
        // it dispatches native handlers, and leave native device detection intact.
        [HarmonyPriority(Priority.First)]
        private static void BeforeInputUpdate(GameInput __instance)
        {
            var gateway = instance;
            if (gateway == null || gateway.failed) return;
            try
            {
                if (gateway.Synchronize(__instance)) gateway.ConsumeNativeInput();
            }
            catch (Exception error) { gateway.Fail(error); }
        }

        [HarmonyPriority(Priority.First)]
        private static bool BeforeMenuNavigation(GameInput __instance)
        {
            var gateway = instance;
            if (gateway == null || gateway.failed) return true;
            try { return gateway.HandleController(__instance); }
            catch (Exception error)
            {
                gateway.Fail(error);
                return true;
            }
        }

        [HarmonyPriority(Priority.First)]
        private static bool BeforeTitleClick()
        {
            var gateway = instance;
            if (gateway == null || gateway.failed || !TitleScope() || UIOnScreenKeyboardWindow.IsOpenThisFrame)
                return true;
            return !gateway.IsCaptured && !gateway.isOpen();
        }

        [HarmonyPriority(Priority.First)]
        private static bool BeforeGameOptionsInput(UIOptionsManager __instance, ref bool __result)
        {
            if (!OwnsGameOptionsInput(__instance)) return true;
            __result = false;
            return false;
        }

        [HarmonyPriority(Priority.First)]
        private static bool BeforeGameOptionsVisibilityInput(UIOptionsManager __instance)
        {
            return !OwnsGameOptionsInput(__instance);
        }

        [HarmonyPriority(Priority.First)]
        private static void BeforeGameOptionsHide(UIOptionsManager __instance)
        {
            var gateway = instance;
            if (gateway == null || !ReferenceEquals(__instance, gateway.capturedGameOptions)) return;
            try
            {
                gateway.forceClose();
                gateway.RemoveOwnedContext(allowCovered: true);
            }
            catch (Exception error) { gateway.Fail(error); }
        }

        [HarmonyPriority(Priority.First)]
        private static bool BeforeNativeMouse()
        {
            var gateway = instance;
            if (gateway == null || gateway.failed || UIOnScreenKeyboardWindow.IsOpenThisFrame) return true;
            if (OwnsGameOptionsInput(gateway.capturedGameOptions)) return false;
            if (!gateway.GameOptionsWindow() || !CanOpen) return true;
            var pointer = Input.mousePosition;
            return !BepInExOptions.LauncherBounds.Contains(new Vector2(pointer.x, Screen.height - pointer.y));
        }

        private static bool OwnsGameOptionsInput(UIOptionsManager window)
        {
            var gateway = instance;
            return window && gateway != null && !gateway.failed && gateway.IsCaptured
                && ReferenceEquals(window, gateway.capturedGameOptions) && ReferenceEquals(window, gateway.GameOptionsWindow())
                && !UIOnScreenKeyboardWindow.IsOpenThisFrame;
        }

        private void ConsumeNativeInput()
        {
            GameInput.HandleAllKeys();
            if (capturedGameOptions) GameInput.HandleAllClicks();
        }

        private bool Synchronize(GameInput input)
        {
            if (stack != null && (!input || !ReferenceEquals(stack, input.InputStack)))
            {
                forceClose();
                RemoveOwnedContext(allowCovered: true);
                ResetCommands();
                return false;
            }

            if (UIOnScreenKeyboardWindow.IsOpenThisFrame
                && (SceneManager.GetActiveScene().name == "MainMenu" || capturedGameOptions))
            {
                ResetCommands();
                return false;
            }

            if (!(TitleScope() || InGameOptionsVisible)
                || (capturedGameOptions && !ReferenceEquals(capturedGameOptions, GameOptionsWindow())))
            {
                if (isOpen()) forceClose();
                RemoveOwnedContext(allowCovered: true);
                openArmed = false;
                ResetCommands();
                return false;
            }

            if (stack != null && !IsCaptured)
            {
                // A native modal may temporarily sit above our empty context. Never
                // pop that modal. Keep enough state to retire our entry on return.
                var contexts = (Stack<List<UIIsButton>>)contextsField.GetValue(stack);
                if (!contexts.Contains(ownedContext))
                {
                    // A device change or scene rebuild can replace the entire native stack.
                    stack = null;
                    capturedGameOptions = null;
                }
                else
                {
                    if (isOpen()) forceClose();
                    RemoveOwnedContext(allowCovered: true);
                    ResetCommands();
                    return false;
                }
            }

            if (isOpen())
            {
                if (!IsCaptured && !Capture(input))
                {
                    forceClose();
                    return false;
                }
                if (NativeDialogActive())
                {
                    forceClose();
                    RemoveOwnedContext();
                    ResetCommands();
                    return false;
                }
                quietFrame = -1;
                return true;
            }

            if (!IsCaptured) return false;
            ResetCommands();
            if (!CloseInputIsNeutral())
            {
                quietFrame = -1;
                return true;
            }
            if (quietFrame < 0) quietFrame = Time.frameCount;
            if (Time.frameCount <= quietFrame) return true;
            RemoveOwnedContext();
            return false;
        }

        private bool Capture(GameInput input)
        {
            if (!TryGetMenuContext(input, out var menuStack)) return false;
            capturedGameOptions = GameOptionsWindow();
            stack = menuStack;
            stack.PushContext(ownedContext, null);
            if (!IsCaptured || stack.FocusedElement())
                throw new InvalidOperationException("Native focus did not move to the IE Mod options panel.");
            quietFrame = -1;
            ResetCommands();
            return true;
        }

        private void RemoveOwnedContext(bool allowCovered = false)
        {
            if (stack == null) return;
            if (IsCaptured)
            {
                var oldStack = stack;
                stack = null;
                capturedGameOptions = null;
                quietFrame = -1;
                if (!ReferenceEquals(oldStack.PopContext(), ownedContext))
                    throw new InvalidOperationException("The native input stack returned an unexpected context.");
                return;
            }

            if (!allowCovered) return;
            var contexts = (Stack<List<UIIsButton>>)contextsField.GetValue(stack);
            var elements = (Stack<UIIsButton>)elementsField.GetValue(stack);
            var currentContexts = contexts.ToArray();
            int index = Array.FindIndex(currentContexts, item => ReferenceEquals(item, ownedContext));
            if (index >= 0)
            {
                // During teardown a native window may still cover our modal. Remove
                // the one matching pair without popping or re-highlighting that window.
                var currentElements = elements.ToArray();
                if (index == 0 || currentContexts.Length != currentElements.Length
                    || !ReferenceEquals(currentElements[index], null)
                    || Array.FindLastIndex(currentContexts, item => ReferenceEquals(item, ownedContext)) != index)
                    throw new InvalidOperationException("Native focus changed independently under the IE Mod options panel.");
                contexts.Clear();
                elements.Clear();
                for (int i = currentContexts.Length - 1; i >= 0; --i)
                {
                    if (i == index) continue;
                    contexts.Push(currentContexts[i]);
                    elements.Push(currentElements[i]);
                }
            }
            stack = null;
            capturedGameOptions = null;
            quietFrame = -1;
        }

        private bool HandleController(GameInput input)
        {
            bool captured = Synchronize(input);
            if (!(TitleScope() || InGameOptionsVisible)) return true;
            var active = ActiveController();
            if (active == null || !ApplicationHasFocus() || GameInput.DisableInput || UIOnScreenKeyboardWindow.IsOpenThisFrame)
            {
                device = null;
                ResetCommands();
                return !captured;
            }

            if (!ReferenceEquals(active, device))
            {
                device = active;
                openArmed = false;
                ResetCommands();
            }
            var sample = ReadButtons(active);
            if (!captured)
            {
                if (!CanOpen || !CanUseOpeningButton(active))
                {
                    openArmed = false;
                    return true;
                }
                if (sample.Neutral) openArmed = true;
                if (openArmed && sample.OpenAlone && active.GetControl(OpenButton).WasPressed)
                {
                    openArmed = false;
                    open();
                    if (!isOpen()) return true;
                    if (!Capture(input))
                    {
                        forceClose();
                        return true;
                    }
                    ConsumeNativeInput();
                    return false;
                }
                if (sample.Open) openArmed = false;
                return true;
            }

            ConsumeNativeInput();
            if (!isOpen()) return false; // Hold native focus through the closing release.
            if (WatcherShortcuts.PadCommand) { ResetCommands(); return false; }
            if (!commandsArmed)
            {
                if (sample.Neutral)
                {
                    commandsArmed = true;
                    previous = sample;
                }
                return false;
            }

            var next = ReadCommand(sample);
            previous = sample;
            if (editorPad!=null && !sample.Accept && !sample.Back && !sample.PreviousTab && !sample.NextTab &&
                !sample.Left && !sample.Right && !sample.Up && !sample.Down && !sample.Open && !sample.NativeChord &&
                editorPad(active,next)) return false;
            if (next != TitleMenuCommand.None) command(next);
            return false;
        }

        private TitleMenuCommand ReadCommand(Buttons sample)
        {
            // Accept and Back on release, as the native title's UI_SELECT does.
            if (previous.Back && !sample.Back && sample.BackReleased) return TitleMenuCommand.Back;
            if (previous.Accept && !sample.Accept && sample.AcceptReleased) return TitleMenuCommand.Accept;
            if (previous.PreviousTab && !sample.PreviousTab && sample.PreviousTabReleased) return TitleMenuCommand.PreviousTab;
            if (previous.NextTab && !sample.NextTab && sample.NextTabReleased) return TitleMenuCommand.NextTab;

            var held = Direction(sample);
            float now = Time.realtimeSinceStartup;
            if (held != direction)
            {
                direction = held;
                repeatAfter = now + InitialRepeat;
                return held;
            }
            if (held != TitleMenuCommand.None && now >= repeatAfter)
            {
                repeatAfter = now + RepeatPeriod;
                return held;
            }
            return TitleMenuCommand.None;
        }

        private TitleMenuCommand Direction(Buttons sample)
        {
            if (sample.Up != sample.Down) return sample.Up ? TitleMenuCommand.Up : TitleMenuCommand.Down;
            if (sample.Left != sample.Right) return sample.Left ? TitleMenuCommand.Left : TitleMenuCommand.Right;
            bool vertical = Mathf.Abs(sample.StickY) >= Mathf.Abs(sample.StickX);
            float axis = vertical ? sample.StickY : sample.StickX;
            if (Mathf.Abs(axis) < StickThreshold)
            {
                if (Mathf.Abs(axis) > StickNeutral)
                {
                    if (vertical && direction == (axis > 0 ? TitleMenuCommand.Up : TitleMenuCommand.Down)) return direction;
                    if (!vertical && direction == (axis > 0 ? TitleMenuCommand.Right : TitleMenuCommand.Left)) return direction;
                }
                return TitleMenuCommand.None;
            }
            if (vertical) return axis > 0 ? TitleMenuCommand.Up : TitleMenuCommand.Down;
            return axis > 0 ? TitleMenuCommand.Right : TitleMenuCommand.Left;
        }

        private void ResetCommands()
        {
            commandsArmed = false;
            previous = default(Buttons);
            direction = TitleMenuCommand.None;
        }

        private void OnInputTypeChanged(GameInput.InputDeviceType _)
        {
            device = null;
            openArmed = false;
            ResetCommands();
        }

        private static NativeButtonState ReadState(InputDevice active, MappedControl control)
        {
            var mapping = GameState.Controls;
            if (mapping == null) return default(NativeButtonState);
            var state = new NativeButtonState();
            foreach (var key in mapping.GamepadControls[(int)control])
                state.Add(active.GetControl(key));
            foreach (var chord in mapping.ModifiedGamepadControls[(int)control])
                if (active.GetControl(chord.ModifierKey).IsPressed) state.Add(active.GetControl(chord.Key));
            return state;
        }

        private struct NativeButtonState
        {
            internal bool Pressed;
            internal bool Released;

            internal void Add(InputControl control)
            {
                Pressed |= control.IsPressed;
                Released |= control.WasReleased;
            }
        }

        private static Buttons ReadButtons(InputDevice active)
        {
            var accept = ReadState(active, MappedControl.UI_SELECT);
            var back = ReadState(active, MappedControl.UI_BACK);
            var previousTab = ReadState(active, MappedControl.UI_PREVIOUS);
            var nextTab = ReadState(active, MappedControl.UI_NEXT);
            return new Buttons
            {
                Open = active.GetControl(OpenButton).IsPressed,
                Accept = accept.Pressed,
                Back = back.Pressed,
                PreviousTab = previousTab.Pressed,
                NextTab = nextTab.Pressed,
                AcceptReleased = accept.Released,
                BackReleased = back.Released,
                PreviousTabReleased = previousTab.Released,
                NextTabReleased = nextTab.Released,
                Up = ReadState(active, MappedControl.UI_DPAD_NAV_UP).Pressed,
                Down = ReadState(active, MappedControl.UI_DPAD_NAV_DOWN).Pressed,
                Left = ReadState(active, MappedControl.UI_DPAD_NAV_LEFT).Pressed,
                Right = ReadState(active, MappedControl.UI_DPAD_NAV_RIGHT).Pressed,
                StickX = active.LeftStickX.Value,
                StickY = active.LeftStickY.Value,
                NativeChord = ReadState(active, MappedControl.PREVIOUS_COMPANION).Pressed
            };
        }

        private static bool CloseInputIsNeutral()
        {
            if (Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButtonUp(0) || Input.GetMouseButtonUp(1)
                || Input.GetKey(KeyCode.Escape) || Input.GetKeyUp(KeyCode.Escape)
                || Input.GetKey(KeyCode.F10) || Input.GetKeyUp(KeyCode.F10))
                return false;
            var active = ActiveController();
            return active == null || (ReadButtons(active).Neutral && !active.AnyButtonWasReleased);
        }

        private static InputDevice ActiveController()
        {
            if (!GameInput.UsingGamepad) return null;
            var active = InputManager.ActiveDevice;
            return active == null || ReferenceEquals(active, InputDevice.Null) ? null : active;
        }

        private static bool CanUseOpeningButton(InputDevice active)
        {
            if (!active.HasControl(OpenButton) || GameState.Controls == null) return false;
            var gameOptions = instance?.GameOptionsWindow();
            return !OpeningButtonConflicts(TitleBindings) && (!gameOptions ||
                (!OpeningButtonConflicts(InGameOptionsBindings) && !OpeningButtonConflicts(gameOptions.CurrentBindings)));
        }

        private static bool OpeningButtonConflicts(MappedControl[] actions)
        {
            var mapping = GameState.Controls;
            foreach (var action in actions)
            {
                if (mapping.GamepadControls[(int)action].Contains(OpenButton)) return true;
                foreach (var chord in mapping.ModifiedGamepadControls[(int)action])
                    if (chord.Key == OpenButton || chord.ModifierKey == OpenButton) return true;
            }
            return false;
        }

        private static bool TitleScope()
        {
            return SceneManager.GetActiveScene().name == "MainMenu" && !GameState.IsLoading
                && UIMainMenuManager.Instance && UIMainMenuManager.Instance.MenuActive;
        }

        private static bool NativeDialogActive()
        {
            var windows = UIWindowManager.Instance;
            return windows && (UIWindowManager.IsMessageBoxShowing()
                || (windows.TopActiveWindow && !InGameOptionsVisible));
        }

        private UIOptionsManager GameOptionsWindow()
        {
            if (!GameState.IsInGameSession || SceneManager.GetActiveScene().name == "MainMenu" || GameState.IsLoading
                || Cutscene.CutsceneActive || !InGameHUD.Instance || !TimeController.Instance
                || !TimeController.Instance.UiPaused || !GameState.Paused)
                return null;
            var windows = UIWindowManager.Instance;
            var options = windows ? windows.TopActiveWindow as UIOptionsManager : null;
            return options && options.WindowActive() && options.PausesGame && !options.WaitToSet
                && (MappedControl)settingControlField.GetValue(options) == MappedControl.NONE
                && !UIWindowManager.IsMessageBoxShowing() ? options : null;
        }

        private static bool TryGetMenuContext(GameInput input, out InputStack menuStack)
        {
            menuStack = null;
            if (!input || NativeDialogActive() || UIOnScreenKeyboardWindow.IsOpenThisFrame
                || GameInput.DisableInput || GameInput.BlockAllKeys || !ApplicationHasFocus())
                return false;
            var native = input.InputStack;
            if (native == null) return false;
            if (InGameOptionsVisible)
            {
                menuStack = native;
                return true;
            }
            if (!TitleScope()) return false;
            var current = native.CurrentContext();
            if (current == null) return false;
            foreach (var button in current)
            {
                if (!button || !button.GetComponentInChildren<UIMainMenuClickHandler>(true)) continue;
                menuStack = native;
                return true;
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool ApplicationHasFocus()
        {
            return Application.isFocused;
        }

        private void Fail(Exception error)
        {
            failed = true;
            try { RemoveOwnedContext(allowCovered: true); }
            catch (Exception cleanup) { error = new AggregateException(error, cleanup); }
            try { forceClose(); }
            catch (Exception cleanup) { error = new AggregateException(error, cleanup); }
            ModMain.FeatureError("options input", error);
        }

        private static MethodInfo Prefix(string name)
        {
            return typeof(TitleControllerInput).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        private static MethodInfo Verify(Type type, string name, int token, string digest, Type returns,
            bool isStatic, params Type[] parameters)
        {
            var target = type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static
                | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, parameters, null);
            if (!Compatibility.IsSupportedModule(type.Module) || target == null
                || target.MetadataToken != Compatibility.RuntimeToken(type.Module, token)
                || target.ReturnType != returns || target.IsStatic != isStatic || target.GetMethodBody() == null)
                throw new InvalidOperationException("Unexpected native title input target: " + type.Name + "." + name);
            using (var hash = System.Security.Cryptography.SHA256.Create())
                if (BitConverter.ToString(hash.ComputeHash(target.GetMethodBody().GetILAsByteArray())).Replace("-", "") != Compatibility.RuntimeHash(target, digest))
                    throw new InvalidOperationException("Unexpected native title input body: " + type.Name + "." + name);
            return target;
        }
    }
}
