using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using NewIEMod.Core;
using UnityEngine;
#if BEPINEX
using BepInEx;
#else
using UnityModManagerNet;
#endif

namespace NewIEMod
{
    public static class ModMain
    {
        public const string OwnerId = "NewIEMod.Diagnostics";
        private static OwnedPatchSession session;
#if !BEPINEX
        private static UnityModManager.ModEntry entry;
#endif
        private static string installationPath;
        private static Action<string> writeLog;
        private static int observations;
        private static string status = "Not loaded";
        private const string BlockedShortcut = "ui.shortcut-blocked-0";
        private static string blockedAction;
        private static Settings settings;
        private static int settingsTab;
        internal static readonly string[] SettingsCategories = {
            "Controls", "Shortcuts", "Interface", "Inventory", "Characters", "Disposition", "Progression",
            "Spells", "Abilities", "Wizard", "Combat", "Console", "Tools"
#if BEPINEX
            , "Profiles", "Items", "Party editor", "World", "Journal", "Caed Nua"
#endif
        };
#if BEPINEX
        internal static int SettingsTab { get { return settingsTab; } set { settingsTab = value; } }
#endif
        private static Vector2 advancedScroll;
        private static UISettings guiUiDraft, guiUiSource;
        private static readonly HashSet<string> reportedErrors = new HashSet<string>();
        public static Settings Preferences { get { return settings; } }
        internal static bool Active { get { return session != null && session.Active; } }

#if !BEPINEX
        public static bool Load(UnityModManager.ModEntry modEntry)
        {
            if (modEntry == null || session != null) return false;
            entry = modEntry;
            if (!Initialize(modEntry.Path, modEntry.Logger.Log, () => UnityModManager.ModSettings.Load<Settings>(modEntry)))
            {
                entry = null;
                return false;
            }
            modEntry.OnToggle = OnToggle;
            modEntry.OnUnload = OnUnload;
            modEntry.OnGUI = OnGUI;
            modEntry.OnSaveGUI = item => SaveSettings();
            modEntry.OnFixedGUI = item => ShortcutFeatures.DrawFeedback();
            modEntry.OnUpdate = (item, delta) => Tick();
            return true;
        }
#else
        internal static bool LoadBepInEx(string path, Action<string> logger)
        {
            return Initialize(path, logger, () => Settings.Read(path));
        }
#endif

        private static bool Initialize(string path, Action<string> logger, Func<Settings> loadSettings)
        {
            if (session != null) return false;
            installationPath = path;
            writeLog = logger;
            try
            {
                var target = VerifyRuntime();
#if BEPINEX
                string storefront = Compatibility.RuntimeName(target.Module.ModuleVersionId);
                string coexistence = Compatibility.UsesUmmCoexistence ? " with Unity Mod Manager coexistence" : "";
                Log("Verified " + storefront + " game profile" + coexistence + ".");
#endif
                UtilityFeatures.Initialize();
                HotkeyShutdownFeatures.Initialize();
                AppearanceFeatures.Initialize();
                CircleWidthFeatures.Initialize();
                DebugTools.Initialize();
                GameplayToolsFeatures.Initialize();
                ScoutingFeatures.Initialize();
                MovementFeatures.Initialize();
                CameraFeatures.Initialize();
                AutosaveFeatures.Initialize();
                TimeFeatures.Initialize();
                ShortcutFeatures.Initialize();
                UIFeatures.Initialize(path);
                InventoryFeatures.Initialize();
                CharacterFeatures.Initialize(path);
                DispositionFeatures.Initialize(path);
                ProgressionFeatures.Initialize(path);
                SpellFeatures.Initialize(path);
                AbilityFeatures.Initialize(path, Log);
                WizardFeatures.Initialize(path);
                CombatFeatures.Initialize();
                AbilityUseFeatures.Initialize();
                ConsoleRegistration.Initialize(path);
                AchievementFeatures.Initialize();
                CheatFeatures.Initialize();
                settings = loadSettings();
#if BEPINEX
                if (settings.Toolkit == null) settings.Toolkit = new ToolkitSettings();
                if (settings.Stronghold == null) settings.Stronghold = new StrongholdSettings();
                settings.Toolkit.Validate();
                settings.Stronghold.Validate();
                if (settings.PartyFeatures == null) settings.PartyFeatures = new PartyFeatureSettings();
                settings.PartyFeatures.Validate();
                Toolkit.Initialize(path);
#endif
                if (settings.Shortcuts == null) settings.Shortcuts = new ShortcutSettings();
                if (settings.UI == null) settings.UI = new UISettings();
                if (settings.Inventory == null) settings.Inventory = new InventorySettings();
                if (settings.Characters == null) settings.Characters = new CharacterSettings();
                if (settings.Disposition == null) settings.Disposition = new DispositionSettings();
                if (settings.Progression == null) settings.Progression = new ProgressionSettings();
                if (settings.Spells == null) settings.Spells = new SpellSettings();
                if (settings.Abilities == null) settings.Abilities = new AbilitySettings();
                if (settings.Wizard == null) settings.Wizard = new WizardSettings();
                if (settings.Combat == null) settings.Combat = new CombatSettings();
                if (settings.Scouting == null) settings.Scouting = new ScoutingSettings();
                if (settings.AbilityUse == null) settings.AbilityUse = new AbilityUseSettings();
                if (settings.Console == null) settings.Console = new ConsoleSettings();
                if (settings.GameplayTools == null) settings.GameplayTools = new GameplayToolsSettings();
                settings.Shortcuts.Validate();
                settings.UI.MigrateBundledArtwork();
                settings.UI.Validate();
                settings.Inventory.Validate();
                settings.Characters.Validate();
                settings.Disposition.Validate();
                settings.Progression.Validate();
                settings.Spells.Validate();
                settings.Abilities.Validate();
                settings.Wizard.Validate();
                settings.Combat.Validate();
                settings.Scouting.Validate();
                settings.AbilityUse.Validate();
                settings.Console.Validate();
                settings.GameplayTools.Validate();
#if !BEPINEX
                settings.MigrateLegacyUtilities(System.IO.Path.Combine(path, "Settings.xml"));
#endif
                UIFeatures.SetLayoutSaveHandler(value => { if (!ConfigureUI(value)) throw new InvalidOperationException("Layout save was refused; editor remains open."); SaveSettings(); });
                session = new OwnedPatchSession(OwnerId, target, typeof(ModMain).GetMethod("ObserveLevelLoaded", BindingFlags.Static | BindingFlags.NonPublic));
                observations = 0;
                status = "Compatible baseline; mod disabled";
                Log(status);
                return true;
            }
            catch (Exception error)
            {
                try { DebugTools.Shutdown(); } catch (Exception cleanup) { error = new AggregateException(error, cleanup); }
                try { GameplayToolsFeatures.Disable(); } catch (Exception cleanup) { error = new AggregateException(error, cleanup); }
                try { CircleWidthFeatures.Shutdown(); } catch (Exception cleanup) { error = new AggregateException(error, cleanup); }
                try { UIFeatures.Shutdown(); } catch (Exception cleanup) { error = new AggregateException(error, cleanup); }
                try { return ReportFailure("ui.compatibility-check-refused-this-candidate-0", error); }
                finally
                {
                    UIFeatures.SetLayoutSaveHandler(null);
                    session = null;
                    installationPath = null;
                    settings = null;
                    writeLog = null;
                }
            }
        }

