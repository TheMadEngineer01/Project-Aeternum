using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    // Console commands and configured keys have no modal settings page. They rebuild
    // the complete request on every invocation. Never store an action or a live setter.
    internal static partial class ConsoleReview
    {
        private sealed class Request
        {
            internal string[] Fields;
            internal string Command;
            internal object Player, Session;
            internal int Scene, Frame;
            internal float Started;
            internal bool Combat;
        }
        private static Request pending;
        internal static bool HotkeyPending
        {
            get
            {
                return pending != null && pending.Fields[6] != null &&
                    pending.Fields[6].StartsWith("hotkey/", StringComparison.Ordinal) &&
                    Time.realtimeSinceStartup - pending.Started <= 30f;
            }
        }
        internal static string Effect { get { return Loc.Text("This change affects later saves and may trigger native events."); } }
        internal static string Recovery { get { return Loc.Text("Make a separate manual save first. To recover, reload that save. Removing IE Mod cannot undo changes stored in a save."); } }
        internal static string PrefsRecovery { get { return Loc.Text("Back up game preferences separately before deleting values. A saved game cannot restore them."); } }

        internal static bool Cancel()
        {
            var request = pending;
            pending = null;
            return request != null && Time.realtimeSinceStartup - request.Started <= 30f;
        }

        internal static bool Confirm(string command, string target, string current, string proposed,
            string effects, string recovery, Action<string> show, bool requireGameplay = true,
            bool allowCombat = false, string binding = null)
        {
            var old = pending;
            pending = null;
            if (show == null) return false;
            if (GameState.IsLoading || (requireGameplay && (!GameState.Instance || !GameState.s_playerCharacter ||
                !GameState.IsInGameSession || GameState.Instance.CurrentMap == null || Cutscene.CutsceneActive ||
                GameState.IsCutsceneOrConversationRunning() || (!allowCombat && GameState.InCombat) || GameState.Instance.TrialOfIron)))
            {
                show(Loc.Text("This save cannot be edited right now."));
                return false;
            }
            var fields = new[] { command, target, current, proposed, effects, recovery, binding,
                requireGameplay.ToString(), allowCombat.ToString() };
            if (fields.Take(6).Any(String.IsNullOrWhiteSpace))
            {
                show(Loc.Text("Review cannot be shown safely. No change was made."));
                return false;
            }
            var fresh = new Request
            {
                Command=Executing, Fields = fields, Player = GameState.s_playerCharacter, Session = GameState.Instance,
                Scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle, Frame = Time.frameCount,
                Started = Time.realtimeSinceStartup, Combat = GameState.Instance && GameState.InCombat
            };
            bool repeat = old != null && ReferenceEquals(fresh.Session, old.Session) &&
                ReferenceEquals(fresh.Player, old.Player) && old.Scene == fresh.Scene && old.Combat == fresh.Combat &&
                fresh.Started >= old.Started && fresh.Started - old.Started <= 30f &&
                fresh.Fields.SequenceEqual(old.Fields, StringComparer.Ordinal);
            if (repeat)
            {
                if (fresh.Frame > old.Frame) return true;
                pending = old;
                return false;
            }
            var message = (old == null ? "" : Loc.Text("The target, proposed change or context changed. Review the new request before confirming.") + "\n") +
                Loc.Text("Review changes") + "  " + command + "  " + target + "\n" +
                Loc.Text("Current value") + "  " + current + "\n" +
                Loc.Text("New value") + "  " + proposed + "\n" + effects + "\n" + recovery + "\n" +
                (binding != null && binding.StartsWith("hotkey/", StringComparison.Ordinal)
                    ? Loc.Text("Press the same shortcut again within 30 seconds to confirm. Use IECancelReview or wait to cancel.")
                    : Loc.Text("Repeat the same command within 30 seconds to confirm. Use IECancelReview or wait to cancel."));
            show(message);
            pending = fresh;
            return false;
        }
    }
    public static partial class ConsoleCommands
    {
        [IEConsoleCommand]
        public static void IECancelReview()
        { Success(ConsoleReview.Cancel() ? Loc.Text("Pending review cancelled.") : Loc.Text("No active review.")); }

        private static string Subject(CharacterStats stats)
        { return stats.Name() + " #" + stats.GetInstanceID(); }
        private static bool Review(string command, string target, object current, object proposed, string binding = null, string effects = null)
        {
            return ConsoleReview.Confirm(command, target, Convert.ToString(current, CultureInfo.InvariantCulture),
                Convert.ToString(proposed, CultureInfo.InvariantCulture), effects ?? ConsoleReview.Effect, ConsoleReview.Recovery, Refuse, binding: binding);
        }
        private static bool PreferenceReview(string command, string target, string current, string proposed, string binding = null)
        {
            return ConsoleReview.Confirm(command, target, current, proposed,
                Loc.Text("This changes live settings. Save preferences to keep them."),
                Loc.Text("Restore the previous setting or reload backed-up preferences."), Refuse, false, binding: binding);
        }
        private static bool Verified(bool result)
        {
            if (!result) Refuse(Loc.Text("The action could not be verified. Check the current state before continuing or reload your earlier save."));
            return result;
        }
        private static string Point(Vector3 point)
        { return point.x.ToString("R", CultureInfo.InvariantCulture) + "," + point.y.ToString("R", CultureInfo.InvariantCulture) + "," + point.z.ToString("R", CultureInfo.InvariantCulture); }
        private static string Names<T>(IEnumerable<T> items) where T : UnityEngine.Object
        { return String.Join(", ", items.Where(x => x).Select(x => x.name + " #" + x.GetInstanceID()).ToArray()); }
        private static int Investment(CharacterStats actor, CharacterStats.SkillType skill)
        {
            switch (skill)
            {
                case CharacterStats.SkillType.Stealth: return actor.StealthSkill;
                case CharacterStats.SkillType.Athletics: return actor.AthleticsSkill;
                case CharacterStats.SkillType.Lore: return actor.LoreSkill;
                case CharacterStats.SkillType.Mechanics: return actor.MechanicsSkill;
                case CharacterStats.SkillType.Survival: return actor.SurvivalSkill;
                case CharacterStats.SkillType.Crafting: return actor.CraftingSkill;
                default: throw new ArgumentOutOfRangeException("skill");
            }
        }
        private static string BaseScores(int[] scores)
        {
            return Loc.Text("Might") + " " + scores[0] + ", " + Loc.Text("Constitution") + " " + scores[1] +
                ", " + Loc.Text("Dexterity") + " " + scores[2] + ", " + Loc.Text("Perception") + " " + scores[3] +
                ", " + Loc.Text("Intellect") + " " + scores[4] + ", " + Loc.Text("Resolve") + " " + scores[5];
        }
        private static int[] BaseScores(CharacterStats actor)
        { return new[] { actor.BaseMight, actor.BaseConstitution, actor.BaseDexterity, actor.BasePerception, actor.BaseIntellect, actor.BaseResolve }; }
        private static int[] BaseScores(CharacterStatEntry entry)
        { return new[] { entry.Might.Value, entry.Constitution.Value, entry.Dexterity.Value, entry.Perception.Value, entry.Intellect.Value, entry.Resolve.Value }; }
        private static string QuestSummary(QuestManager manager, Quest quest)
        {
            if (quest.IsComplete()) return (manager.IsQuestFailed(quest) ? Loc.Text("Failed") : Loc.Text("Completed")) + " #" + manager.GetEndStateID(quest);
            return Loc.Text("Active objectives") + " " + String.Join(", ", quest.ActiveStates ?? new List<int>());
        }
        private sealed class UnlockRow
        {
            internal readonly EquipmentSoulbind Item;
            internal readonly int Level;
            internal readonly bool Bound, Complete;
            internal readonly string Label;
            internal UnlockRow(EquipmentSoulbind item, string owner)
            {
                Item = item;
                Level = item.UnlockLevel;
                Bound = item.IsBound;
                Complete = item.AreUnlocksComplete;
                Label = owner + " / " + item.name + " #" + item.GetInstanceID();
            }
            internal bool Eligible { get { return Bound && !Complete; } }
            internal bool Same(UnlockRow other)
            {
                return ReferenceEquals(Item, other.Item) && Item && Label == other.Label &&
                    Level == other.Level && Bound == other.Bound && Complete == other.Complete;
            }
        }

        private static void ReviewUnlock(string command, string target, Func<UnlockRow[]> resolve)
        {
            var rows = resolve();
            if (rows != null && rows.Length == 0) { ConsoleReview.Cancel(); return; }
            if (rows == null) { Refuse(Loc.Get("ui.no-soulbound-primary-weapon-was-found-on-that-character")); return; }
            if (rows.Select(x => x.Item).Distinct().Count() != rows.Length)
            { Refuse(Loc.Text("The target changed. Review it again.")); return; }
            var eligible = rows.Where(x => x.Eligible).ToArray();
            var binding = String.Join("\n", rows.Select(x => x.Label + " " + x.Level + "/" + x.Bound + "/" + x.Complete).ToArray());
            if (eligible.Length > 0 && !Review(command, target,
                String.Join("\n", eligible.Select(x => x.Label + " " + x.Level).ToArray()),
                String.Join("\n", eligible.Select(x => x.Label + " " + (x.Level + 1)).ToArray()), binding)) return;
            var player = GameState.s_playerCharacter;
            var session = GameState.Instance;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            for (int i = 0; i < rows.Length; i++)
            {
                var row = rows[i];
                if (!row.Eligible)
                {
                    Refuse(Loc.Format(row.Bound ? "ui.0-already-has-all-soulbind-levels" : "ui.0-is-not-bound-no-level-was-changed", (object)row.Label));
                    continue;
                }
                if (!OutsideCombat() || !ReferenceEquals(session, GameState.Instance) || !ReferenceEquals(player, GameState.s_playerCharacter) ||
                    scene != UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle || !GameState.IsInGameSession ||
                    GameState.Instance.TrialOfIron || Cutscene.CutsceneActive || GameState.IsCutsceneOrConversationRunning())
                { Verified(false); return; }
                // A native callback on a previous unlock may change the party or inventory.
                // Resolve for comparison only. Never add a newly discovered item to this batch.
                var live = resolve();
                if (!Verified(live != null && rows.Length == live.Length && rows.Zip(live, (a,b) => a.Same(b)).All(match => match))) return;
                row.Item.DebugLevelUp();
                if (!Verified(row.Item && row.Item.UnlockLevel == row.Level + 1)) return;
                var after = resolve();
                if (!Verified(after != null && rows.Length == after.Length &&
                    ReferenceEquals(after[i].Item, row.Item) && after[i].Label == row.Label && after[i].Level == row.Level + 1)) return;
                rows[i] = after[i];
                if (!Verified(rows.Zip(after, (a,b) => a.Same(b)).All(match => match))) return;
                Success(Loc.Format("ui.0-advanced-one-soulbind-level", (object)row.Label));
            }
        }
        private static string SettingsSnapshot(object settings)
        {
            using (var stream = new MemoryStream())
            {
                new System.Xml.Serialization.XmlSerializer(settings.GetType()).Serialize(stream, settings);
                using (var sha = System.Security.Cryptography.SHA256.Create())
                    return Convert.ToBase64String(sha.ComputeHash(stream.ToArray()));
            }
        }

        private static string modRoot;
        private static readonly string[] storyInnates = {
            "crucible_of_the_soul", "armed_to_the_teeth", "speaker_to_the_restless", "dominion_of_the_sleepers", "steps_to_the_wheel",
            "Beraths_Boon", "Hyleas_Boon", "Waels_Boon", "Galawains_Boon", "Rymrgands_Boon", "Skaens_Boon", "Second_Skin",
            "The_Merciless_Hand", "Mob_Justice", "Mob Justice", "Blooded_Hunter", "Song_of_the_Heavens", "Wild_Running",
            "Dungeon_Delver", "Scale-Breaker", "Gift_from_the_Machine", "Effigys_Resentment" };
        public static string[] PreservedStoryInnates { get { return (string[])storyInnates.Clone(); } }
        public static string LastMessage { get; private set; }
        internal static void Initialize(string root)
        {
            if (String.IsNullOrWhiteSpace(root)) throw new ArgumentException("A mod directory is required.");
            modRoot = Path.GetFullPath(root);
        }
        public static bool IsRegistered(MethodInfo method)
        { return method != null && method.DeclaringType == typeof(ConsoleCommands) && method.IsDefined(typeof(IEConsoleCommandAttribute), false); }
        public static void Message(string value, Color color)
        {
            LastMessage = value;
            global::Console.AddMessage(Loc.Format("ui.ie-mod-0", (object)(value)), color);
        }
        private static void Success(string value) { Message(value, Color.green); }
        private static void Refuse(string value) { ConsoleReview.Cancel(); Message(value, Color.yellow); }
        public static void ReportFailure(string command, Exception error)
        { ConsoleReview.Cancel(); Message(Loc.Format("ui.command-error-review", command, error.Message), Color.red); }
        private static void Action(string name, System.Action command)
        { try { command(); } catch (Exception error) { ReportFailure(name, error); } }
        private static bool Ready()
        {
            if (!GameState.Instance || GameState.IsLoading || !GameState.s_playerCharacter)
            { Refuse(Loc.Get("ui.load-a-game-and-wait-for-loading-to-finish-before-using-th")); return false; }
            return true;
        }
        private static bool OutsideCombat()
        { if (!Ready()) return false; if (GameState.InCombat) { Refuse(Loc.Get("ui.this-command-requires-being-outside-combat")); return false; } return true; }
        public static string NormalizeCharacterName(string value)
        {
            if (value == null) return String.Empty;
            var text = new StringBuilder();
            foreach (char character in value.Replace('_', ' ').Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark) text.Append(character);
            return text.ToString().Normalize(NormalizationForm.FormC);
        }
        private static CharacterStats Character(string identifier, bool partyOnly = false)
        {
            if (String.IsNullOrWhiteSpace(identifier)) { Refuse(Loc.Get("ui.a-character-name-or-identifier-is-required")); return null; }
            string normalized = NormalizeCharacterName(identifier);
            var party = PartyMemberAI.PartyMembers.Where(member => member).Select(member => member.GetComponent<CharacterStats>())
                .Where(stats => stats).Distinct().ToArray();
            var exact = party.Where(stats => String.Equals(NormalizeCharacterName(stats.Name()), normalized, StringComparison.OrdinalIgnoreCase)
                || String.Equals(stats.name, identifier, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (exact.Length == 1) return exact[0];
            if (exact.Length > 1) { Refuse(Loc.Get("ui.character-name-is-ambiguous-use-its-full-object-name-or-gu")); return null; }
            if (!partyOnly)
            {
                Guid guid;
                var direct = Guid.TryParse(identifier, out guid) ? InstanceID.GetObjectByID(guid) : GameObject.Find(identifier);
                if (direct) { var stats = direct.GetComponent<CharacterStats>(); if (stats) return stats; }
            }
            var partial = party.Where(stats => NormalizeCharacterName(stats.Name()).IndexOf(normalized, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            if (partial.Length == 1) return partial[0];
            Refuse((partial.Length > 1 ? Loc.Get("ui.character-name-is-ambiguous-specify-a-full-name-or-guid") : Loc.Format("ui.character-not-found-0", (object)(identifier))));
            return null;
        }
        public static bool IsPreservedClassFeature(string name, bool racial, bool watcher, bool sagani)
        {
            return racial || watcher || (!String.IsNullOrEmpty(name) && (storyInnates.Any(innate => name.IndexOf(innate, StringComparison.OrdinalIgnoreCase) >= 0)
                || (sagani && name.IndexOf("SummonCompanionArcticFox", StringComparison.OrdinalIgnoreCase) >= 0)));
        }
        private static bool KeepAbility(GenericAbility value, bool sagani)
        {
            if (!value) return false;
            // Second Wind is a native party grant independent of the chosen class.
            return String.Equals(value.name, "Second_Wind", StringComparison.Ordinal)
                || String.Equals(value.name, "Second_Wind(Clone)", StringComparison.Ordinal)
                || IsPreservedClassFeature(value.name, value.EffectType == GenericAbility.AbilityType.Racial, value.IsWatcherAbility, sagani);
        }
        private static bool KeepTalent(GenericTalent value, bool sagani)
        {
            return value && (IsPreservedClassFeature(value.name, false, false, sagani)
                || (value.Abilities != null && value.Abilities.Any(ability => KeepAbility(ability, sagani))));
        }
        private static bool NamedEnum<T>(string text, out T value) where T : struct
        {
            value = default(T);
            return !String.IsNullOrWhiteSpace(text) && Enum.GetNames(typeof(T)).Any(name => String.Equals(name, text, StringComparison.OrdinalIgnoreCase))
                && Enum.TryParse(text, true, out value);
        }

        [IEConsoleCommand, Cheat]
        public static void ChangeClass(string character, string characterClass)
        {
            Action("ChangeClass", () => {
                if (!OutsideCombat()) return;
                CharacterStats.Class next;
                if (!NamedEnum(characterClass, out next) || next < CharacterStats.Class.Fighter || next > CharacterStats.Class.Chanter)
                { Refuse(Loc.Get("ui.choose-a-named-playable-class-from-fighter-through-chanter")); return; }
                var stats = Character(character); if (!stats) return;
                bool sagani = stats.name.IndexOf("Sagani", StringComparison.OrdinalIgnoreCase) >= 0;
                var equipment = stats.GetComponent<Equipment>();
                if (!equipment && (stats.CharacterClass == CharacterStats.Class.Wizard || next == CharacterStats.Class.Wizard))
                { Refuse(Loc.Get("ui.class-conversion-requires-the-character-s-native-equipment")); return; }
                // The legacy conversion damaged and disabled a ranger's companion. Keep the
                // existing animal unharmed; the native summon remains associated with its owner.
                var talents = stats.ActiveTalents.Concat(stats.Talents).Where(talent => talent && !KeepTalent(talent, sagani)).Distinct().ToArray();
                var abilities = stats.ActiveAbilities.Concat(stats.Abilities).Where(ability => ability && !KeepAbility(ability, sagani)).Distinct().ToArray();
                var points = String.Join("/", new[] { stats.StealthSkill, stats.AthleticsSkill, stats.LoreSkill, stats.MechanicsSkill, stats.SurvivalSkill, stats.RemainingSkillPoints });
                var previousBook = equipment && equipment.m_currentItems != null ? equipment.m_currentItems.Grimoire : null;
                if (!Review("ChangeClass", Subject(stats), stats.CharacterClass + " / " + Loc.Text("Level") + " " + stats.Level +
                    " / " + points + "\n" + Names(talents) + "\n" + Names(abilities), next + " / " + Loc.Text("Level") + " 0 / 0/0/0/0/0/0",
                    character + "\n" + characterClass + "\n" + (previousBook ? previousBook.GetInstanceID() : 0) + "/" +
                    String.Join("/", new[] { stats.StealthBonus, stats.AthleticsBonus, stats.LoreBonus, stats.MechanicsBonus, stats.SurvivalBonus }),
                    Loc.Text("This resets level and skill investment, removes class abilities and talents, and may change the grimoire."))) return;
                Equippable grimoire = null;
                if (stats.CharacterClass != next && next == CharacterStats.Class.Wizard)
                {
                    grimoire = GameResources.LoadPrefab<Equippable>("empty_grimoire_01", true);
                    if (!grimoire || !grimoire.GetComponent<Grimoire>())
                    { if (grimoire) UnityEngine.Object.Destroy(grimoire.gameObject); Refuse(Loc.Get("ui.the-native-empty-grimoire-is-unavailable-class-was-not-cha")); return; }
                }
                bool grimoireTransferred = false;
                try {
                foreach (var talent in talents) AbilityProgressionTable.RemoveAbilityFromCharacter(talent.gameObject, stats);
                foreach (var ability in abilities)
                    if (ability) { ability.ForceDeactivate(stats.gameObject); AbilityProgressionTable.RemoveAbilityFromCharacter(ability.gameObject, stats); }
                if (stats.CharacterClass != next)
                {
                    if (stats.CharacterClass == CharacterStats.Class.Wizard) equipment.UnEquip(Equippable.EquipmentSlot.Grimoire);
                    stats.CharacterClass = next;
                    if (grimoire) { grimoire.GetComponent<Grimoire>().PrimaryOwnerName = stats.Name(); equipment.Equip(grimoire);
                        grimoireTransferred = equipment.CurrentItems.GetItemInSlot(Equippable.EquipmentSlot.Grimoire) == grimoire;
                        if (!grimoireTransferred) throw new InvalidOperationException("The native equipment consumer refused the new grimoire."); }
                }
                object adjusted = stats; DataManager.AdjustFromData(ref adjusted);
                stats.Level = 0;
                stats.StealthSkill = stats.StealthBonus = stats.AthleticsSkill = stats.AthleticsBonus = 0;
                stats.LoreSkill = stats.LoreBonus = stats.MechanicsSkill = stats.MechanicsBonus = 0;
                stats.SurvivalSkill = stats.SurvivalBonus = 0; stats.RemainingSkillPoints = 0;
                if (!Verified(stats.CharacterClass == next && stats.Level == 0 && stats.RemainingSkillPoints == 0 &&
                    stats.StealthSkill == 0 && stats.AthleticsSkill == 0 && stats.LoreSkill == 0 && stats.MechanicsSkill == 0 && stats.SurvivalSkill == 0)) return;
                Success(Loc.Format("ui.0-converted-to-1-level-and-skill-investment-reset-for-nati", (object)(stats.Name()), (object)(next)));
                } finally {
                    // Native Equip may store the slot before a later callback throws. Honor
                    // its actual retained ownership even when the method does not return.
                    if (grimoire && !grimoireTransferred)
                        grimoireTransferred = equipment && equipment.m_currentItems != null && equipment.m_currentItems.Grimoire == grimoire;
                    if (grimoire && !grimoireTransferred) UnityEngine.Object.Destroy(grimoire.gameObject);
                }
            });
        }
        [IEConsoleCommand, Cheat]
        public static void AssignClericalGod(string character, string deity)
        {
            Action("AssignClericalGod", () => {
                if (!OutsideCombat()) return;
                Religion.Deity value; if (!NamedEnum(deity, out value)) { Refuse(Loc.Format("ui.unknown-named-deity-0", (object)(deity))); return; }
                var stats = Character(character, true); if (!stats) return;
                if (!Review("AssignClericalGod", Subject(stats), stats.Deity, value, character + "\n" + deity)) return;
                stats.Deity = value;
                if (Verified(stats.Deity == value)) Success(Loc.Format("ui.0-deity-set-to-1", (object)(stats.Name()), (object)(value)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void AssignPaladinOrder(string character, string order)
        {
            Action("AssignPaladinOrder", () => {
                if (!OutsideCombat()) return;
                Religion.PaladinOrder value; if (!NamedEnum(order, out value)) { Refuse(Loc.Format("ui.unknown-named-paladin-order-0", (object)(order))); return; }
                var stats = Character(character, true); if (!stats) return;
                if (!Review("AssignPaladinOrder", Subject(stats), stats.PaladinOrder, value, character + "\n" + order)) return;
                stats.PaladinOrder = value;
                if (Verified(stats.PaladinOrder == value)) Success(Loc.Format("ui.0-paladin-order-set-to-1", (object)(stats.Name()), (object)(value)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void IERemove(string character, string ability)
        {
            Action("IERemove", () => {
                if (!OutsideCombat()) return;
                if (String.IsNullOrWhiteSpace(ability)) { Refuse(Loc.Get("ui.an-ability-or-talent-name-is-required")); return; }
                var stats = Character(character, true); if (!stats) return;
                int count = 0;
                // Preserve the legacy scope: remove at most the last match in each of its
                // four lists. Deduplicate shared objects before native list mutation.
                var selected = new List<GameObject>();
                var activeTalent = stats.ActiveTalents.LastOrDefault(value => value && value.name.IndexOf(ability, StringComparison.OrdinalIgnoreCase) >= 0);
                var talent = stats.Talents.LastOrDefault(value => value && value.name.IndexOf(ability, StringComparison.OrdinalIgnoreCase) >= 0);
                var activeAbility = stats.ActiveAbilities.LastOrDefault(value => value && value.name.IndexOf(ability, StringComparison.OrdinalIgnoreCase) >= 0);
                var passiveAbility = stats.Abilities.LastOrDefault(value => value && value.name.IndexOf(ability, StringComparison.OrdinalIgnoreCase) >= 0);
                if (activeTalent) selected.Add(activeTalent.gameObject); if (talent) selected.Add(talent.gameObject);
                if (activeAbility) selected.Add(activeAbility.gameObject); if (passiveAbility) selected.Add(passiveAbility.gameObject);
                if (selected.Count != 0 && !Review("IERemove", Subject(stats), Names(selected.Distinct()),
                    Loc.Text("Remove"), character + "\n" + ability)) return;
                foreach (var value in selected.Distinct())
                {
                    var generic = value.GetComponent<GenericAbility>(); if (generic) generic.ForceDeactivate(stats.gameObject);
                    if (AbilityProgressionTable.RemoveAbilityFromCharacter(value, stats)) count++;
                }
                if (count == 0) Refuse(Loc.Get("ui.no-matching-ability-or-talent-was-removed")); else Success(Loc.Format("ui.removed-0-matching-ability-talent-object-s-from-1", (object)(count), (object)(stats.Name())));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void Skill(Guid character, CharacterStats.SkillType skill, int score)
        {
            Action("Skill", () => {
                if (!OutsideCombat()) return;
                if (character == Guid.Empty || (int)skill < (int)CharacterStats.SkillType.Stealth || (int)skill > (int)CharacterStats.SkillType.Crafting || score < 0 || score > 1000000)
                { Refuse(Loc.Get("ui.skill-requires-a-resolved-character-one-of-the-six-support")); return; }
                var stats = Scripts.GetCharacterStatsComponent(character); if (!stats) { Refuse(Loc.Get("ui.character-stats-not-found")); return; }
                if (!Review("Skill", Subject(stats) + " " + skill, Investment(stats, skill), score, character.ToString())) return;
                switch (skill)
                {
                    case CharacterStats.SkillType.Stealth: stats.StealthSkill = score; break;
                    case CharacterStats.SkillType.Athletics: stats.AthleticsSkill = score; break;
                    case CharacterStats.SkillType.Lore: stats.LoreSkill = score; break;
                    case CharacterStats.SkillType.Mechanics: stats.MechanicsSkill = score; break;
                    case CharacterStats.SkillType.Survival: stats.SurvivalSkill = score; break;
                    case CharacterStats.SkillType.Crafting: stats.CraftingSkill = score; break;
                }
                if (!Verified(Investment(stats, skill) == score)) return;
                Success(Loc.Format("ui.0-1-investment-replaced-with-2-points-temporary-bonuses-re", (object)(stats.Name()), (object)(skill), (object)(score)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void RenameCreature(string character, string name) { Rename(character, name); }
        [IEConsoleCommand, Cheat]
        public static void RenameCreature(string character, string first, string second) { Rename(character, first + " " + second); }
        [IEConsoleCommand, Cheat]
        public static void RenameCreature(string character, string first, string second, string third) { Rename(character, first + " " + second + " " + third); }
        private static void Rename(string character, string name)
        {
            Action("RenameCreature", () => {
                if (!OutsideCombat()) return;
                if (String.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(Char.IsControl)) { Refuse(Loc.Get("ui.the-new-name-must-contain-1-to-256-printable-characters")); return; }
                var stats = Character(character); if (!stats) return;
                if (!Review("RenameCreature", Subject(stats), stats.Name(), name, character)) return;
                stats.OverrideName = name;
                if (Verified(stats.OverrideName == name)) Success(Loc.Format("ui.character-renamed-to-0", (object)(name)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void UnlockSoulbound(Guid character)
        {
            Action("UnlockSoulbound", () => {
                if (!OutsideCombat()) return;
                var equipment = character == Guid.Empty ? null : Scripts.GetComponentByGuid<Equipment>(character);
                ReviewUnlock("UnlockSoulbound", character.ToString(), () => {
                    if (!equipment || Scripts.GetComponentByGuid<Equipment>(character) != equipment) return null;
                    var primary = equipment.CurrentItems.GetItemInSlot(Equippable.EquipmentSlot.PrimaryWeapon);
                    var soulbind = primary ? primary.GetComponent<EquipmentSoulbind>() : null;
                    return soulbind ? new[] { new UnlockRow(soulbind, character + " #" + equipment.GetInstanceID()) } : null;
                });
            });
        }
        [IEConsoleCommand, Cheat]
        public static void UnlockSoulBound()
        {
            Action("UnlockSoulBound", () => {
                if (!OutsideCombat()) return;
                var members = PartyMemberAI.GetSelectedPartyMembers().Where(member => member).ToArray();
                if (members.Length == 0) { Refuse(Loc.Get("ui.select-at-least-one-party-member")); return; }
                foreach (var member in members)
                    if (member.GetComponentsInChildren<EquipmentSoulbind>().Length == 0)
                        Message(Loc.Format("ui.no-soulbound-item-found-on-selected-character-0", (object)member.name), Color.yellow);
                ReviewUnlock("UnlockSoulBound", Names(members), () => {
                    var current = PartyMemberAI.GetSelectedPartyMembers().Where(member => member).ToArray();
                    if (!current.SequenceEqual(members)) return null;
                    return members.SelectMany(owner => owner.GetComponentsInChildren<EquipmentSoulbind>()
                        .Where(item => item).Select(item => new UnlockRow(item, owner.name + " #" + owner.GetInstanceID()))).ToArray();
                });
            });
        }
        [IEConsoleCommand, Cheat]
        public static void FixSagani(string character)
        {
            Action("FixSagani", () => {
                if (!OutsideCombat()) return;
                var stats = Character(character); if (!stats) return;
                var remove = stats.ActiveAbilities.Where(value => value && value.name.IndexOf("SummonCompanion", StringComparison.OrdinalIgnoreCase) >= 0
                    && value.name.IndexOf("ArcticFox", StringComparison.OrdinalIgnoreCase) < 0).ToArray();
                if (remove.Length > 0 && !Review("FixSagani", Subject(stats), Names(remove), Loc.Text("Remove"), character)) return;
                foreach (var value in remove) { value.ForceDeactivate(stats.gameObject); AbilityProgressionTable.RemoveAbilityFromCharacter(value.gameObject, stats); }
                if (!Verified(!stats.ActiveAbilities.Any(a => a && remove.Contains(a)))) return;
                Success(Loc.Format("ui.removed-0-non-arcticfox-companion-summon-ability-s-the-exi", (object)(remove.Length)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void AddExperienceSelected(int experience)
        {
            Action("AddExperienceSelected", () => {
                if (!OutsideCombat()) return;
                if (experience < 0 || experience > CharacterStats.MAX_EXPERIENCE) { Refuse(Loc.Get("ui.experience-must-be-between-0-and-the-native-maximum")); return; }
                var members = PartyMemberAI.GetSelectedPartyMembers().Where(member => member).Select(member => member.GetComponent<CharacterStats>()).Where(stats => stats).ToArray();
                if (members.Length == 0) { Refuse(Loc.Get("ui.select-at-least-one-character-with-native-stats")); return; }
                if (!Review("AddExperienceSelected", String.Join(", ", members.Select(Subject).ToArray()),
                    String.Join("\n", members.Select(s => Subject(s) + " XP " + s.Experience).ToArray()), "XP +" + experience)) return;
                var previous = members.Select(m => m.Experience).ToArray();
                foreach (var stats in members) stats.AddExperience(experience);
                if (!Verified(members.Select((s,i) => s && s.Experience >= previous[i] &&
                    (experience == 0 || previous[i] >= CharacterStats.MAX_EXPERIENCE || s.Experience > previous[i])).All(valid => valid))) return;
                Success(String.Join(", ", members.Select(s => Subject(s) + " XP " + s.Experience).ToArray()));
                Success(Loc.Format("ui.added-0-experience-to-1-selected-character-s-through-nativ", (object)(experience), (object)(members.Length)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void SwitchPOTD()
        { Action("SwitchPOTD", () => { if (!OutsideCombat()) return;
            var old = GameState.Instance.Difficulty;
            var next = old == GameDifficulty.PathOfTheDamned ? GameDifficulty.Hard : GameDifficulty.PathOfTheDamned;
            if (!Review("SwitchPOTD", GameState.ApplicationLoadedLevelName, old, next)) return;
            GameState.Instance.Difficulty = next;
            if (Verified(GameState.Instance.Difficulty == next)) Success(Loc.Format("ui.difficulty-is-now-0-encounter-changes-follow-native-area-l", (object)(GameState.Instance.Difficulty))); }); }
        [IEConsoleCommand, Cheat]
        public static void OpenContainer(string identifier)
        {
            Action("OpenContainer", () => {
                if (!OutsideCombat()) return; var target = GameObject.Find(identifier); var container = target ? target.GetComponent<Container>() : null;
                if (!container) { Refuse(Loc.Format("ui.container-not-found-0", (object)(identifier))); return; }
                if (!Review("OpenContainer", container.name + " #" + container.GetInstanceID(), Loc.Text("Present"), Loc.Text("Open"), identifier)) return;
                if (container.Open(GameState.s_playerCharacter.gameObject, true)) Success(Loc.Get("ui.container-opened")); else Refuse(Loc.Get("ui.the-native-container-did-not-open"));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void Jump()
        {
            Action("Jump", () => {
                if (!OutsideCombat()) return;
                if (!GameState.s_playerCharacter.IsMouseOnWalkMesh()) { Refuse(Loc.Get("ui.move-the-mouse-onto-the-native-navigation-mesh")); return; }
                var selected = PartyMemberAI.GetSelectedPartyMembers().Where(member => member).ToArray();
                if (selected.Length == 0) { Refuse(Loc.Get("ui.select-at-least-one-party-member")); return; }
                Vector3 destination = GameInput.WorldMousePosition;
                if (!Review("Jump", Names(selected), String.Join("\n", selected.Select(m => m.name + " " + Point(m.transform.position)).ToArray()), Point(destination))) return;
                foreach (var member in selected) member.transform.position = destination;
                if (!Verified(selected.All(m => m && m.transform.position == destination))) return;
                Success(Loc.Format("ui.moved-0-selected-party-member-s-to-the-mouse-position", (object)(selected.Length)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void BSC(string prefabName, int hostile)
        {
            Action("BSC", () => {
                if (!OutsideCombat()) return;
                if (String.IsNullOrWhiteSpace(prefabName) || prefabName.Length > 256 || prefabName.IndexOfAny(new[] { '/', '\\', ':' }) >= 0)
                { Refuse(Loc.Get("ui.provide-a-native-creature-prefab-name-without-a-path")); return; }
                if (!GameState.s_playerCharacter.IsMouseOnWalkMesh()) { Refuse(Loc.Get("ui.move-the-mouse-onto-the-native-navigation-mesh")); return; }
                var position = GameInput.WorldMousePosition;
                if (!Review("BSC", prefabName + " " + Point(position), "0", "1 / " + (hostile > 0 ? "monster" : "player"), hostile.ToString(CultureInfo.InvariantCulture))) return;
                var creature = GameResources.LoadPrefab<GameObject>(prefabName, true);
                if (!creature) { Refuse(Loc.Format("ui.creature-prefab-not-found-0", (object)(prefabName))); return; }
                bool transferred = false;
                try {
                var faction = creature.GetComponent<Faction>(); var ai = creature.GetComponent<AIPackageController>();
                var team = Team.GetTeamByTag(hostile > 0 ? "monster" : "player");
                if (!faction || !ai || team == null)
                { Refuse(Loc.Get("ui.prefab-lacks-the-native-creature-faction-ai-or-team-no-cre")); return; }
                creature.transform.position = position; creature.transform.rotation = GameState.s_playerCharacter.transform.rotation;
                // RelationshipToPlayer mutates the shared team's relations for every unit.
                // Set the requested native team and this unit's hostile override instead.
                faction.CurrentTeamInstance = team; faction.UnitHostileToPlayer = hostile > 0;
                ai.ChangeBehavior(AIPackageController.PackageType.DefaultAI); ai.InitAI();
                if (!Verified(creature && faction.CurrentTeamInstance == team && faction.UnitHostileToPlayer == (hostile > 0))) return;
                if (CameraControl.Instance) CameraControl.Instance.FocusOnPoint(creature.transform.position);
                Success(Loc.Format("ui.spawned-0-creature-1", (object)((hostile > 0 ? "hostile" : "friendly player-team")), (object)(prefabName)));
                transferred = true;
                } finally { if (creature && !transferred) UnityEngine.Object.Destroy(creature); }
            });
        }
        [IEConsoleCommand, Cheat]
        public static void AdAb()
        {
            Action("AdAb", () => {
                if (!OutsideCombat()) return;
                var stats = GameState.s_playerCharacter.GetComponent<CharacterStats>();
                var table = AbilityProgressionTable.LoadAbilityProgressionTable("Wizard");
                if (!stats || !table || table.AbilityUnlocks == null) { Refuse(Loc.Get("ui.the-player-or-native-wizard-progression-table-is-unavailab")); return; }
                var known = new HashSet<string>(stats.GetCopyOfCoreData().KnownSkills.Where(value => value).Select(value => value.name.Replace("(Clone)", String.Empty)), StringComparer.Ordinal);
                var missing = table.AbilityUnlocks.Where(x => x.Ability && known.Add(x.Ability.name)).Select(x => x.Ability.name).ToArray();
                int added = 0;
                if (missing.Length > 0 && !Review("AdAb", Subject(stats), "0 / " + missing.Length, String.Join(", ", missing), Names(stats.GetCopyOfCoreData().KnownSkills))) return;
                foreach (var name in missing) { AbilityProgressionTable.AddAbilityToCharacter(name, stats, false); added++; }
                var now = new HashSet<string>(stats.GetCopyOfCoreData().KnownSkills.Where(x => x).Select(x => x.name.Replace("(Clone)", String.Empty)), StringComparer.Ordinal);
                if (!Verified(missing.All(now.Contains))) return;
                Success(Loc.Format("ui.added-0-missing-wizard-progression-entries-through-native", (object)(added)));
            });
        }
        [IEConsoleCommand]
        public static void ListActiveQuests()
        {
            Action("ListActiveQuests", () => {
                if (!Ready() || !QuestManager.Instance) return;
                var getter = typeof(QuestManager).GetProperty("ActiveQuests", BindingFlags.NonPublic | BindingFlags.Instance);
                if (getter == null) throw new MissingMemberException("QuestManager.ActiveQuests");
                var quests = getter.GetValue(QuestManager.Instance, null) as Dictionary<string, Quest>;
                if (quests == null) { Refuse(Loc.Get("ui.the-native-active-quest-collection-is-unavailable")); return; }
                foreach (string path in quests.Keys.OrderBy(value => value, StringComparer.Ordinal)) Success(path);
                Success(Loc.Format("ui.active-quest-count-0", (object)(quests.Count)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void ForceAdvanceQuest(string path)
        {
            Action("ForceAdvanceQuest", () => {
                if (!OutsideCombat() || !QuestManager.Instance) return;
                var lookup = typeof(QuestManager).GetMethod("GetQuestByPath", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance, null, new[] { typeof(string) }, null);
                if (lookup == null) throw new MissingMethodException("QuestManager.GetQuestByPath");
                var quest = String.IsNullOrWhiteSpace(path) ? null : lookup.Invoke(QuestManager.Instance, new object[] { path }) as Quest;
                if (!quest) { Refuse(Loc.Format("ui.quest-path-not-found-0", (object)(path))); return; }
                if (!QuestManager.Instance.IsQuestActive(quest.Filename)) { Refuse(Loc.Get("ui.the-native-quest-is-not-active-no-graph-state-was-changed")); return; }
                var manager = QuestManager.Instance;
                if (!QuestManager.IsInitialized || QuestManager.StartingQuest || quest.IsComplete() || !quest.IsActive())
                { Refuse(Loc.Text("This save cannot be edited right now.")); return; }
                var warning = Loc.Text("Force quest advancement. Conditions may be bypassed and story outcomes or rewards may change.");
                if (!Review("ForceAdvanceQuest", quest.Filename, QuestSummary(manager, quest), warning,
                    path + "\n" + manager.GetInstanceID() + "/" + quest.GetInstanceID())) return;
                manager.AdvanceQuest(path, true);
                if (!Verified(manager && manager == QuestManager.Instance && quest)) return;
                Success(QuestSummary(manager, quest)); Success(Loc.Format("ui.requested-native-forced-advancement-of-quest-0", (object)(path)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void ImportStats(string filename)
        {
            Action("ImportStats", () => {
                if (!OutsideCombat()) return;
                if (String.IsNullOrWhiteSpace(filename) || filename.Length > 128 || filename.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || filename == "." || filename == "..")
                { Refuse(Loc.Get("ui.provide-a-file-base-name-inside-this-mod-s-custom-director")); return; }
                string path = "Custom/" + (filename.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? filename : filename + ".xml");
                if (!CharacterFeatures.SafeImport()) { Refuse("Load a regular save and return to safe exploration first."); return; }
                var input=WatcherCharacterFile.Read(modRoot,path);
                var entries = CharacterStatFile.Parse(input, CharacterStatFileFormat.OriginalXml);
                var actors = UnityEngine.Object.FindObjectsOfType<CharacterStats>().Where(value => value && value.gameObject.scene.IsValid()).OrderBy(value => value.GetInstanceID()).ToArray();
                var changes = new List<KeyValuePair<CharacterStats, CharacterStatEntry>>();
                foreach (var entry in entries)
                {
                    var matching=actors.Where(value=>CharacterStatFile.MatchesOriginal(entry,value.name,value.Name())).ToArray();
                    if (matching.Length>1 || matching.Any(a=>changes.Any(c=>c.Key==a)))
                    { Refuse("Ambiguous import. Use unique character names and inspect recipients on Characters."); return; }
                    if (matching.Length==1) changes.Add(new KeyValuePair<CharacterStats,CharacterStatEntry>(matching[0],entry));
                }
                if (changes.Count == 0) { Refuse(Loc.Text("No matching characters.")); return; }
                var effective = changes.GroupBy(pair => pair.Key).Select(group => group.Last()).ToArray();
                var prior = effective.Select(row => BaseScores(row.Key)).ToArray();
                var proposed = effective.Select(row => BaseScores(row.Value)).ToArray();
                var rows = String.Join("\n", changes.Select(row => Subject(row.Key) + " " + BaseScores(BaseScores(row.Value))).ToArray());
                if (!Review("ImportStats", path,
                    String.Join("\n", effective.Select((row,i) => Subject(row.Key) + " " + BaseScores(prior[i])).ToArray()),
                    String.Join("\n", effective.Select((row,i) => Subject(row.Key) + " " + BaseScores(proposed[i])).ToArray()),
                    filename + "\n" + rows+"\n"+WatcherCharacterFile.Stamp(input,path),
                    "Imports all six base scores for the listed actors, including matching NPCs. "+
                    "Only conflicting local scores yield. Reload an earlier save to reverse saved changes.")) return;
                var player=GameState.s_playerCharacter;
                var session=player.SessionID;
                string save=GameState.LoadedFileName;
                int scene=GameState.NumSceneLoads;
                if (!WatcherSaves.BeforeEdit() || !CharacterFeatures.SafeImport() ||
                    player!=GameState.s_playerCharacter || session!=GameState.s_playerCharacter.SessionID ||
                    scene!=GameState.NumSceneLoads || save!=GameState.LoadedFileName || !WatcherCharacterFile.Read(modRoot,path).SequenceEqual(input))
                { Refuse("Checkpoint or import verification failed. Review again."); return; }
                var fresh=UnityEngine.Object.FindObjectsOfType<CharacterStats>().Where(value=>value && value.gameObject.scene.IsValid()).ToArray();
                var now=entries.Select(entry=>fresh.Where(value=>CharacterStatFile.MatchesOriginal(entry,value.name,value.Name())).ToArray()).ToArray();
                if (now.Any(x=>x.Length>1) || !now.SelectMany(x=>x).SequenceEqual(effective.Select(x=>x.Key)) ||
                    !entries.Where((entry,i)=>now[i].Length==1).SequenceEqual(effective.Select(x=>x.Value)) ||
                    effective.Where((x,i)=>!BaseScores(x.Key).SequenceEqual(prior[i])).Any())
                { Refuse("Recipients changed. Review again."); return; }
                void Assign(CharacterStats stats,int[] values)
                {
                    stats.BaseMight=values[0]; stats.BaseConstitution=values[1]; stats.BaseDexterity=values[2];
                    stats.BasePerception=values[3]; stats.BaseIntellect=values[4]; stats.BaseResolve=values[5];
                }
                try
                {
                    for (int i=0;i<effective.Length;i++) Assign(effective[i].Key,proposed[i]);
                    if (effective.Where((x,i)=>!x.Key || !BaseScores(x.Key).SequenceEqual(proposed[i])).Any()) throw new InvalidOperationException();
                }
                catch
                {
                    bool restored=true;
                    for (int i=0;i<effective.Length;i++)
                        try { Assign(effective[i].Key,prior[i]); restored&=BaseScores(effective[i].Key).SequenceEqual(prior[i]); }
                        catch { restored=false; }
                    Refuse(restored?"Import failed. Original values restored.":"Partial import. Reload your checkpoint.");
                    return;
                }
#if BEPINEX
                foreach (var row in effective) WatcherCompanionEdits.Imported(row.Key,row.Value);
#endif
                Success(Loc.Format("ui.imported-0-character-base-attribute-row-s-from-1-changes-e", (object)(changes.Count), (object)(path)));
            });
        }
        [IEConsoleCommand]
        public static void SetDefaultZoom(float value)
        {
            Action("SetDefaultZoom", () => {
                if (!CameraFeatures.IsValidResetZoom(value)) { Refuse(Loc.Get("ui.default-zoom-must-be-finite-and-between-0-5-and-2")); return; }
                var old = ModMain.Preferences.LegacyUtility;
                if (!PreferenceReview("SetDefaultZoom", "ZoomReset", old.ZoomReset + " " + old.ResetZoom.ToString("R", CultureInfo.InvariantCulture),
                    ResetZoomMode.Custom + " " + value.ToString("R", CultureInfo.InvariantCulture))) return;
                var draft = ModMain.Preferences.LegacyUtility.Clone(); draft.ZoomReset = ResetZoomMode.Custom; draft.ResetZoom = value;
                if (ModMain.ConfigureLegacyUtilities(draft)) Success(Loc.Format("ui.reset-zoom-set-to-0-save-mod-preferences-to-retain-it", (object)(value.ToString("0.###", CultureInfo.InvariantCulture)))); else Refuse(Loc.Get("ui.reset-zoom-configuration-was-refused"));
            });
        }
        [IEConsoleCommand]
        public static void DisableBackerDialogues(bool disabled)
        {
            Action("DisableBackerDialogues", () => {
                if (!PreferenceReview("DisableBackerDialogues", "DisableBackerDialogs", ModMain.Preferences.UI.DisableBackerDialogs.ToString(), disabled.ToString())) return;
                var draft = ModMain.Preferences.UI.Clone(); draft.DisableBackerDialogs = disabled;
                if (ModMain.ConfigureUI(draft)) Success(Loc.Format("ui.backer-dialogues-0-save-mod-preferences-to-retain-it", Loc.Get(disabled ? "ui.disabled" : "ui.enabled"))); else Refuse(Loc.Get("ui.backer-dialogue-configuration-was-refused"));
            });
        }
        [IEConsoleCommand]
        public static void ResetCustomUI()
        { Action("ResetCustomUI", () => {
            if (!PreferenceReview("ResetCustomUI", "UI", Loc.Text("Current settings"), Loc.Text("Game defaults"), SettingsSnapshot(ModMain.Preferences.UI))) return;
            if (ModMain.ConfigureUI(new UISettings())) Success(Loc.Get("ui.ui-options-reset-to-native-defaults-other-mod-settings-wer")); else Refuse(Loc.Get("ui.ui-reset-was-refused")); }); }
        [IEConsoleCommand]
        public static void SelectCircles(float width)
        {
            Action("SelectCircles", () => {
                if (!Ready()) return;
                if (Single.IsNaN(width) || Single.IsInfinity(width) || width <= 0f || width > 20f) { Refuse(Loc.Get("ui.circle-width-must-be-finite-greater-than-zero-and-at-most")); return; }
                if (!InGameHUD.Instance) { Refuse(Loc.Get("ui.the-native-hud-is-unavailable")); return; }
                var draft = ModMain.Preferences.LegacyUtility.Clone();
                if (!PreferenceReview("SelectCircles", "CircleWidth", draft.CustomCircleWidth + " / " + draft.CircleWidth.ToString("R", CultureInfo.InvariantCulture),
                    width.ToString("R", CultureInfo.InvariantCulture))) return;
                draft.CustomCircleWidth = true; draft.CircleWidth = width;
                if (!ModMain.ConfigureLegacyUtilities(draft)) { Refuse(Loc.Get("ui.circle-width-setting-was-refused")); return; }
                Success(Loc.Format("ui.selection-and-engagement-circle-width-set-to-0-while-enabl", (object)(width.ToString("0.###", CultureInfo.InvariantCulture))));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void DeleteIEModSettings(bool confirmation)
        {
            Action("DeleteIEModSettings", () => {
                if (!confirmation) { Refuse(Loc.Get("ui.pass-true-to-delete-only-this-mod-s-modern-settings-xml-an")); return; }
                if (!ConsoleReview.Confirm("DeleteIEModSettings", "Settings.xml", Loc.Text("Current settings"),
                    Loc.Text("Delete") + " / " + Loc.Text("Game defaults"), Loc.Text("This changes live settings. Save preferences to keep them."),
                    Loc.Text("Save a separate copy of the file before replacing or deleting it."), Refuse, false,
                    binding: SettingsSnapshot(ModMain.Preferences))) return;
                if (ModMain.DeleteModSettings(true)) Success(Loc.Get("ui.this-mod-s-settings-xml-was-deleted-and-live-options-reset")); else Refuse(Loc.Get("ui.the-mod-settings-deletion-was-refused"));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void PlayerPrefs_DeleteAll(bool confirmation)
        {
            if (!confirmation) { Refuse(ConsoleReview.NativePreferenceWarning); return; }
            ChangeNativePreferences("PlayerPrefs_DeleteAll",null,true,false);
        }
        [IEConsoleCommand, Cheat]
        public static void PlayerPrefs_Delete(string name)
        {
            ChangeNativePreferences("PlayerPrefs_Delete",name,false,false);
        }
        [IEConsoleCommand]
        public static void CC()
        { Action("CC", () => { if (!OutsideCombat()) return; var mover = GameState.s_playerCharacter.GetComponent<Mover>(); if (!mover) { Refuse(Loc.Get("ui.the-player-has-no-native-movement-component")); return; } mover.UseWalkSpeed(); Success(Loc.Get("ui.player-movement-changed-to-native-walk-speed")); }); }
        [IEConsoleCommand]
        public static void ShowAIState()
        {
            Action("ShowAIState", () => {
                if (!Ready()) return; var target = GameCursor.CharacterUnderCursor; var ai = target ? target.GetComponent<AIController>() : null;
                if (!ai || ai.StateManager == null) { Refuse(Loc.Get("ui.no-native-ai-state-is-available-under-the-cursor")); return; }
                var text = new StringBuilder(); ai.StateManager.BuildDebugText(text); Success(text.ToString());
            });
        }
        [IEConsoleCommand, Cheat]
        public static void ShowMouseDebug() { Action("ShowMouseDebug", () => { GameCursor.ShowDebug = !GameCursor.ShowDebug; Success(Loc.Format("ui.mouse-debug-0", Loc.Get(GameCursor.ShowDebug ? "ui.enabled-e8c89c33e900" : "ui.disabled-4535006d5d34"))); }); }
        [IEConsoleCommand, Cheat]
        public static void DD() { Action("DD", () => {
            int current = QualitySettings.GetQualityLevel();
            if (!PreferenceReview("DD", "QualitySettings", current.ToString(), Math.Min(current + 1, QualitySettings.names.Length - 1).ToString())) return;
            QualitySettings.IncreaseLevel(); Success(Loc.Format("ui.native-quality-level-increased-to-0", (object)(QualitySettings.GetQualityLevel()))); }); }
        [IEConsoleCommand, Cheat]
        public static void TS() { Action("TS", () => { Debug.DrawLine(new Vector3(20f, 0f, 0f), new Vector3(30f, 0f, 0f)); Success(Loc.Get("ui.requested-the-historical-native-debug-line-from-20-0-0-to")); }); }
        [IEConsoleCommand]
        public static void ExtractMemorials()
        {
            Action("ExtractMemorials", () => {
                var resource = Resources.Load<TextAsset>("Data/UI/BackerMemorials");
                if (!resource) { Refuse(Loc.Get("ui.native-backermemorials-text-resource-was-not-found")); return; }
                var bytes = new UTF8Encoding(false, true).GetBytes(resource.text);
                ConfinedFile.CreateNew(modRoot, "Exports/MemorialEntries.xml", stream => stream.Write(bytes, 0, bytes.Length));
                Success(Loc.Get("ui.extracted-memorial-text-to-this-mod-s-exports-memorialentr"));
            });
        }
        [IEConsoleCommand]
        public static void CheckAchievements() { AchievementFeatures.OriginalCheckAchievements(); }
        [IEConsoleCommand, Cheat]
        public static void ReenableAchievements() { AchievementFeatures.OriginalReenableAchievements(); }
        [IEConsoleCommand, Cheat]
        public static void CheckAchievementStatus() { AchievementFeatures.RewriteCheckAchievementStatus(); }
        [IEConsoleCommand, Cheat]
        public static void EnableAchievements() { AchievementFeatures.RewriteEnableAchievements(); }
        [IEConsoleCommand]
        public static void WaitHours(string hours) { AchievementFeatures.WaitHours(hours); }
        [IEConsoleCommand]
        public static void WaitDays(string days) { AchievementFeatures.WaitDays(days); }
    }
}

