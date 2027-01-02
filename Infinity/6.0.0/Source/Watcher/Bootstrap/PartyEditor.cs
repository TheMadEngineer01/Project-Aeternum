using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;
using Score = CharacterStats.AttributeScoreType;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private const int PageSize = 6;
        private static readonly Score[] Scores = { Score.Might, Score.Constitution, Score.Dexterity,
            Score.Perception, Score.Intellect, Score.Resolve };

        private static CharacterStats actor;
        private static int attribute, partyPage;
        private static int draftBase;
        private static string draft = "", partySearch = "";
        private static bool showTalents;
        private static CharacterStats.Class indexedClass;
        private static string nativeLocale;
        private static List<ProgressionRow> progression;
        private static ProgressionRow preview;
        private static string description;

        internal static void Reset()
        {
#if BEPINEX
            ResetActorReview();
            ClearRecipientReport();
            reserveScan.Set(new string[0],false);
#endif
            actor = null;
            draft = partySearch = "";
            attribute = partyPage = 0;
            showTalents = false;
            ClearProgression();
            ResetItems();
        }

        private static void ClearProgression()
        {
            progression = null;
            preview = null;
            description = null;
            partyPage = 0;
        }

        private static bool Open(UIHudWindow window) { return window && window.WindowActive(); }

        private static bool Ready()
        {
            return GameState.Instance && GameState.s_playerCharacter && !GameState.IsLoading &&
                !GameState.InCombat && !GameState.IsCutsceneOrConversationRunning() &&
                PartyMemberAI.PartyMembers != null && GameState.PlayerInventory &&
                !Open(UIInventoryManager.Instance) && !Open(UIStoreManager.Instance) &&
                !Open(UICraftingManager.Instance) && !Open(UILootManager.Instance) &&
                !Open(UIStashManager.Instance) && !Open(UICharacterCreationManager.Instance) &&
                (!UIGlobalInventory.Instance || InventoryItem.IsNullOrEmpty(UIGlobalInventory.Instance.DraggedItem));
        }

        private static bool ReadyToDraw()
        {
            if (Ready()) return true;
            GUILayout.Label(Loc.Text("Load a game and close inventory, loot, shops and character creation. Leave combat and dialogue first."));
            return false;
        }

        private static bool Eligible(CharacterStats target)
        {
            if (!target || !target.gameObject.scene.IsValid() || !CharacterStats.IsPlayableClass(target.CharacterClass)) return false;
            var member = target.GetComponent<PartyMemberAI>();
            var health = target.GetComponent<Health>();
            return member && member.IsActiveInParty && health && !health.IsDeadOrUnconscious &&
                PartyMemberAI.OnlyPrimaryPartyMembers.Contains(member);
        }

        private static string AttributeLabel(int index)
        {
            switch (Scores[index])
            {
                case Score.Might: return Loc.Text("Might");
                case Score.Constitution: return Loc.Text("Constitution");
                case Score.Dexterity: return Loc.Text("Dexterity");
                case Score.Perception: return Loc.Text("Perception");
                case Score.Intellect: return Loc.Text("Intellect");
                default: return Loc.Text("Resolve");
            }
        }

        private static void ResetDraft()
        {
            draftBase = actor.GetBaseAttribute(Scores[attribute]);
            draft = draftBase.ToString(CultureInfo.InvariantCulture);
        }

        // These are the persistent fields used by native AttributeScore and by existing stat imports.
        // Leave modifiers, class, skills, configuration and imported records alone.
        internal static void WriteBase(CharacterStats target, Score score, int proposed)
        {
            switch (score)
            {
                case Score.Might: target.BaseMight = proposed; break;
                case Score.Constitution: target.BaseConstitution = proposed; break;
                case Score.Dexterity: target.BaseDexterity = proposed; break;
                case Score.Perception: target.BasePerception = proposed; break;
                case Score.Intellect: target.BaseIntellect = proposed; break;
                case Score.Resolve: target.BaseResolve = proposed; break;
                default: throw new ArgumentOutOfRangeException(nameof(score));
            }
        }

        internal static bool ReviewAttribute(CharacterStats target, int index, int proposed)
        {
            if (!Ready() || Toolkit.Reviewing || !Eligible(target) || index < 0 || index >= Scores.Length || proposed < 1 || proposed > 1000) return false;
            Score score = Scores[index];
            int before = target.GetBaseAttribute(score);
            if (proposed == before) return false;
            var profession = target.CharacterClass;
            string name = target.Name();
            string label = name + " · " + AttributeLabel(index);
            Guid reviewed = WatcherCompanionEdits.ReviewId(target);
            var key=PersistentId(target);
            var identity=target.GetInstanceID();
            Toolkit.Review(Loc.Text("Edit base attribute"), label+" • "+(key==Guid.Empty?"scene "+identity:key.ToString("D")),
                before.ToString(), proposed.ToString(),
                target.gameObject != GameState.s_playerCharacter && target.GetComponent<CompanionInstanceID>()
                    ? (reviewed != Guid.Empty ? Loc.Get("ui.companion-save-record")
                        : Loc.Text("Changes this companion's base score now. The game can reset it when you recall this companion or reload a save. A later stat import can also replace it."))
                    : Loc.Text("Changes the saved base score and derived values. A later stat import can overwrite this change."),
                () => PartyReady() && Eligible(target) && PersistentId(target)==key && target.GetInstanceID()==identity &&
                    (key==Guid.Empty || InstanceID.GetObjectByID(key)==target.gameObject) && target.CharacterClass == profession && target.Name() == name &&
                    target.GetBaseAttribute(score) == before && reviewed == WatcherCompanionEdits.ReviewId(target),
                () =>
                {
                    WriteBase(target, score, proposed);
                    int actual = target.GetBaseAttribute(score);
                    if (actual != proposed)
                    {
                        WriteBase(target, score, before);
                        return Loc.Text("Attribute readback failed. Check the score or reload your backup.");
                    }
                    if (reviewed != Guid.Empty) WatcherCompanionEdits.Remember(target, index, before, actual);
                    if (actor == target)
                    {
                        ResetDraft();
                        ClearProgression();
                    }
                    return string.Format(Loc.Text("{0} now has a base score of {1}."), label, actual);
                });
            return Toolkit.Reviewing;
        }

        internal static void DrawParty()
        {
            PartyFeatures.Draw();
            DrawRosterGuide();
            if (!ReadyToDraw()) return;
            var members = PartyMemberAI.OnlyPrimaryPartyMembers.Where(m => m)
                .Select(m => m.GetComponent<CharacterStats>()).Where(Eligible).Distinct().ToArray();
            if (members.Length == 0) { GUILayout.Label(Loc.Text("No eligible active party member.")); return; }
            var next = members.Contains(actor) ? actor : members[0];
            for (int i = 0; i < members.Length; ++i)
            {
                var member = members[i];
                if (OptionsGui.ChoiceButton((member == actor ? "✓  " : "") + (i + 1) + "  " + member.Name() +
                        " · " + member.CharacterClass, "party.member." + member.GetInstanceID())) next = member;
            }
            if (next != actor || actor.CharacterClass != indexedClass || nativeLocale != ModLanguagePresentation.NativeLocale)
            {
#if BEPINEX
                ResetActorReview();
#endif
                actor = next;
                indexedClass = actor.CharacterClass;
                nativeLocale = ModLanguagePresentation.NativeLocale;
                ClearProgression();
                ResetDraft();
            }
            DrawRecipient(actor);
            GUILayout.Label(Loc.Text("Base attributes · base / effective"));
            for (int i = 0; i < Scores.Length; i += 3)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < i + 3; ++j)
                {
                    Score score = Scores[j];
                    if (OptionsGui.ChoiceButton((attribute == j ? "✓  " : "") + AttributeLabel(j) + "  " +
                        actor.GetBaseAttribute(score) + " / " + actor.GetAttributeScore(score), "party.attribute." + j))
                    {
                        attribute = j;
                        ResetDraft();
                    }
                }
                GUILayout.EndHorizontal();
            }
            DrawOutfits();
            DrawBreakdown();
            GUILayout.Label(string.Format(Loc.Text("New base {0} (1–1000)"), AttributeLabel(attribute)));
            draft = LimitedField("party.attribute.value", draft, 8);
            if (OptionsGui.Button("Reset draft to current score")) ResetDraft();
            if (OptionsGui.Button("Review attribute change"))
            {
                int value;
                if (actor.GetBaseAttribute(Scores[attribute]) != draftBase || !Positive(draft, 1000, out value) ||
                    !ReviewAttribute(actor, attribute, value))
                    Toolkit.Status(Loc.Text("Check the current score. Reset the draft and enter a different whole number in range."));
            }
            GUILayout.Space(8);
            GUILayout.Label(Loc.Text("Inspect class abilities and talents. Use the native level-up screen to learn them."));
            GUILayout.BeginHorizontal();
            bool abilities = OptionsGui.Button("Browse class abilities");
            bool talents = OptionsGui.Button("Browse talents");
            GUILayout.EndHorizontal();
            if (abilities || talents)
            {
                ClearProgression();
                showTalents = talents;
                progression = ReadProgression(actor, talents);
                partySearch = "";
            }
            if (progression != null) DrawProgression();
        }

        private static string LimitedField(string key, string value, int maximum)
        {
            string input = OptionsGui.PathField(key, value);
            // Never turn an overlong quantity into a shorter valid transaction.
            return input.Length <= maximum ? input : string.Empty;
        }

        private static bool Positive(string value, int maximum, out int number)
        {
            return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number)
                && number >= 1 && number <= maximum;
        }

        private static bool Contains(string value, string term)
        {
            return value != null && value.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static int Page(int count, int page)
        {
            int last = Math.Max(0, (count - 1) / PageSize);
            page = Math.Min(page, last);
            GUILayout.BeginHorizontal();
            if (OptionsGui.Button("Previous page") && page > 0) --page;
            GUILayout.Label(string.Format(Loc.Text("{0} matches · page {1} of {2}"), count, page + 1, last + 1));
            if (OptionsGui.Button("Next page") && page < last) ++page;
            GUILayout.EndHorizontal();
            return page;
        }

        private sealed class ProgressionRow
        {
            internal string Id, Name;
            internal GameObject Ability;
        }

        private static List<ProgressionRow> ReadProgression(CharacterStats target, bool talents)
        {
            var rows = new List<ProgressionRow>();
            var table = AbilityProgressionTable.LoadAbilityProgressionTable(talents ? "Talents" : target.CharacterClass.ToString());
            if (!table || table.AbilityUnlocks == null) return rows;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in table.AbilityUnlocks)
            {
                if (entry == null || !entry.Ability || !seen.Add(entry.Ability.name)) continue;
                // The stock talent-name wrapper depends on a live character creation window.
                var talent = AbilityProgressionTable.GetGenericTalent(entry.Ability);
                var name = talent ? talent.Name(target.gameObject) : AbilityProgressionTable.GetAbilityName(entry.Ability);
                rows.Add(new ProgressionRow { Id = entry.Ability.name, Name = NativeText(name) ?? "", Ability = entry.Ability });
            }
            return rows.OrderBy(row => row.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        private static void DrawProgression()
        {
            GUILayout.Label(showTalents ? Loc.Text("Find a talent by name or ID") : Loc.Text("Find a class ability by name or ID"));
            string value = LimitedField("party.progression.filter", partySearch, 100);
            if (partySearch != value) { partySearch = value; partyPage = 0; preview = null; }
            string term = partySearch.Trim();
            var rows = progression.Where(row => row.Ability && (Contains(row.Id, term) || Contains(row.Name, term))).ToList();
            partyPage = Page(rows.Count, partyPage);
            foreach (var row in rows.Skip(partyPage * PageSize).Take(PageSize))
            {
                if (OptionsGui.ChoiceButton((row.Name.Length == 0 ? "" : row.Name + " · ") + row.Id, "party.progression." + row.Id))
                {
                    preview = row;
                    description = NativeText(AbilityProgressionTable.GetAbilityDesc(row.Ability));
                }
            }
            if (preview == null || !preview.Ability) return;
            GUILayout.Label((preview.Name.Length == 0 ? "" : preview.Name + " · ") + preview.Id, GUI.skin.box);
            if (!string.IsNullOrEmpty(description)) GUILayout.Label(description);
            GUILayout.Label(Loc.Text("Preview only. Class, level and other prerequisites still apply."));
#if BEPINEX
            DrawGrantReview(preview.Ability);
#endif
        }
    }
}
