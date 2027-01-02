using System;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WatcherShortcuts
    {
        // A shortcut may open review only. Never carry confirmation across
        // a load, a character change, a closed window or an unsafe save state.
        static string reviewSave;
        static Guid saveOwner;
        static int saveScene, saveFrame;
        static bool ReviewSave(BepInExOptions options,string action)
        {
            var owner=WatcherSaves.ShortcutOwner;
            if ((action!="Checkpoint" && action!="Backup") || owner==Guid.Empty ||
                !options.Shortcut("page",Array.IndexOf(pages,"saves"))) return false;
            reviewSave=action;
            saveOwner=owner;
            saveScene=GameState.NumSceneLoads;
            saveFrame=Time.frameCount;
            return true;
        }
        internal static bool ReviewingSave()
        {
            if (reviewSave==null) return false;
            if (!Application.isFocused || !ModMain.Active || !BepInExOptions.Open ||
                GameState.IsLoading || saveScene!=GameState.NumSceneLoads || saveOwner!=WatcherSaves.ShortcutOwner ||
                (Time.frameCount>saveFrame+1 && ModMain.SettingsTab!=Array.IndexOf(pages,"saves")))
                reviewSave=null;
            return reviewSave!=null;
        }
        static bool FinishSave(bool accept)
        {
            if (!ReviewingSave() || ModMain.SettingsTab!=Array.IndexOf(pages,"saves") ||
                Time.frameCount<=saveFrame || Suppress) return false;
            string action=reviewSave;
            reviewSave=null;
            return !accept || WatcherSaves.Command(action);
        }
        internal static bool DrawSaveReview()
        {
            if (!ReviewingSave()) return false;
            bool checkpoint=reviewSave=="Checkpoint";
            GUILayout.Label(checkpoint ? "Create a checkpoint for this character?" : "Create a named backup for this character?");
            if (OptionsGui.Button("Cancel save request")) FinishSave(false);
            else if (OptionsGui.Button(checkpoint ? "Confirm checkpoint" : "Confirm named backup")) FinishSave(true);
            return true;
        }
    }
}
