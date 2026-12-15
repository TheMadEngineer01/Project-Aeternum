using System;

namespace NewIEMod
{
    // Coordinates in the HUD camera's pixel rectangle, measured from its lower left.
    internal struct PartyHudGeometry
    {
        internal float PortraitX, PortraitY, PortraitScale, ControlsRight, ControlsBottom, ControlsScale;
        internal float LogRight, LogBottom, LogScale, Gap, Handle;

        internal static PartyHudGeometry Fit(float width, float height, float unit, float rowWidth,
            float rowHeight, float halfWidth, float halfHeight, float requestedX, float requestedY,
            bool vertical, float buttonsWidth, float buttonsHeight, float logWidth, float logHeight)
        {
            var g = new PartyHudGeometry();
            g.Gap = Math.Max(2f, 5f * unit);
            g.Handle = 30f * unit;
            float margin = g.Gap;
            // Leave a dedicated space for both minimize handles, which live outside their panels.
            g.ControlsRight = width - margin - g.Handle;
            g.ControlsBottom = margin;
            g.ControlsScale = Math.Min(1f, Math.Min((width * .45f - margin - g.Handle) / buttonsWidth,
                (height * .32f - margin) / buttonsHeight));
            float left = g.ControlsRight - buttonsWidth * g.ControlsScale;
            g.LogRight = width - margin;
            g.LogBottom = g.ControlsBottom + buttonsHeight * g.ControlsScale + 4f * g.Gap;
            // Reserve the native ability row above the portraits on normal height displays.
            if (height >= 520f * unit) g.LogBottom = Math.Max(g.LogBottom, 196f * unit);
            float available = left - 2f * margin;
            g.PortraitScale = Math.Min(1f, Math.Min(available / rowWidth, (height - 2f * margin) / rowHeight));
            float w = rowWidth * g.PortraitScale;
            float h = rowHeight * g.PortraitScale;
            float x = halfWidth * g.PortraitScale;
            float y = (vertical ? rowHeight - halfHeight : halfHeight) * g.PortraitScale;
            // Retain custom offsets inside the available area. A tall portrait rail must clear the log too.
            g.PortraitX = Math.Max(margin + x, Math.Min(requestedX, left - margin - w + x));
            g.PortraitY = Math.Max(margin + y, Math.Min(requestedY, height - margin - h + y));
            if (!vertical && g.PortraitY - y + h + margin > g.LogBottom)
            {
                float highest = height - margin - Math.Min(logHeight, height * .5f);
                g.PortraitY = Math.Max(margin + y, Math.Min(g.PortraitY, highest - h - margin + y));
                g.LogBottom = Math.Max(g.LogBottom, g.PortraitY - y + h + margin);
            }
            float logLimit = vertical ? g.PortraitX - x + w + margin : margin;
            g.LogScale = Math.Min(1f, Math.Min((g.LogRight - g.Handle - logLimit) / logWidth,
                (height - margin - g.LogBottom) / logHeight));
            return g;
        }
    }
}
