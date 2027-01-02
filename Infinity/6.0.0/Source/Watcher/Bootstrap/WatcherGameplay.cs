#if BEPINEX
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WatcherGameplay
    {
        private static string copperText = "0";
        private static bool advanced;
        internal static void Draw()
        {
            advanced = OptionsGui.Toggle(advanced, "Session tools and party resources");
            if (!advanced) return;
            if (!GameState.InCombat) PartyEditor.DrawBudget();
            GUILayout.Label(Loc.Text("These temporary choices reset when you load a save or disable IE Mod."));
            var draft = rules.Copy();
            draft.Health = OptionsGui.Toggle(rules.Health, "Protect party Health against attacks");
            draft.Endurance = OptionsGui.Toggle(rules.Endurance, "Protect party Endurance against attacks");
            draft.Recovery = OptionsGui.Toggle(rules.Recovery, "Skip real-time ability recovery timers");
            draft.Avoid = OptionsGui.Toggle(rules.Avoid, "Prevent hostile targeting and new engagements");
            GUILayout.Label(Loc.Text("Attacks with an actor source only. Scripted deaths, area effects, ongoing attacks, detection, ability charges and turn costs still apply."));
            if (OptionsGui.Button("Reset session tools")) Uninstall();
            else if (draft.Health != rules.Health || draft.Endurance != rules.Endurance || draft.Recovery != rules.Recovery ||
                draft.Avoid != rules.Avoid)
                Configure(draft);
            Rate("Walking speed", rules.Walk, 7901);
            Rate("Running speed", rules.Run, 7902);
            Rate("Scouting speed", rules.Scout, 7903);
            if (!GameState.InCombat) DiscoveryChoices();
            CombatChoices();
            if (GameState.Instance.TrialOfIron) return;
            if (GameState.InCombat)
            {
                GUILayout.Label(Loc.Text("Only visible enemies in this fight are eligible. Defeating them may permanently change quests."));
                if (OptionsGui.Button("Review defeat of hostiles")) ReviewHostiles();
                return;
            }
            var inventory = GameState.s_playerCharacter.Inventory;
            if (inventory)
            {
                GUILayout.Label(Loc.Text("Copper") + "  " + inventory.currencyTotalValue.v.ToString("0.##"));
                copperText = OptionsGui.PathField("Copper change (+ or −)", copperText);
                if (copperText.Length > 12) copperText = "";
                if (OptionsGui.Button("Review copper change"))
                {
                    int delta;
                    if (!Int32.TryParse(copperText, out delta) || !ReviewCopper(inventory, delta))
                        Toolkit.Status(Loc.Text("Choose a nonzero whole amount that keeps the balance within range."));
                }
            }
            if (OptionsGui.Button("Review local map reveal")) ReviewFog();
        }

        private static void Rate(string name, int value, int key)
        {
            var snapshot = rules;
            var player = GameState.s_playerCharacter;
            ModMain.DrawChoice(name, (value - 50) / 25, new[] { "50%", "75%", "100%", "125%", "150%", "175%", "200%" },
                i =>
                {
                    if (i < 0 || i > 6 || rules != snapshot || !player || player != GameState.s_playerCharacter) return;
                    var draft = rules.Copy();
                    int selected = 50 + i * 25;
                    if (key == 7901) draft.Walk = selected;
                    else if (key == 7902) draft.Run = selected;
                    else draft.Scout = selected;
                    Configure(draft);
                }, key);
        }

        internal static bool CanChangeCopper(float before, int delta)
        {
            // CurrencyValue stores a Single. Reject transactions that would
            // drop existing fractions or round a requested whole-copper delta.
            double after = (double)before + delta;
            return before >= 0 && before <= 16777215 && delta != 0 && after >= 0 && after <= 16777215 &&
                (double)(float)after == after;
        }

        internal static bool ReviewCopper(PlayerInventory inventory, int delta)
        {
            if (!inventory || !PartyEditor.PartyReady() || inventory != GameState.s_playerCharacter.Inventory) return false;
            float before = inventory.currencyTotalValue.v;
            if (!CanChangeCopper(before, delta)) return false;
            float expected = before + delta;
            Func<bool> valid = () => PartyEditor.PartyReady() && inventory &&
                inventory == GameState.s_playerCharacter.Inventory && inventory.currencyTotalValue.v == before;
            Toolkit.Review("Copper", "Shared balance", before.ToString(), expected.ToString() + " (" + delta.ToString("+0;-0") + ")",
                "This changes the party balance in your save.", valid, () =>
                {
                    if (!valid()) throw new InvalidOperationException("Balance changed.");
                    if (delta > 0) inventory.AddCurrency(delta);
                    else inventory.RemoveCurrency(-delta, 1);
                    if (!inventory || inventory.currencyTotalValue.v != expected) throw new InvalidOperationException("Balance readback failed.");
                    return Loc.Text("Copper") + "  " + expected;
                });
            return Toolkit.Reviewing;
        }

        private static void ReviewFog()
        {
            var fog = FogOfWar.Instance;
            if (!fog) { Toolkit.Status(Loc.Text("No local map is available.")); return; }
            Toolkit.Review("Reveal local map", GameState.ApplicationLoadedLevelName, "Current exploration", "Map terrain revealed",
                "Changes local fog of war only. This does not detect traps or unlock world travel.",
                () => fog && fog == FogOfWar.Instance, () =>
                {
                    fog.QueueRevealAll();
                    return Loc.Text("The game queued the local map reveal.");
                });
        }

        private static int defeatEncounter;

        private static void InvalidateDefeat(object sender, EventArgs args)
        {
            GameState.OnCombatEnd -= InvalidateDefeat;
            unchecked { defeatEncounter++; }
        }

        private static bool CanReviewDefeat()
        {
            return ModMain.Active && GameState.Instance && GameState.IsInGameSession && GameState.InCombat &&
                !GameState.Instance.TrialOfIron && !GameState.IsLoading && !Cutscene.CutsceneActive &&
                !GameState.IsCutsceneOrConversationRunning() && GameState.s_playerCharacter &&
                ActiveMember(GameState.s_playerCharacter.gameObject);
        }

        // InCombat also covers confused units and fighting on another part of the
        // map. Require a native combat link to the party or the tactical encounter.
        private static bool FightingParty(AIController enemy)
        {
            if (TacticalModeManager.IsInTacticalCombat()) return TacticalModeManager.IsInTacticalCombat(enemy);
            if (enemy.MustDieForCombatToEnd || ActiveMember(enemy.CurrentTarget)) return true;
            foreach (var member in PartyMemberAI.PartyMembers)
                if (member && member.InCombat && ActiveMember(member.gameObject) &&
                    (member.CurrentTarget == enemy.gameObject || member.IsEngagedBy(enemy.gameObject) ||
                     enemy.IsEngagedBy(member.gameObject))) return true;
            return false;
        }

        private static bool ActiveOpponent(AIController enemy)
        {
            if (!enemy || !enemy.isActiveAndEnabled || !CurrentMap(enemy.gameObject) || !enemy.InCombat ||
                enemy.IsFactionSwapped() || enemy.GetComponent<PartyMemberAI>() ||
                GameUtilities.FindActiveAIController(enemy.gameObject) != enemy) return false;
            var faction = enemy.Faction;
            return faction && faction.isActiveAndEnabled && !faction.IsInPlayerFaction && !faction.isPartyMember &&
                faction.CurrentTeam && faction.RelationshipToPlayer == Faction.Relationship.Hostile &&
                faction.IsHostile(GameState.s_playerCharacter.gameObject);
        }

        // A death script or conversation can own a surrender, quest update or
        // prisoner choice. External story references cannot all be inferred here.
        private static bool ProtectedActor(AIController enemy)
        {
            var persistence = enemy.GetComponent<Persistence>();
            var ai = enemy as AIPackageController;
            if (!ai || ai.IsPet || (persistence && persistence.GlobalObject) ||
                enemy.GetComponent<CompanionInstanceID>() || enemy.GetComponent<StrongholdPrisoner>() ||
                enemy.GetComponent<Vendor>() || enemy.GetComponent<QuestAsset>() ||
                enemy.GetComponent<TriggerQuestObjective>() || enemy.GetComponent<ConversationScript>() ||
                enemy.GetComponent<NPCDialogue>()) return true;
            foreach (var script in enemy.GetComponents<ScriptEvent>())
                if (script && script.Scripts != null && script.Scripts.Count > 0) return true;
            return false;
        }

        private static bool Hostile(AIController enemy)
        {
            if (!CanReviewDefeat() || !ActiveOpponent(enemy) || enemy.IsInvisible || !enemy.IsFogVisible() ||
                ProtectedActor(enemy)) return false;
            var health = enemy.GetComponent<Health>();
            var stats = enemy.GetComponent<CharacterStats>();
            if (!stats || stats.IsPartyMember || stats.DeathPrevented != 0 || !health || !health.CanDie ||
                !health.Targetable || Health.NoDamage || !health.TakesDamage || health.IsDeadOrUnconscious ||
                !(health.CurrentHealth > 0)) return false;
            if (enemy.SummonType == AIController.AISummonType.NotSummoned)
                return !enemy.Summoner && FightingParty(enemy);
            if (enemy.SummonType != AIController.AISummonType.Summoned || !enemy.Summoner ||
                enemy.GetComponent<Persistence>()) return false;
            var owner = GameUtilities.FindActiveAIController(enemy.Summoner);
            return ActiveOpponent(owner) && (FightingParty(enemy) ||
                (!TacticalModeManager.IsInTacticalCombat() && FightingParty(owner)));
        }

        private static AIController[] DefeatTargets()
        {
            var combatants = new List<Faction>();
            GameState.GetAllActiveCombatants(combatants);
            // Process temporary summons before their owners can disappear.
            return combatants.Where(x => x).Select(x => x.AIController).Where(Hostile).Distinct()
                .OrderBy(x => x.Summoner ? 0 : 1).ThenBy(x => x.GetInstanceID()).ToArray();
        }

        private static void ReviewHostiles()
        {
            if (!CanReviewDefeat() || Toolkit.Reviewing) return;
            var list = DefeatTargets();
            if (list.Length < 1 || list.Length > 32)
            { Toolkit.Status(Loc.Text("Review requires 1 to 32 eligible enemies.")); return; }
            var summoners = list.Select(x => x.Summoner).ToArray();
            var teams = list.Select(x => x.Faction.CurrentTeam).ToArray();
            var kinds = list.Select(x => x.SummonType).ToArray();
            var health = list.Select(x => x.GetComponent<Health>()).ToArray();
            var description = String.Join("\n", list.Select(x => x.GetComponent<CharacterStats>().Name() + "  #" + x.GetInstanceID()));
            var player = GameState.s_playerCharacter;
            int encounter = defeatEncounter;
            GameState.OnCombatEnd -= InvalidateDefeat;
            GameState.OnCombatEnd += InvalidateDefeat;
            float expires = Time.realtimeSinceStartup + 15f;
            Func<bool> valid = () => CanReviewDefeat() && player == GameState.s_playerCharacter &&
                encounter == defeatEncounter && Time.realtimeSinceStartup < expires;
            Func<int, bool> member = i => Hostile(list[i]) && list[i].Summoner == summoners[i] &&
                list[i].SummonType == kinds[i] && list[i].Faction.CurrentTeam == teams[i] &&
                health[i] && list[i].GetComponent<Health>() == health[i];
            Toolkit.Preference("Defeat hostiles", "Current encounter", description, Loc.Text("Apply lethal damage to the listed enemies"),
                "Some quest actors may be unmarked. Defeating them can permanently change quests. Keep an earlier save. Confirm within 15 seconds.",
                () => valid() && DefeatTargets().SequenceEqual(list) && Enumerable.Range(0, list.Length).All(member), () =>
                {
                    int defeated = 0;
                    var remaining = new List<Faction>();
                    for (int i = 0; i < list.Length; i++)
                    {
                        if (!valid() || !member(i)) break;
                        // Native death callbacks may remove a later actor from
                        // combat without immediately clearing its AI target.
                        remaining.Clear();
                        GameState.GetAllActiveCombatants(remaining);
                        if (!remaining.Contains(list[i].Faction)) break;
                        health[i].ApplyDamageDirectly(50000f, false);
                        if (health[i] && !health[i].IsDeadOrUnconscious) break;
                        defeated++;
                    }
                    return Loc.Text("Defeated") + "  " + defeated + " / " + list.Length;
                });
        }

        internal static void Tick()
        {
            AchievementSession.Tick();
            if (!GameState.IsLoading && (subscribed || (modifiers != null && modifiers.Active) ||
                (timing != null && timing.Active) || (discovery != null && discovery.Active)) && !InRun()) Uninstall();
        }

        internal static void Disable()
        {
            InvalidateDefeat(null, EventArgs.Empty);
            try { Uninstall(); }
            finally { AchievementSession.Disable(); }
        }
    }
}
#endif
