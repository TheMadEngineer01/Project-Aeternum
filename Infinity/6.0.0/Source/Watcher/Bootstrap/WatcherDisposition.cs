using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    public static partial class DispositionFeatures
    {
        static DispositionSettings baseline, proposed;
        static HashSet<Guid> excluded = new HashSet<Guid>(), draftExcluded = new HashSet<Guid>();
        static Guid trackedSession;
        static bool acknowledged;
        static string notice;

        internal static string EncodeRules(DispositionSettings rules)
        {
            rules.Validate();
            return String.Join(",", new[] { (int)rules.NPCBonuses, (int)rules.PalleginaRules, (int)rules.Favored1,
                (int)rules.Favored2, (int)rules.Disfavored1, (int)rules.Disfavored2 }
                .Select(x => x.ToString(CultureInfo.InvariantCulture)).ToArray());
        }

        internal static DispositionSettings DecodeRules(string text)
        {
            var tokens = text.Split(',');
            if (tokens.Length != 6 || tokens.Any(t => t.Length != 1 || t[0] < '0' || t[0] > '9'))
                throw new InvalidDataException("Invalid profile disposition rules.");
            var values = tokens.Select(t => t[0] - '0').ToArray();
            var rules = new DispositionSettings {
                NPCBonuses = (NPCDispositionScope)values[0], PalleginaRules = (PalleginaDispositionRules)values[1],
                Favored1 = (Disposition.Axis)values[2], Favored2 = (Disposition.Axis)values[3],
                Disfavored1 = (Disposition.Axis)values[4], Disfavored2 = (Disposition.Axis)values[5]
            };
            try { rules.Validate(); }
            catch (InvalidOperationException error) { throw new InvalidDataException("Unknown profile disposition.", error); }
            return rules;
        }

        static string Trait(Disposition.Axis value) { return Loc.Text(axisNames[(int)value]); }
        static string Scope(DispositionSettings rules)
        {
            return Loc.Text(rules.NPCBonuses == NPCDispositionScope.Native ? "Native: player only" :
                rules.NPCBonuses == NPCDispositionScope.PartyMembers ? "Apply to party NPCs" : "Historical: all NPCs");
        }
        internal static string RuleText(DispositionSettings rules)
        {
            string scope = Scope(rules);
            if (rules.PalleginaRules == PalleginaDispositionRules.Native)
                return scope + "   ·   " + Loc.Text("Native order traits");
            return scope + "   ·   + " + Trait(rules.Favored1) + ", " + Trait(rules.Favored2)
                + "   ·   − " + Trait(rules.Disfavored1) + ", " + Trait(rules.Disfavored2);
        }
        static bool InitialSlots(DispositionSettings rules)
        {
            return rules.PalleginaRules == PalleginaDispositionRules.Custom && rules.Favored1 == 0 &&
                rules.Favored2 == 0 && rules.Disfavored1 == 0 && rules.Disfavored2 == 0;
        }
        internal static string ProfileText(DispositionSettings rules)
        {
            return RuleText(rules) + (rules.NPCBonuses == NPCDispositionScope.HistoricalAllNPCs ?
                "\nHistorical scope includes enemies and non-party NPCs." : "") +
                (InitialSlots(rules) ? "\nAll four slots use " + Trait(rules.Favored1) + ". Both curves apply twice." : "");
        }

        static Guid ActorId(CharacterStats member)
        {
            var id = PartyEditor.PersistentId(member);
            return id != Guid.Empty && InstanceID.GetObjectByID(id) == member.gameObject ? id : Guid.Empty;
        }
        static bool Excluded(CharacterStats stats)
        {
            return trackedSession != Guid.Empty && GameState.s_playerCharacter.SessionID == trackedSession
                && excluded.Count > 0 && excluded.Contains(ActorId(stats));
        }
        static bool Available()
        {
            return WatcherProgression.Ready && ReputationManager.Instance && ReputationManager.Instance.PlayerDisposition != null;
        }

        static void Ranks()
        {
            var player = ReputationManager.Instance.PlayerDisposition;
            GUILayout.Label("Watcher ranks   ·   Religious bonuses use at most rank 3.");
            for (int i = 0; i < axisNames.Length; ++i)
            {
                var axis = (Disposition.Axis)i;
                var thresholds = player.m_pointsPerRank;
                var points = player.m_dispositions;
                if (points == null || points.Length <= i || thresholds == null || thresholds.Count <= i || thresholds[i] == null)
                { GUILayout.Label(Trait(axis) + "   ·   Unavailable"); continue; }
                int rank = player.GetRank(axis);
                string next = rank >= 0 && rank < thresholds[i].Length ? " / " + thresholds[i][rank] : "";
                GUILayout.Label(Trait(axis) + "   ·   " + points[i] + next + " points   ·   Rank " + rank +
                    "   ·   Religious " + Math.Min(3, rank));
            }
        }

        static string Multiplier(CharacterStats actor, DispositionSettings rules, bool skip, float penalty)
        {
            bool player = actor.gameObject == GameState.s_playerCharacter.gameObject;
            bool include = !skip && (player || rules.NPCBonuses == NPCDispositionScope.HistoricalAllNPCs ||
                (rules.NPCBonuses == NPCDispositionScope.PartyMembers && actor.IsPartyMember));
            if (!include) return "×1   ·   Native NPC";
            var religion = Religion.Instance;
            if (!religion || getBonus == null) return "Unavailable";
            Disposition.Axis[] plus, minus;
            if (actor.CharacterClass == CharacterStats.Class.Priest)
            {
                var deity = religion.FindDeityData(actor.Deity);
                if (deity == null) return "Missing deity data";
                plus = deity.PositiveTrait;
                minus = deity.NegativeTrait;
            }
            else
            {
                var order = religion.FindPaladinOrderData(actor.PaladinOrder);
                if (order == null) return "Missing order data";
                bool custom = !skip && actor.PaladinOrder == Religion.PaladinOrder.FrermasMesCancSuolias &&
                    rules.PalleginaRules == PalleginaDispositionRules.Custom;
                plus = custom ? new[] { rules.Favored1, rules.Favored2 } : order.PositiveTrait;
                minus = custom ? new[] { rules.Disfavored1, rules.Disfavored2 } : order.NegativeTrait;
            }
            if (plus == null || minus == null || plus.Length < 2 || minus.Length < 2) return "Incomplete native traits";
            float a = getBonus(religion, plus[0], religion.PositiveTraitBonus);
            float b = getBonus(religion, plus[1], religion.PositiveTraitBonus);
            float c = getBonus(religion, minus[0], religion.NegativeTraitBonus) * penalty;
            float d = getBonus(religion, minus[1], religion.NegativeTraitBonus) * penalty;
            return "×" + (a + b + c + d + 1f).ToString("0.###") + "   ·   " +
                Trait(plus[0]) + " " + a + ", " + Trait(plus[1]) + " " + b + ", " +
                Trait(minus[0]) + " " + c + ", " + Trait(minus[1]) + " " + d;
        }

        static void Members()
        {
            var native = new DispositionSettings();
            foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
            {
                if (!member) continue;
                var actor = member.GetComponent<CharacterStats>();
                if (!actor) continue;
                bool priest = actor.CharacterClass == CharacterStats.Class.Priest;
                if (!priest && actor.CharacterClass != CharacterStats.Class.Paladin) continue;
                string name = actor.Name();
                string order = priest ? actor.Deity.ToString() :
                    actor.PaladinOrder == Religion.PaladinOrder.FrermasMesCancSuolias ?
                    Loc.Text("Brotherhood of the Five Suns") : actor.PaladinOrder.ToString();
                string abilityName = priest ? "Holy Radiance" : "Faith and Conviction";
                GUILayout.Label(name + "   ·   " + order + "   ·   " + abilityName);
                Guid id = ActorId(actor);
                bool npc = actor.gameObject != GameState.s_playerCharacter.gameObject;
                if (npc && id != Guid.Empty && trackedSession != Guid.Empty)
                {
                    bool skip = draftExcluded.Contains(id);
                    if (OptionsGui.Toggle(skip, "Exclude for this session   ·   " + name) != skip)
                    {
                        if (skip) draftExcluded.Remove(id); else draftExcluded.Add(id);
                        acknowledged = false;
                        notice = null;
                    }
                }
                bool excludedDraft = npc && draftExcluded.Contains(id);
                GUILayout.Label(!npc ? "Watcher   ·   Native scope or custom order" :
                    excludedDraft ? "Excluded   ·   Native behavior" : proposed.NPCBonuses == NPCDispositionScope.Native ?
                    "Inactive   ·   Player only" : "Eligible party member   ·   " + Scope(proposed));
                string key = abilityName.Replace(" ", "");
                if (actor.ActiveAbilities == null || actor.Abilities == null)
                { GUILayout.Label("Ability data unavailable."); continue; }
                var abilities = actor.ActiveAbilities.Concat(actor.Abilities).Where(a => a && a.name != null &&
                    String.Equals(a.name.Replace("(Clone)", "").Replace("_", "").Replace(" ", ""), key, StringComparison.OrdinalIgnoreCase))
                    .Distinct().Take(2).ToArray();
                if (abilities.Length != 1)
                { GUILayout.Label("Ability unavailable or ambiguous. No multiplier estimated."); continue; }
                float penalty = abilities[0].GatherAbilityModProduct(AbilityMod.AbilityModType.NegativeReligiousTraitMultiplier);
                GUILayout.Label("Negative scale   ×" + penalty);
                GUILayout.Label("Native   " + Multiplier(actor, native, false, penalty));
                GUILayout.Label("Current   " + Multiplier(actor, Active ? current : native, Active && Excluded(actor), penalty));
                GUILayout.Label("Draft   " + Multiplier(actor, proposed, excludedDraft, penalty));
            }
        }
        static void Draft(DispositionSettings value) { proposed = value; acknowledged = false; notice = null; }
        static void Revert()
        {
            baseline = ModMain.Preferences.Disposition;
            Draft(baseline.Clone());
            draftExcluded = new HashSet<Guid>(excluded);
        }
        static void Apply(bool needsConsent)
        {
            Guid session = WatcherProgression.Ready ? GameState.s_playerCharacter.SessionID : Guid.Empty;
            if (trackedSession != session || baseline != ModMain.Preferences.Disposition)
            { notice = "Session changed. Review the current party first."; return; }
            if (needsConsent && !acknowledged) { notice = "Confirm the highlighted scope and slots first."; return; }
            if (!ModMain.ConfigureDisposition(proposed)) { notice = "Change refused. Current rules retained."; return; }
            excluded = new HashSet<Guid>(draftExcluded);
            Revert();
            notice = "Applied for future calculations. Save preferences to retain the group rules.";
        }

        internal static void DrawReview()
        {
            Guid session = WatcherProgression.Ready ? GameState.s_playerCharacter.SessionID : Guid.Empty;
            if (trackedSession != session) { trackedSession = session; excluded.Clear(); baseline = null; }
            if (baseline != ModMain.Preferences.Disposition) Revert();
            if (!ModMain.Active) GUILayout.Label("Toolkit disabled. The game uses native behavior.");
            GUILayout.Label("Active effects can retain earlier values. This changes new calculations without replaying effects.");
            GUILayout.Label("Applied   ·   " + RuleText(baseline));
            GUILayout.Label("Draft   ·   " + RuleText(proposed));
            DrawDraft(Draft, proposed);
            bool custom = proposed.PalleginaRules == PalleginaDispositionRules.Custom;
            bool historical = proposed.NPCBonuses == NPCDispositionScope.HistoricalAllNPCs;
            bool allInitial = InitialSlots(proposed);
            if (custom)
            {
                if (proposed.Favored1 == proposed.Favored2 || proposed.Disfavored1 == proposed.Disfavored2)
                    GUILayout.Label(Loc.Text("Repeated slots contribute twice."));
                if (proposed.Favored1 == proposed.Disfavored1 || proposed.Favored1 == proposed.Disfavored2 ||
                    proposed.Favored2 == proposed.Disfavored1 || proposed.Favored2 == proposed.Disfavored2)
                    GUILayout.Label(Loc.Text("Opposing slots use different curves and may not cancel."));
            }
            if (historical) GUILayout.Label(Loc.Text("Historical scope includes enemies and non-party NPCs."));
            if (allInitial) GUILayout.Label("All four slots use " + Trait(proposed.Favored1) + ". Both positive and both negative contributions apply.");
            if (Available())
            {
                try { Ranks(); Members(); }
                catch (Exception e) when (!(e is ExitGUIException)) { GUILayout.Label("Party or disposition data unavailable. Try again after loading."); }
            }
            else GUILayout.Label("Load a Watcher save to see ranks and party bonuses.");
            if (historical || allInitial) acknowledged = OptionsGui.Toggle(acknowledged, "I reviewed the scope and all four slots");
            WatcherProgression.ActionButton("Apply disposition draft", () => Apply(historical || allInitial));
            WatcherProgression.ActionButton("Cancel disposition draft", Revert);
            WatcherProgression.ActionButton("Use native rules in draft", () => {
                var value = proposed.Clone();
                value.PalleginaRules = PalleginaDispositionRules.Native;
                value.NPCBonuses = NPCDispositionScope.Native;
                Draft(value);
                draftExcluded.Clear();
            });
            WatcherProgression.SaveApplied(() => baseline == ModMain.Preferences.Disposition &&
                EncodeRules(baseline) == EncodeRules(proposed) && excluded.SetEquals(draftExcluded), message => notice = message);
            if (notice != null) GUILayout.Label(Loc.Text(notice));
            WatcherProgression.Link("Profiles", "Profiles   /   Optional disposition rules");
            WatcherProgression.Link("Party editor", "Party editor   /   Identity");
            WatcherProgression.Link("Console", "Console   /   Deity and order");
            WatcherProgression.Link("World", "World   /   Faction reputation");
            WatcherProgression.Link("Journal", "Journal   /   Conversation checks");
        }
    }
}
