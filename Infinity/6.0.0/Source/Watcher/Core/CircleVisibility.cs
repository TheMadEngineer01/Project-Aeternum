namespace NewIEMod.Core
{
    public static class CircleVisibility
    {
        // Extend only the final highlight decision. Fog, HUD, explicit draw and dead-target gates remain authoritative.
        public static bool AlwaysVisible(bool original, bool hasHud, bool hudVisible, bool drawCircle, bool fogVisible, bool hasHealth, bool dead, bool selectDead)
        {
            return original || (hasHud && hudVisible && drawCircle && fogVisible && (!hasHealth || !dead || selectDead));
        }
    }
}