        internal static void Tick()
        {
#if BEPINEX
            WatcherViewport.Tick();
            WatcherCompanionEdits.Tick();
            try { Toolkit.Tick(); } catch (Exception failure) { FeatureError("party helpers", failure); }
            try { WorldEditor.Update(); } catch (Exception failure) { FeatureError("travel", failure); }
            try { PartyFeatures.Update(); } catch (Exception failure) { FeatureError("party features", failure); }
#endif
            try { ScoutingFeatures.Tick(); } catch (Exception failure) { FeatureError("scouting awareness", failure); }
            MovementFeatures.Tick();
            AppearanceFeatures.PruneDestroyedCapes();
            try { CircleWidthFeatures.Tick(); } catch (Exception failure) { FeatureError("circle width", failure); }
            try { DebugTools.Tick(); } catch (Exception failure) { FeatureError("debug tools", failure); }
            try { UIFeatures.Tick(); } catch (Exception failure) { FeatureError("interface refresh", failure); }
            try { InventoryFeatures.Tick(); } catch (Exception failure) { FeatureError("inventory refresh", failure); }
            try { ShortcutFeatures.Tick(Active); } catch (Exception failure) { FeatureError("shortcut input", failure); }
            try { CheatFeatures.Tick(Active); } catch (Exception failure) { FeatureError("cheat input", failure); }
        }

        internal static void SaveSettings()
        {
#if BEPINEX
            settings.Write(installationPath);
#else
            settings.Save(entry);
#endif
        }

        private static RuntimeFileGuard movementFiles;

        private static MethodInfo VerifyRuntime() { return CheckRuntime(null); }

        private static MethodInfo CheckRuntime(RuntimeFileGuard files)
        {
            if (IntPtr.Size != 8) throw new InvalidOperationException("The supported game process is x64.");
            // One fresh inventory per verification. Never reuse a previous assembly list.
            var libraries = AppDomain.CurrentDomain.GetAssemblies()
                .ToLookup(a => a.GetName().Name, StringComparer.OrdinalIgnoreCase);
#if BEPINEX
            HostSafety.VerifyLoadedPair(installationPath, files, libraries);
            VerifyLibrary(files, typeof(BaseUnityPlugin).Assembly, "BepInEx", new Version(5, 4, 23, 6), "780F175821781C14FDC349BF214603B7BAB594AC556AECB1F6679B80248133F0");
            VerifyLibrary(files, typeof(HarmonyLib.Harmony).Assembly, "0Harmony", new Version(2, 9, 0, 0), "1A21CC03424FC82C3DD1346905D16494536B9595AE4162228D99FB7C285C1031");
            if (libraries["0Harmony"].Count() != 1 || !ReferenceEquals(libraries["0Harmony"].Single(), typeof(HarmonyLib.Harmony).Assembly))
                throw new InvalidOperationException("The BepInEx build requires exactly one loaded HarmonyX assembly.");
            var managers = libraries["UnityModManager"].ToArray();
            if (managers.Length > 1)
                throw new InvalidOperationException("More than one Unity Mod Manager assembly is loaded.");
#else
            VerifyLibrary(files, typeof(HarmonyLib.Harmony).Assembly, "0Harmony", new Version(2, 2, 2, 0), "9611251F080E4855CD9D5FA54B5E56034DF25B70B374C49BA09550B08A1BF875");
            VerifyLibrary(files, typeof(UnityModManager).Assembly, "UnityModManager", new Version(0, 32, 5, 0), "766C60E035F5B3A9A46FD3C523A831B468B0FF4D1AFE27840423812279D58486");
#endif
            var root = System.IO.Directory.GetParent(Application.dataPath).FullName;
            var assemblies = libraries["Assembly-CSharp"].ToArray();
            if (assemblies.Length != 1) throw new InvalidOperationException("Expected exactly one loaded game assembly.");
#if BEPINEX
            return managers.Length == 1
                ? Compatibility.VerifyUmmCoexistence(assemblies[0], root, managers[0], files)
                : Compatibility.VerifyRuntime(assemblies[0], root, files);
#else
            var failures = Compatibility.CheckFiles(root);
            if (failures.Count != 0) throw new InvalidOperationException(String.Join("; ", failures));
            return Compatibility.ResolveLoadedTarget(assemblies[0], root);
#endif
        }

        private static void VerifyLibrary(RuntimeFileGuard files, Assembly assembly, string name, Version version, string hash)
        {
            var identity = assembly.GetName();
            if (identity.Name != name || identity.Version != version || RuntimeFileGuard.Digest(assembly.Location, files) != hash)
                throw new InvalidOperationException("Unsupported runtime dependency: " + name + ". Use the preserved profile-selected library.");
        }

#if !BEPINEX
        private static bool OnToggle(UnityModManager.ModEntry modEntry, bool enabled) { return SetEnabled(enabled); }
#endif

        internal static bool SetEnabled(bool enabled)
        {
            if (session == null) return false;
            bool wasActive = session.Active;
            bool runtimeVerified = !enabled;
#if BEPINEX
            if (!enabled && wasActive && !PartyFeatures.CanDisable())
            {
                status = Loc.Text("Reduce the active party to six or fewer, save, then return to the main menu before disabling IE Mod.");
                return false;
            }
#endif
            try
            {
                if (enabled)
                {
                    EnableVerified(ref runtimeVerified);
                }
                else
                {
                    DisableAll();
                }
                status = enabled ? "Mod enabled" : "Mod disabled";
                Log(status);
                return true;
            }
            catch (Exception error)
            {
                error = RecoverPatchTransition(error, wasActive && runtimeVerified);
                return ReportFailure("ui.mod-transition-failed-0", error);
            }
        }

        private static void EnableVerified(ref bool runtimeVerified)
        {
            runtimeVerified = false;
            ReleaseMovementFiles();
            var candidate = new RuntimeFileGuard();
            try
            {
                CheckRuntime(candidate);
                candidate.Seal();
                movementFiles = candidate;
            }
            catch { candidate.Dispose(); throw; }
            runtimeVerified = true;
            session.Enable();
            ApplyPreferences();
            MovementFeatures.Prepare();
        }

