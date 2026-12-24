#if BEPINEX
using System;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        internal static bool PartyReady() { return Ready() && !GameState.IsClosingPartyManager && !Open(UIPartyManager.Instance); }

        private static bool budgetVisible;
        internal static void DrawBudget()
        {
            budgetVisible = OptionsGui.Toggle(budgetVisible, "Inspect companion skill and ability budgets");
            if (!budgetVisible) return;
            if (!actor || !Eligible(actor))
            {
                GUILayout.Label(Loc.Text("Select an active party member below."));
                return;
            }
            var id = PersistentId(actor);
            GUILayout.Label(actor.Name() + "  ·  " + actor.CharacterClass + "  ·  " +
                (id != Guid.Empty ? id.ToString("D") : Loc.Text("Identity unavailable")));
            GUILayout.Label(Loc.Text("Level") + "  " + actor.Level + "  ·  XP " + actor.Experience);
            GUILayout.Label(Loc.Text("Unspent skill points") + "  " + actor.RemainingSkillPoints);
            GUILayout.Label(Loc.Text("Skill points spent / effective level"));
            foreach (var skill in new[] { CharacterStats.SkillType.Athletics, CharacterStats.SkillType.Lore,
                CharacterStats.SkillType.Mechanics, CharacterStats.SkillType.Survival, CharacterStats.SkillType.Stealth })
            {
                int points = skill == CharacterStats.SkillType.Athletics ? actor.AthleticsSkill :
                    skill == CharacterStats.SkillType.Lore ? actor.LoreSkill :
                    skill == CharacterStats.SkillType.Mechanics ? actor.MechanicsSkill :
                    skill == CharacterStats.SkillType.Survival ? actor.SurvivalSkill : actor.StealthSkill;
                GUILayout.Label(Loc.Text(skill.ToString()) + "  " + points + " / " + actor.CalculateSkill(skill));
            }
            GUILayout.Label(Loc.Text("Active abilities") + "  " + actor.ActiveAbilities.Count(x => x) + "  ·  " +
                Loc.Text("Active talents") + "  " + actor.ActiveTalents.Count(x => x));
            GUILayout.Label(Loc.Text("Counts include granted features. Native creation and level-up screens decide how many choices remain."));
            DrawBuild(actor);
            DrawEffectReview(actor);
        }
    }
}
#endif
