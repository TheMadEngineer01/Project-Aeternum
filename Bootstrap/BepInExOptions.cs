using System;
using System.IO;
using NewIEMod.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NewIEMod
{
    internal sealed class BepInExOptions
    {
        private enum WindowOperation { None, Move, Resize }

        private static readonly string DisplayVersion = (System.Attribute.GetCustomAttribute(typeof(BepInExHost).Assembly,
            typeof(System.Reflection.AssemblyInformationalVersionAttribute)) as System.Reflection.AssemblyInformationalVersionAttribute)?.InformationalVersion ?? BepInExHost.PluginVersion;
        private static string BuildLabel { get { return Loc.Format("ui.ie-mod-0-game-1", DisplayVersion, Compatibility.GameVersion); } }
        // The widest retained row is the character file editor. A narrow display can
        // force a smaller window, so its settings pane also supports horizontal scrolling.
        private const float MinimumWidth = 816f, MinimumHeight = 460f;
        private const float ContentMinimumWidth = 595f, GeometryStep = 20f;
        private const float Margin = 12f, WriteDelay = 0.45f;
        private static readonly Color WindowColor = new Color(0.09f, 0.11f, 0.14f);
        private static readonly Color Gold = new Color(0.59f, 0.48f, 0.30f);
        private static readonly Color WarmText = new Color(0.99f, 0.91f, 0.74f);
        private static readonly Color HelpText = new Color(0.65f, 0.84f, 1f);

        private static int expandedChoice = -1;
        private static string expandedChoiceLabel;
        private static Action deferredChoice;
        private static string capturingBinding;
        private readonly TitleMenuFocus focus = new TitleMenuFocus();
        private readonly TitleControllerInput controller;
        private OptionsWindowLayout layout = new OptionsWindowLayout();
        private string layoutSaveNotice;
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
                    return name.IndexOf(categoryFilter,StringComparison.OrdinalIgnoreCase)>=0 ||
                        Loc.Text(name).IndexOf(categoryFilter,StringComparison.OrdinalIgnoreCase)>=0;
                });
            }
            return visiblePages;
        }
        private WindowOperation operation, pointerOperation;
        private Rect pointerStartBounds;
        private Vector2 pointerStart;
        private GUIStyle titleStyle, helpStyle, footerStyle, categoryStyle;
        private GUISkin styleSkin;

        internal static bool Open { get; private set; }
        internal static bool TitleScreen { get { return SceneManager.GetActiveScene().name == "MainMenu"; } }
        internal static bool ControllerActive { get { return GameInput.Instance && GameInput.UsingGamepad; } }
        internal static bool CanShow { get { return TitleScreen || TitleControllerInput.InGameOptionsVisible; } }
        internal static float Scale { get { return (ModMain.Preferences?.Toolkit?.Active?.InterfacePercent ?? 100) / 100f; } }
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
                float width = Mathf.Min(launcherWidth, Mathf.Max(1f, Screen.width - 24f));
                return new Rect(Screen.width - width - 12f, 12f, width, 34f);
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
            if (controllerInstalled) controller.Update();
            PartyEditor.UpdateNativeRequest(Close);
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

        private void OpenMenu()
        {
            if (Open || !CanShow || (!TitleScreen && !controller.Available)
                || (controller.Available && !TitleControllerInput.CanOpen)) return;
            focus.Reset();
            pendingFilter = categoryFilter = "";
            visiblePages = null;
            navigationScroll = contentScroll = Vector2.zero;
            focusWindowRequested = true;
            Open = true;
        }

        private void HandleController(TitleMenuCommand command)
        {
            if (!Open) return;
            focus.ControllerMode = true;
            focus.UseNavigation();
            HandleNavigation(command);
        }

        private void HandleNavigation(TitleMenuCommand command)
        {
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
                if (capturingBinding != null) capturingBinding = null;
                else if (expandedChoice >= 0)
                {
                    focus.SelectLabel(expandedChoiceLabel);
                    CollapseChoice();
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
            focus.Handle(command);
        }

        private void HandleKeyboard(Event input)
        {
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

        internal void Close()
        {
            Open = false;
            Toolkit.Cancel();
            focusWindowRequested = false;
            FinishPointer();
            operation = WindowOperation.None;
            CollapseChoice();
            nextCategory = -1;
            lookupPage = selectAfterRepaint = null;
            lookupTarget = null;
            capturingBinding = null;
            focus.Reset();
            SaveLayout();
        }

        internal void Shutdown()
        {
            Close();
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
                pointerOperation = resizeHandle.Contains(input.mousePosition) ? WindowOperation.Resize : WindowOperation.Move;
                operation = WindowOperation.None;
                pointerStartBounds = renderedBounds;
                pointerStart = GUIUtility.GUIToScreenPoint(input.mousePosition);
                pointerControl = id;
                GUIUtility.hotControl = id;
                input.Use();
            }
            else if (pointerOperation != WindowOperation.None && GUIUtility.hotControl == pointerControl)
            {
                if (input.type == EventType.MouseDrag)
                {
                    OffsetBounds(pointerStartBounds, pointerOperation, (GUIUtility.GUIToScreenPoint(input.mousePosition) - pointerStart) / Scale);
                    input.Use();
                }
                else if (input.type == EventType.MouseUp || input.type == EventType.Ignore)
                {
                    if (input.type == EventType.MouseUp)
                        OffsetBounds(pointerStartBounds, pointerOperation, (GUIUtility.GUIToScreenPoint(input.mousePosition) - pointerStart) / Scale);
                    FinishPointer();
                    input.Use();
                }
            }
        }

        internal void Draw(Action drawSettings)
        {
            if (Open && UIOnScreenKeyboardWindow.IsOpen) return;
            if (!Open)
            {
                EnsureStyles();
                bool title = TitleScreen;
                launcherCaption.text = Loc.Get("ui.ie-mod-options");
                launcherBuild.text = title ? BuildLabel : "";
                launcherHint.text = Loc.Get("ui.click-right-stick-to-open");
                // Reserve the hint width even with mouse input so switching devices never moves the target.
                float widest = Mathf.Max(launcherLabel.CalcSize(launcherBuild).x, launcherLabel.CalcSize(launcherHint).x);
                launcherWidth = Mathf.Max(210f, Mathf.Ceil(Mathf.Max(widest, styleSkin.button.CalcSize(launcherCaption).x)) + 8f);
                var launch = LauncherBounds;
                if (!title) InGameHUD.BlockClicksInRect(launch);
                if (GUI.Button(launch, launcherCaption)) OpenMenu();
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
                GUI.Window(0x3629167, bounds, _ => DrawWindow(bounds, drawSettings), Loc.Text(GUIContent.none), GUIStyle.none);
            }
            finally { GUI.matrix = original; }
            if (Open && focusWindowRequested)
            {
                GUI.FocusWindow(0x3629167);
                focusWindowRequested = false;
            }
        }

        private void DrawWindow(Rect bounds, Action drawSettings)
        {
            Event input = Event.current;
            EventType type = input.type;
            if (type == EventType.MouseMove || type == EventType.MouseDown || type == EventType.MouseDrag || type == EventType.ScrollWheel)
                focus.UsePointer();
            if (type == EventType.Layout)
            {
                ApplyLookupPage();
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
                if (compactChange && ModMain.Preferences != null)
                {
                    ModMain.Preferences.CompactMenu = !ModMain.Preferences.CompactMenu;
                    compactChange = false;
                }
                if (Toolkit.Reviewing && !previousReview) contentScroll = Vector2.zero;
                previousReview = Toolkit.Reviewing;
                if (nextCategory >= 0)
                {
                    if (nextCategory != SelectedCategory)
                    {
                        Toolkit.Cancel();
                        ModMain.SettingsTab = nextCategory;
                        focus.SelectLabel(ModMain.SettingsCategories[nextCategory]);
                        focus.ResetScroll();
                        capturingBinding = null;
                        GUIUtility.keyboardControl = 0;
                        CollapseChoice();
                    }
                    nextCategory = -1;
                }
                if (deferredChoice != null)
                {
                    var apply = deferredChoice;
                    deferredChoice = null;
                    try { apply(); }
                    catch (Exception error) { ModMain.FeatureError("controller option choice", error); }
                }
            }

            EnsureStyles();
            float right = bounds.width - Margin;
            float footerTop = bounds.height - 26f;
            bool compact = ModMain.Preferences?.CompactMenu == true || bounds.width < 690f || bounds.height < 525f;
            float helpHeight = compact ? 66f : Mathf.Clamp(bounds.height * 0.17f, 66f, 102f);
            float helpTop = footerTop - helpHeight - 4f;
            float textFactor = Mathf.Clamp01(((ModMain.Preferences?.Toolkit?.Active?.TextPercent ?? 100) - 100) / 30f);
            float compactWidth = Mathf.Min(120f + textFactor * 52f, Mathf.Max(120f, bounds.width - ContentMinimumWidth - 54f));
            float categoryWidth = compact ? compactWidth : Mathf.Clamp(bounds.width * 0.20f, 112f, 174f);
            const float bodyTop = 106f;
            float bodyHeight = Mathf.Max(20f, helpTop - bodyTop - 8f);
            var navigation = new Rect(Margin, bodyTop, categoryWidth, bodyHeight);
            var content = new Rect(navigation.xMax + 10f, bodyTop, Mathf.Max(40f, right - navigation.xMax - 10f), bodyHeight);
            var help = new Rect(Margin, helpTop, right - Margin, helpHeight);
            var close = new Rect(right - 88f, 8f, 88f, 26f);
            var titleBar = new Rect(Margin, 3f, Mathf.Max(1f, close.x - Margin - 4f), 35f);
            var handle = new Rect(bounds.width - 22f, bounds.height - 22f, 22f, 22f);

            HandlePointer(input, bounds, titleBar, handle);
            HandleKeyboard(input);
            if (!Open) return;
            DrawFrame(bounds, navigation, content, help, handle);
            GUI.Label(new Rect(Margin, 7f, titleBar.width, 29f), titleBar.width < 450f ? "The Watcher's Toolkit" : "IE Mod: Definitive Edition — The Watcher's Toolkit", titleStyle);

            focus.BeginPass();
            var previous = OptionsGui.Focus;
            bool wrap = GUI.skin.label.wordWrap;
            OptionsGui.Focus = focus;
            GUI.skin.label.wordWrap = true;
            try
            {
                focus.SetPane(OptionsPane.Toolbar, new Rect(0, 0, bounds.width, bodyTop));
                GUILayout.BeginArea(close);
                bool closeRequested;
                try { closeRequested = OptionsGui.Button("Close", GUILayout.Height(24f)); }
                finally { GUILayout.EndArea(); }
                if (closeRequested) { Close(); return; }
                DrawToolbar(new Rect(Margin, 40f, right - Margin, 61f));
                DrawCategories(navigation);
                DrawContent(content, drawSettings);
                focus.EndPass();
                if (type == EventType.Repaint && selectAfterRepaint != null)
                {
                    if (CategoryIndex(selectAfterRepaint) == SelectedCategory) focus.SelectLabel(selectAfterRepaint);
                    selectAfterRepaint = null;
                }
                DrawHelp(help);
            }
            finally
            {
                if (type == EventType.Layout) focus.ClearPending();
                GUI.skin.label.wordWrap = wrap;
                OptionsGui.Focus = previous;
            }
            GUI.Label(new Rect(Margin, footerTop, right - Margin - 18f, 22f), Loc.Text(layoutSaveNotice ?? BuildLabel), footerStyle);
        }

        private void DrawToolbar(Rect rect)
        {
            GUILayout.BeginArea(rect);
            try
            {
                GUILayout.BeginHorizontal();
                try
                {
                    if (OptionsGui.Button("Move Window")) operation = WindowOperation.Move;
                    if (OptionsGui.Button("Resize Window")) operation = WindowOperation.Resize;
                    if (OptionsGui.Button("Reset Window Layout"))
                    {
                        operation = WindowOperation.None;
                        if (layout.Reset()) MarkLayoutChanged();
                    }
                }
                finally { GUILayout.EndHorizontal(); }
                GUILayout.BeginHorizontal();
                try
                {
                    var opacity = new GUIContent(Loc.Format("ui.background-opacity-0", (object)(WindowOpacity)));
                    float labelWidth = Mathf.Clamp(Mathf.Ceil(GUI.skin.label.CalcSize(opacity).x) + 8f, 172f, Mathf.Max(172f, rect.width - 100f));
                    GUILayout.Label(opacity, GUILayout.Width(labelWidth));
                    float value = OptionsGui.SteppedSlider("Window opacity", WindowOpacity, OptionsWindowLayout.MinimumOpacity,
                        OptionsWindowLayout.MaximumOpacity, OptionsWindowLayout.OpacityStep, GUILayout.MaxWidth(185f));
                    if (layout.SetOpacity(value)) MarkLayoutChanged();
                    if (operation != WindowOperation.None)
                        GUILayout.Label((operation == WindowOperation.Move ? Loc.Get("ui.move-use-arrows-or-d-pad-then-confirm-or-back") : Loc.Get("ui.resize-use-arrows-or-d-pad-then-confirm-or-back")), footerStyle);
                    else if (focus.KeyboardEntry)
                        GUILayout.Label(Loc.Get("ui.use-the-keyboard-to-type-then-apply-the-field"), footerStyle);
                }
                finally { GUILayout.EndHorizontal(); }
            }
            finally { GUILayout.EndArea(); }
        }

        private void DrawCategories(Rect rect)
        {
            focus.SetPane(OptionsPane.Categories, rect);
            navigationScroll = focus.AdjustScroll(navigationScroll, OptionsPane.Categories);
            GUILayout.BeginArea(rect);
            try
            {
                float buttonWidth = rect.width - 30f;
                navigationScroll = GUILayout.BeginScrollView(navigationScroll, false, true,
                    GUIStyle.none, GUI.skin.verticalScrollbar, GUILayout.Width(rect.width), GUILayout.Height(rect.height));
                try
                {
                    if (ModMain.Preferences != null)
                    {
                        bool pinned = (ModMain.Preferences.PinnedPages & (1 << SelectedCategory)) != 0;
                        string pin = pinned ? "Unpin this page" : "Pin this page";
                        if (OptionsGui.StyledButton(pin, "menu.pin", pin, categoryStyle, GUILayout.Width(buttonWidth))) pinChange = SelectedCategory;
                        string density = ModMain.Preferences.CompactMenu ? "Standard layout" : "Compact layout";
                        if (OptionsGui.StyledButton(density, "menu.layout", density, categoryStyle, GUILayout.Width(buttonWidth))) compactChange = true;
                    }
                    GUILayout.Label(Loc.Text("Find a page"),GUILayout.Width(buttonWidth));
                    pendingFilter = OptionsGui.PathField("menu.filter",pendingFilter,GUILayout.Width(buttonWidth)) ?? "";
                    if (pendingFilter.Length>64) pendingFilter=pendingFilter.Substring(0,64);
                    if (categoryFilter.Length!=0 && OptionsGui.StyledButton("Clear search","menu.filter.clear","Clear search",categoryStyle,GUILayout.Width(buttonWidth)))
                        pendingFilter="";
                    foreach (int index in PageOrder())
                    {
                        string category = ModMain.SettingsCategories[index];
                        Color previous = GUI.backgroundColor;
                        if (index == SelectedCategory) GUI.backgroundColor = new Color(0.95f, 0.76f, 0.47f, 1f);
                        try
                        {
                            float height = Mathf.Max(26f, categoryStyle.CalcHeight(new GUIContent(Loc.Text(category)), buttonWidth));
                            if (OptionsGui.StyledButton(category, category, category, categoryStyle,
                                GUILayout.Width(buttonWidth), GUILayout.Height(height))) nextCategory = index;
                        }
                        finally { GUI.backgroundColor = previous; }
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
                    GUILayout.BeginVertical(GUILayout.MinWidth(ContentMinimumWidth));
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
            string description = ActiveHelpDescription;
            GUI.Label(new Rect(rect.x + 10f, rect.y + 4f, rect.width - 20f, 25f),
                (description == null ? Loc.Get("ui.setting-help") : Loc.Text(ActiveHelpLabel)), helpStyle);
            GUI.Label(new Rect(rect.x + 10f, rect.y + 27f, rect.width - 20f, rect.height - 28f),
                Loc.Text(description ?? "Hover over a setting or navigate to it for more information."), helpStyle);
        }

        private void DrawFrame(Rect bounds, Rect navigation, Rect content, Rect help, Rect handle)
        {
            if (Event.current.type != EventType.Repaint) return;
            var area = new Rect(0f, 0f, bounds.width, bounds.height);
            var background = WindowColor;
            background.a = WindowOpacity / 100f;
            Fill(area, background);
            Fill(new Rect(0f, 0f, bounds.width, 2f), Gold);
            Fill(new Rect(0f, 39f, bounds.width, 1f), Gold);
            Fill(new Rect(navigation.xMin, navigation.yMin, 1f, navigation.height), Gold);
            Fill(new Rect(content.xMin - 5f, content.yMin, 1f, content.height), Gold);
            Fill(new Rect(help.xMin, help.yMin, 2f, help.height), HelpText);
            for (int line = 0; line < 3; line++)
                Fill(new Rect(handle.x + 5f + 4f * line, handle.y + 15f - 4f * line, 12f - 4f * line, 2f), Gold);
        }

        private static void Fill(Rect rect, Color color)
        {
            var previous = GUI.color;
            try
            {
                GUI.color = color;
                GUI.DrawTexture(rect, Texture2D.whiteTexture);
            }
            finally { GUI.color = previous; }
        }

        private float DrawLauncherLine(Rect launch, float y, GUIContent text, float minimum)
        {
            float height = Mathf.Max(minimum, Mathf.Ceil(launcherLabel.CalcHeight(text, launch.width)));
            GUI.Label(new Rect(launch.x, y, launch.width, height), text, launcherLabel);
            return y + height;
        }

        private void EnsureStyles()
        {
            if (ReferenceEquals(styleSkin, GUI.skin) && titleStyle != null) return;
            styleSkin = GUI.skin;
            launcherLabel = new GUIStyle(styleSkin.label)
            {
                alignment = TextAnchor.MiddleCenter, wordWrap = true, fixedHeight = 0f,
                fixedWidth = 0f, contentOffset = Vector2.zero
            };
            titleStyle = new GUIStyle(styleSkin.label) { fontSize = 17, wordWrap = false };
            titleStyle.normal.textColor = WarmText;
            helpStyle = new GUIStyle(styleSkin.label) { wordWrap = true };
            helpStyle.normal.textColor = HelpText;
            footerStyle = new GUIStyle(styleSkin.label) { wordWrap = true };
            footerStyle.normal.textColor = WarmText;
            categoryStyle = new GUIStyle(styleSkin.button) { wordWrap = true, fixedHeight = 0f };
        }

        internal static void DrawChoice(string label, int selected, string[] values, Action<int> changed, int identity)
        {
            string current = selected >= 0 && selected < values.Length ? values[selected] : "Choose";
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.Text(label), GUILayout.Width(180f));
            if (OptionsGui.ChoiceButton(Loc.Text(current) + "  ▾", label, GUILayout.MinWidth(240f)))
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
                    if (!OptionsGui.ChoiceButton(choice == selected ? "✓  " + Loc.Text(values[choice]) : values[choice], label + ": " + values[choice], label)) continue;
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