        private static void ReleaseMovementFiles()
        {
            var prior = movementFiles;
            movementFiles = null;
            if (prior != null) prior.Dispose();
        }

        private static Exception RecoverPatchTransition(Exception failure, bool restoreActive, Settings previous = null)
        {
            try { DisableAll(); }
            catch (Exception cleanup) { return new AggregateException(failure, cleanup); }
            finally { if (previous != null) settings = previous; }
            if (!restoreActive) return failure;

            try
            {
                bool runtimeVerified = false;
                EnableVerified(ref runtimeVerified);
            }
            catch (Exception rollback)
            {
                try { DisableAll(); }
                catch (Exception cleanup) { return new AggregateException(failure, rollback, cleanup); }
                return new AggregateException(failure, rollback);
            }
            return failure;
        }

#if !BEPINEX
        private static bool OnUnload(UnityModManager.ModEntry modEntry) { return Unload(); }
#endif

        internal static bool Unload(bool keepHotkeyGuardUntilExit = false)
        {
            if (session == null) return true;
            if (keepHotkeyGuardUntilExit)
            {
                try { DisableAll(true); }
                catch (Exception failure) { FeatureError("shutdown", failure); return false; }
            }
            else if (!SetEnabled(false)) return false;
            try { DebugTools.Shutdown(); UIFeatures.Shutdown(); }
            catch (Exception failure) { FeatureError("interface shutdown", failure); return false; }
#if !BEPINEX
            entry.OnToggle = null;
            entry.OnUnload = null;
            entry.OnGUI = null;
            entry.OnSaveGUI = null;
            entry.OnUpdate = null;
            entry.OnFixedGUI = null;
            entry = null;
#endif
            UIFeatures.SetLayoutSaveHandler(null);
            session = null;
            settings = null;
            installationPath = null;
            writeLog = null;
            status = "Unloaded";
            return true;
        }
        private static void DisableAll(bool keepHotkeyGuardUntilExit = false)
        {
            var errors = new List<Exception>();
            foreach (Action cleanup in new Action[] {
                ShortcutFeatures.Reset,
                () => CheatFeatures.Apply(settings == null ? new ConsoleSettings() : settings.Console, false),
                () => AchievementFeatures.Apply(settings == null ? new ConsoleSettings() : settings.Console, false),
                ConsoleRegistration.Disable,
                () => DebugTools.Apply(false),
#if BEPINEX
                () => ConsoleReview.Cancel(),
                WatcherViewport.Disable,
                WatcherCompanionEdits.Disable,
                Toolkit.Disable,
                PartyFeatures.Disable,
                DetectionFeatures.Disable,
                StrongholdPanel.Disable,
#endif
                GameplayToolsFeatures.Disable,
                CircleWidthFeatures.Shutdown,
                () => UIFeatures.Apply(settings == null ? new UISettings() : settings.UI, false),
                InventoryFeatures.Disable,
                CharacterFeatures.Disable,
                DispositionFeatures.Disable,
                ProgressionFeatures.Disable,
                SpellFeatures.Remove,
                AbilityFeatures.Remove,
                WizardFeatures.Disable,
                AbilityUseFeatures.Disable,
                CombatFeatures.Disable,
                ScoutingFeatures.Disable,
                () => { if (!keepHotkeyGuardUntilExit) HotkeyShutdownFeatures.Apply(false); },
                () => UtilityFeatures.Apply(false, false),
                MovementFeatures.Shutdown,
                ReleaseMovementFiles,
                () => { if (session != null) session.Disable(); }
            })
                try { cleanup(); } catch (Exception failure) { errors.Add(failure); }
            if (errors.Count != 0) throw new AggregateException("One or more feature owners could not be disabled.", errors);
        }

        private static void ObserveLevelLoaded()
        {
            // Observer exceptions must never escape into the game or its save/level logic.
            foreach (var refresh in new KeyValuePair<string, Action>[] {
#if BEPINEX
                new KeyValuePair<string, Action>("command review", () => ConsoleReview.Cancel()),
                new KeyValuePair<string, Action>("toolkit", Toolkit.Reset),
#endif
                new KeyValuePair<string, Action>("appearance", AppearanceFeatures.RefreshLoadedWorld),
                new KeyValuePair<string, Action>("circle width", CircleWidthFeatures.RefreshLoadedWorld),
                new KeyValuePair<string, Action>("debug tools", DebugTools.Tick),
                new KeyValuePair<string, Action>("inventory", InventoryFeatures.RefreshLoadedWorld),
                new KeyValuePair<string, Action>("characters", CharacterFeatures.RefreshLoadedWorld),
#if BEPINEX
                new KeyValuePair<string, Action>("companion records", WatcherCompanionEdits.LevelReady),
#endif
                new KeyValuePair<string, Action>("abilities", AbilityFeatures.RefreshLoadedWorld),
                new KeyValuePair<string, Action>("interface", UIFeatures.Tick) })
                try { refresh.Value(); } catch (Exception failure) { FeatureError("level-load " + refresh.Key + " refresh", failure); }
            Log("Level load observed (" + Interlocked.Increment(ref observations) + ").");
        }

#if !BEPINEX
        private static void OnGUI(UnityModManager.ModEntry modEntry) { DrawSettings(); }
#endif

        internal static string LocalizationLanguage { get { return settings.LocalizationLanguage; } }

        // The selected language can change while an earlier conflict is still visible.
        private static string DisplayStatus()
        {
            if (status != BlockedShortcut) return Loc.Text(status);
            string action = blockedAction == "IE Mod options shortcut" ? Loc.Get("ui.ie-mod-options") : Loc.Text(blockedAction);
            return Loc.Format(BlockedShortcut, (object)action);
        }

