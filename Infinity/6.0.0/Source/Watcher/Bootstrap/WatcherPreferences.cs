#if BEPINEX
namespace NewIEMod
{
    public static partial class ModMain
    {
        // Keep only the values owned by Controls. Never serialize during repaint,
        // replace the live Settings object or retain another page's editable state.
        private sealed class ControlsValues
        {
            private string language;
            private WatcherTuning tuning;
            private bool remember, circles, audio, capes, walk, scout, shake, zoom;
            private TransitionAutosavePolicy autosave;
            private float speed;
            private readonly LegacyUtilitySettings utility;
            private ScoutingSettings scouting;

            internal ControlsValues(Settings source)
            {
                language = source.LocalizationLanguage;
                remember = source.RememberActivation;
                tuning=source.Tuning;
                circles = source.AlwaysShowCircles;
                audio = source.BackgroundAudio;
                capes = source.HideCapes;
                walk = source.WalkOutsideCombat;
                scout = source.FastScouting;
                shake = source.SuppressCameraShake;
                zoom = source.ExtendedCameraZoom;
                autosave = source.TransitionAutosave;
                speed = source.ExplorationSpeed;
                utility = source.LegacyUtility.Clone();
                scouting = source.Scouting.Clone();
            }

            private bool MatchesUtility(Settings current)
            {
                // BlueFriendlyCircles is the compatibility mirror of CirclePalette.
                var other = current.LegacyUtility;
                return circles == current.AlwaysShowCircles && audio == current.BackgroundAudio
                    && capes == current.HideCapes && walk == current.WalkOutsideCombat
                    && scout == current.FastScouting && shake == current.SuppressCameraShake
                    && zoom == current.ExtendedCameraZoom && autosave == current.TransitionAutosave
                    && speed == current.ExplorationSpeed && utility.CirclePalette == other.CirclePalette
                    && utility.FriendlyColor == other.FriendlyColor && utility.ZoomReset == other.ZoomReset
                    && utility.ResetZoom == other.ResetZoom && utility.GameSpeed == other.GameSpeed
                    && utility.CustomCircleWidth == other.CustomCircleWidth && utility.CircleWidth == other.CircleWidth;
            }

            private bool MatchesScouting(Settings current)
            {
                return scouting.EnemyAwareness == current.Scouting.EnemyAwareness
                    && scouting.DisableNonStealthDetectionPenalty == current.Scouting.DisableNonStealthDetectionPenalty;
            }

            internal bool Matches(Settings current)
            {
                return language == current.LocalizationLanguage && remember == current.RememberActivation && tuning.Equals(current.Tuning)
                    && MatchesScouting(current) && MatchesUtility(current);
            }

            internal static bool ResetSection(string key)
            {
                // Project only the requested defaults onto a detached copy of
                // the current page, including unsaved values in other sections.
                var draft = new ControlsValues(settings);
                var defaults = defaultControls;
                switch (key)
                {
                    case "Toolkit":
                        draft.language = defaults.language;
                        draft.remember = defaults.remember;
                        break;
                    case "Display and audio":
                        draft.tuning.Display = defaults.tuning.Display;
                        draft.circles = defaults.circles;
                        draft.audio = defaults.audio;
                        draft.capes = defaults.capes;
                        draft.utility.CirclePalette = defaults.utility.CirclePalette;
                        draft.utility.FriendlyColor = defaults.utility.FriendlyColor;
                        draft.utility.CustomCircleWidth = defaults.utility.CustomCircleWidth;
                        draft.utility.CircleWidth = defaults.utility.CircleWidth;
                        break;
                    case "Movement and scouting":
                        draft.tuning.Motion = defaults.tuning.Motion;
                        draft.walk = defaults.walk;
                        draft.scout = defaults.scout;
                        draft.scouting = defaults.scouting.Clone();
                        break;
                    case "Camera":
                        draft.tuning.Camera = defaults.tuning.Camera;
                        draft.shake = defaults.shake;
                        draft.zoom = defaults.zoom;
                        draft.utility.ZoomReset = defaults.utility.ZoomReset;
                        draft.utility.ResetZoom = defaults.utility.ResetZoom;
                        break;
                    case "Autosaves":
                        draft.autosave = defaults.autosave;
                        break;
                    case "Game speed":
                        draft.tuning.Speed = defaults.tuning.Speed;
                        draft.speed = defaults.speed;
                        draft.utility.GameSpeed = defaults.utility.GameSpeed;
                        break;
                    default: return false;
                }
                return draft.Restore();
            }

            internal bool Restore()
            {
                // The normal setters enforce patch ownership, validation and live
                // feature transitions. Roll back scouting if utilities refuse.
                var before = settings.Scouting;
                bool changeScouting = !MatchesScouting(settings);
                if (changeScouting && !ConfigureScouting(scouting)) return false;
                if (!MatchesUtility(settings) && !Configure(circles, audio,
                    utility.CirclePalette == CirclePaletteMode.ModernBlue, capes, walk, scout,
                    shake, zoom, autosave, speed, utility))
                {
                    if (changeScouting && !ConfigureScouting(before))
                        status = "Controls recovery failed. Scouting could not be rolled back. Review it before saving.";
                    return false;
                }
                settings.LocalizationLanguage = language;
                settings.RememberActivation = remember;
                settings.Tuning=tuning;
                return true;
            }
        }

        private static ControlsValues originalControls, defaultControls;
        private static bool controlsPersisted, preferencesSaveFailed;

        internal static bool ControlsChanged
        {
            get { return preferencesSaveFailed || !controlsPersisted || !originalControls.Matches(settings); }
        }

        internal static bool ResetControlsSection(string key)
        {
            return settings != null && defaultControls != null && ControlsValues.ResetSection(key);
        }

        private static void BeginControlsSession()
        {
            defaultControls = new ControlsValues(new Settings());
            originalControls = new ControlsValues(settings);
            controlsPersisted = settings.ReadFromFile;
            InventoryFeatures.Remember(settings,controlsPersisted);
            preferencesSaveFailed = false;
        }

        private static void SaveWithControlsState()
        {
            try
            {
                var candidate = new ControlsValues(settings);
                settings.Write(installationPath);
                originalControls = candidate;
                InventoryFeatures.Remember(settings,true);
                controlsPersisted = true;
                preferencesSaveFailed = false;
            }
            catch
            {
                preferencesSaveFailed = true;
                throw;
            }
        }

        private static string ControlsState()
        {
            bool defaults = defaultControls.Matches(settings);
            bool changed = !originalControls.Matches(settings);
            if (preferencesSaveFailed)
                return changed ? "Last preference save failed. Controls have unsaved changes."
                    : "Last preference save failed. Controls match the previous settings.";
            if (changed) return defaults ? "Controls restored to defaults. Changes are unsaved."
                : "Controls have unsaved changes.";
            if (!controlsPersisted) return "Controls use defaults. No preferences file has been saved.";
            return defaults ? "Controls saved with default values." : "Controls saved.";
        }

        private static void DrawControlsRecovery()
        {
            // A restore can add or remove rows drawn earlier in this pass.
            // Commit on the next Layout, exactly like individual sections.
            const string revert = "Revert unsaved changes", defaults = "Restore page defaults";
            if (OptionsGui.Button(revert))
                BepInExOptions.QueueControlsAction(revert, () => originalControls.Restore());
            if (OptionsGui.Button(defaults))
                BepInExOptions.QueueControlsAction(defaults, () => defaultControls.Restore());
        }
    }
}
#endif
