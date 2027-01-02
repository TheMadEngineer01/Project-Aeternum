#if BEPINEX
using System;
using System.IO;
using System.Linq;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static class WatcherSaves
    {
        static readonly WatcherSavePolicy schedule = new WatcherSavePolicy();
        static string message, queued, pendingLeaf, pendingStamp, pendingLabel;
        static string priorFile, verifiedFile;
        internal static string EditBackup;
        internal static void EndEdit() { priorFile=verifiedFile=EditBackup=null; }
        internal static bool SameEditFile(string value)
        {
            return String.Equals(value,GameState.LoadedFileName,StringComparison.Ordinal) ||
                (EditBackup!=null && value==priorFile && verifiedFile==GameState.LoadedFileName);
        }
        static Guid pendingOwner;
        static int pendingLoads;
        static bool busy, advanced, confirm, consent;
        static float nextCheck;
        static WatcherSaveOptions Options { get { return ModMain.Preferences.SaveManagement; } }
        internal static bool LegacyAllowed { get { return consent; } }
        static bool Iron { get { return GameState.Instance && GameState.Instance.TrialOfIron ||
            GameState.Option != null && GameState.Option.TrialOfIron; } }
        static bool Session { get { return ModMain.Active && GameState.Instance && GameState.s_playerCharacter &&
            GameState.IsInGameSession && GameState.Instance.CurrentMap != null && !GameState.IsLoading; } }
        static bool Ready { get { return Session && !Iron && !GameState.InCombat && !GameState.CannotSaveBecauseInCombat &&
            !Cutscene.CutsceneActive && !GameState.IsCutsceneOrConversationRunning() &&
            !GameState.CurrentSceneIsTransitionScene() && !Toolkit.Reviewing &&
            !InfinityToolkit.PillarsReward.RewardBusy && !InfinityToolkit.Hub.Visible; } }
        static void Notify(string text)
        {
            message = text;
            var sink = Notice;
            if (sink != null) sink(text);
        }
        internal static Action<string> Notice;
        internal static void Reset()
        {
            EndEdit();
            schedule.Clear(); busy = advanced = consent = confirm = false;
            queued = pendingLeaf = pendingStamp = pendingLabel = message = null;
            nextCheck = 0;
        }

        internal static void DrawTransitions()
        {
            var current = ModMain.Preferences.TransitionAutosave;
            bool legacy = current == TransitionAutosavePolicy.LegacyDisableAutosave;
            var choices = new[] { "Game default", "Before every transition", "Disable transition autosaves (preserve Trial of Iron)",
                    "After transition — at least 15 minutes", "After transition — at least 30 minutes",
                    "Before transition — at least 15 minutes", "Before transition — at least 30 minutes" };
            if (legacy) choices=choices.Concat(new[]{consent ? "Historical override active" : "Historical override suspended"}).ToArray();
            ModMain.DrawChoice("Area-transition autosaves", (int)current, choices,
                value => { if (value>=7) return; consent = false; confirm = false; ModMain.ConfigureAutosave((TransitionAutosavePolicy)value); },905);
            if (legacy)
            {
                GUILayout.Label(consent ? "Warning — automatic saves are disabled, including Trial of Iron. Explicit Iron saves still work."
                    : "Historical preference suspended. Automatic Iron saves are protected until you confirm for this session.");
                if (OptionsGui.Button("Return to native autosaves")) {
                    consent = confirm = false;
                    ModMain.ConfigureAutosave(TransitionAutosavePolicy.Original);
                }
            }
            else GUILayout.Label("Explicit Trial of Iron saves always use game rules.");
            if (OptionsGui.Button(advanced ? "Hide advanced autosaves" : "Advanced autosaves"))
            { advanced = !advanced; confirm = false; }
            if (!advanced) return;
            if (!confirm)
            {
                if (OptionsGui.Button("Review historical autosave override")) confirm = true;
                return;
            }
            GUILayout.Label("This can remove your automatic Trial of Iron recovery point. Explicit Iron saves are unaffected. Confirm again after restarting.");
            if (OptionsGui.Button("Cancel override")) confirm = false;
            else if (OptionsGui.Button("I understand — suppress automatic Iron saves"))
            {
                consent = ModMain.ConfigureAutosave(TransitionAutosavePolicy.LegacyDisableAutosave);
                confirm = false;
            }
        }

        static SaveGameInfo[] History()
        {
            if (!Session || Iron || SaveGameInfo.CachedSaveGameInfo == null) return new SaveGameInfo[0];
            Guid id = GameState.s_playerCharacter.SessionID;
            return SaveGameInfo.CachedSaveGameInfo.Where(s => s != null && s.SessionID == id && !s.TrialOfIron &&
                !s.GameComplete && !String.IsNullOrEmpty(s.FileName) && s.FileName == Path.GetFileName(s.FileName)
                && s.FileName.EndsWith(".savegame",StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(s => WatcherSaveClock.Utc(s.RealTimestamp)).ToArray();
        }
        static bool IsOurs(SaveGameInfo item)
        {
            return item.UserSaveName != null && item.UserSaveName.StartsWith("Watcher ",StringComparison.Ordinal)
                && item.FileName == item.SessionID.ToString("D")+" "+item.UserSaveName+".savegame";
        }
        static string Stamp(string leaf) { return WatcherCompanionRecord.Key(GameResources.SaveGamePath,leaf); }
        static string Age(SaveGameInfo last)
        {
            if (last == null) return "No save found for this character.";
            return WatcherSaveClock.Describe(last.RealTimestamp, DateTime.UtcNow);
        }
        static void ReviewLoad(SaveGameInfo item)
        {
            try
            {
                string stamp = Stamp(item.FileName);
                if (String.IsNullOrEmpty(stamp)) throw new IOException();
                pendingStamp = stamp; pendingLeaf = item.FileName; pendingLabel = item.UserSaveName;
                pendingOwner = item.SessionID; pendingLoads = GameState.NumSceneLoads;
            }
            catch { Notify("The checkpoint cannot be verified. Nothing loaded."); }
        }
        internal static Guid ShortcutOwner
        {
            get
            {
                return Ready && !busy && queued==null && pendingLeaf==null ?
                    GameState.s_playerCharacter.SessionID : Guid.Empty;
            }
        }
        internal static void Draw()
        {
            var settings = Options;
            GUILayout.Label("Save Management   ·   "+ (Session ? Iron ? "Trial of Iron" : "Current character" : "No loaded character"));
            if (!String.IsNullOrEmpty(message)) GUILayout.Label(message);
            if (WatcherShortcuts.DrawSaveReview()) return;
            DrawTransitions();
            GUILayout.Label("Scheduled saves use the game’s rotating autosave slots. Named backups are separate. No existing manual saves are deleted.");
            settings.AfterCombat = OptionsGui.Toggle(settings.AfterCombat,"Autosave after combat");
            settings.AfterDialogue = OptionsGui.Toggle(settings.AfterDialogue,"Autosave after conversation or cutscene");
            GUILayout.Label(settings.Interval == 0 ? "Timed autosaves off" : "Autosave every "+settings.Interval+" min of session time");
            settings.Minutes = (int)OptionsGui.SteppedSlider("Minutes between saves",settings.Interval,0,120,1);
            settings.BeforeChanges = OptionsGui.Toggle(settings.BeforeChanges,"Require a named backup before reviewed game edits");
            if (!Session || Iron)
            {
                GUILayout.Label("Load a regular save and enable the Toolkit to use checkpoints and history. No extra saves or restores during Trial of Iron.");
                return;
            }
            if (!Ready || busy) { GUILayout.Label("Waiting for safe exploration outside combat or dialogue."); return; }
            if (!String.IsNullOrEmpty(pendingLeaf))
            {
                GUILayout.Label("Load "+pendingLabel+"? All unsaved progress since this checkpoint will be lost.");
                if (OptionsGui.Button("Cancel recovery")) pendingLeaf = null;
                else if (OptionsGui.Button("Load verified checkpoint")) Command("Load");
                return;
            }
            if (OptionsGui.Button("Create checkpoint")) Command("Checkpoint");
            if (OptionsGui.Button("Create named backup")) Command("Backup");
            var history = History();
            GUILayout.Label("Last save   "+Age(history.FirstOrDefault()));
            foreach (var item in history.Take(20))
            {
                GUILayout.Label(item.UserSaveName+"   ·   "+item.MapName+"   ·   "+Age(item));
                if (IsOurs(item) && OptionsGui.Button("Recover "+item.UserSaveName)) ReviewLoad(item);
            }
            if (history.Length > 20) GUILayout.Label("Showing the newest 20. Open the game’s Load menu for older saves.");
        }
        internal static bool BookCheckpoint(out string checkpoint)
        {
            checkpoint = null;
            if (queued != null || !Ready || !Named("Grimoire")) return false;
            checkpoint = Path.GetFileNameWithoutExtension(GameState.LoadedFileName);
            return !String.IsNullOrEmpty(checkpoint);
        }
        static bool Named(string reason)
        {
            if (!Ready || busy) return false;
            busy = true;
            try
            {
                string title = "Watcher "+reason+" "+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+" "+Guid.NewGuid().ToString("N").Substring(0,8);
                string old=GameState.LoadedFileName;
                if (!PartyEditor.SaveWatcherPoint(title)) return false;
                if (reason=="Before edit")
                {
                    priorFile=old; verifiedFile=GameState.LoadedFileName;
                    EditBackup=title;
                }
                Notify("Verified "+title+" UTC."); return true;
            }
            catch (Exception error) { ModMain.FeatureError("checkpoint",error); return false; }
            finally { busy = false; }
        }
        internal static bool BeforeEdit(bool keepFileTransition=false)
        {
            if (Options == null || !Options.BeforeChanges) return true;
            bool ok=queued == null && Named("Before edit");
            if (!keepFileTransition || !ok) EndEdit();
            return ok;
        }
        internal static bool Command(string id)
        {
            if (!ModMain.Active || busy || queued != null) return false;
            if (id == "LastSave") { Notify(Age(History().FirstOrDefault())); return true; }
            if (id != "Checkpoint" && id != "Backup" && id != "Load") return false;
            if (!Ready) { Notify("Return to safe exploration in a regular game first."); return false; }
            if (id != "Load") { pendingOwner = GameState.s_playerCharacter.SessionID; pendingLoads = GameState.NumSceneLoads; }
            queued = id; return true;
        }
        internal static void Tick()
        {
            try
            {
                if (ModMain.Preferences.TransitionAutosave != TransitionAutosavePolicy.LegacyDisableAutosave) consent = false;
                if (!BepInExOptions.Open || (ModMain.SettingsTab!=0 && ModMain.SettingsTab!=19)) advanced=confirm=false;
                if (!Session || Iron)
                {
                    queued = pendingLeaf = null; schedule.Clear(); return;
                }
                if (pendingLeaf != null && (!BepInExOptions.Open || ModMain.SettingsTab != 19 ||
                    pendingOwner != GameState.s_playerCharacter.SessionID || pendingLoads != GameState.NumSceneLoads)) pendingLeaf = null;
                if (queued != null)
                {
                    var task = queued; queued = null;
                    if (!Ready || GameState.s_playerCharacter.SessionID != pendingOwner || pendingLoads != GameState.NumSceneLoads)
                    { Notify("The session changed. No request sent."); return; }
                    if (task == "Load")
                    {
                        string leaf = pendingLeaf; pendingLeaf = null;
                        SaveGameInfo.WaitUntilSafeToSaveLoad();
                        if (leaf == null || !Ready || History().Count(s=>s.FileName==leaf && IsOurs(s)) != 1 ||
                            Stamp(leaf) != pendingStamp || !GameResources.LoadGame(leaf))
                            Notify("Recovery refused. Recheck the file and party.");
                        else Notify("The game accepted the load request.");
                    }
                    else if (!Named(task)) Notify("Checkpoint could not be verified. Check the Load menu before trying again.");
                    schedule.Clear();
                    return;
                }
                if (busy || Time.realtimeSinceStartup < nextCheck) return;
                nextCheck = Time.realtimeSinceStartup + .25f;
                if (schedule.Step(Options,GameState.s_playerCharacter.SessionID,GameState.NumSceneLoads,
                    Time.realtimeSinceStartup,GameState.InCombat,GameState.IsCutsceneOrConversationRunning() || Cutscene.CutsceneActive,
                    Ready && !GameState.Paused && !BepInExOptions.Open && !consent))
                {
                    busy = true;
                    try { Notify(AutosaveFeatures.Scheduled() ? "Autosave verified at "+DateTime.Now.ToString("T") : "Autosave unconfirmed. Check the Load menu."); }
                    finally { busy = false; }
                }
            }
            catch (Exception e) { Notify("Save request failed. Check the Load menu."); ModMain.FeatureError("save management",e); }
        }
    }

    internal static partial class PartyEditor
    {
        internal static bool SaveWatcherPoint(string title)
        {
            var plan = CaptureAddition();
            return plan != null && SaveAddition(plan,title,false) && plan.Current();
        }
    }
}
#endif