        internal static void DrawSettings()
        {
#if !BEPINEX
            GUILayout.Label(Loc.Get("ui.new-ie-mod-modern-recreation"));
            GUILayout.Label(Loc.Get("ui.options-start-with-game-defaults-changes-take-effect-while"));
            settingsTab = OptionsGui.Tabs(settingsTab, SettingsCategories, 4);
#endif
            GUILayout.Label(DisplayStatus());
#if BEPINEX
            if (settingsTab >= 13) { Toolkit.Draw(settingsTab); return; }
            if ((settingsTab == 4 || settingsTab == 11 || settingsTab == 12) && Toolkit.DrawPending(settingsTab)) return;
            if (settingsTab == 0)
            {
                if (Loc.Language != "en" && OptionsGui.Button("English [EN]")) settings.LocalizationLanguage = "en";
                DrawLanguage();
            }
#endif
            if (settingsTab != 0)
            {
                var draft = settings.Clone();
                advancedScroll = OptionsGui.BeginScrollView(advancedScroll, GUILayout.MaxHeight(400f));
                if (settingsTab == 1 && ShortcutFeatures.DrawSettings(draft.Shortcuts)) ConfigureShortcuts(draft.Shortcuts);
                if (settingsTab == 2)
                {
#if BEPINEX
                    WatcherViewport.Draw(settings);
#endif
                    if (guiUiDraft == null || !ReferenceEquals(guiUiSource, settings.UI)) { guiUiSource = settings.UI; guiUiDraft = settings.UI.Clone(); }
                    if (UIFeatures.DrawSettings(guiUiDraft) && ConfigureUI(guiUiDraft)) guiUiSource = settings.UI;
                }
                if (settingsTab == 3)
                {
                    bool previousChanged = GUI.changed; GUI.changed = false;
                    InventoryFeatures.DrawSettings(draft.Inventory);
                    bool changed = GUI.changed; GUI.changed |= previousChanged;
                    if (changed) ConfigureInventory(draft.Inventory);
                }
                if (settingsTab == 4) CharacterFeatures.DrawUI(value => ConfigureCharacters(value));
                if (settingsTab == 5) DispositionFeatures.DrawUI(value => ConfigureDisposition(value));
                if (settingsTab == 6) ProgressionFeatures.DrawUI(value => ConfigureProgression(value));
                if (settingsTab == 7) SpellFeatures.DrawUI(value => ConfigureSpells(value));
                if (settingsTab == 8) AbilityFeatures.DrawUI(value => ConfigureAbilities(value));
                if (settingsTab == 9) WizardFeatures.DrawUI(value => ConfigureWizard(value));
                if (settingsTab == 10)
                {
                    CombatFeatures.DrawUI(value => ConfigureCombat(value));
                    AbilityUseFeatures.DrawUI(value => ConfigureAbilityUse(value));
                }
                if (settingsTab == 11) CheatFeatures.DrawUI(value => ConfigureConsole(value));
                if (settingsTab == 12)
                {
                    GameplayToolsFeatures.DrawUI(settings.GameplayTools, value => ConfigureGameplayTools(value));
                    DebugTools.DrawUI();
                }
                OptionsGui.EndScrollView();
#if !BEPINEX
                GUILayout.Label(Loc.Get("ui.use-the-manager-s-save-button-to-retain-preferences"));
#endif
                GUILayout.Label(Loc.Format("ui.completed-level-loads-observed-0", (object)(Volatile.Read(ref observations))));
                return;
            }
            advancedScroll = OptionsGui.BeginScrollView(advancedScroll, GUILayout.MaxHeight(400f));
            bool circles = OptionsGui.Toggle(settings.AlwaysShowCircles, "Always show eligible selection circles");
            bool audio = OptionsGui.Toggle(settings.BackgroundAudio, "Keep game audio playing in the background");
            DrawChoice("Selection circle width", settings.LegacyUtility.CustomCircleWidth ? 1 : 0,
                new[] { "Game default", "Custom width" },
                value => ChangeLegacyUtility(draft => draft.CustomCircleWidth = value == 1), 909);
            if (settings.LegacyUtility.CustomCircleWidth)
            {
                GUILayout.Label(Loc.Format("ui.selection-and-engagement-ring-width-0-game-units", (object)(settings.LegacyUtility.CircleWidth.ToString("0.###"))));
                float sliderWidth = Mathf.Clamp(settings.LegacyUtility.CircleWidth, 0.005f, 0.2f);
                float ringWidth = OptionsGui.HorizontalSlider("Selection and engagement ring width", sliderWidth, 0.005f, 0.2f);
                if (Math.Abs(ringWidth - sliderWidth) > 0.00001f)
                    ChangeLegacyUtility(draft => draft.CircleWidth = ringWidth);
                GUILayout.Label(Loc.Get("ui.applies-to-current-and-newly-created-huds-game-default-res"));
            }
            DrawChoice("Selection circle palette", (int)settings.LegacyUtility.CirclePalette,
                new[] { "Game default", "Modern blue", "Original IE Mod azure", "Original IE Mod cyan", "IE Mod Rewrite colors" },
                value => ChangeLegacyUtility(draft => draft.CirclePalette = (CirclePaletteMode)value), 901);
            if (settings.LegacyUtility.CirclePalette == CirclePaletteMode.RewriteFriendly)
                DrawChoice("Friendly circle color", (int)settings.LegacyUtility.FriendlyColor,
                    new[] { "Green", "Yellow", "Blue", "Cyan", "Magenta", "White", "Orange", "Purple" },
                    value => ChangeLegacyUtility(draft => draft.FriendlyColor = (RewriteCircleColor)value), 902);
            if (settings.LegacyUtility.CirclePalette == CirclePaletteMode.OriginalAzure || settings.LegacyUtility.CirclePalette == CirclePaletteMode.OriginalIECyan)
                GUILayout.Label(Loc.Get("ui.original-palettes-recolor-friendly-npc-circles-party-circl"));
            bool capes = OptionsGui.Toggle(settings.HideCapes, "Hide cape meshes (equipment remains equipped)");
            bool walk = OptionsGui.Toggle(settings.WalkOutsideCombat, "Walk outside combat");
            bool scout = OptionsGui.Toggle(settings.FastScouting, "Scout at the character's running speed outside combat");
            ScoutingFeatures.DrawUI(value => ConfigureScouting(value));
            bool shake = OptionsGui.Toggle(settings.SuppressCameraShake, "Suppress camera shake");
            bool zoom = OptionsGui.Toggle(settings.ExtendedCameraZoom, "Extend narrower zoom limits to cover 0.5–2.0");
            if (GameState.Option != null && GameState.Option.MinZoom <= CameraFeatures.ExtendedMinimum && GameState.Option.MaxZoom >= CameraFeatures.ExtendedMaximum)
                GUILayout.Label(Loc.Get("ui.current-game-zoom-limits-already-cover-this-range"));
            DrawChoice("Reset zoom", (int)settings.LegacyUtility.ZoomReset, new[] { "Game default", "Custom zoom" },
                value => ChangeLegacyUtility(draft => draft.ZoomReset = (ResetZoomMode)value), 903);
            if (settings.LegacyUtility.ZoomReset == ResetZoomMode.Custom)
            {
                GUILayout.Label(Loc.Format("ui.reset-zoom-value-0", (object)(settings.LegacyUtility.ResetZoom.ToString("0.00"))));
                float reset = OptionsGui.HorizontalSlider("Reset zoom value", settings.LegacyUtility.ResetZoom, CameraFeatures.ExtendedMinimum, CameraFeatures.ExtendedMaximum);
                if (Math.Abs(reset - settings.LegacyUtility.ResetZoom) > 0.0001f) ChangeLegacyUtility(draft => draft.ResetZoom = reset);
                GUILayout.Label(Loc.Get("ui.uses-the-game-s-reset-zoom-control-the-camera-still-enforc"));
            }
            DrawChoice("Ctrl fast / slow speed", (int)settings.LegacyUtility.GameSpeed, new[] { "Game default", "Historical 5× fast / 0.16× slow" },
                value => ChangeLegacyUtility(draft => draft.GameSpeed = (HistoricalSpeedMode)value), 904);
            if (settings.LegacyUtility.GameSpeed == HistoricalSpeedMode.ControlExtreme)
                GUILayout.Label(Loc.Get("ui.hold-ctrl-while-using-the-game-s-fast-or-slow-control-expl"));
            DrawChoice("Area-transition autosaves", (int)settings.TransitionAutosave,
                new[] { "Game default", "Before every transition", "Disable transition autosaves (preserve Trial of Iron)",
                    "After transition — at least 15 minutes", "After transition — at least 30 minutes", "Before transition — at least 15 minutes",
                    "Before transition — at least 30 minutes", "Historical disable autosaves (includes Trial of Iron)" },
                value => ConfigureAutosave((TransitionAutosavePolicy)value), 905);
            if (settings.TransitionAutosave == TransitionAutosavePolicy.LegacyDisableAutosave)
                GUILayout.Label(Loc.Get("ui.this-also-disables-automatic-trial-of-iron-saves-explicit"));
            else
                GUILayout.Label(Loc.Get("ui.trial-of-iron-retains-game-behavior-timed-choices-use-real"));
            GUILayout.Label(Loc.Get("ui.exploration-speed-pause-cutscenes-and-combat-retain-game-s"));
            var speedPresets = new[] { 0.5f, 1f, 1.5f, 2f };
            int speedChoice = Array.IndexOf(speedPresets, settings.ExplorationSpeed);
            DrawChoice("Exploration speed", speedChoice < 0 ? 4 : speedChoice,
                new[] { "0.5×", "1×", "1.5×", "2×", "Current: " + settings.ExplorationSpeed.ToString("0.00") + "×" },
                value => { if (value < speedPresets.Length) ConfigureExplorationSpeed(speedPresets[value]); }, 906);
            if (circles != settings.AlwaysShowCircles || audio != settings.BackgroundAudio || capes != settings.HideCapes || shake != settings.SuppressCameraShake || zoom != settings.ExtendedCameraZoom)
                Configure(circles, audio, settings.BlueFriendlyCircles, capes, walk, scout, shake, zoom, settings.TransitionAutosave, settings.ExplorationSpeed);
            else if (walk != settings.WalkOutsideCombat || scout != settings.FastScouting)
                ConfigureMovement(walk, scout);
            OptionsGui.EndScrollView();
            GUILayout.Label(Loc.Format("ui.completed-level-loads-observed-0", (object)(Volatile.Read(ref observations))));
        }
#if BEPINEX
        private static void DrawLanguage()
        {
            var locales = Loc.Available;
            var values = new List<string>(locales.Count + 2) { "Use game language" };
            string configured = String.IsNullOrWhiteSpace(settings.LocalizationLanguage)
                ? null : LocalizationCatalog.NormalizeLanguage(settings.LocalizationLanguage);
            int selected = 0;
            for (int index = 0; index < locales.Count; index++)
            {
                string code = locales[index];
                values.Add(Loc.LanguageName(code));
                if (String.Equals(configured, code, StringComparison.OrdinalIgnoreCase)) selected = index + 1;
            }
            if (configured != null && selected == 0)
            {
                selected = values.Count;
                values.Add(Loc.LanguageName(configured));
            }
            DrawChoice("IE Mod language", selected, values.ToArray(),
                index => settings.LocalizationLanguage = index == 0 ? null : index <= locales.Count ? locales[index - 1] : configured,
                0x3629168);
            if (configured != null && Loc.Language == "en" && !configured.Split('-')[0].Equals("en", StringComparison.Ordinal))
                GUILayout.Label(Loc.Get("ui.localization-unavailable-using-english"));
        }
#endif

