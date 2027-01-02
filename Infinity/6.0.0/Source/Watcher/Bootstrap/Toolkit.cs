using System;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NewIEMod
{
    internal static class Toolkit
    {
        private sealed class Request
        {
            public string Action, Target, Before, After, Consequences;
            public Func<bool> Valid;
            public Func<string> Apply;
            public Player Player;
            public Guid Session;
            public string Save;
            public int Loads;
            public int Scene, Tab, Frame;
            public bool Preference;
        }

        private static Request pending;
        private static string message;
        // Keep the same controls through input and repaint, even when focus accepts during Layout.
        private static Request layoutReview;
        private static string layoutMessage;
        private static OwnedPatchSet awards;
        private static float nextCheck;
        internal static bool Reviewing { get { return pending != null; } }

        internal static void Initialize(string root)
        {
            ToolkitProfiles.Initialize(root);
            AchievementDescriptions.Initialize(root);
            awards = new OwnedPatchSet("NewIEMod.PartyRewards",
                new PatchBinding(GameplayToolsFeatures.VerifiedPartyAward,
                    prefix: typeof(Toolkit).GetMethod("BeforeAward", BindingFlags.NonPublic | BindingFlags.Static)));
        }

        internal static void SetAwardPatch(bool enable)
        {
            if (enable) awards.Enable(); else if (awards.Active) awards.Disable();
        }

        internal static void Enable()
        {
            SetAwardPatch(ModMain.Preferences.Toolkit.Active.XpPercent != 100);
            WatcherTrades.Configure(ModMain.Preferences.CleanSales);
            WatcherExploration.Enable();
            WatcherDialogue.Enable();
            WatcherRecovery.Configure(ModMain.Preferences.Recovery != null && ModMain.Preferences.Recovery.Enabled);
        }

        internal static void Disable()
        {
            try { if (awards != null) SetAwardPatch(false); }
            finally
            {
                try { DisableTradingTools(); }
                finally
                {
                    try { WatcherRecovery.Configure(false); }
                    finally { try { WatcherGameplay.Disable(); } finally { try { WatcherExploration.Disable(); } finally { try { WatcherDialogue.Disable(); } finally { Reset(); } } } }
                }
            }
        }

        private static void DisableTradingTools()
        {
            try { WatcherTrades.Configure(false); }
            finally
            {
                try { WatcherPrices.Disable(); }
                finally { WatcherCrafting.Disable(); }
            }
        }

        internal static void Reset()
        {
            Cancel();
            nextCheck = 0;
            PartyEditor.Reset();
            PartyEditor.ResetSoulbound();
            WorldEditor.Reset();
            StrongholdPanel.Reset();
            ToolkitProfiles.Reset();
        }

        private static void DismissReview() { pending = null; message = null; }
        internal static void Cancel()
        {
            DismissReview();
            layoutReview = null;
            layoutMessage = null;
        }
        internal static void Status(string text) { message = text; }

        private static bool InSession()
        {
            return ModMain.Active && GameState.Instance && !GameState.IsLoading && GameState.IsInGameSession
                && GameState.s_playerCharacter && GameState.Instance.CurrentMap != null && !Cutscene.CutsceneActive && !GameState.IsCutsceneOrConversationRunning();
        }

        private static bool Editable()
        {
            return InSession() && !GameState.InCombat && !GameState.Instance.TrialOfIron;
        }

        internal static void Review(string action, string target, string current, string proposed, string effects,
            Func<bool> stillValid, Func<string> apply)
        {
            Begin(action, target, current, proposed, effects, stillValid, apply, false);
        }

        internal static void Preference(string action, string target, string current, string proposed, string effects,
            Func<bool> stillValid, Func<string> apply)
        {
            Begin(action, target, current, proposed, effects, stillValid, apply, true);
        }

        private static void Begin(string action, string target, string current, string proposed, string effects,
            Func<bool> stillValid, Func<string> apply, bool preference)
        {
            if (pending != null || stillValid == null || apply == null) return;
            if (!preference && !Editable()) { Status(Loc.Text("This save cannot be edited right now.")); return; }
            pending = new Request {
                Action = action, Target = target, Before = current, After = proposed, Consequences = effects,
                Valid = stillValid, Apply = apply, Frame = Time.frameCount, Tab = ModMain.SettingsTab,
                Session = GameState.s_playerCharacter ? GameState.s_playerCharacter.SessionID : Guid.Empty,
                Save = GameState.LoadedFileName, Loads = GameState.NumSceneLoads,
                Scene = SceneManager.GetActiveScene().handle, Player = GameState.s_playerCharacter, Preference = preference
            };
            message = null;
        }

        private static bool Commit()
        {
            var change = pending;
            if (change == null || Time.frameCount == change.Frame) return false;
            pending = null;
            try
            {
                if (change.Scene != SceneManager.GetActiveScene().handle || change.Tab != ModMain.SettingsTab ||
                    change.Loads != GameState.NumSceneLoads || change.Save != GameState.LoadedFileName ||
                    change.Session != (GameState.s_playerCharacter ? GameState.s_playerCharacter.SessionID : Guid.Empty) ||
                    (!change.Preference && (!Editable() || change.Player != GameState.s_playerCharacter)) || !change.Valid())
                {
                    Status(Loc.Text("The target changed. Review it again."));
                    return false;
                }
                if (!change.Preference && ModMain.Preferences.SaveManagement.BeforeChanges)
                {
                    if (!WatcherSaves.BeforeEdit(true)) { Status("Backup not verified. No change applied."); return false; }
                    if (!Editable() || change.Session != GameState.s_playerCharacter.SessionID ||
                        change.Player != GameState.s_playerCharacter || change.Loads != GameState.NumSceneLoads ||
                        change.Scene != SceneManager.GetActiveScene().handle || !change.Valid())
                    { Status("Backup verified but the target changed. Review it again."); return false; }
                }
                Status(change.Apply());
                return true;
            }
            catch (Exception error)
            {
                ModMain.FeatureError("reviewed action", error);
                Status(Loc.Text("The action could not be verified. Check the current state before continuing or reload your earlier save."));
                return false;
            }
            finally { WatcherSaves.EndEdit(); }
        }

        private static void DrawReview(Request change)
        {
            GUILayout.Label(Loc.Text("Review changes"), GUI.skin.box);
            GUILayout.Label(Loc.Text(change.Action) + "  ·  " + Loc.Text(change.Target));
            // A character import can contain hundreds of records. Keep each row
            // within its own Unity text mesh, inside the existing scroll view.
            if (change.Tab == 4 || (change.Before ?? "").Contains("\n") || (change.After ?? "").Contains("\n"))
            {
                GUILayout.Label(Loc.Text("Current value"));
                foreach (var line in (change.Before ?? "").Split('\n')) GUILayout.Label(line);
                GUILayout.Label(Loc.Text("New value"));
                foreach (var line in (change.After ?? "").Split('\n')) GUILayout.Label(line);
            }
            else
            {
                GUILayout.Label(Loc.Text("Current value") + "  " + Loc.Text(change.Before));
                GUILayout.Label(Loc.Text("New value") + "  " + Loc.Text(change.After));
            }
            GUILayout.Label(Loc.Text(change.Consequences));
            if (!change.Preference)
                GUILayout.Label(Loc.Text("Make a separate manual save first. To recover, reload that save. Removing IE Mod cannot undo changes stored in a save."));
            bool cancel = OptionsGui.Button("Cancel");
            bool confirm = OptionsGui.Button("Confirm change");
            if (pending != change) return;
            if (cancel) DismissReview();
            else if (confirm) Commit();
        }

        private static void DrawExploration()
        {
            var settings = ModMain.Preferences;
            GUILayout.Label("Eligible loot   ·   Nearby radius " + (DetectionFeatures.ExtendAreaLoot ? "+2 m" : "Native") +
                "   ·   Interaction reach " + (DetectionFeatures.ExtendLootReach ? "+1 m" : "Native"));
            GUILayout.Label("Detection   ·   " + (ScoutingFeatures.DetectionActive ? "Full scouting range" :
                DetectionFeatures.AutoDetectTraps ? "Scouting range for eligible traps" : "Native"));
            GUILayout.Label("Loot bonuses require eligible containers and a reachable path. Loading, dialogue and combat restrict exploration.");
            if (OptionsGui.Button("Movement and scouting   /   Controls")) BepInExOptions.RequestCategory("Controls");
            bool detect = OptionsGui.Toggle(settings.AutoDetectTraps, "Use scouting detection for traps");
            bool loot = OptionsGui.Toggle(settings.ExtendAreaLoot, "Extend nearby area loot by 2 m");
            bool reach = OptionsGui.Toggle(settings.ExtendLootReach, "Extend loot interaction reach by 1 m");
            if (detect == settings.AutoDetectTraps && loot == settings.ExtendAreaLoot && reach == settings.ExtendLootReach) return;
            try
            {
                DetectionFeatures.Configure(detect, loot, reach);
                settings.AutoDetectTraps = detect;
                settings.ExtendAreaLoot = loot;
                settings.ExtendLootReach = reach;
            }
            catch (Exception error)
            {
                ModMain.FeatureError("exploration", error);
                Status(Loc.Text("Could not apply exploration settings."));
            }
        }

        internal static bool DrawPending(int tab)
        {
            if (Event.current.type == EventType.Layout)
            {
                if (pending != null && pending.Tab != tab) Cancel();
                layoutReview = pending;
                layoutMessage = message;
            }
            if (!String.IsNullOrEmpty(layoutMessage)) GUILayout.Label(layoutMessage, GUI.skin.box);
            if (layoutReview == null) return false;
            DrawReview(layoutReview);
            return true;
        }

        internal static void Draw(int tab)
        {
            if (DrawPending(tab)) return;
            if (tab == 19) { WatcherSaves.Draw(); return; }
            if (tab == 13) { ToolkitProfiles.Draw(); return; }
            if (tab == 18 && (!ModMain.Active || !InSession() || GameState.InCombat))
            {
                StrongholdPanel.DrawUnavailable();
                return;
            }
            if (!ModMain.Active) { GUILayout.Label(Loc.Text("Enable IE Mod to use these tools.")); return; }
            if (tab == 15 && !GameState.IsInGameSession) PartyFeatures.Draw();
            if (tab == 15 && InSession()) { WatcherGameplay.Draw(); WatcherVisuals.Draw(); }
            if (tab == 16 && !GameState.InCombat) DrawExploration();
            if (!InSession() || GameState.InCombat)
            {
                GUILayout.Label(Loc.Text("Open the game options during exploration outside combat."));
                return;
            }
            if (GameState.Instance.TrialOfIron)
                GUILayout.Label(Loc.Text("Trial of Iron has no separate recovery slot. Save edits are disabled."));
            else
                GUILayout.Label(Loc.Text("Keep a separate manual save before making changes."));
            PartyEditor.DrawFocusedResult(tab);
            switch (tab)
            {
                case 14: PartyEditor.ItemsByTask(); break;
                case 15: PartyEditor.DrawParty(); break;
                case 16: WatcherExploration.Draw(); WorldEditor.DrawWorld(); break;
                case 17: WorldEditor.DrawJournal(); WatcherDialogue.Draw(); break;
                case 18: StrongholdPanel.Draw(); break;
            }
        }

        // Scale positive party rewards once, before native party size bonuses and logging.
        // Leave direct character grants, level thresholds and negative adjustments alone.
        private static void BeforeAward(ref int __0)
        {
            if (__0 <= 0 || !ModMain.Active || !GameState.Instance || GameState.Instance.TrialOfIron || GameState.IsLoading || !GameState.IsInGameSession) return;
            __0 = GameplayProfile.ScaleAward(__0, ModMain.Preferences.Toolkit.Active.XpPercent);
        }

        internal static void Tick()
        {
            WatcherGameplay.Tick();
            WatcherExploration.Tick();
            WatcherRecovery.Tick();
            var policy = ModMain.Preferences.Toolkit.Active;
            if (policy.HealBelow == 0 || Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 1f;
            if (!Editable() || GameState.Paused || BepInExOptions.Open || !UIWindowManager.KeyInputAvailable) return;
            var members = PartyMemberAI.PartyMembers;
            if (members == null) return;
            foreach (var member in members)
            {
                if (!member || member.Secondary || !member.IsActiveInParty || !member.IsControllablePartyMember()) continue;
                var health = member.GetComponent<Health>();
                if (!health || health.IsDeadOrUnconscious || !(health.CurrentHealth > 0) || !(health.MaxHealth > 0)) continue;
                if (health.CurrentHealth < health.MaxHealth * (policy.HealBelow / 100f))
                    health.AddHealth(health.MaxHealth - health.CurrentHealth);
            }
        }
    }
}
