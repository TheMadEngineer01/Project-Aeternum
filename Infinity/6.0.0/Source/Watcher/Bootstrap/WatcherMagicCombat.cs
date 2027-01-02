using System;
using System.Collections.Generic;
using System.Linq;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static partial class CombatFeatures
    {
        private static void DrawEngagementChoices(CombatSettings value,Action<CombatSettings> configure)
        {
            if (value.DisableEngagement)
            {
                GUILayout.Label("The combined preset overrides all three individual choices. Turn it off to restore them.");
                return;
            }
            var next = value.Clone();
            next.SuppressDisengagement = OptionsGui.Toggle(value.SuppressDisengagement,"Stop disengagement attacks");
            next.HideEngagementIndicators = OptionsGui.Toggle(value.HideEngagementIndicators,"Hide engagement indicators");
            next.HideEngagementLog = OptionsGui.Toggle(value.HideEngagementLog,"Hide engagement log messages");
            if (next.HideEngagementIndicators != value.HideEngagementIndicators ||
                next.SuppressDisengagement != value.SuppressDisengagement || next.HideEngagementLog != value.HideEngagementLog)
                configure(next);
        }

        private static void DrawCombatEffects(CombatSettings value)
        {
            GUILayout.Label("The game still tracks engagement and sends AI events even with hidden indicators.");
            switch (value.FriendlyFire)
            {
                case FriendlyFirePolicy.OriginalAndBlues:
                    GUILayout.Label("Allies get a miss after a defended hit check. All-target effects skip allies unless the game also allows a hostile target. Player traps spare the party. Neutral actors have no extra protection.");
                    break;
                case FriendlyFirePolicy.Rewrite:
                    GUILayout.Label("Friendly and neutral hit rolls are blocked. All-target areas still allow hostile targets. Traps spare actors friendly to the owner and neutral victims.");
                    break;
                default:
                    GUILayout.Label("Native hit checks and traps apply to allies, neutral actors and enemies."); break;
            }
            GUILayout.Label("Protection does not undo ongoing damage or guarantee that secondary effects stop.");
            switch (value.TurnedEnemies)
            {
                case TurnedEnemyPolicy.Native: GUILayout.Label("Native targeting uses current allegiance."); break;
                case TurnedEnemyPolicy.Original: GUILayout.Label("Targeting and protection consult the original team for charm or domination."); break;
                case TurnedEnemyPolicy.Blues: GUILayout.Label("Targeting and protection use the game's original-team lookup."); break;
                case TurnedEnemyPolicy.Rewrite: GUILayout.Label("Only protection checks consult the original team. Targeting stays native."); break;
            }
            if (GameState.IsInGameSession && !GameState.IsLoading && Faction.ActiveFactionComponents != null)
            {
                var player = Faction.PlayerTeam;
                foreach (var faction in Faction.ActiveFactionComponents)
                {
                    if (!player || !faction || !faction.isFowVisible || faction.IsDead) continue;
                    var original = faction.OriginalTeamInstance;
                    var team = faction.CurrentTeamInstance;
                    if (!original || !team || original == team) continue;
                    var actor = faction.GetComponent<CharacterStats>();
                    if (actor) GUILayout.Label(actor.Name() + "   /   Original " + original.GetRelationship(player) +
                        "   /   Now " + team.GetRelationship(player));
                }
            }
            GUILayout.Label(value.RemoveMovingRecoveryPenalty ?
                "Recovery ignores movement, including the ranged adjustment. Other speed modifiers remain." :
                "Recovery uses the game's movement and ranged adjustments while the character has a movement goal.");
            if (OptionsGui.Button("Inspect character speed and difficulty")) BepInExOptions.RequestCategory("Party editor");
        }
    }

    public static partial class AbilityUseFeatures
    {
        private static bool inspectCombatAbilities;
        private static void DrawCombatAbilities()
        {
            inspectCombatAbilities = OptionsGui.Toggle(inspectCombatAbilities,"Inspect combat-only abilities in the party");
            if (!inspectCombatAbilities) return;
            GUILayout.Label("Only the combat restriction changes. Target, cooldown, resource cost and recovery checks still apply.");
            int count = 0;
            foreach (var actor in SpellFeatures.PartyCasters())
            {
                var seen = new HashSet<GenericAbility>();
                foreach (var ability in actor.ActiveAbilities)
                {
                    if (!ability || !seen.Add(ability)) continue;
                    CombatOnlyLease lease;
                    bool trackedHere = leases.TryGetValue(ability,out lease);
                    if (!ability.CombatOnly && (!trackedHere || !lease.Original)) continue;
                    ++count;
                    string state = !Activated ? "Rule off" : !trackedHere ? "Awaiting initialization" :
                        lease.Released || ability.CombatOnly ? "Another writer changed the rule" :
                        lease.Owned ? "Combat restriction lifted" : "Native";
                    var mode = ability.CooldownType;
                    string cost = mode == GenericAbility.CooldownMode.PerEncounter || mode == GenericAbility.CooldownMode.PerRest ?
                        WatcherMagicRules.Balance(ability.UsesLeft(), (int)ability.MaxCooldown) + " " + mode : mode.ToString();
                    GUILayout.Label(actor.Name() + "   /   " + ability.Name() + "   /   " + state + "   /   " + cost);
                }
            }
            if (count == 0) GUILayout.Label("No combat-only abilities found in the loaded party. Passive and unrestricted abilities are omitted.");
        }
    }

    public static partial class AbilityFeatures
    {
        private static string abilityReviewResult;
        private static string reviewedPath;
        private static void ReviewAbilityFile(AbilitySettings draft, Action<AbilitySettings> configure)
        {
            string source = draft.AbilityModsFormat + "|" + draft.SelectedDataFile;
            if (source != reviewedPath) { abilityReviewResult = null; reviewedPath = source; }
            GUILayout.Label("File rules pause party and equipment recovery. Switching back keeps your group rules and exceptions.");
            GUILayout.Label("Selected file   /   " + draft.SelectedDataFile + ". Use path before reviewing a different file.");
            if (draft.EnableAbilityMods)
            {
                if (OptionsGui.Button("Turn off files and resume party and equipment rules"))
                {
                    var off = draft.Clone(); off.EnableAbilityMods = false;
                    configure(off);
                    abilityReviewResult = null;
                }
                return;
            }
            if (OptionsGui.Button("Validate selected file without applying"))
            {
                try
                {
                    var next = ValidateCustomFile(draft);
                    abilityReviewResult = next.SelectedDataFile + " passed file validation. Review the changes before enabling.";
                }
                catch (Exception ex) { abilityReviewResult = "Validation failed. " + ex.Message; }
            }
            if (!String.IsNullOrEmpty(abilityReviewResult)) GUILayout.Label(abilityReviewResult);
            if (OptionsGui.Button("Validate, pause recovery rules and enable file"))
            {
                try
                {
                    var next = ValidateCustomFile(draft);
                    configure(next);
                    abilityReviewResult = ModMain.Preferences.Abilities.EnableAbilityMods ? null : "The game refused the change. See the log.";
                }
                catch (Exception ex) { abilityReviewResult = "No change. " + ex.Message; }
            }
        }
        private static AbilitySettings ValidateCustomFile(AbilitySettings draft)
        {
            var next = draft.Clone();
            next.EnableAbilityMods = true;
            next.Validate();
            if (next.UsesLegacyAttackXml) AttackPrefabFile.Load(modRoot,next.AttackPrefabDataFile);
            else AbilityModFile.Load(modRoot,next.AbilityModsFile);
            return next;
        }
        private static void DrawVeilState()
        {
            GUILayout.Label("Change Arcane Veil from the title screen, save preferences, then reload your game. Resting does not apply a queued change.");
            foreach (var actor in SpellFeatures.PartyCasters())
            foreach (var ability in actor.ActiveAbilities)
            {
                if (!ability || ability.DisplayName == null || ability.DisplayName.Package != 0 ||
                    (int)ability.DisplayName.StringTable != 6 || ability.DisplayName.StringID != 26 ||
                    (ability.gameObject.name != "Arcane_Veil" && ability.gameObject.name != "Arcane_Veil(Clone)")) continue;
                bool active = actor.ActiveStatusEffects.Any(e=>e != null && e.Applied && e.AbilityOrigin == ability);
                GUILayout.Label(actor.Name() + "   /   " + (active ? "Effect active" : "No active effect") +
                    "   /   " + ability.CooldownType + "   /   " + WatcherMagicRules.Balance(ability.UsesLeft(),(int)ability.MaxCooldown));
            }
        }
    }
}