        internal static void DrawChoice(string label, int selected, string[] values, Action<int> changed, int identity)
        {
#if BEPINEX
            BepInExOptions.DrawChoice(label, selected, values, changed, identity);
#else
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.Text(label), GUILayout.Width(180f));
            UnityModManager.UI.PopupToggleGroup(selected, Loc.Choices(values), changed, Loc.Text(label), identity, null, GUILayout.MinWidth(240f));
            GUILayout.EndHorizontal();
#endif
        }
        private static void ChangeLegacyUtility(Action<LegacyUtilitySettings> change)
        {
            var draft = settings.LegacyUtility.Clone(); change(draft); ConfigureLegacyUtilities(draft);
        }

        public static bool ConfigureShortcuts(ShortcutSettings value)
        {
            if (settings == null || value == null) return false;
            try { value.Validate(); settings.Shortcuts = value.Copy(); ShortcutFeatures.Reset(); return true; }
            catch (Exception error) { return ReportFailure("ui.shortcut-change-failed-0", error); }
        }
        public static bool ConfigureUI(UISettings value)
        {
            return settings != null && ConfigureAdvanced(value, settings.Inventory);
        }
        public static bool ConfigureInventory(InventorySettings value)
        {
            return settings != null && ConfigureAdvanced(settings.UI, value);
        }
        public static bool ConfigureCharacters(CharacterSettings value) { return ConfigureReviewedCharacters(value, null); }
        internal static bool ConfigureReviewedCharacters(CharacterSettings value, CharacterStatEntry[] expected)
        {
            if (settings == null || session == null || value == null) return false;
            try
            {
                var requested = value.Clone(); requested.Validate();
                if (session.Active) { VerifyRuntime(); CharacterFeatures.ApplyChecked(requested, true, expected); }
                settings.Characters = requested;
                return true;
            }
            catch (Exception error) { return ReportFailure("ui.character-settings-change-failed-0", error); }
        }
        public static bool ConfigureDisposition(DispositionSettings value)
        {
            if (settings == null || session == null || value == null) return false;
            try
            {
                var requested = value.Clone(); requested.Validate();
                if (session.Active) { VerifyRuntime(); DispositionFeatures.Apply(requested, true); }
                settings.Disposition = requested;
                return true;
            }
            catch (Exception error) { return ReportFailure("ui.disposition-settings-change-failed-0", error); }
        }
        public static bool ConfigureProgression(ProgressionSettings value)
        {
            if (settings == null || session == null || value == null) return false;
            try
            {
                var requested = value.Clone(); requested.Validate();
                if (session.Active) { VerifyRuntime(); ProgressionFeatures.Apply(requested, true); }
                settings.Progression = requested;
                return true;
            }
            catch (Exception error) { return ReportFailure("ui.progression-settings-change-failed-0", error); }
        }
        public static bool ConfigureSpells(SpellSettings value)
        {
            if (settings == null || session == null || value == null) return false;
            try
            {
                var requested = value.Clone(); requested.Validate();
                if (session.Active) { VerifyRuntime(); SpellFeatures.Configure(requested, true); }
                settings.Spells = requested; return true;
            }
            catch (Exception error) { return ReportFailure("ui.spell-settings-change-failed-0", error); }
        }
        public static bool ConfigureAbilities(AbilitySettings value)
        {
            if (settings == null || session == null || value == null) return false;
            try
            {
                var requested = value.Clone(); requested.Validate();
                if (session.Active) { VerifyRuntime(); AbilityFeatures.Configure(requested, true); }
                settings.Abilities = requested; return true;
            }
            catch (Exception error) { return ReportFailure("ui.ability-settings-change-failed-0", error); }
        }
        public static bool ConfigureWizard(WizardSettings value)
        {
            if (settings == null || session == null || value == null) return false;
            try
            {
                var requested = value.Clone(); requested.Validate();
                if (session.Active) { VerifyRuntime(); WizardFeatures.Apply(requested, true); }
                settings.Wizard = requested; return true;
            }
            catch (Exception error) { return ReportFailure("ui.wizard-settings-change-failed-0", error); }
        }
        public static bool ConfigureCombat(CombatSettings value)
        {
            if (settings == null || session == null || value == null) return false;
            try
            {
                var requested = value.Clone(); requested.Validate();
                if (session.Active) { VerifyRuntime(); CombatFeatures.Configure(requested); }
                settings.Combat = requested;
                return true;
            }
            catch (Exception error) { return ReportFailure("ui.combat-settings-change-failed-0", error); }
        }
        public static bool ConfigureScouting(ScoutingSettings value)
        {
            if (settings == null || session == null || value == null) return false;
            try
            {
                var requested = value.Clone(); requested.Validate();
                if (session.Active) { VerifyRuntime(); ScoutingFeatures.Configure(requested); }
                settings.Scouting = requested;
                return true;
            }
            catch (Exception error) { return ReportFailure("ui.scouting-settings-change-failed-0", error); }
        }
        public static bool ConfigureAbilityUse(AbilityUseSettings value)
        {
            if (settings == null || session == null || value == null) return false;
            try
            {
                var requested = value.Clone(); requested.Validate();
                if (session.Active) { VerifyRuntime(); AbilityUseFeatures.Configure(requested); }
                settings.AbilityUse = requested;
                return true;
            }
            catch (Exception error) { return ReportFailure("ui.abilityuse-settings-change-failed-0", error); }
        }
        public static bool ConfigureConsole(ConsoleSettings value)
        {
            if (settings == null || session == null || value == null) return false;
            try
            {
                var requested = value.Clone(); requested.Validate();
#if BEPINEX
                if (CheatFeatures.AddsMovementConflict(settings.Console?.CheatKeys, requested.CheatKeys))
                {
                    blockedAction = "Exploration controls";
                    status = BlockedShortcut;
                    return false;
                }
#endif
                if (session.Active)
                {
                    VerifyRuntime();
                    AchievementFeatures.Apply(requested, true);
                    try { CheatFeatures.Apply(requested, true); }
                    catch { AchievementFeatures.Apply(settings.Console, true); throw; }
                }
                settings.Console = requested;
                return true;
            }
            catch (Exception error) { return ReportFailure("ui.console-settings-change-failed-0", error); }
        }

