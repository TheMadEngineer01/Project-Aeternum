using System;

namespace NewIEMod
{
    public enum CirclePaletteMode { Native, ModernBlue, OriginalAzure, OriginalIECyan, RewriteFriendly }
    public enum RewriteCircleColor { Green, Yellow, Blue, Cyan, Magenta, White, Orange, Purple }
    public enum ResetZoomMode { Native, Custom }
    public enum HistoricalSpeedMode { Native, ControlExtreme }

    [Serializable]
    public sealed class LegacyUtilitySettings
    {
        public CirclePaletteMode CirclePalette = CirclePaletteMode.Native;
        public RewriteCircleColor FriendlyColor = RewriteCircleColor.Green;
        public ResetZoomMode ZoomReset = ResetZoomMode.Native;
        public float ResetZoom = 1f;
        public HistoricalSpeedMode GameSpeed = HistoricalSpeedMode.Native;
        public bool CustomCircleWidth;
        public float CircleWidth = 0.03f;

        public void Validate()
        {
            if (!Enum.IsDefined(typeof(CirclePaletteMode), CirclePalette)
                || !Enum.IsDefined(typeof(RewriteCircleColor), FriendlyColor)
                || !Enum.IsDefined(typeof(ResetZoomMode), ZoomReset)
                || !Enum.IsDefined(typeof(HistoricalSpeedMode), GameSpeed))
                throw new InvalidOperationException("Invalid legacy utility mode.");
            if (!CameraFeatures.IsValidResetZoom(ResetZoom))
                throw new InvalidOperationException("Reset zoom must be finite and between 0.5 and 2.");
            if (!CircleWidthFeatures.IsValidWidth(CircleWidth))
                throw new InvalidOperationException("Circle width must be finite, greater than zero, and at most 20 game units.");
        }

        public LegacyUtilitySettings Clone()
        {
            Validate();
            return new LegacyUtilitySettings {
                CirclePalette = CirclePalette, FriendlyColor = FriendlyColor,
                ZoomReset = ZoomReset, ResetZoom = ResetZoom, GameSpeed = GameSpeed,
                CustomCircleWidth = CustomCircleWidth, CircleWidth = CircleWidth
            };
        }
    }
}
