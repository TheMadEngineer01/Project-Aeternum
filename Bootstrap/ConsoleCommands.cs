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
    public static partial class ConsoleCommands
    {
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
        private static void Refuse(string value) { Message(value, Color.yellow); }
        public static void ReportFailure(string command, Exception error)
        { Message(command + " failed: " + error.Message + ". Check the current state before issuing another action.", Color.red); }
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
        { return value && IsPreservedClassFeature(value.name, value.EffectType == GenericAbility.AbilityType.Racial, value.IsWatcherAbility, sagani); }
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
                var stats = Character(character, true); if (!stats) return; stats.Deity = value; Success(Loc.Format("ui.0-deity-set-to-1", (object)(stats.Name()), (object)(value)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void AssignPaladinOrder(string character, string order)
        {
            Action("AssignPaladinOrder", () => {
                if (!OutsideCombat()) return;
                Religion.PaladinOrder value; if (!NamedEnum(order, out value)) { Refuse(Loc.Format("ui.unknown-named-paladin-order-0", (object)(order))); return; }
                var stats = Character(character, true); if (!stats) return; stats.PaladinOrder = value; Success(Loc.Format("ui.0-paladin-order-set-to-1", (object)(stats.Name()), (object)(value)));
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
                switch (skill)
                {
                    case CharacterStats.SkillType.Stealth: stats.StealthSkill = score; break;
                    case CharacterStats.SkillType.Athletics: stats.AthleticsSkill = score; break;
                    case CharacterStats.SkillType.Lore: stats.LoreSkill = score; break;
                    case CharacterStats.SkillType.Mechanics: stats.MechanicsSkill = score; break;
                    case CharacterStats.SkillType.Survival: stats.SurvivalSkill = score; break;
                    case CharacterStats.SkillType.Crafting: stats.CraftingSkill = score; break;
                }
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
                var stats = Character(character); if (!stats) return; stats.OverrideName = name; Success(Loc.Format("ui.character-renamed-to-0", (object)(name)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void UnlockSoulbound(Guid character)
        {
            Action("UnlockSoulbound", () => {
                if (!OutsideCombat()) return;
                var equipment = character == Guid.Empty ? null : Scripts.GetComponentByGuid<Equipment>(character);
                var primary = equipment ? equipment.CurrentItems.GetItemInSlot(Equippable.EquipmentSlot.PrimaryWeapon) : null;
                var soulbind = primary ? primary.GetComponent<EquipmentSoulbind>() : null;
                if (!soulbind) { Refuse(Loc.Get("ui.no-soulbound-primary-weapon-was-found-on-that-character")); return; }
                Unlock(soulbind);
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
                {
                    var items = member.GetComponentsInChildren<EquipmentSoulbind>();
                    if (items.Length == 0) Refuse(Loc.Format("ui.no-soulbound-item-found-on-selected-character-0", (object)(member.name)));
                    foreach (var item in items) Unlock(item);
                }
            });
        }
        private static void Unlock(EquipmentSoulbind item)
        {
            if (!item.IsBound) { Refuse(Loc.Format("ui.0-is-not-bound-no-level-was-changed", (object)(item.name))); return; }
            if (item.AreUnlocksComplete) { Refuse(Loc.Format("ui.0-already-has-all-soulbind-levels", (object)(item.name))); return; }
            int before = item.UnlockLevel; item.DebugLevelUp();
            if (item.UnlockLevel > before) Success(Loc.Format("ui.0-advanced-one-soulbind-level", (object)(item.name))); else Refuse(Loc.Format("ui.0-did-not-advance-a-soulbind-level", (object)(item.name)));
        }
        [IEConsoleCommand, Cheat]
        public static void FixSagani(string character)
        {
            Action("FixSagani", () => {
                if (!OutsideCombat()) return;
                var stats = Character(character); if (!stats) return;
                var remove = stats.ActiveAbilities.Where(value => value && value.name.IndexOf("SummonCompanion", StringComparison.OrdinalIgnoreCase) >= 0
                    && value.name.IndexOf("ArcticFox", StringComparison.OrdinalIgnoreCase) < 0).ToArray();
                foreach (var value in remove) { value.ForceDeactivate(stats.gameObject); AbilityProgressionTable.RemoveAbilityFromCharacter(value.gameObject, stats); }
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
                foreach (var stats in members) stats.AddExperience(experience);
                Success(Loc.Format("ui.added-0-experience-to-1-selected-character-s-through-nativ", (object)(experience), (object)(members.Length)));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void SwitchPOTD()
        { Action("SwitchPOTD", () => { if (!OutsideCombat()) return; GameState.Instance.Difficulty = GameState.Instance.Difficulty == GameDifficulty.PathOfTheDamned ? GameDifficulty.Hard : GameDifficulty.PathOfTheDamned; Success(Loc.Format("ui.difficulty-is-now-0-encounter-changes-follow-native-area-l", (object)(GameState.Instance.Difficulty))); }); }
        [IEConsoleCommand, Cheat]
        public static void OpenContainer(string identifier)
        {
            Action("OpenContainer", () => {
                if (!OutsideCombat()) return; var target = GameObject.Find(identifier); var container = target ? target.GetComponent<Container>() : null;
                if (!container) { Refuse(Loc.Format("ui.container-not-found-0", (object)(identifier))); return; }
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
                foreach (var member in selected) member.transform.position = GameInput.WorldMousePosition;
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
                var creature = GameResources.LoadPrefab<GameObject>(prefabName, true);
                if (!creature) { Refuse(Loc.Format("ui.creature-prefab-not-found-0", (object)(prefabName))); return; }
                bool transferred = false;
                try {
                var faction = creature.GetComponent<Faction>(); var ai = creature.GetComponent<AIPackageController>();
                var team = Team.GetTeamByTag(hostile > 0 ? "monster" : "player");
                if (!faction || !ai || team == null)
                { Refuse(Loc.Get("ui.prefab-lacks-the-native-creature-faction-ai-or-team-no-cre")); return; }
                creature.transform.position = GameInput.WorldMousePosition; creature.transform.rotation = GameState.s_playerCharacter.transform.rotation;
                // RelationshipToPlayer mutates the shared team's relations for every unit.
                // Set the requested native team and this unit's hostile override instead.
                faction.CurrentTeamInstance = team; faction.UnitHostileToPlayer = hostile > 0;
                ai.ChangeBehavior(AIPackageController.PackageType.DefaultAI); ai.InitAI();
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
                int added = 0;
                foreach (var unlock in table.AbilityUnlocks)
                    if (unlock.Ability && known.Add(unlock.Ability.name)) { AbilityProgressionTable.AddAbilityToCharacter(unlock.Ability.name, stats, false); added++; }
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
                QuestManager.Instance.AdvanceQuest(path, true); Success(Loc.Format("ui.requested-native-forced-advancement-of-quest-0", (object)(path)));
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
                var entries = CharacterStatFile.Load(modRoot, path, CharacterStatFileFormat.OriginalXml);
                var actors = UnityEngine.Object.FindObjectsOfType<CharacterStats>().Where(value => value && value.gameObject.scene.IsValid()).OrderBy(value => value.GetInstanceID()).ToArray();
                var changes = new List<KeyValuePair<CharacterStats, CharacterStatEntry>>();
                foreach (var entry in entries)
                {
                    var actor = actors.FirstOrDefault(value => CharacterStatFile.MatchesOriginal(entry, value.name, value.Name()));
                    if (actor) changes.Add(new KeyValuePair<CharacterStats, CharacterStatEntry>(actor, entry));
                }
                foreach (var change in changes)
                {
                    var stats = change.Key; var entry = change.Value;
                    stats.BaseMight = entry.Might.Value; stats.BaseConstitution = entry.Constitution.Value; stats.BaseDexterity = entry.Dexterity.Value;
                    stats.BasePerception = entry.Perception.Value; stats.BaseIntellect = entry.Intellect.Value; stats.BaseResolve = entry.Resolve.Value;
                }
                Success(Loc.Format("ui.imported-0-character-base-attribute-row-s-from-1-changes-e", (object)(changes.Count), (object)(path)));
            });
        }
        [IEConsoleCommand]
        public static void SetDefaultZoom(float value)
        {
            Action("SetDefaultZoom", () => {
                if (!CameraFeatures.IsValidResetZoom(value)) { Refuse(Loc.Get("ui.default-zoom-must-be-finite-and-between-0-5-and-2")); return; }
                var draft = ModMain.Preferences.LegacyUtility.Clone(); draft.ZoomReset = ResetZoomMode.Custom; draft.ResetZoom = value;
                if (ModMain.ConfigureLegacyUtilities(draft)) Success(Loc.Format("ui.reset-zoom-set-to-0-save-mod-preferences-to-retain-it", (object)(value.ToString("0.###", CultureInfo.InvariantCulture)))); else Refuse(Loc.Get("ui.reset-zoom-configuration-was-refused"));
            });
        }
        [IEConsoleCommand]
        public static void DisableBackerDialogues(bool disabled)
        {
            Action("DisableBackerDialogues", () => {
                var draft = ModMain.Preferences.UI.Clone(); draft.DisableBackerDialogs = disabled;
                if (ModMain.ConfigureUI(draft)) Success(Loc.Format("ui.backer-dialogues-0-save-mod-preferences-to-retain-it", Loc.Get(disabled ? "ui.disabled" : "ui.enabled"))); else Refuse(Loc.Get("ui.backer-dialogue-configuration-was-refused"));
            });
        }
        [IEConsoleCommand]
        public static void ResetCustomUI()
        { Action("ResetCustomUI", () => { if (ModMain.ConfigureUI(new UISettings())) Success(Loc.Get("ui.ui-options-reset-to-native-defaults-other-mod-settings-wer")); else Refuse(Loc.Get("ui.ui-reset-was-refused")); }); }
        [IEConsoleCommand]
        public static void SelectCircles(float width)
        {
            Action("SelectCircles", () => {
                if (!Ready()) return;
                if (Single.IsNaN(width) || Single.IsInfinity(width) || width <= 0f || width > 20f) { Refuse(Loc.Get("ui.circle-width-must-be-finite-greater-than-zero-and-at-most")); return; }
                if (!InGameHUD.Instance) { Refuse(Loc.Get("ui.the-native-hud-is-unavailable")); return; }
                var draft = ModMain.Preferences.LegacyUtility.Clone();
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
                if (ModMain.DeleteModSettings(true)) Success(Loc.Get("ui.this-mod-s-settings-xml-was-deleted-and-live-options-reset")); else Refuse(Loc.Get("ui.the-mod-settings-deletion-was-refused"));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void PlayerPrefs_DeleteAll(bool confirmation)
        {
            Action("PlayerPrefs_DeleteAll", () => {
                if (!confirmation) { Refuse(Loc.Get("ui.pass-true-only-to-delete-all-native-game-playerprefs-this")); return; }
                PlayerPrefs.DeleteAll(); Success(Loc.Get("ui.all-native-game-playerprefs-were-deleted-restart-the-game"));
            });
        }
        [IEConsoleCommand, Cheat]
        public static void PlayerPrefs_Delete(string name)
        {
            Action("PlayerPrefs_Delete", () => {
                if (String.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(Char.IsControl)) { Refuse(Loc.Get("ui.provide-a-playerprefs-key-of-1-to-256-printable-characters")); return; }
                if (!PlayerPrefs.HasKey(name)) { Refuse(Loc.Format("ui.playerprefs-key-not-found-0", (object)(name))); return; }
                PlayerPrefs.DeleteKey(name); Success(Loc.Format("ui.deleted-only-native-playerprefs-key-0-restart-if-this-key", (object)(name)));
            });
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
        public static void DD() { Action("DD", () => { QualitySettings.IncreaseLevel(); Success(Loc.Format("ui.native-quality-level-increased-to-0", (object)(QualitySettings.GetQualityLevel()))); }); }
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