        public static bool ConfigureGameplayTools(GameplayToolsSettings value)
        {
            if (settings == null || session == null || value == null) return false;
            try
            {
                var requested = value.Clone(); requested.Validate();
                if (session.Active) { VerifyRuntime(); GameplayToolsFeatures.Apply(requested, true); }
                settings.GameplayTools = requested;
                return true;
            }
            catch (Exception error) { return ReportFailure("ui.gameplay-tools-change-failed-0", error); }
        }

        public static bool DeleteModSettings(bool confirmation)
        {
            if (!confirmation || settings == null || installationPath == null || session == null) return false;
#if BEPINEX
            if (session.Active && !PartyFeatures.CanDisable()) { status = Loc.Text("Reduce the active party to six or fewer, save, then return to the main menu before disabling IE Mod."); return false; }
#endif
            var previous = settings;
            bool wasActive = session.Active;
            bool runtimeVerified = true;
            try
            {
                // The modern mod owns this one XML file. Native game and legacy PlayerPrefs remain outside this command.
                DisableAll();
                settings = new Settings();
                if (wasActive) EnableVerified(ref runtimeVerified);
#if BEPINEX
                previous.DeleteForReset(installationPath, settings);
#else
                ConfinedFile.DeleteIfExists(installationPath, "Settings.xml");
#endif
                status = "Mod preferences reset to game defaults. Save in the mod options to retain later choices.";
                Log(status);
                return true;
            }
            catch (Exception error)
            {
                error = RecoverPatchTransition(error, wasActive && runtimeVerified, previous);
                return ReportFailure("ui.settings-reset-failed-0", error);
            }
        }

        public static bool ConfigureAdvanced(UISettings ui, InventorySettings inventory)
        {
            if (settings == null || session == null || ui == null || inventory == null) return false;
            try
            {
                ui.Validate(); inventory.Validate();
                var newUI = ui.Clone(); var newInventory = inventory.Copy();
                if (session.Active)
                {
                    VerifyRuntime();
                    UIFeatures.Apply(newUI, true);
                    try { InventoryFeatures.Apply(newInventory, true); }
                    catch
                    {
                        UIFeatures.Apply(settings.UI, true);
                        throw;
                    }
                }
                settings.UI = newUI; settings.Inventory = newInventory;
                return true;
            }
            catch (Exception error) { return ReportFailure("ui.advanced-settings-change-failed-0", error); }
        }
        public static bool ConfigureBinding(int index, KeyBinding value)
        {
            if (settings == null || value == null) return false;
            var draft = settings.Clone().Shortcuts;
            var copy = new KeyBinding(); copy.Change(value.keyCode, value.modifiers);
#if BEPINEX
            string conflict = ShortcutFeatures.Conflict(copy, draft.Bindings(), index);
            if (conflict != null)
            {
                blockedAction = conflict;
                status = BlockedShortcut;
                return false;
            }
#endif
            switch (index)
            {
                case 0: draft.Walk = copy; break;
                case 1: draft.FastScout = copy; break;
                case 2: draft.HalfSpeed = copy; break;
                case 3: draft.NormalSpeed = copy; break;
                case 4: draft.OneAndHalfSpeed = copy; break;
                case 5: draft.DoubleSpeed = copy; break;
                case 6: draft.CycleSpeed = copy; break;
#if BEPINEX
                case 7: draft.ProtectHealth = copy; break;
                case 8: draft.ProtectEndurance = copy; break;
                case 9: draft.SkipRecovery = copy; break;
                case 10: draft.AvoidTargeting = copy; break;
#endif
                default: return false;
            }
            return ConfigureShortcuts(draft);
        }

