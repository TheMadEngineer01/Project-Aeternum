#if BEPINEX
using System;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public sealed class PartyFeatureSettings
    {
        public bool ExpandParty;
        public bool EligibleBanter;
        public void Validate() { } // Both switches are optional XML booleans.
    }

    internal static class PartyFeatures
    {
        private static OwnedPatchSet banter;
        private static bool rejected, held;
        private static string layoutHint;
        private static readonly FieldInfo Resting = typeof(GameState).GetField("s_inRestMode", BindingFlags.NonPublic | BindingFlags.Static);
        private static readonly FieldInfo Running = typeof(Timer).GetField("m_Running", BindingFlags.NonPublic | BindingFlags.Instance);

        internal static bool Expanded { get { return PartyRosterHooks.Active; } }
        internal static bool BanterEnabled { get { return banter != null && banter.Active; } }
        internal static bool CanDisable()
        {
            return !Expanded || PartyRosterHooks.CanRestore();
        }

        internal static void Apply(PartyFeatureSettings settings, bool enabled)
        {
            if (!enabled || settings == null) { Disable(); return; }
            ConfigureBanter(settings.EligibleBanter);
            rejected = false;
            if (!settings.ExpandParty)
            {
                if (Expanded)
                {
                    if (!CanDisable()) throw new InvalidOperationException("Restore the six-member limit only at an empty main menu.");
                    PartyRosterHooks.Disable();
                }
                return;
            }
            if (Expanded) return;
            // An incompatible roster owner leaves the other IE Mod features usable.
            if (!PartyRosterHooks.AtTitle() || PartyRosterHooks.Conflict()) { rejected = true; return; }
            PartyRosterHooks.Enable();
        }

        internal static void Disable()
        {
            PartyHud.Restore();
            ConfigureBanter(false);
            PartyRosterHooks.Disable();
            rejected = false;
        }

        internal static void Update()
        {
            if (held && (!GameState.IsInGameSession || GameState.IsLoading)) held = false;
            if (!Expanded || Time.frameCount % 120 != 0 || !PartyRosterHooks.AtTitle()) return;
            // A loader may finish registering another party owner after the title first appears.
            if (PartyRosterHooks.Conflict()) { PartyRosterHooks.Disable(); rejected = true; }
        }

        private static void ConfigureBanter(bool enable)
        {
            if (!enable)
            {
                if (BanterEnabled) banter.Disable();
                held = false;
                return;
            }
            if (Resting == null || Running == null) throw new MissingFieldException("Native banter guard");
            if (banter == null)
            {
                var update = typeof(Timer).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
                var prefix = typeof(PartyFeatures).GetMethod(nameof(BeforeTimer), BindingFlags.Static | BindingFlags.NonPublic);
                banter = new OwnedPatchSet("NewIEMod.NativeBanter", new PatchBinding(update, prefix: prefix));
            }
            banter.Enable();
        }

        // This timer is created by the native area. Its original OnTimerFinished
        // script owns the random roll, language, history, assignments and dialogue.
        // Never create a timer, restart it, edit a global, or select a node here.
        private static bool BeforeTimer(Timer __instance, bool ___m_Running)
        {
            if (!___m_Running || !__instance || __instance.Delay > Time.deltaTime || GameState.IsLoading ||
                __instance.name != "Timer_Banter_Delay") return true;

            held = false;
            var script = __instance.GetComponent<ScriptEvent>();
            if (!script || !script.HasScriptType(ScriptEvent.ScriptEvents.OnTimerFinished)) return true;
            var globals = GlobalVariables.Instance;
            if (globals == null || globals.GetVariable("bBanterDisabled") != 0 ||
                globals.GetVariable("bBanterReady") != 1) return true;

            var chat = ConversationManager.Instance;
            var barks = UIBarkstringManager.Instance;
            var hud = UIWindowManager.Instance;
            held = !GameState.IsInGameSession || GameState.GameOver || GameState.Paused ||
                   GameState.InCombat || GameState.IsInCutscene ||
                   GameState.IsCutsceneOrConversationRunning() || Cutscene.CutsceneActive ||
                   (bool)Resting.GetValue(null) || chat == null || barks == null || hud == null ||
                   hud.IsAnyWindowOpen(null, null) || UIWindowManager.IsMessageBoxShowing() ||
                   chat.IsConversationOrSIRunning() || chat.GetActiveBarkstringConversationsForHUD().Count != 0 ||
                   barks.GetActiveBarks().Count != 0;
            return !held;
        }

        internal static void Draw()
        {
            var settings = ModMain.Preferences.PartyFeatures;
            bool atTitle = !GameState.IsInGameSession;
            if (Event.current.type == EventType.Layout)
                layoutHint = rejected ? Loc.Text("Party expansion is unavailable. Check for another party-size mod and use the main menu.") :
                    (held && BanterEnabled ? Loc.Text("Waiting for a quiet moment for native banter.") : null);

            if (atTitle)
            {
                bool next = OptionsGui.Toggle(settings.ExpandParty, "Allow up to 12 active party members");
                if (next != settings.ExpandParty)
                {
                    bool before = settings.ExpandParty;
                    Toolkit.Preference("Allow up to 12 active party members", "Party",
                        before ? "12" : "6", next ? "12" : "6",
                        "Keep a separate save. Enable this before loading more than six active members. Return to six or fewer and save before turning it off.",
                        () => ModMain.Active && settings == ModMain.Preferences.PartyFeatures &&
                            before == settings.ExpandParty && PartyRosterHooks.AtTitle() && (next || CanDisable()),
                        () =>
                        {
                            if (next && PartyRosterHooks.Conflict())
                            {
                                rejected = true;
                                return Loc.Text("Another party-size mod controls this roster.");
                            }
                            if (next) PartyRosterHooks.Enable(); else PartyRosterHooks.Disable();
                            if (Expanded != next) throw new InvalidOperationException("Party storage remained in use.");
                            rejected = false;
                            settings.ExpandParty = next;
                            return next ? Loc.Text("Active party limit set to 12.") : Loc.Text("Six-member limit restored.");
                        });
                }
            }
            else
                GUILayout.Label(Expanded ? Loc.Text("Active party limit set to 12.") :
                    Loc.Text("Change the active party limit at the main menu before loading a save."));
            GUILayout.Label(Loc.Text("Keep a separate save. Enable this before loading more than six active members. Return to six or fewer and save before turning it off."));
            bool banterNext = OptionsGui.Toggle(settings.EligibleBanter, "Wait for a quiet moment for native banter");
            if (banterNext != settings.EligibleBanter)
            {
                try { ConfigureBanter(banterNext); settings.EligibleBanter = banterNext; }
                catch (Exception error) { ModMain.FeatureError("native banter", error); Toolkit.Status(Loc.Text("Could not change native banter timing.")); }
            }
            GUILayout.Label(Loc.Text("Preserve eligible area banter during interruptions. The game chooses the speakers, chance and dialogue."));
            if (!string.IsNullOrEmpty(layoutHint)) GUILayout.Label(layoutHint);
        }
    }
}
#endif
