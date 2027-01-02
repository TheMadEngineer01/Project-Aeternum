using System;
using System.Linq;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static class WatcherProgression
    {
        static ProgressionSettings source, draft;
        static bool confirm;
        static string notice;
        internal static bool Ready
        {
            get { return GameState.Instance && GameState.IsInGameSession && !GameState.IsLoading && GameState.s_playerCharacter; }
        }
        internal static void Link(string key, string title)
        {
            if (OptionsGui.Button(title)) BepInExOptions.RequestCategory(key);
        }
        internal static void ActionButton(string key, Action perform)
        {
            if (OptionsGui.Button(key)) BepInExOptions.QueueControlsAction(key, perform);
        }
        internal static void SaveApplied(Func<bool> ready, Action<string> result)
        {
            ActionButton("Save applied preferences for all pages", () => {
                if (!ready()) { result("Apply or cancel the draft before saving."); return; }
                try { ModMain.SaveSettings(); result("Applied preferences saved."); }
                catch (Exception error)
                {
                    ModMain.FeatureError("save applied preferences",error);
                    result("Save failed. Current settings remain active for this session.");
                }
            });
        }
        static int Limit(ProgressionSettings value)
        {
            return ProgressionPolicy.AdventurerLimit(value.AdventurerLimit, PartyMemberAI.MaxAdventurers);
        }
        static void Edit(ProgressionSettings value)
        {
            draft = value;
            notice = null;
            confirm = false;
        }

        // Smallest unscaled party award that reaches a target under the existing
        // rounded profile rule, before any native distribution or difficulty bonuses.
        internal static int AwardFor(int remaining, int rate)
        {
            if (remaining <= 0) return 0;
            if (remaining == 1) return 1;
            return (int)(((long)remaining * 100 - 50 + rate - 1) / rate);
        }

        static void Party(int cap, XpProgressionMode current, int proposedLimit, int rate)
        {
            if (!Ready)
            {
                GUILayout.Label("Load a save to compare each member and check active and stored adventurers.");
                return;
            }
            int activeHires = 0;
            var members = PartyMemberAI.OnlyPrimaryPartyMembers;
            if (members == null) { GUILayout.Label("Party data unavailable."); return; }
            foreach (var member in members)
            {
                if (!member) { GUILayout.Label("Party roster changing. Refresh after loading."); return; }
                if (member.IsAdventurer) activeHires++;
                var actor = member.GetComponent<CharacterStats>();
                if (!actor || actor.Level < 1) { GUILayout.Label("Member data unavailable."); continue; }
                int level = actor.Level, xp = actor.Experience;
                string row = actor.Name() + "   ·   Level " + level + "   ·   " + xp + " XP";
                if (level >= cap)
                    row += "   ·   Level cap reached";
                else
                {
                    int before = ProgressionPolicy.ExperienceForNextLevel(current, level);
                    int next = ProgressionPolicy.ExperienceForNextLevel(draft.ExperienceMode, level);
                    int remaining = Math.Max(0, next - xp);
                    row += "\nNext level   " + before + " → " + next + "   ·   " + remaining + " XP remaining";
                    row += remaining == 0 ? "   ·   Threshold met" : "   ·   Base award " + AwardFor(remaining, rate);
                    if ((xp >= before) != (xp >= next)) row += "   ·   Eligibility changes";
                }
                if (xp >= ProgressionPolicy.ExperienceForLevel(draft.ExperienceMode, cap))
                    row += "\nAt or above proposed XP cap. The next award may clamp stored XP.";
                GUILayout.Label(row);
            }
            var reserve = Stronghold.Instance ? Stronghold.Instance.GetCompanions() : null;
            if (reserve == null || reserve.Any(m => m == null))
            {
                GUILayout.Label("Active adventurers   " + activeHires + "   ·   Reserve and open slots unavailable.");
                return;
            }
            int stored = reserve.Count(m => m.IsAdventurer);
            int left = proposedLimit - activeHires - stored;
            GUILayout.Label("Adventurers   ·   Active " + activeHires + "   ·   Stored " + stored +
                "   ·   Available hires " + Math.Max(0, left));
            if (left <= 0) GUILayout.Label(Loc.Text("Recruitment blocked at this limit. Existing hires stay in your roster."));
        }

        internal static void Draw()
        {
            var live = ModMain.Preferences.Progression;
            if (source != live) { source = live; Edit(live.Clone()); }
            int cap = CharacterStats.PlayerLevelCap;
            int rate = ModMain.Active ? ModMain.Preferences.Toolkit.Active.XpPercent : 100;
            var current = ModMain.Active ? live.ExperienceMode : XpProgressionMode.GameDefault;
            int currentLimit = ModMain.Active ? Limit(live) : PartyMemberAI.MaxAdventurers;
            if (!ModMain.Active) GUILayout.Label("Toolkit disabled. Current requirements use game defaults.");
            ProgressionFeatures.DrawDraft(draft, Edit);
            int previous = ProgressionPolicy.ExperienceForLevel(current, cap);
            int proposed = ProgressionPolicy.ExperienceForLevel(draft.ExperienceMode, cap);
            bool lower = proposed < previous || Limit(draft) < currentLimit ||
                proposed < ProgressionPolicy.ExperienceForLevel(live.ExperienceMode, cap) || Limit(draft) < Limit(live);
            if (!ModMain.Active) GUILayout.Label("Configured for this session   ·   XP cap " +
                ProgressionPolicy.ExperienceForLevel(live.ExperienceMode, cap) + "   ·   Hiring limit " + Limit(live));
            GUILayout.Label("Installed level cap " + cap + "   ·   XP cap " + previous + " → " + proposed +
                "   ·   Hiring limit " + currentLimit + " → " + Limit(draft));
            if (lower) GUILayout.Label(Loc.Text("Lower limit proposed. No levels, XP or hires change here. Future XP awards can clamp XP to the new cap."));
            GUILayout.Label(Loc.Text("Level   ·   Current XP   →   Proposed XP"));
            for (int level = 1; level <= cap; ++level)
                GUILayout.Label(level + "   ·   " + ProgressionPolicy.ExperienceForLevel(current, level) + "   →   " +
                    ProgressionPolicy.ExperienceForLevel(draft.ExperienceMode, level));
            GUILayout.Label("Active party XP awards   " + rate + "%   ·   Base estimates exclude native bonuses and party distribution.");
            Party(cap, current, Limit(draft), rate);
            ActionButton("Reset XP table draft", () => { var copy = draft.Clone(); copy.ExperienceMode = XpProgressionMode.GameDefault; Edit(copy); });
            ActionButton("Reset hiring limit draft", () => { var copy = draft.Clone(); copy.AdventurerLimit = AdventurerLimitPreset.GameDefault; Edit(copy); });
            ActionButton("Cancel progression draft", () => Edit(live.Clone()));
            if (lower) confirm = OptionsGui.Toggle(confirm, "I reviewed the lower limit and future XP awards");
            ActionButton("Apply progression draft", () => {
                if (source != ModMain.Preferences.Progression || (lower && !confirm))
                { notice = "Check the current limits and confirm any reduction."; return; }
                if (!ModMain.ConfigureProgression(draft)) { notice = "Progression change refused."; return; }
                source = ModMain.Preferences.Progression;
                Edit(source.Clone());
                notice = "Applied. Save preferences to keep this table and hiring limit.";
            });
            SaveApplied(() => source == ModMain.Preferences.Progression && source.ExperienceMode == draft.ExperienceMode &&
                source.AdventurerLimit == draft.AdventurerLimit, message => notice = message);
            if (notice != null) GUILayout.Label(Loc.Text(notice));
            Link("Profiles", "Profiles   /   Party XP awards");
            ActionButton("Review resetting XP awards to 100%", () => {
                var profile = ToolkitProfiles.Current();
                profile.XpPercent = 100;
                ToolkitProfiles.ReviewProfile(profile);
            });
            Link("Party editor", "Party editor   /   Party capacity");
            Link("Caed Nua", "Stronghold   /   Staff");
        }
    }
}