        public static bool ConfigureUtilities(bool circles, bool audio)
        {
            return settings != null && Configure(circles, audio, settings.BlueFriendlyCircles, settings.HideCapes, settings.WalkOutsideCombat, settings.FastScouting);
        }
        public static bool ConfigureAppearance(bool blue, bool capes)
        {
            if (settings == null) return false;
            var legacy = settings.LegacyUtility.Clone();
            legacy.CirclePalette = blue ? CirclePaletteMode.ModernBlue : CirclePaletteMode.Native;
            return Configure(settings.AlwaysShowCircles, settings.BackgroundAudio, blue, capes, settings.WalkOutsideCombat, settings.FastScouting,
                settings.SuppressCameraShake, settings.ExtendedCameraZoom, settings.TransitionAutosave, settings.ExplorationSpeed, legacy);
        }
        public static bool ConfigureLegacyUtilities(LegacyUtilitySettings value)
        {
            return settings != null && value != null && Configure(settings.AlwaysShowCircles, settings.BackgroundAudio, settings.BlueFriendlyCircles,
                settings.HideCapes, settings.WalkOutsideCombat, settings.FastScouting, settings.SuppressCameraShake, settings.ExtendedCameraZoom,
                settings.TransitionAutosave, settings.ExplorationSpeed, value);
        }
        public static bool ConfigureMovement(bool walk, bool fastScout)
        {
            if (settings == null || session == null) return false;
            try
            {
                if (session.Active)
                {
                    CheckRuntime(movementFiles);
                    session.Enable(); // Already active, assert the existing owner and target.
                    MovementFeatures.Apply(walk, fastScout);
                }
                settings.WalkOutsideCombat = walk;
                settings.FastScouting = fastScout;
                return true;
            }
            catch (Exception error) { return ReportFailure("ui.settings-change-failed-0", error); }
        }
        public static bool ConfigureCamera(bool shake, bool zoom)
        {
            return settings != null && Configure(settings.AlwaysShowCircles, settings.BackgroundAudio, settings.BlueFriendlyCircles, settings.HideCapes, settings.WalkOutsideCombat, settings.FastScouting, shake, zoom, settings.TransitionAutosave);
        }
        public static bool ConfigureAutosave(TransitionAutosavePolicy policy)
        {
            return settings != null && Configure(settings.AlwaysShowCircles, settings.BackgroundAudio, settings.BlueFriendlyCircles, settings.HideCapes, settings.WalkOutsideCombat, settings.FastScouting, settings.SuppressCameraShake, settings.ExtendedCameraZoom, policy);
        }
        public static bool ConfigureExplorationSpeed(float speed)
        {
            return settings != null && Configure(settings.AlwaysShowCircles, settings.BackgroundAudio, settings.BlueFriendlyCircles, settings.HideCapes, settings.WalkOutsideCombat, settings.FastScouting, settings.SuppressCameraShake, settings.ExtendedCameraZoom, settings.TransitionAutosave, speed);
        }
#if BEPINEX
        internal static bool ApplyProfile(GameplayProfile profile)
        {
            profile.Validate();
            if (Active) VerifyRuntime();
            var previous = settings.Toolkit.Active;
            try
            {
                Toolkit.SetAwardPatch(Active && profile.XpPercent != 100);
                if (Configure(settings.AlwaysShowCircles, settings.BackgroundAudio, settings.BlueFriendlyCircles,
                    settings.HideCapes, profile.Walk, profile.FastScout, profile.NoShake,
                    settings.ExtendedCameraZoom, settings.TransitionAutosave, profile.SpeedPercent / 100f))
                {
                    settings.Toolkit.Active = profile.Copy();
                    return true;
                }
            }
            catch
            {
                Toolkit.SetAwardPatch(Active && previous.XpPercent != 100);
                throw;
            }
            Toolkit.SetAwardPatch(Active && previous.XpPercent != 100);
            return false;
        }
#endif

        private static void ApplyPreferences()
        {
            HotkeyShutdownFeatures.Apply(true);
            ScoutingFeatures.Configure(settings.Scouting);
            UtilityFeatures.Apply(settings.AlwaysShowCircles, settings.BackgroundAudio, settings.BlueFriendlyCircles, settings.HideCapes, settings.WalkOutsideCombat, settings.FastScouting, settings.SuppressCameraShake, settings.ExtendedCameraZoom, settings.TransitionAutosave, settings.ExplorationSpeed, settings.LegacyUtility);
            UIFeatures.Apply(settings.UI, true);
            InventoryFeatures.Apply(settings.Inventory, true);
            CharacterFeatures.Apply(settings.Characters, true);
            DispositionFeatures.Apply(settings.Disposition, true);
            ProgressionFeatures.Apply(settings.Progression, true);
            SpellFeatures.Configure(settings.Spells, true);
            AbilityFeatures.Configure(settings.Abilities, true);
            WizardFeatures.Apply(settings.Wizard, true);
            CombatFeatures.Configure(settings.Combat);
            AbilityUseFeatures.Configure(settings.AbilityUse);
            ConsoleRegistration.Apply(true);
            AchievementFeatures.Apply(settings.Console, true);
            CheatFeatures.Apply(settings.Console, true);
            GameplayToolsFeatures.Apply(settings.GameplayTools, true);
#if BEPINEX
            Toolkit.Enable();
            WatcherCompanionEdits.Enable(installationPath);
            PartyFeatures.Apply(settings.PartyFeatures, true);
            DetectionFeatures.Configure(settings.AutoDetectTraps, settings.ExtendAreaLoot, settings.ExtendLootReach);
            StrongholdPanel.Apply(settings.Stronghold, true);
#endif
            DebugTools.Apply(true);
        }
        private static bool Configure(bool circles, bool audio, bool blue, bool capes, bool walk, bool fastScout)
        {
            return Configure(circles, audio, blue, capes, walk, fastScout, settings.SuppressCameraShake, settings.ExtendedCameraZoom, settings.TransitionAutosave);
        }
        private static bool Configure(bool circles, bool audio, bool blue, bool capes, bool walk, bool fastScout, bool shake, bool zoom, TransitionAutosavePolicy autosave)
        {
            return Configure(circles, audio, blue, capes, walk, fastScout, shake, zoom, autosave, settings.ExplorationSpeed);
        }
        private static bool Configure(bool circles, bool audio, bool blue, bool capes, bool walk, bool fastScout, bool shake, bool zoom, TransitionAutosavePolicy autosave, float speed, LegacyUtilitySettings legacy = null)
        {
            if (settings == null || session == null) return false;
            try
            {
                if (!Enum.IsDefined(typeof(TransitionAutosavePolicy), autosave)) throw new ArgumentOutOfRangeException("autosave");
                if (!TimeFeatures.IsValidMultiplier(speed)) throw new ArgumentOutOfRangeException("speed");
                var requestedLegacy = (legacy ?? settings.LegacyUtility).Clone();
                if (session.Active) { VerifyRuntime(); UtilityFeatures.Apply(circles, audio, blue, capes, walk, fastScout, shake, zoom, autosave, speed, requestedLegacy); }
                settings.AlwaysShowCircles = circles;
                settings.BackgroundAudio = audio;
                settings.LegacyUtility = requestedLegacy;
                settings.BlueFriendlyCircles = requestedLegacy.CirclePalette == CirclePaletteMode.ModernBlue;
                settings.HideCapes = capes;
                settings.WalkOutsideCombat = walk;
                settings.FastScouting = fastScout;
                settings.SuppressCameraShake = shake;
                settings.ExtendedCameraZoom = zoom;
                settings.TransitionAutosave = autosave;
                settings.ExplorationSpeed = speed;
                return true;
            }
            catch (Exception error) { return ReportFailure("ui.settings-change-failed-0", error); }
        }

