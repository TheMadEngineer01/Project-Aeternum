using System;

namespace NewIEMod
{
    // All dimensions are in IMGUI logical points. Unity scales the entire window once.
    internal readonly struct WatcherLayout
    {
        internal readonly float TitleHeight, SideWidth, PageHeight, ActionHeight, HelpHeight, FooterHeight;
        internal readonly float Padding, ContentX, ContentWidth, ContentY, ContentHeight, ActionsY, HelpY;
        internal readonly float HeaderButton, SettingsWidth, TitleWidth;
        internal readonly bool Tight;

        internal static float ScreenScale(float width, float height, int percent)
        {
            // Use the smaller dimension so a wide monitor doesn't imply a tall one.
            float display = Math.Max(1f, Math.Min(2f, Math.Min(width / 1640f, height / 1080f)));
            return Math.Min(display * percent / 100f, Math.Min(width / 650f, height / 420f));
        }

        internal WatcherLayout(float w, float h, float text, bool compact, float settingsLabelWidth, int sidebar=0, int help=0)
        {
            Tight = compact || w < 900 || h < 585;
            Padding = Tight ? 9 : 16;
            TitleHeight = (float)Math.Ceiling((Tight ? 55 : 73) * Math.Max(1f, text * .90f));
            HeaderButton = Tight ? 34 : 42;
            SettingsWidth = Math.Min(w * .30f, Math.Max(135f, settingsLabelWidth + 20));
            TitleWidth = w - Padding - 3 * HeaderButton - SettingsWidth - (Tight ? 28 : 45);
            SideWidth = (float)Math.Round(Math.Min(w * .26f, Math.Max((Tight ? 143 : 178) * text, Math.Min(252, w * .197f))));
            SideWidth = Math.Min(w*.34f, SideWidth+Math.Min(96,Math.Max(0,sidebar)));
            ContentX = SideWidth + Padding;
            ContentWidth = w - ContentX - Padding;
            PageHeight = (float)Math.Ceiling((Tight ? 34 : 49) * Math.Max(1, text));
            FooterHeight = Tight ? 25 : 29;
            ActionHeight = (float)Math.Ceiling((Tight ? 42 : 51) * Math.Max(1f, text));
            HelpHeight = (float)Math.Ceiling(Math.Min(h * .175f, (Tight ? 66 : 88) * Math.Max(1f, text)));
            HelpHeight += Math.Min(Math.Max(0,help),Math.Min(80f,Math.Max(0f,h*.27f-HelpHeight)));
            HelpY = h - FooterHeight - HelpHeight;
            ActionsY = HelpY - ActionHeight;
            ContentY = TitleHeight + PageHeight + 4;
            ContentHeight = ActionsY - ContentY - 5;
        }
    }
}
