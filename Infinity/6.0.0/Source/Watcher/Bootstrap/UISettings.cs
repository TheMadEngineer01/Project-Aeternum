using System;
using UnityEngine;

namespace NewIEMod
{
    public enum BackerNamePolicy { Original, Fantasy, RaceOnly }
    public enum ButtonTextureLayout { Native, LegacyOriginal, LegacyRepacked }

    // Stored separately from game saves. Position values are offsets from each fresh native HUD.
    [Serializable]
    public sealed class UISettings
    {
        public WatcherInspectionOptions Inspection = WatcherInspectionOptions.Defaults;
        public WatcherHudLayers Layers = WatcherHudLayers.Defaults;
        public WatcherEquipmentEffects Effects = WatcherEquipmentEffects.Defaults;
        public bool OneTooltip;
        public bool InstantHighlightTooltips;
        public bool WorldPartyTooltips;
        public bool AlwaysRevealEnemyDefenses;
        public bool EnableCustomUI;
        public bool ArtworkOnly;
        public bool VerticalPartyBar;
        public bool HorizontalHud;
        public bool BuffsSideLeft;
        public bool HideHudTexture;
        public bool LogButtonsLeft;
        public bool HideButtonBackgrounds;
        public bool DisablePortraitHighlights;
        public bool TooltipOffset;
        public bool UseCustomButtonTexture;
        public string ButtonTexturePath = "";
        public ButtonTextureLayout CustomButtonLayout;
        public string FramePath = "";
        // Formation, portraits, solid background, HUD trim, abilities, left buttons,
        // right buttons, clock, log, and the editor's own button.
        public Vector2[] PositionOffsets = new Vector2[10];
        public BackerNamePolicy BackerNames;
        public NewIEMod.Core.WatcherBacker[] IndividualBackers = new NewIEMod.Core.WatcherBacker[0];
        public bool DisableBackerDialogs;
        public bool MinimizeTombstones;
        public string MemorialEntriesPath = "";
        public bool ChangeFogOpacity;
        public float FogOpacity = 1f;
        public bool HideWeaponEffects;

        public UISettings Clone()
        {
            var copy = (UISettings)MemberwiseClone();
            copy.IndividualBackers = (NewIEMod.Core.WatcherBacker[])IndividualBackers.Clone();
            copy.PositionOffsets = PositionOffsets == null ? new Vector2[10] : (Vector2[])PositionOffsets.Clone();
            return copy;
        }

        internal void MigrateBundledArtwork()
        {
            if ((ButtonTexturePath ?? "").StartsWith("builtin/", StringComparison.OrdinalIgnoreCase))
            {
                ButtonTexturePath = "";
                UseCustomButtonTexture = false;
            }
            if ((FramePath ?? "").StartsWith("builtin/", StringComparison.OrdinalIgnoreCase))
                FramePath = "";
        }

        public void Validate()
        {
            Inspection.Validate(); Layers.Validate(); Effects.Validate();
            if (!Enum.IsDefined(typeof(BackerNamePolicy), BackerNames)) throw new ArgumentException("Unknown backer naming policy.");
            if (!Enum.IsDefined(typeof(ButtonTextureLayout), CustomButtonLayout)) throw new ArgumentException("Unknown custom button texture layout.");
            if (float.IsNaN(FogOpacity) || float.IsInfinity(FogOpacity) || FogOpacity < 0f || FogOpacity > 1f)
                throw new ArgumentException("Fog opacity must be between zero and one.");
            if (PositionOffsets == null || PositionOffsets.Length != 10) throw new ArgumentException("Ten HUD position offsets are required.");
            foreach (var value in PositionOffsets)
                if (float.IsNaN(value.x) || float.IsInfinity(value.x) || float.IsNaN(value.y) || float.IsInfinity(value.y)
                    || Math.Abs(value.x) > 10000f || Math.Abs(value.y) > 10000f)
                    throw new ArgumentException("HUD offsets must be finite and within ten thousand native UI units.");
            NewIEMod.Core.WatcherAppearanceFiles.Validate(IndividualBackers);
            if (FramePath == null || ButtonTexturePath == null || MemorialEntriesPath == null)
                throw new ArgumentException("Presentation paths cannot be null.");
            if (UseCustomButtonTexture && string.IsNullOrWhiteSpace(ButtonTexturePath)) throw new ArgumentException("Select a button texture before enabling it.");
        }
    }
}
