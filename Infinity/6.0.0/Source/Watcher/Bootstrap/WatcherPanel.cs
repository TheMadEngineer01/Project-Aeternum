using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace InfinityToolkit
{
    internal static partial class PillarsReward
    {
        internal static bool RewardBusy { get { return working || queuedAdd != null || pending != null; } }
    }
}

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        // Reuse the Watcher's verified save path. Leave the reward undo/restore slot separate.
        internal static bool ChestCheckpoint(out string title)
        {
            title = "Infinity Chest " + Guid.NewGuid().ToString("N").Substring(0,12);
            if (InfinityToolkit.PillarsReward.RewardBusy || InfinityToolkit.Hub.Visible ||
                !BepInExOptions.Open || !BepInExOptions.CanShow || GameState.IsCutsceneOrConversationRunning()) return false;
            var plan = CaptureAddition();
            return plan != null && SaveAddition(plan,title,false) && plan.Current();
        }
    }

    public static partial class AbilityFeatures
    {
        static int usagePage;
        static bool showFiles;
        static readonly string[] sections = { "Arcane Veil", "Party abilities", "Equipment", "Figurines" };
        static void RecoveryMenu(AbilitySettings draft, Action<AbilitySettings> configure)
        {
            GUILayout.Label("Usage & Recovery");
            usagePage = OptionsGui.SelectionGrid("Recovery category",usagePage, sections,2);
            if (!ModMain.Active) GUILayout.Label("Enable IE Mod to use your settings. Save preferences keeps them for later sessions.");
            if (usagePage == 0) { UsagePanel(draft,configure); DrawVeilState(); }
            if (usagePage == 1 || usagePage == 2)
            {
                if (!String.IsNullOrEmpty(WatcherRecharge.Message)) GUILayout.Label(WatcherRecharge.Message);
                if (draft.EnableAbilityMods)
                {
                    GUILayout.Label("File customization is active. Party and equipment rules are paused.");
                    if (OptionsGui.Button("Use in-game controls instead"))
                    {
                        var fresh = draft.Clone(); fresh.EnableAbilityMods = false; configure(fresh);
                    }
                }
                if (usagePage == 1) WatcherRecharge.Draw();
                else WatcherEquipment.Draw();
            }
            if (usagePage == 3)
            {
                DrawFigurines();
                InspectFigurines();
            }
            GUILayout.Label("Spell tiers have their own recovery options on the Spells page.");
        }
    }

    internal static partial class WatcherRecharge
    {
        static GenericAbility selected;
        static PartyUse draft;
        static int page;
        static string feedback;
        static bool reviewReset;
        static readonly string[] modes = { "Follow group", "Per rest", "Per encounter" };
        static readonly string[] counts = { "Keep original", "1","2","3","4","5","6","7","8","9","10" };

        static void ClearSelection()
        {
            selected = null; draft = null; page = 0; feedback = null; reviewReset = false;
        }

        internal static void Hud()
        {
            var prefs = ModMain.Preferences;
            bool undo = prefs.HudBeforeClean >= 0 && prefs.HudBeforeClean < 16;
            GUILayout.Label("Clean UI hides the central background, button artwork and portrait highlights.");
            if (!OptionsGui.Button(undo ? "Restore previous HUD" : "Apply Clean UI")) return;
            int before = WatcherHudPreset.Capture(prefs.UI);
            if (ModMain.ConfigureUI(WatcherHudPreset.WithFlags(prefs.UI, undo ? prefs.HudBeforeClean : 15)))
                prefs.HudBeforeClean = undo ? -1 : before;
        }

        static bool EditAllowed()
        {
            return !GameState.IsLoading && (BepInExOptions.TitleScreen ||
                (Live() && !GameState.InCombat && !GameState.IsCutsceneOrConversationRunning() && !Toolkit.Reviewing));
        }

        static void Commit(PartyRecovery value)
        {
            if (!EditAllowed()) { feedback = "Finish combat or dialogue and close other reviews first."; return; }
            var next = value.Validated();
            ModMain.Preferences.PartyRules = next;
            foreach (var entry in pending.ToArray())
                if (!entry.Key || !next.Encounter(entry.Key.EffectType == GenericAbility.AbilityType.Racial, next.Find(entry.Value.Key)))
                    pending.Remove(entry.Key);
            ClearSelection();
            feedback = "Updated. Save preferences to keep these settings after quitting.";
        }

        static IEnumerable<GenericAbility> Available()
        {
            foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
            {
                if (!member) continue;
                var actor = member.GetComponent<CharacterStats>();
                if (!actor) continue;
                foreach (var ability in actor.ActiveAbilities)
                    if (Eligible(ability) && Key(ability) != null) yield return ability;
            }
        }

        internal static void Draw()
        {
            var prefs = ModMain.Preferences.PartyRules;
            GUILayout.Label("Only learned, ungrouped per-rest abilities. Arcane Veil, equipment and spells are separate.");
            if (!String.IsNullOrEmpty(feedback)) GUILayout.Label(feedback);
            if (!EditAllowed()) { GUILayout.Label("Use the title screen or a regular save outside combat and dialogue."); return; }
            bool classes = OptionsGui.Toggle(prefs.ClassEncounter, "Recover class abilities per encounter");
            bool racial = OptionsGui.Toggle(prefs.RacialEncounter, "Recover racial abilities per encounter");
            if (classes != prefs.ClassEncounter || racial != prefs.RacialEncounter)
            {
                var next = prefs.Validated(); next.ClassEncounter = classes; next.RacialEncounter = racial;
                Commit(next); return;
            }
            GUILayout.Label("Off keeps per-rest recovery. Individual choices take priority for all party members with that ability.");
            GUILayout.Label("Saving during combat or changing areas can interrupt recovery. Rest to recover spent uses.");
            if (prefs.Any && OptionsGui.Button("Reset party ability rules")) reviewReset = true;
            if (reviewReset)
            {
                if (OptionsGui.Button("Confirm reset to original uses")) { Commit(new PartyRecovery()); return; }
                if (OptionsGui.Button("Keep party rules")) reviewReset = false;
                return;
            }
            if (prefs.Overrides.Length > 0)
            {
                foreach (var row in prefs.Overrides)
                    if (OptionsGui.Button("Clear exception   /   " + row.Label))
                    {
                        var clear = prefs.Validated(); clear.Put(new PartyUse { Key=row.Key, Label=row.Label });
                        Commit(clear); return;
                    }
            }
            if (!Live()) { GUILayout.Label("Enable IE Mod and load a regular save to choose a party ability."); return; }
            var rows = Available().Distinct().OrderBy(a => a.Name()).ToList();
            if (draft != null)
            {
                if (!selected || !rows.Contains(selected) || draft.Key != Key(selected))
                { ClearSelection(); feedback = "Party changed. Choose the ability again."; return; }
                var change = draft;
                GUILayout.Label("Editing   /   " + change.Label);
                ModMain.DrawChoice("Recovery", change.Rule, modes, n => change.Rule=n, 8141);
                ModMain.DrawChoice("Maximum uses", change.Limit, counts, n => change.Limit=n, 8142);
                bool encounter = prefs.Encounter(selected.EffectType == GenericAbility.AbilityType.Racial,change);
                GUILayout.Label("After applying   /   " + counts[change.Limit] + "   /   " + (encounter ? "Per encounter" : "Per rest"));
                if (OptionsGui.Button("Apply party ability rule"))
                {
                    var revised = prefs.Validated();
                    if (revised.Put(change)) Commit(revised);
                    else feedback = "Cannot add this rule. Clear an exception and try again.";
                    return;
                }
                if (OptionsGui.Button("Cancel ability edit")) ClearSelection();
                return;
            }
            if (rows.Count == 0) { GUILayout.Label("No eligible per-rest abilities found in the active party."); return; }
            page = Math.Min(page,(rows.Count - 1)/6);
            if (page > 0 && OptionsGui.Button("Previous abilities")) --page;
            if ((page+1)*6 < rows.Count && OptionsGui.Button("More abilities")) ++page;
            foreach (var a in rows.Skip(page*6).Take(6))
            {
                string key = Key(a), name = a.Name();
                if (String.IsNullOrWhiteSpace(name)) continue;
                var custom = prefs.Find(key);
                bool race = a.EffectType == GenericAbility.AbilityType.Racial;
                string label = a.Owner.GetComponent<CharacterStats>().Name() + "   /   " + name + "   " +
                    WatcherMagicRules.Balance(a.UsesLeft(),(int)a.MaxCooldown) +
                    (Frequency(a) == GenericAbility.CooldownMode.PerEncounter ? " per encounter" : " per rest");
                GUILayout.Label((race ? "Racial" : "Class") +
                    ((race ? prefs.RacialEncounter : prefs.ClassEncounter) ? " group per encounter" : " group per rest") +
                    (custom == null ? ", no exception" : ", exception " + modes[custom.Rule] + ", " + counts[custom.Limit]));
                if (!OptionsGui.Button(label)) continue;
                var prior = prefs.Find(key);
                draft = new PartyUse { Key=key, Label=name.Length > 160 ? name.Substring(0,160) : name,
                    Rule=prior == null ? 0 : prior.Rule, Limit=prior == null ? 0 : prior.Limit };
                selected = a;
                feedback = null;
                break;
            }
        }
    }
}