        internal static void FeatureError(string feature, Exception error)
        {
            if (!reportedErrors.Add(feature)) return;
#if BEPINEX
            if (feature == "shutdown" || feature == "interface shutdown")
            {
                Log("Utility error in " + feature + ": " + RefusalDiagnostic(error));
                return;
            }
#endif
            Log("Utility error in " + feature + ": " + error.Message);
        }

#if BEPINEX
        // AggregateException.Message may omit the original failure or expose private
        // exception text. Retain causes in order and emit only fixed public labels.
        internal static string RefusalDiagnostic(Exception error)
        {
            const string host = "IE Mod " + BepInExHost.PluginVersion + " | BepInEx ";
            const string game = " | target PoE " + Compatibility.GameVersion + " | ";
            try
            {
                var causes = new List<string>();
                int budget = 12;
                CollectCauses(error, causes, ref budget);
                return host + typeof(BaseUnityPlugin).Assembly.GetName().Version + game + string.Join(" + ", causes);
            }
            catch { return host + "unknown" + game + "Runtime failure (details unavailable)."; }
        }

        private static void CollectCauses(Exception error, List<string> causes, ref int budget)
        {
            if (--budget < 0) { causes.Add("Additional causes omitted."); return; }
            if (error is AggregateException group && group.InnerExceptions.Count != 0)
            {
                foreach (var child in group.InnerExceptions)
                {
                    CollectCauses(child, causes, ref budget);
                    if (budget < 0) break;
                }
                return;
            }
            if (error?.InnerException != null) { CollectCauses(error.InnerException, causes, ref budget); return; }
            causes.Add(RefusalCause(error));
        }

        private static string RefusalCause(Exception error)
        {
            if (error is System.Security.SecurityException)
            {
                var site = error.TargetSite;
                if (site?.DeclaringType == typeof(ModMain) && (site.Name == nameof(VerifyRuntime) || site.Name == nameof(CheckRuntime)))
                    return "SecurityException during runtime verification.";
                if (site?.DeclaringType == typeof(DebugTools) && site.Name == "CancelAppearance")
                    return "SecurityException during appearance cleanup.";
                return "SecurityException.";
            }
            if (error is UnauthorizedAccessException) return "Access denied.";
            if (error is System.IO.FileNotFoundException || error is System.IO.DirectoryNotFoundException) return "Missing file or directory.";
            if (error is System.IO.IOException) return "File access failed.";
            if (error is BadImageFormatException || error is TypeLoadException || error is MissingMemberException) return "Assembly incompatible.";
            if (error?.GetType() != typeof(InvalidOperationException)) return "Runtime failure.";
            string message = error.Message;
            switch (message)
            {
                case "The loaded game module is not a supported build.":
                case "The loaded game assembly does not belong to the verified game root.":
                case "The loaded game assembly is absent or has the wrong identity.":
                case "Expected exactly one loaded game assembly.":
                case "More than one Unity Mod Manager assembly is loaded.":
                case "The BepInEx build requires exactly one loaded HarmonyX assembly.":
                case "Install both IE Mod DLLs from the same archive.":
                case "Install NewIEMod.dll in the NewIEMod.Diagnostics folder under BepInEx/plugins.":
                case "The supported game process is x64.":
                case "Unexpected existing patches use this mod's owner ID.":
                case "The diagnostic patch could not be removed.":
                case "The expected owned diagnostic patch is not installed.":
                    return message;
            }
            if (message.StartsWith("HASH MISMATCH:", StringComparison.Ordinal)) return "Game profile hash mismatch.";
            if (message.StartsWith("MISSING:", StringComparison.Ordinal)) return "Required game profile file missing.";
            if (message.StartsWith("UNREADABLE:", StringComparison.Ordinal)) return "Required game profile file unreadable.";
            if (message.StartsWith("Unsupported runtime dependency: BepInEx", StringComparison.Ordinal)) return "Unsupported BepInEx.";
            if (message.StartsWith("Unsupported runtime dependency: 0Harmony", StringComparison.Ordinal)) return "Unsupported HarmonyX.";
            if (message.EndsWith("Unity Mod Manager coexistence configuration.", StringComparison.Ordinal)) return "Unity Mod Manager profile mismatch.";
            if (message.StartsWith("Unexpected installation path for ", StringComparison.Ordinal)) return "Unexpected plugin installation path.";
            if (message.StartsWith("Multiple loaded copies of ", StringComparison.Ordinal)) return "Duplicate plugin DLL.";
            if (message.StartsWith("The plugin directory is a filesystem link:", StringComparison.Ordinal)) return "Linked plugin directory refused.";
            return "Invalid operation.";
        }
#endif

        private static bool ReportFailure(string messageId, Exception error)
        {
#if BEPINEX
            if (messageId == "ui.compatibility-check-refused-this-candidate-0" || messageId == "ui.mod-transition-failed-0")
            {
                string diagnostic = RefusalDiagnostic(error);
                Log("[" + messageId + "] " + diagnostic);
                status = Loc.Format(messageId, diagnostic);
                return false;
            }
#endif
            Log("[" + messageId + "] " + error.GetType().Name + ": " + error.Message);
            status = Loc.Format(messageId, error.Message);
            return false;
        }

        private static void Log(string message)
        {
            // A diagnostic logger must not turn a successful patch transition into a refused toggle.
            try
            {
                if (writeLog == null) return;
                var line = message.ToCharArray();
                for (int index = 0; index < line.Length; index++)
                    if (Char.IsControl(line[index]) || line[index] == '\u2028' || line[index] == '\u2029') line[index] = ' ';
                writeLog(new string(line));
            }
            catch { }
        }
    }
}
