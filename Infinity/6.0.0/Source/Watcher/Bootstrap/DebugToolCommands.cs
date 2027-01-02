using UnityEngine;

namespace NewIEMod
{
    public static partial class ConsoleCommands
    {
        // Original / Blues did not mark these three commands as cheats.
        [IEConsoleCommand]
        public static void BB()
        {
            Action("BB", () => { if (!Ready()) return; if (UIFeatures.OpenLayoutEditor()) Success("HUD layout editor opened."); else Refuse("The native HUD layout editor is unavailable."); });
        }

        [IEConsoleCommand]
        public static void TT()
        {
            Action("TT", () => { if (!Ready()) return; DebugTools.RequestTool(false); Message(DebugTools.Status, Color.white); });
        }

        [IEConsoleCommand]
        public static void ShowModelViewer()
        {
            Action("ShowModelViewer", () => { if (!OutsideCombat()) return; DebugTools.RequestTool(true); Message(DebugTools.Status, Color.white); });
        }
    }
}
