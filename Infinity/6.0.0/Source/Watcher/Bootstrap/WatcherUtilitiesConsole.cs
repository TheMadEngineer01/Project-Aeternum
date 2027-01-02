#if BEPINEX
using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class ConsoleReview
    {
        internal static string Executing;
        internal static string NativePreferenceWarning
        {
            get { return Loc.Text("Deletes only after review and a verified private backup. DeleteAll requires true and a complete Windows key list. Restore missing values with PlayerPrefs_Restore and the backup ID."); }
        }
        internal static bool BackupForRepeat(string text)
        {
            var p=pending;
            if (p==null || p.Command!=text || p.Fields[7]!="True" || p.Fields[0]=="ImportStats" ||
                !ValidWindow(p) || Time.frameCount<=p.Frame) return true;
            if (WatcherSaves.BeforeEdit()) return true;
            Cancel();
            Toolkit.Status("Checkpoint unavailable. Command cancelled.");
            return false;
        }
        private static bool ValidWindow(Request p)
        {
            return Time.realtimeSinceStartup>=p.Started && Time.realtimeSinceStartup-p.Started<=30f &&
                !GameState.IsLoading && p.Scene==UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle &&
                ReferenceEquals(p.Player,GameState.s_playerCharacter) && ReferenceEquals(p.Session,GameState.Instance);
        }
        internal static void DrawPending()
        {
            var p=pending;
            if (p==null) return;
            if (!ValidWindow(p)) { Cancel(); return; }
            GUILayout.Label("Pending • "+p.Fields[0]+" • "+Mathf.CeilToInt(30f-(Time.realtimeSinceStartup-p.Started))+" s");
            var summary=(p.Fields[1]+"\nCurrent • "+p.Fields[2]+"\nProposed • "+p.Fields[3]+"\n"+p.Fields[4]+"\n"+p.Fields[5])
                .Replace('<','‹').Replace('>','›');
            foreach (string line in summary.Split('\n')) GUILayout.Label(line);
            if (OptionsGui.Button("Read pending command aloud"))
                InfinityToolkit.Narration.Play(InfinityToolkit.Hub.Root,"",p.Fields[0]+". "+summary);
            if (p.Command!=null)
            {
                if (OptionsGui.Button("Confirm reviewed command")) BepInExOptions.QueueControlsAction("Confirm reviewed command",()=>{
                    if (pending==p && ValidWindow(p)) ConsoleRegistration.RepeatReviewed(p.Command);
                });
            }
            else GUILayout.Label("Use the same shortcut or typed command to confirm.");
            if (OptionsGui.Button("Cancel pending command")) Cancel();
        }
    }
    public static partial class ConsoleRegistration
    {
        private static string query="",amount="1";
        private static int index;
        private static bool days;
        internal static void RepeatReviewed(string command)
        {
            if (!Active || RunCommand(command)) Toolkit.Status("The command is unavailable. Review it again.");
        }
        private static string Example(MethodInfo method)
        {
            switch (method.Name)
            {
                case "WaitHours": return "WaitHours 3";
                case "WaitDays": return "WaitDays 1";
                case "ImportStats": return "ImportStats custom.xml";
                case "ChangeClass": return "ChangeClass <character GUID> Wizard";
                case "Skill": return "Skill <character GUID> Mechanics 3";
                case "RenameCreature": return "RenameCreature <character GUID> "+
                    String.Join(" ",new[]{"New","Character","Name"}.Take(method.GetParameters().Length-1));
                case "CC": return "CC • walk";
                case "DD": return "DD • increase quality";
                case "AdAb": return "AdAb • add missing abilities";
                case "BSC": return "BSC <prefab> 0 • spawn";
                default: return method.Name+" "+String.Join(" ",method.GetParameters().Select(p=>"<"+p.Name+">"));
            }
        }
        private static string Audience(MethodInfo method)
        {
            if (!ConsoleCommands.IsRegistered(method)) return "Consult the owning game or mod for supported recipients and effects.";
            switch (method.Name)
            {
                case "ShowAIState": return "Inspect the native AI state of a character under the pointer.";
                case "ListActiveQuests": return "Read active quests from the loaded game. May reveal story details.";
                case "CheckAchievements": case "CheckAchievementStatus": return "Inspect the current achievement state.";
                case "WaitDays": case "WaitHours": return "Advance the loaded world clock. Review the duration below.";
                case "ChangeClass": case "AssignClericalGod": case "AssignPaladinOrder": case "RenameCreature":
                case "IERemove": case "Skill": case "UnlockSoulbound":
                    return "Targets a loaded character. Verify the recipient before applying a permanent change.";
                case "ImportStats": return "Targets matching loaded characters. Review the file and matches on Characters.";
                case "PlayerPrefs_DeleteAll": case "PlayerPrefs_Delete": return ConsoleReview.NativePreferenceWarning;
                case "PlayerPrefs_Restore": return "Restore from a private backup ID. Existing values are protected.";
                case "DeleteIEModSettings": return "Deletes Toolkit preferences after a verified backup.";
                case "IECancelReview": return "Cancel the waiting command without applying it.";
                default: return "Check the command and recipient before using it. Commands may affect saves, achievements and progression.";
            }
        }
        internal static void DrawCatalog()
        {
            ConsoleReview.DrawPending();
            GUILayout.Label("Future IRoll20s policy, temporary eligibility for this run and platform progress are independent. Earlier awards cannot be replayed.");
            if (OptionsGui.Button("View platform achievements")) BepInExOptions.ShowPlatformAwards();
            if (OptionsGui.Button("Review shortcut conflicts")) BepInExOptions.RequestCategory("Shortcuts");
            if (OptionsGui.Button("Review checkpoint options")) BepInExOptions.RequestCategory("Save Management");
            if (!WatcherSections.Begin("Command browser")) return;
            var search=OptionsGui.PathField("Find command or alias",query)??"";
            if (search!=query) { query=search; index=0; }
            var found=(Active?ReadMethods():RegisteredMethods)
                .Where(m=>Example(m).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)
                .OrderBy(m=>m.Name,StringComparer.OrdinalIgnoreCase).ThenBy(m=>m.GetParameters().Length).ToArray();
            GUILayout.Label(found.Length+" commands. Typed commands continue to use the game's policy.");
            if (found.Length>0)
            {
                index=Mathf.Clamp(index,0,found.Length-1);
                ModMain.DrawChoice("Command",index,found.Select(m=>m.Name+" • "+m.GetParameters().Length+" args").ToArray(),i=>index=i,39610);
                var action=found[index];
                var available=Active && CommandLineRun.MethodIsAvailable(action);
                string policy=(ConsoleCommands.IsRegistered(action)?"Toolkit":"Native or other mod")+" • "+
                    (available?"Available under current policy":"Blocked by current policy");
                string[] descriptions=action.GetParameters().Select(arg=>arg.Name+" • "+arg.ParameterType.Name+
                    (arg.ParameterType.IsEnum?" • "+String.Join(", ",Enum.GetNames(arg.ParameterType)):"")).ToArray();
                GUILayout.Label(policy);
                GUILayout.Label(Example(action));
                foreach(var arg in descriptions) GUILayout.Label(arg);
                GUILayout.Label(Audience(action));
                if (OptionsGui.Button("Read command details aloud"))
                    InfinityToolkit.Narration.Play(InfinityToolkit.Hub.Root,"",Example(action)+". "+policy+". "+
                        String.Join(". ",descriptions)+". "+Audience(action));
                if (available && ConsoleCommands.IsRegistered(action) && action.GetParameters().Length==0 &&
                    new[]{"CheckAchievements","ListActiveQuests","CheckAchievementStatus","IECancelReview","ShowAIState"}.Contains(action.Name) &&
                    OptionsGui.Button("Run selected inspection")) RepeatReviewed(action.Name);
            }
            days=OptionsGui.Toggle(days,"Wait in days instead of hours");
            foreach(string duration in new[]{"1","3","6","12"})
                if (OptionsGui.Button(String.Format(days ? Loc.Text("Set wait to {0} d") : Loc.Text("Set wait to {0} h"),duration)))
                    BepInExOptions.QueueControlsAction("Wait duration",()=>amount=duration);
            amount=OptionsGui.PathField("Wait duration",amount)??"";
            var clock=WorldTime.Instance;
            int hours,seconds;
            if (clock && clock.CurrentTime!=null && ConsolePolicy.TryTimeAdvance(amount,days,clock.HoursPerDay,clock.MinutesPerHour,
                clock.SecondsPerMinute,clock.CurrentTime.TotalSeconds,out hours,out seconds))
            {
                GUILayout.Label("Advance "+hours+" game hours • "+seconds+" seconds • Caed Nua notification "+
                    (ModMain.Preferences.Console.AdvanceStrongholdTimeWithCommands?"enabled":"off"));
                string command=(days?"WaitDays ":"WaitHours ")+amount;
                if (OptionsGui.Button("Review wait command")) BepInExOptions.QueueControlsAction("Review wait command",()=>RepeatReviewed(command));
            }
            else GUILayout.Label("Load a game and enter a positive whole duration within the world clock limit.");
        }
    }
}
#endif
