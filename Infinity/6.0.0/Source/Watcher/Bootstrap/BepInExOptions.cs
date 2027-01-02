using System;
using System.IO;
using NewIEMod.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NewIEMod
{
    internal sealed partial class BepInExOptions
    {
        private enum WindowOperation { None, Move, Resize }

        private static readonly string DisplayVersion = (System.Attribute.GetCustomAttribute(typeof(BepInExHost).Assembly,
            typeof(System.Reflection.AssemblyInformationalVersionAttribute)) as System.Reflection.AssemblyInformationalVersionAttribute)?.InformationalVersion ?? BepInExHost.PluginVersion;
        private static string BuildLabel { get { return Loc.Format("ui.ie-mod-0-game-1", DisplayVersion, Compatibility.GameVersion); } }
        // The widest retained row is the character file editor. A narrow display can
        // force a smaller window, so its settings pane also supports horizontal scrolling.
        private const float MinimumWidth = 816f, MinimumHeight = 460f;
        private const float ContentMinimumWidth = 595f, GeometryStep = 20f;
        private const float WriteDelay = 0.45f;
        private static int expandedChoice = -1;
        private static string expandedChoiceLabel;
        private static Action deferredChoice;
        private static string capturingBinding;
        internal static bool CapturingLegacy { get { return capturingBinding != null; } }
        internal bool ShortcutTyping { get { return capturingBinding != null || (Open && focus.TextFocused); } }
        private readonly TitleMenuFocus focus = new TitleMenuFocus();
        private readonly TitleControllerInput controller;
        private OptionsWindowLayout layout = new OptionsWindowLayout();
        private string layoutSaveNotice;
        private string actionNotice;
        private float showNoticeUntil;
        private bool announcingSave;
        internal void UpdateSaveNotice(bool edited)
        {
            if (!announcingSave || (!edited && !ModMain.ControlsChanged && !WatcherShortcuts.Dirty)) return;
            announcingSave = false;
            actionNotice = null;
        }
        internal void Announce(string message)
        {
            announcingSave = message == "Preferences saved.";
            actionNotice = Loc.Text(message);
            showNoticeUntil = Time.realtimeSinceStartup + 7;
        }
        private Vector2 navigationScroll, contentScroll;
        private string layoutRoot;
        private float writeAfter;
        private bool layoutDirty, controllerInstalled, focusWindowRequested;
        private bool previousReview;
        private int nextCategory = -1, pointerControl;
        private int pinChange = -1, orderMask = -1;
        private bool compactChange;
        private string categoryFilter = "", pendingFilter = "", filterLocale;
        private int[] visiblePages;
        private int[] pageOrder;
        private static BepInExOptions drawingMenu;
        private string lookupPage, selectAfterRepaint;
        private Func<bool> lookupTarget;

        internal static int CategoryIndex(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return -1;
            var pages = ModMain.SettingsCategories;
            int index = Array.IndexOf(pages, key);
            return index >= 0 && index == Array.LastIndexOf(pages, key) ? index : -1;
        }

        internal static bool RequestCategory(string key, Func<bool> target = null)
        {
            if (!Open || drawingMenu == null || CategoryIndex(key) < 0) return false;
            drawingMenu.lookupPage = key;
            drawingMenu.lookupTarget = target;
            return true;
        }

        // Resolve the stable key again during Layout. The sidebar may have hidden
        // the requested page, so restore its focus once the new rows exist.
        private void ApplyLookupPage()
        {
            if (lookupPage == null) return;
            string key = lookupPage;
            lookupPage = null;
            var target = lookupTarget;
            lookupTarget = null;
            int index = CategoryIndex(key);
            if (index < 0 || (target != null && !target()))
            {
                Toolkit.Status(Loc.Text("Target unavailable. Refresh the search."));
                return;
            }
            pendingFilter = "";
            nextCategory = index;
            selectAfterRepaint = key;
            if (index == SelectedCategory) focus.ResetScroll();
        }

        internal static int[] CategoryOrder(int mask, int count)
        {
            if (count < 0 || count > 31) throw new ArgumentOutOfRangeException(nameof(count));
            var order = new int[count];
            int pos = 0;
            for (int group = 1; group >= 0; group--)
                for (int i = 0; i < count; i++)
                    if (((mask >> i) & 1) == group) order[pos++] = i;
            return order;
        }

        private int[] PageOrder()
        {
            int count = ModMain.SettingsCategories.Length;
            int mask = ModMain.Preferences?.PinnedPages ?? 0;
            if (orderMask != mask || pageOrder == null || pageOrder.Length != count)
            {
                pageOrder = CategoryOrder(mask, count);
                orderMask = mask;
                visiblePages = null;
            }
            if (categoryFilter.Length == 0) return pageOrder;
            if (visiblePages == null || filterLocale != Loc.Language)
            {
                filterLocale = Loc.Language;
                visiblePages = Array.FindAll(pageOrder, index =>
                {
                    var name = ModMain.SettingsCategories[index];
                    return PageTitle(index).IndexOf(categoryFilter,StringComparison.OrdinalIgnoreCase)>=0 ||
                        name.IndexOf(categoryFilter,StringComparison.OrdinalIgnoreCase)>=0 ||
                        Loc.Text(name).IndexOf(categoryFilter,StringComparison.OrdinalIgnoreCase)>=0;
                });
            }
            return visiblePages;
        }
        private WindowOperation operation, pointerOperation;
        private Rect pointerStartBounds;
        private Vector2 pointerStart, pointerAnchor;
        private bool minimized, settingsOpen, switchSettings, swapSize, thumbAdjusting;
        private Vector2 savedScroll, helpScroll;
        private string lastHelp, returnFocus;
        private int interfacePercent, textPercent;
        private GUISkin styleSkin;
        private bool compact;
        private readonly GUIContent measure = new GUIContent();

        internal static bool Open { get; private set; }
        internal static bool TitleScreen { get { return SceneManager.GetActiveScene().name == "MainMenu"; } }
        internal static bool ControllerActive { get { return GameInput.Instance && GameInput.UsingGamepad; } }
        internal static bool CanShow { get { return TitleScreen || TitleControllerInput.InGameOptionsVisible; } }
        internal static float Scale
        {
            get
            {
                return WatcherLayout.ScreenScale(Screen.width, Screen.height,
                    ModMain.Preferences?.Toolkit?.Active?.InterfacePercent ?? 100);
            }
        }
        private static float ViewWidth { get { return Screen.width / Scale; } }
        private static float ViewHeight { get { return Screen.height / Scale; } }
        // The game also queries the clickable rectangle outside OnGUI.
        private static float launcherWidth = 210f;
        private GUIStyle launcherLabel;
        private readonly GUIContent launcherCaption = new GUIContent();
        private readonly GUIContent launcherBuild = new GUIContent();
        private readonly GUIContent launcherHint = new GUIContent();

        internal static Rect LauncherBounds
        {
            get
            {
                var safe = InfinityToolkit.Hub.LauncherRect(Screen.width, Screen.height);
                if (safe.width <= 0) return safe;
                float width = Mathf.Min(Mathf.Max(launcherWidth, safe.width), Screen.width - 32f);
                return new Rect(Screen.width - width - 16f, safe.y, width, safe.height);
            }
        }

        internal string FocusedControlLabel { get { return focus.Label; } }
        internal int FocusIndex { get { return focus.Index; } }
        internal int WindowOpacity { get { return layout.OpacityPercent; } }
        internal int SelectedCategory { get { return ModMain.SettingsTab; } }
        internal Vector2 NavigationScroll { get { return navigationScroll; } }
        internal Vector2 ContentScroll { get { return contentScroll; } }
        internal string ActiveHelpLabel { get { return focus.HelpLabel; } }
        internal string ActiveHelpDescription { get { return OptionDescriptions.Get(ActiveHelpLabel); } }
        internal static void RequestWatcherWindow()
        {
            if (Open && drawingMenu != null && !drawingMenu.settingsOpen) drawingMenu.switchSettings = true;
        }

        internal static string PageTitle(int index)
        {
            string key = ModMain.SettingsCategories[index];
            return Loc.Text(key == "Caed Nua" ? "Stronghold" : key);
        }

        internal Rect WindowBounds
        {
            get
            {
                var bounds = layout.Bounds(ViewWidth, ViewHeight, MinimumWidth, MinimumHeight);
                return new Rect(bounds.X, bounds.Y, bounds.Width, bounds.Height);
            }
        }

        internal BepInExOptions()
        {
            controller = new TitleControllerInput(() => Open, OpenMenu, Close, HandleController);
        }

        internal void InitializeLayout(string root)
        {
            layoutRoot = root;
            WatcherMenu.Initialize(root);
            try { layout = OptionsWindowLayout.Read(root); }
            catch (Exception error) when (error is IOException || error is InvalidDataException
                || error is UnauthorizedAccessException || error is InvalidOperationException)
            { ModMain.FeatureError("window layout read", error); }
        }

        internal void InstallController()
        {
            controller.Install();
            controllerInstalled = true;
        }

        internal void Update()
        {
            // Wait for thumb release so a change of scale never moves the track mid-drag.
            if (thumbAdjusting && !Input.GetMouseButton(0)) CommitScale();
            if (controllerInstalled) controller.Update();
            PartyEditor.UpdateNativeRequest(Close);
            DebugTools.UpdateToolLaunch(this);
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
            if (Application.isFocused && capturingBinding == null && !focus.TextFocused &&
                !UICamera.inputHasFocus && !(UIInput.current && UIInput.current.selected) &&
                !UIOnScreenKeyboardWindow.IsOpenThisFrame && WatcherMenu.Pressed())
            {
                if (Open) Close();
                else OpenMenu();
            }
            if (pointerOperation != WindowOperation.None && (!Application.isFocused
                || !Input.GetMouseButton(0) && !Input.GetMouseButtonUp(0)))
                FinishPointer();
            if (layoutDirty && Time.realtimeSinceStartup >= writeAfter && operation == WindowOperation.None
                && pointerOperation == WindowOperation.None && !Input.GetMouseButton(0))
                SaveLayout();
        }

        internal void OpenMenu()
        {
            if (InfinityToolkit.Hub.Visible) return;
            if (Open || !CanShow || (!TitleScreen && !controller.Available)
                || (controller.Available && !TitleControllerInput.CanOpen)) return;
            focus.Reset();
            if (!minimized)
            {
                pendingFilter = categoryFilter = "";
                visiblePages = null;
                navigationScroll = contentScroll = Vector2.zero;
            }
            else selectAfterRepaint = returnFocus;
            minimized = false;
            focusWindowRequested = true;
            Open = true;
        }

        private void HandleController(TitleMenuCommand command)
        {
            if (!Open) return;
            if (InfinityToolkit.Hub.FeatureActive)
            {
                string page = InfinityToolkit.Hub.FeatureName;
                InfinityToolkit.Hub.WatcherFeatureInput(command);
                if (!InfinityToolkit.Hub.FeatureActive)
                {
                    InfinityToolkit.Hub.FeatureCollapsed = false;
                    focus.ReturnToFeature(page);
                }
                return;
            }
            focus.ControllerMode = true;
            focus.UseNavigation();
            HandleNavigation(command);
        }

        private void HandleNavigation(TitleMenuCommand command)
        {
            if (UIFeatures.EditorCommand(command)) return;
            if (operation != WindowOperation.None)
            {
                if (command == TitleMenuCommand.Accept || command == TitleMenuCommand.Back)
                {
                    operation = WindowOperation.None;
                    SaveLayout();
                    return;
                }
                float x = command == TitleMenuCommand.Left ? -GeometryStep : command == TitleMenuCommand.Right ? GeometryStep : 0f;
                float y = command == TitleMenuCommand.Up ? -GeometryStep : command == TitleMenuCommand.Down ? GeometryStep : 0f;
                if (x != 0f || y != 0f) OffsetBounds(WindowBounds, operation, new Vector2(x, y));
                return;
            }
            if (command == TitleMenuCommand.Back)
            {
                if (focus.Adjusting) { focus.EndAdjustment(); return; }
                if (capturingBinding != null) capturingBinding = null;
                else if (expandedChoice >= 0)
                {
                    focus.SelectLabel(expandedChoiceLabel);
                    CollapseChoice();
                }
                else if (settingsOpen) switchSettings = true;
                else if (Toolkit.Reviewing) Toolkit.Cancel();
                else if (SelectedCategory == 18 && StrongholdPanel.BackToOverview())
                {
                    focus.ResetScroll();
                    selectAfterRepaint = "Overview";
                }
                else Close();
                return;
            }
            if (command == TitleMenuCommand.PreviousTab || command == TitleMenuCommand.NextTab)
            {
                int selected = nextCategory >= 0 ? nextCategory : SelectedCategory;
                var order = PageOrder();
                int count = order.Length;
                if (count==0) return;
                int pos = Array.IndexOf(order, selected);
                if (pos<0 && command != TitleMenuCommand.NextTab) pos=0;
                nextCategory = order[(pos + (command == TitleMenuCommand.NextTab ? 1 : -1) + count) % count];
                return;
            }
            if (capturingBinding != null) capturingBinding = null;
            if (focus.OnCategory && (command == TitleMenuCommand.Accept || command == TitleMenuCommand.Right))
            {
                var pages = InfinityToolkit.Hub.FeaturePages();
                int feature = focus.FeatureIndex(pages);
                if (feature >= 0)
                {
                    if (CanEnterFeature()) requestedFeature = pages[feature];
                    return;
                }
                if (focus.ControllerMode && command == TitleMenuCommand.Right)
                {
                    int index = CategoryIndex(focus.Label);
                    if (index >= 0 && !Toolkit.Reviewing)
                    {
                        nextCategory = index;
                        focus.EnterPage();
                        return;
                    }
                }
            }
            focus.Handle(command);
        }

        private void HandleKeyboard(Event input)
        {
            if (WatcherShortcuts.Suppress) return;
            if (input.type != EventType.KeyDown || capturingBinding != null || input.control || input.alt || input.command)
                return;
            if (focus.TextFocused)
            {
                focus.FollowTextInput();
                if (input.keyCode == KeyCode.Escape)
                {
                    GUIUtility.keyboardControl = 0;
                    input.Use();
                    return;
                }
                if (input.keyCode != KeyCode.Tab) return;
                GUIUtility.keyboardControl = 0;
            }
            TitleMenuCommand command;
            switch (input.keyCode)
            {
                case KeyCode.Tab: command = input.shift ? TitleMenuCommand.Up : TitleMenuCommand.Down; break;
                case KeyCode.UpArrow: command = TitleMenuCommand.Up; break;
                case KeyCode.DownArrow: command = TitleMenuCommand.Down; break;
                case KeyCode.LeftArrow: command = TitleMenuCommand.Left; break;
                case KeyCode.RightArrow: command = TitleMenuCommand.Right; break;
                case KeyCode.Return:
                case KeyCode.KeypadEnter: command = TitleMenuCommand.Accept; break;
                case KeyCode.Escape: command = TitleMenuCommand.Back; break;
                default: return;
            }
            focus.ControllerMode = false;
            focus.UseNavigation();
            HandleNavigation(command);
            input.Use();
        }

        private void CommitScale()
        {
            if (!thumbAdjusting) return;
            thumbAdjusting = false;
            ToolkitProfiles.ChangeDisplay(interfacePercent, textPercent);
            // Recheck the focused slider after the newly sized rows have been measured.
            if (settingsOpen && focus.NavigationActive) selectAfterRepaint = focus.Label;
        }

        internal static void ShowPlatformAwards()
        {
            if (drawingMenu!=null && drawingMenu.CanEnterFeature() &&
                Array.IndexOf(InfinityToolkit.Hub.FeaturePages(),"Achievements")>=0)
                drawingMenu.requestedFeature="Achievements";
            else Toolkit.Status("Platform achievements are unavailable for this installation.");
        }
        private string requestedFeature;

        internal static void RequestLegacyHistory()
        {
            if (drawingMenu != null && drawingMenu.CanEnterFeature()) drawingMenu.requestedFeature = "Legacy History";
        }

        private bool CanEnterFeature()
        {
            return !settingsOpen && !Toolkit.Reviewing && capturingBinding == null &&
                operation == WindowOperation.None && pointerOperation == WindowOperation.None &&
                !UIOnScreenKeyboardWindow.IsOpenThisFrame && !UIWindowManager.IsMessageBoxShowing();
        }

        private void DrawInfinityRail(Rect area)
        {
            var pages = InfinityToolkit.Hub.FeaturePages();
            bool embedded = InfinityToolkit.Hub.FeatureActive;
            int selected = GUI.enabled && focus.NavigationActive && !embedded ? focus.FeatureIndex(pages) : -1;
            InfinityToolkit.Hub.DrawFeatureRail(area, selected);
            focus.RecordRail(pages, InfinityToolkit.Hub.FeatureCollapsed);
        }

        internal void CloseFromInfinity()
        {
            if (Open && CanShow && !Toolkit.Reviewing && capturingBinding == null && !focus.TextFocused &&
                !UIOnScreenKeyboardWindow.IsOpenThisFrame && !UIWindowManager.IsMessageBoxShowing() &&
                operation == WindowOperation.None && pointerOperation == WindowOperation.None)
                Close();
        }

        private void Minimize()
        {
            string selected = focus.Label;
            bool wasSettings = settingsOpen;
            Close();
            minimized = true;
            settingsOpen = wasSettings;
            returnFocus = selected;
        }

        internal void Close()
        {
            UIFeatures.EndEditorInput();
            InfinityToolkit.Hub.LeaveFeature();
            CommitScale();
            settingsOpen = minimized = swapSize = switchSettings = false;
            returnFocus = null;
            Open = false;
            Toolkit.Cancel();
            focusWindowRequested = false;
            FinishPointer();
            operation = WindowOperation.None;
            CollapseChoice();
            nextCategory = -1;
            requestedFeature = lookupPage = selectAfterRepaint = null;
            lookupTarget = null;
            capturingBinding = null;
            focus.Reset();
            SaveLayout();
        }

        internal void Shutdown()
        {
            Close();
            WatcherTheme.Release();
            controller.Dispose();
            controllerInstalled = false;
        }

        private void OffsetBounds(Rect source, WindowOperation kind, Vector2 difference)
        {
            var bounds = kind == WindowOperation.Move
                ? new OptionsWindowBounds(source.x + difference.x, source.y + difference.y, source.width, source.height)
                : new OptionsWindowBounds(source.x, source.y, source.width + difference.x, source.height + difference.y);
            if (layout.SetBounds(bounds, ViewWidth, ViewHeight, MinimumWidth, MinimumHeight)) MarkLayoutChanged();
        }

        private void MarkLayoutChanged()
        {
            layoutDirty = true;
            writeAfter = Time.realtimeSinceStartup + WriteDelay;
        }

        private void SaveLayout()
        {
            if (!layoutDirty || String.IsNullOrEmpty(layoutRoot)) return;
            try
            {
                layout.Write(layoutRoot);
                layoutDirty = false;
                layoutSaveNotice = null;
            }
            catch (EditableXmlConflictException error)
            {
                layoutDirty = false;
                layoutSaveNotice = error.Message;
                ModMain.FeatureError("window layout conflict", error);
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException
                || error is UnauthorizedAccessException || error is InvalidOperationException)
            {
                writeAfter = Time.realtimeSinceStartup + 5f;
                ModMain.FeatureError("window layout write", error);
            }
        }

        private void FinishPointer()
        {
            if (pointerOperation == WindowOperation.None) return;
            if (GUIUtility.hotControl == pointerControl) GUIUtility.hotControl = 0;
            pointerOperation = WindowOperation.None;
            pointerControl = 0;
            SaveLayout();
        }

        private void HandlePointer(Event input, Rect renderedBounds, Rect titleBar, Rect resizeHandle)
        {
            int id = GUIUtility.GetControlID(0x3629170, FocusType.Passive);
            if (input.type == EventType.MouseDown && input.button == 0 && GUIUtility.hotControl == 0)
            {
                if (!titleBar.Contains(input.mousePosition) && !resizeHandle.Contains(input.mousePosition)) return;
                if (input.clickCount == 2 && titleBar.Contains(input.mousePosition))
                {
                    swapSize = true;
                    input.Use();
                    return;
                }
                if (layout.Maximized && !titleBar.Contains(input.mousePosition)) return;
                pointerOperation = resizeHandle.Contains(input.mousePosition) ? WindowOperation.Resize : WindowOperation.Move;
                operation = WindowOperation.None;
                pointerStartBounds = renderedBounds;
                pointerAnchor = input.mousePosition;
                pointerStart = GUIUtility.GUIToScreenPoint(input.mousePosition);
                pointerControl = id;
                GUIUtility.hotControl = id;
                input.Use();
            }
            else if (pointerOperation != WindowOperation.None && GUIUtility.hotControl == pointerControl)
            {
                if (input.type == EventType.MouseDrag)
                {
                    var delta = (GUIUtility.GUIToScreenPoint(input.mousePosition) - pointerStart) / Scale;
                    if (layout.Maximized && delta.sqrMagnitude >= 9f)
                    {
                        layout.SetMaximized(false);
                        var restored = WindowBounds;
                        restored.x = pointerStartBounds.x + pointerAnchor.x * (1 - restored.width / pointerStartBounds.width);
                        restored.y = pointerStartBounds.y;
                        pointerStartBounds = restored;
                        MarkLayoutChanged();
                    }
                    if (!layout.Maximized) OffsetBounds(pointerStartBounds, pointerOperation, delta);
                    input.Use();
                }
                else if (input.type == EventType.MouseUp || input.type == EventType.Ignore)
                {
                    if (input.type == EventType.MouseUp && !layout.Maximized)
                        OffsetBounds(pointerStartBounds, pointerOperation, (GUIUtility.GUIToScreenPoint(input.mousePosition) - pointerStart) / Scale);
                    FinishPointer();
                    input.Use();
                }
            }
        }

        internal void Draw(Action drawSettings, Action drawActions)
        {
            if (Event.current.type == EventType.Layout && compactChange && ModMain.Preferences != null)
            {
                ModMain.Preferences.CompactMenu = !ModMain.Preferences.CompactMenu;
                compactChange = false;
            }
            if (Event.current.type == EventType.Layout && swapSize)
            {
                swapSize = false;
                operation = WindowOperation.None;
                if (!Locked && layout.SetMaximized(!layout.Maximized)) MarkLayoutChanged();
            }
            var previousSkin = GUI.skin;
            var bounds = WindowBounds;
            compact = ModMain.Preferences?.CompactMenu == true || bounds.width < 900f || bounds.height < 585f;
            try
            {
                GUI.skin = WatcherTheme.Get(previousSkin, ModMain.Preferences?.Toolkit?.Active?.TextPercent ?? 100, compact,ModMain.Preferences?.RowSpacing ?? 0);
                DrawThemed(drawSettings, drawActions);
            }
            finally { GUI.skin = previousSkin; }
        }

        private void DrawThemed(Action drawSettings, Action drawActions)
        {
            if (Open && UIOnScreenKeyboardWindow.IsOpen) return;
            if (!Open)
            {
                EnsureStyles();
                bool title = TitleScreen;
                launcherCaption.text = (minimized ? Loc.Text("Restore window") : Loc.Text("Open Watcher"))
                    + " / Infinity Toolkit / " + InfinityToolkit.Hub.PrimaryShortcut;
                launcherBuild.text = title ? BuildLabel : "";
                launcherHint.text = Loc.Get("ui.click-right-stick-to-open");
                // Reserve the hint width even with mouse input so switching devices never moves the target.
                float widest = Mathf.Max(launcherLabel.CalcSize(launcherBuild).x, launcherLabel.CalcSize(launcherHint).x);
                launcherWidth = Mathf.Max(210f, Mathf.Ceil(Mathf.Max(widest, WatcherTheme.Framed.CalcSize(launcherCaption).x)) + 8f);
                var launch = LauncherBounds;
                if (launch.width <= 0) return;
                if (!title) InGameHUD.BlockClicksInRect(launch);
                var captionStyle = new GUIStyle(WatcherTheme.Framed) {wordWrap=true};
                while (captionStyle.fontSize > 11 && captionStyle.CalcHeight(launcherCaption, launch.width) > launch.height)
                    --captionStyle.fontSize;
                if (GUI.Button(launch, launcherCaption, captionStyle)) OpenMenu();
                float y = launch.yMax + 1f;
                if (title) y = DrawLauncherLine(launch, y, launcherBuild, 21f);
                if (controllerInstalled && ControllerActive && TitleControllerInput.ControllerReady)
                    DrawLauncherLine(launch, y, launcherHint, 24f);
                return;
            }

            Rect bounds = WindowBounds;
            float factor = Scale;
            if (!TitleScreen) InGameHUD.BlockClicksInRect(new Rect(bounds.position * factor, bounds.size * factor));
            var original = GUI.matrix;
            try
            {
                GUIUtility.ScaleAroundPivot(new Vector2(factor, factor), Vector2.zero);
                GUI.Window(0x3629167, bounds, _ => DrawWindow(bounds, drawSettings, drawActions), Loc.Text(GUIContent.none), GUIStyle.none);
            }
            finally { GUI.matrix = original; }
            if (Open && focusWindowRequested)
            {
                GUI.FocusWindow(0x3629167);
                focusWindowRequested = false;
            }
        }

        private bool ApplyCategoryChange()
        {
            var index=nextCategory;
            nextCategory=-1;
            if (index<0 || index>=ModMain.SettingsCategories.Length || index==SelectedCategory) return false;
            Toolkit.Cancel();
            ModMain.SettingsTab=index;
            focus.SelectLabel(ModMain.SettingsCategories[index]);
            focus.ResetScroll();
            capturingBinding=null;
            CollapseChoice();
            return true;
        }

        private void DrawWindow(Rect bounds, Action drawSettings, Action drawActions)
        {
            Event input = Event.current;
            EventType type = input.type;
            if (type == EventType.MouseMove || type == EventType.MouseDown || type == EventType.MouseDrag || type == EventType.ScrollWheel)
                focus.UsePointer();
            if (type == EventType.Layout)
            {
                ApplyLookupPage();
                if (requestedFeature != null)
                {
                    string page = requestedFeature;
                    requestedFeature = null;
                    if (nextCategory < 0 && !switchSettings && CanEnterFeature())
                        InfinityToolkit.Hub.ShowFeature(page);
                }
                if (nextCategory >= 0 || switchSettings || InfinityToolkit.Hub.FeatureActive) UIFeatures.EndEditorInput();
                if (nextCategory >= 0 || switchSettings) InfinityToolkit.Hub.LeaveFeature();
                if (nextCategory >= 0) switchSettings = settingsOpen;
                if (switchSettings)
                {
                    switchSettings = false;
                    ToggleSettings();
                }
                if (categoryFilter != pendingFilter.Trim())
                {
                    categoryFilter=pendingFilter.Trim();
                    visiblePages=null;
                    navigationScroll=Vector2.zero;
                }
                if (ModMain.Preferences != null && pinChange >= 0)
                {
                    ModMain.Preferences.PinnedPages ^= 1 << pinChange;
                    pinChange = -1;
                    navigationScroll = Vector2.zero;
                }
                if (!settingsOpen && Toolkit.Reviewing && !previousReview)
                {
                    // A stale row index must never land on Confirm after a page change.
                    contentScroll = Vector2.zero;
                    focus.ClearPending();
                    selectAfterRepaint = "Cancel";
                }
                previousReview = Toolkit.Reviewing;
                if (ApplyCategoryChange()) GUIUtility.keyboardControl = 0;
                if (deferredChoice != null)
                {
                    var apply = deferredChoice;
                    deferredChoice = null;
                    try { apply(); }
                    catch (Exception error) { ModMain.FeatureError("controller option choice", error); }
                }
            }

            EnsureStyles();
            string settingsTitle = settingsOpen ? "Back to toolkit" : "Window settings";
            measure.text = Loc.Text(settingsTitle);
            var plan = new WatcherLayout(bounds.width, bounds.height, WatcherTheme.TextScale, compact,
                WatcherTheme.Framed.CalcSize(measure).x, ModMain.Preferences.SidebarExtra, ModMain.Preferences.HelpExtra);
            TitleMenuFocus.StrongFocus=ModMain.Preferences.StrongToolkitFocus;
            TitleMenuFocus.FocusPalette=ModMain.Preferences.FocusPalette;
            var titleBar = new Rect(7, 4, plan.TitleWidth, plan.TitleHeight - 5);
            var nav = new Rect(9, plan.TitleHeight + 6, plan.SideWidth - 14, bounds.height - plan.TitleHeight - 27);
            var content = new Rect(plan.ContentX, plan.ContentY, plan.ContentWidth, plan.ContentHeight);
            var help = new Rect(plan.ContentX, plan.HelpY, plan.ContentWidth, plan.HelpHeight);
            var grip = layout.Maximized ? new Rect() : new Rect(bounds.width - 23, bounds.height - 23, 23, 23);
            if (!Locked) HandlePointer(input, bounds, titleBar, grip);
            if (!InfinityToolkit.Hub.FeatureActive) HandleKeyboard(input);
            if (!Open) return;
            DrawFrame(bounds, plan, help, grip);
            DrawTitles(titleBar, plan);
            focus.BeginPass();
            var previous = OptionsGui.Focus;
            OptionsGui.Focus = focus;
            try
            {
                focus.SetPane(OptionsPane.Toolbar, new Rect(0, 0, bounds.width, bounds.height));
                if (!DrawChrome(plan, settingsTitle)) return;
                bool embedded = InfinityToolkit.Hub.FeatureActive;
                if (!embedded) DrawActions(plan, drawActions);
                bool allow = CanEnterFeature();
                float reserved = Mathf.Min(InfinityToolkit.Hub.FeatureRailHeight(nav.height), nav.height - 58);
                if (reserved >= 36 && !settingsOpen && !Toolkit.Reviewing)
                {
                    var rail = new Rect(nav.x, nav.yMax - reserved, nav.width, reserved);
                    nav.height -= reserved + 4;
                    DrawCategories(nav);
                    bool enabled = GUI.enabled;
                    try { GUI.enabled = enabled && allow; DrawInfinityRail(rail); }
                    finally { GUI.enabled = enabled; }
                }
                else DrawCategories(nav);
                if (embedded)
                {
                    content.height = Mathf.Max(1, help.y - 8 - content.y);
                    drawingMenu = this;
                    try { InfinityToolkit.Hub.DrawFeaturePage(content); }
                    finally { drawingMenu = null; }
                }
                else DrawContent(content, settingsOpen ? (Action)DrawWindowSettings : drawSettings);
                focus.EndPass();
                if (type == EventType.Repaint && selectAfterRepaint != null)
                {
                    if (Toolkit.Reviewing && selectAfterRepaint == "Cancel") focus.FocusReview();
                    else focus.SelectLabel(selectAfterRepaint);
                    selectAfterRepaint = null;
                }
                DrawHelp(help);
            }
            finally
            {
                if (type == EventType.Layout) focus.ClearPending();
                OptionsGui.Focus = previous;
            }
            string footer = layoutSaveNotice ?? (Time.realtimeSinceStartup < showNoticeUntil ? actionNotice : null) ?? BuildLabel;
            if (operation != WindowOperation.None)
                footer = operation == WindowOperation.Move ? Loc.Get("ui.move-use-arrows-or-d-pad-then-confirm-or-back") :
                    Loc.Get("ui.resize-use-arrows-or-d-pad-then-confirm-or-back");
            else if (focus.CanAdjust) footer = focus.Adjusting ?
                "Left / Right adjust. A or B finishes." : "A adjusts. Left returns to the sidebar.";
            else if (focus.KeyboardEntry) footer = Loc.Get("ui.use-the-keyboard-to-type-then-apply-the-field");
            FitLine(new Rect(plan.ContentX, help.yMax - 2, plan.ContentWidth - 30, plan.FooterHeight), footer, WatcherTheme.Small);
        }

        private void DrawTitles(Rect bar, WatcherLayout plan)
        {
            if (Event.current.type != EventType.Repaint) return;
            float x = bar.x + (plan.Tight ? 12 : 24);
            if (bar.width >= 377f)
            {
                float eye = Mathf.Min(plan.TitleHeight - 16, bar.width * .096f);
                WatcherTheme.DrawIcon(new Rect(x, (plan.TitleHeight - eye) / 2, eye * 2, eye), "Eye");
                x += eye * 2 + 14;
                WatcherTheme.Fill(new Rect(x, 12, 1, plan.TitleHeight - 24), WatcherTheme.Gold);
                x += 13;
            }
            float width = bar.xMax - x;
            FitLine(new Rect(x, 3, width, plan.TitleHeight * .54f), "The Watcher's Toolkit", WatcherTheme.Title);
            FitLine(new Rect(x, plan.TitleHeight * .53f, width, plan.TitleHeight * .42f), "IE Mod: Definitive Edition", WatcherTheme.Subtitle);
            FitLine(new Rect(plan.ContentX, plan.TitleHeight + 1, plan.ContentWidth, plan.PageHeight - 2),
                InfinityToolkit.Hub.FeatureActive ? Loc.Text("Infinity features") :
                settingsOpen ? Loc.Get("ui.ie-mod-options") : PageTitle(SelectedCategory), WatcherTheme.Page);
        }

        private void FitLine(Rect rect, string text, GUIStyle style)
        {
            if (Event.current.type != EventType.Repaint) return;
            measure.text = text;
            Vector2 wanted = style.CalcSize(measure);
            int size = style.fontSize;
            bool wrap = style.wordWrap;
            try
            {
                style.wordWrap = false;
                float ratio = Mathf.Min(1, Mathf.Min((rect.width - 4) / Mathf.Max(1, wanted.x),
                    (rect.height - 1) / Mathf.Max(1, wanted.y)));
                style.fontSize = Mathf.Max(10, Mathf.FloorToInt(size * ratio));
                GUI.Label(rect, measure, style);
            }
            finally { style.fontSize = size; style.wordWrap = wrap; }
        }

        private bool HeaderButton(Rect rect, string label, string mark, GUIStyle style)
        {
            var entry = focus.Control(label);
            measure.text = mark;
            measure.tooltip = Loc.Text(label);
            bool clicked = GUI.Button(rect, measure, style);
            measure.tooltip = "";
            focus.Record(entry, rect);
            return clicked || focus.Take(entry, TitleMenuCommand.Accept);
        }

        private bool DrawChrome(WatcherLayout plan, string key)
        {
            float side = plan.HeaderButton;
            float height = Mathf.Min(plan.TitleHeight - 10, Mathf.Max(side - 4, WatcherTheme.Framed.CalcHeight(
                new GUIContent(Loc.Text(key)), plan.SettingsWidth)));
            var trigger = new Rect(plan.TitleWidth + 10, (plan.TitleHeight - height) / 2, plan.SettingsWidth, height);
            if (HeaderButton(trigger, key, Loc.Text(key), WatcherTheme.Framed)) switchSettings = true;
            Rect buttonRect = new Rect(trigger.xMax + 6, (plan.TitleHeight - side) / 2, side, side);
            if (HeaderButton(buttonRect, "Minimize", "", WatcherTheme.Symbol))
            {
                Minimize();
                return false;
            }
            var center = buttonRect.center;
            WatcherTheme.Fill(new Rect(center.x - 8, center.y - 1, 16, 2), WatcherTheme.Ivory);
            buttonRect.x += side;
            if (HeaderButton(buttonRect, layout.Maximized ? "Restore window" : "Maximize", "", WatcherTheme.Symbol))
                swapSize = true;
            center = buttonRect.center;
            if (layout.Maximized)
            {
                WatcherTheme.Border(new Rect(center.x - 4, center.y - 9, 13, 13), WatcherTheme.Ivory, 2);
                WatcherTheme.Fill(new Rect(center.x - 9, center.y - 4, 13, 13), WatcherTheme.Ink);
                WatcherTheme.Border(new Rect(center.x - 9, center.y - 4, 13, 13), WatcherTheme.Ivory, 2);
            }
            else WatcherTheme.Border(new Rect(center.x - 7, center.y - 7, 14, 14), WatcherTheme.Ivory, 2);
            buttonRect.x += side;
            if (HeaderButton(buttonRect, "Close", "×", WatcherTheme.Exit))
            {
                Close();
                return false;
            }
            return true;
        }

        private void DrawActions(WatcherLayout plan, Action drawActions)
        {
            float width = Mathf.Min(plan.ContentWidth, 400 * WatcherTheme.TextScale);
            var rect = new Rect(plan.ContentX + plan.ContentWidth - width, plan.ActionsY + 4, width, plan.ActionHeight - 9);
            focus.SetPane(OptionsPane.Actions, rect);
            GUILayout.BeginArea(rect);
            try
            {
                GUILayout.BeginHorizontal();
                try { drawActions(); }
                finally { GUILayout.EndHorizontal(); }
            }
            finally { GUILayout.EndArea(); }
        }

        private void ToggleSettings()
        {
            operation = WindowOperation.None;
            capturingBinding = null;
            GUIUtility.keyboardControl = 0;
            CollapseChoice();
            Toolkit.Cancel();
            CommitScale();
            settingsOpen = !settingsOpen;
            if (settingsOpen)
            {
                var current = ModMain.Preferences.Toolkit.Active;
                interfacePercent = current.InterfacePercent;
                textPercent = current.TextPercent;
                savedScroll = contentScroll;
                contentScroll = Vector2.zero;
                selectAfterRepaint = "Move Window";
            }
            else
            {
                contentScroll = savedScroll;
                selectAfterRepaint = ModMain.SettingsCategories[nextCategory >= 0 ? nextCategory : SelectedCategory];
            }
        }

        private void StartOperation(WindowOperation kind)
        {
            if (layout.SetMaximized(false)) MarkLayoutChanged();
            operation = kind;
        }

        private void DrawWindowSettings()
        {
            if (OptionsGui.Button("Move Window") && !Locked) StartOperation(WindowOperation.Move);
            if (OptionsGui.Button("Resize Window") && !Locked) StartOperation(WindowOperation.Resize);
            if (OptionsGui.Button("Reset Window Layout"))
            {
                operation = WindowOperation.None;
                ModMain.Preferences.LockToolkitWindow=false;
                widthInput=heightInput=leftInput=topInput="";
                if (layout.Reset()) MarkLayoutChanged();
            }
            GUILayout.Space(9);
            GUILayout.Label(Loc.Format("ui.background-opacity-0", WindowOpacity));
            if (layout.SetOpacity(OptionsGui.SteppedSlider("Window opacity", WindowOpacity,
                OptionsWindowLayout.MinimumOpacity, OptionsWindowLayout.MaximumOpacity, OptionsWindowLayout.OpacityStep,
                GUILayout.ExpandWidth(true)))) MarkLayoutChanged();
            GUILayout.Space(9);
            if (!thumbAdjusting)
            {
                var current = ModMain.Preferences.Toolkit.Active;
                interfacePercent = current.InterfacePercent;
                textPercent = current.TextPercent;
            }
            ScaleControl("Interface scale", ref interfacePercent, 75, 160);
            ScaleControl("Text scale", ref textPercent, 80, 150);
            GUILayout.Label(Loc.Get("ui.live-settings"), WatcherTheme.Small);
            DrawWindowRecovery();
            GUILayout.Space(8);
            if (OptionsGui.Button("Back to toolkit")) switchSettings = true;
        }

        private void ScaleControl(string key, ref int value, int low, int high)
        {
            GUILayout.Label(Loc.Text(key) + "    " + value + "%");
            float input = OptionsGui.SteppedSlider(key, value, low, high, 5, GUILayout.ExpandWidth(true));
            if (Mathf.Approximately(input, value)) return;
            value = Mathf.Clamp(Mathf.RoundToInt(input / 5f) * 5, low, high);
            thumbAdjusting = true;
        }

        private void DrawCategories(Rect rect)
        {
            focus.SetPane(OptionsPane.Categories, rect);
            navigationScroll = focus.AdjustScroll(navigationScroll, OptionsPane.Categories);
            GUILayout.BeginArea(rect);
            try
            {
                float buttonWidth = rect.width - 21f;
                navigationScroll = GUILayout.BeginScrollView(navigationScroll, false, false,
                    GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Width(rect.width), GUILayout.Height(rect.height));
                try
                {
                    pendingFilter = OptionsGui.PathField("menu.filter", pendingFilter, GUILayout.Width(buttonWidth - 4)) ?? "";
                    if (focusSearch && Event.current.type == EventType.Repaint)
                    {
                        GUI.FocusControl("ie-mod:Categories:menu.filter:0");
                        focusSearch=false;
                    }
                    if (pendingFilter.Length > 64) pendingFilter = pendingFilter.Substring(0, 64);
                    if (pendingFilter.Length == 0 && Event.current.type == EventType.Repaint && !focus.TextFocused)
                    {
                        var field = GUILayoutUtility.GetLastRect();
                        field.x += 6;
                        field.width -= 12;
                        FitLine(field, Loc.Text("Find a page"), WatcherTheme.Small);
                    }
                    if (categoryFilter.Length != 0 && OptionsGui.StyledButton("Clear search", "menu.filter.clear",
                        "Clear search", WatcherTheme.Framed, GUILayout.Width(buttonWidth))) pendingFilter = "";
                    GUILayout.Space(3);
                    foreach (int index in PageOrder())
                    {
                        string category = ModMain.SettingsCategories[index];
                        string name = PageTitle(index);
                        bool active = index == SelectedCategory && !settingsOpen && !InfinityToolkit.Hub.FeatureActive;
                        GUIStyle style = active ? WatcherTheme.Chosen : WatcherTheme.Sidebar;
                        measure.text = name;
                        float h = Mathf.Max(compact ? 26f : 30f, Mathf.Ceil(style.CalcHeight(measure, buttonWidth)));
                        if (OptionsGui.StyledButton(name, category, category, style, GUILayout.Width(buttonWidth), GUILayout.Height(h)))
                            nextCategory = index;
                        if (Event.current.type == EventType.Repaint)
                        {
                            var row = GUILayoutUtility.GetLastRect();
                            WatcherTheme.Fill(new Rect(row.x, row.yMax, row.width, 1), new Color(.49f,.56f,.61f,.45f));
                        }
                    }
                    if (ModMain.Preferences != null)
                    {
                        GUILayout.Space(6);
                        bool pinned = (ModMain.Preferences.PinnedPages & (1 << SelectedCategory)) != 0;
                        string pin = pinned ? "Unpin this page" : "Pin this page";
                        if (OptionsGui.StyledButton(pin, "menu.pin", pin, WatcherTheme.Framed, GUILayout.Width(buttonWidth - 4)))
                            pinChange = SelectedCategory;
                        string density = ModMain.Preferences.CompactMenu ? "Standard layout" : "Compact layout";
                        if (OptionsGui.StyledButton(density, "menu.layout", density, WatcherTheme.Framed, GUILayout.Width(buttonWidth - 4)))
                            compactChange = true;
                    }
                }
                finally { GUILayout.EndScrollView(); }
            }
            finally { GUILayout.EndArea(); }
        }

        private void DrawContent(Rect rect, Action drawSettings)
        {
            focus.SetPane(OptionsPane.Content, rect);
            contentScroll = focus.AdjustScroll(contentScroll, OptionsPane.Content);
            GUILayout.BeginArea(rect);
            try
            {
                contentScroll = GUILayout.BeginScrollView(contentScroll, false, true, GUILayout.Width(rect.width), GUILayout.Height(rect.height));
                try
                {
                    float width = Mathf.Max(1, rect.width - 24);
                    WatcherTheme.ContentWidth = width;
                    float minimum = settingsOpen || SelectedCategory == 18 ? width : Mathf.Max(width, ContentMinimumWidth);
                    GUILayout.BeginVertical(GUILayout.MinWidth(minimum));
                    drawingMenu = this;
                    try { drawSettings(); }
                    finally { drawingMenu = null; GUILayout.EndVertical(); }
                }
                finally { GUILayout.EndScrollView(); }
            }
            finally { GUILayout.EndArea(); }
        }

        private void DrawHelp(Rect rect)
        {
            // Keep the active tip under the pointer for long, scrollable translations.
            string key = !focus.NavigationActive && rect.Contains(Event.current.mousePosition) ? lastHelp : ActiveHelpLabel;
            if (key != lastHelp) helpScroll = Vector2.zero;
            lastHelp = key;
            string description = OptionDescriptions.Get(key);
            string title = description == null ? Loc.Get("ui.setting-help") : Loc.Text(key);
            if (description == null && !settingsOpen && SelectedCategory == 18)
                description = OptionDescriptions.Get("Caed Nua");
            if (description == null && settingsOpen) description = OptionDescriptions.Get("Window settings");
            if (description == null) description = Loc.Text("Hover over a setting or navigate to it for more information.");
            if (InfinityToolkit.Hub.FeatureActive)
            {
                title = Loc.Text(InfinityToolkit.Hub.FeatureName);
                description = Loc.Text("Choose a page on the left. Escape or Back returns to the Watcher's tools.");
            }
            float head = Mathf.Min(rect.height * .42f, 31 * WatcherTheme.TextScale);
            var heading = new Rect(rect.x + 13, rect.y + 3, rect.width - 26, head);
            FitLine(heading, title, WatcherTheme.Heading);
            var box = new Rect(heading.x, heading.yMax, heading.width, rect.yMax - heading.yMax - 4);
            float width = box.width - 19;
            measure.text = description;
            float required = WatcherTheme.Help.CalcHeight(measure, width);
            helpScroll = GUI.BeginScrollView(box, helpScroll, new Rect(0, 0, width, required), false, false);
            try { GUI.Label(new Rect(0, 0, width, required), measure, WatcherTheme.Help); }
            finally { GUI.EndScrollView(); }
        }

        private void DrawFrame(Rect bounds, WatcherLayout plan, Rect help, Rect handle)
        {
            if (Event.current.type != EventType.Repaint) return;
            float w = bounds.width, h = bounds.height;
            var ink = WatcherTheme.Ink;
            ink.a = WindowOpacity / 100f;
            WatcherTheme.Fill(new Rect(0, 0, w, h), ink);
            Color gold = WatcherTheme.Gold;
            var area = new Rect(4, 4, w - 8, h - 8);
            WatcherTheme.Border(area, gold, 2);
            var panel = WatcherTheme.Panel;
            panel.a = ink.a * .75f;
            WatcherTheme.Fill(new Rect(6, plan.TitleHeight, plan.SideWidth - 6, h - plan.TitleHeight - 6), panel);
            WatcherTheme.Fill(new Rect(9, plan.TitleHeight - 1, w - 18, 1), gold);
            WatcherTheme.Fill(new Rect(plan.SideWidth - 1, plan.TitleHeight, 1, h - plan.TitleHeight - 5), gold);
            WatcherTheme.Fill(new Rect(plan.ContentX, plan.ContentY - 5, plan.ContentWidth, 1), gold);
            if (!InfinityToolkit.Hub.FeatureActive)
                WatcherTheme.Fill(new Rect(plan.ContentX, plan.ActionsY - 1, plan.ContentWidth, 1), gold);
            WatcherTheme.Fill(help, panel);
            WatcherTheme.Border(help, gold);
            WatcherTheme.Fill(new Rect(help.x, help.y, 5, help.height), gold);
            WatcherTheme.Corners(w, h, plan.Tight ? 24 : 34);
            if (handle.width > 0 && handle.Contains(Event.current.mousePosition))
                WatcherTheme.Border(handle, WatcherTheme.Ivory);
        }

        private float DrawLauncherLine(Rect launch, float y, GUIContent text, float minimum)
        {
            float height = Mathf.Max(minimum, Mathf.Ceil(launcherLabel.CalcHeight(text, launch.width)));
            var line = new Rect(launch.x, y, launch.width, height);
            WatcherTheme.Fill(line, new Color(.03f, .08f, .14f, .8f));
            GUI.Label(line, text, launcherLabel);
            return y + height;
        }

        private void EnsureStyles()
        {
            if (ReferenceEquals(styleSkin, GUI.skin) && launcherLabel != null) return;
            styleSkin = GUI.skin;
            launcherLabel = new GUIStyle(WatcherTheme.Small) { alignment = TextAnchor.MiddleCenter };
        }

        internal static void DrawChoice(string label, int selected, string[] values, Action<int> changed, int identity)
        {
            string current = selected >= 0 && selected < values.Length ? values[selected] : "Choose";
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.Text(label), GUILayout.Width(180f));
            if (OptionsGui.ChoiceButton(Loc.Text(current) + "  ▾", label, GUILayout.MinWidth(240f)))
            {
                if (expandedChoice == identity) CollapseChoice();
                else
                {
                    expandedChoice = identity; expandedChoiceLabel = label;
                    if (((identity >= 0x4A2813 && identity <= 0x4A2815) || identity == 1101 || identity == 1102 || (identity >= 1201 && identity <= 1206)) &&
                        drawingMenu != null && drawingMenu.focus.NavigationActive && selected >= 0 && selected < values.Length)
                        drawingMenu.selectAfterRepaint = label + ": " + values[selected];
                }
            }
            GUILayout.EndHorizontal();
            if (expandedChoice != identity) return;

            GUILayout.BeginVertical(GUI.skin.box);
            try
            {
                for (int choice = 0; choice < values.Length; choice++)
                {
                    if (!OptionsGui.ChoiceButton(choice == selected ? "✓  " + Loc.Text(values[choice]) : values[choice], label + ": " + values[choice], label)) continue;
                    int picked = choice;
                    if (Event.current.type == EventType.Layout)
                    {
                        // Emit this event's full group. Removing its rows during Layout
                        // would leave stale entries for the following Repaint.
                        var menu = drawingMenu;
                        deferredChoice = () =>
                        {
                            menu?.focus.SelectLabel(label);
                            CollapseChoice();
                            if (picked != selected) changed(picked);
                        };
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

        internal bool LaunchTool(Func<bool> open)
        {
            if (lookupPage!=null || nextCategory>=0 || deferredChoice!=null || !Shortcut("page",CategoryIndex("Tools"))) return false;
            lookupTarget=open;
            return true;
        }
        internal static void FocusTool(string key)
        {
            if (drawingMenu==null) return;
            drawingMenu.focus.UseNavigation();
            drawingMenu.selectAfterRepaint=key;
        }
        internal static void QueueToolAction(string key, Action apply)
        {
            var menu=drawingMenu;
            QueueControlsAction(key,()=>{
                apply();
                // The restored opener often did not exist until this action.
                if (Open && menu!=null && !Toolkit.Reviewing) menu.selectAfterRepaint=key;
            });
        }
        internal static void QueueControlsAction(string key, Action apply)
        {
            var menu = drawingMenu;
            deferredChoice = () =>
            {
                CollapseChoice();
                menu?.focus.EndAdjustment();
                menu?.focus.SelectLabel(key);
                apply();
            };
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
