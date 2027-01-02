#if BEPINEX
using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewIEMod
{
    internal static class WatcherSections
    {
        // Presentation only. All settings remain available on first open.
        private static readonly HashSet<string> collapsed = new HashSet<string>(StringComparer.Ordinal);

        internal static bool ShowLanguage()
        {
            collapsed.Remove("Toolkit");
            return true;
        }

        internal static bool Begin(string name)
        {
            bool open = !collapsed.Contains(name);
            string key = name + " section";
            GUILayout.Space(6f);
            if (OptionsGui.StyledButton((open ? "−  " : "+  ") + Loc.Text(name), key, key,
                open ? WatcherTheme.Chosen : WatcherTheme.Sidebar,
                GUILayout.MinHeight(32f * WatcherTheme.TextScale), GUILayout.ExpandWidth(true)))
                BepInExOptions.QueueControlsAction(key, () => {
                    if (open) collapsed.Add(name);
                    else collapsed.Remove(name);
                });
            return open;
        }

        internal static void ResetButton(string name, string label)
        {
            if (OptionsGui.StyledButton(label, label, label, WatcherTheme.Framed,
                GUILayout.MinHeight(30f * WatcherTheme.TextScale), GUILayout.ExpandWidth(true)))
                BepInExOptions.QueueControlsAction(label, () => ModMain.ResetControlsSection(name));
        }
    }
}
#endif
