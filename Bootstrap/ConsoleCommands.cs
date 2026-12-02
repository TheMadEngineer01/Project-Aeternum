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
            global::Console.AddMessage("[IE Mod] " + value, color);
        }
        private static void Success(string value) { Message(value, Color.green); }
        private static void Refuse(string value) { Message(value, Color.yellow); }
        public static void ReportFailure(string command, Exception error)
        { Message(command + " failed: " + error.Message + ". Check the current state before issuing another action.", Color.red); }
        private static void Action(string name, System.Action command)
        { try { command(); } catch (Exception error) { ReportFailure(name, error); } }
        private static string ConfinedFile(string relative)
        {
            string path = Compatibility.ResolveFile(modRoot, relative);
            string selected = path;
            while (selected.Length >= modRoot.Length)
            {
                if ((File.Exists(selected) || Directory.Exists(selected))
                    && (File.GetAttributes(selected) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Console files cannot pass through a symbolic link or reparse point.");
                if (String.Equals(selected, modRoot, StringComparison.OrdinalIgnoreCase)) break;
                selected = Path.GetDirectoryName(selected);
            }
            return path;
        }
        private static bool Ready()
        {
            if (!GameState.Instance || GameState.IsLoading || !GameState.s_playerCharacter)
            { Refuse("Load a game and wait for loading to finish before using this command."); return false; }
            return true;
        }
        private static bool OutsideCombat()
        { if (!Ready()) return false; if (GameState.InCombat) { Refuse("This command requires being outside combat."); return false; } return true; }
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
            if (String.IsNullOrWhiteSpace(identifier)) { Refuse("A character name or identifier is required."); return null; }
            string normalized = NormalizeCharacterName(identifier);
            var party = PartyMemberAI.PartyMembers.Where(member => member).Select(member => member.GetComponent<CharacterStats>())
                .Where(stats => stats).Distinct().ToArray();
            var exact = party.Where(stats => String.Equals(NormalizeCharacterName(stats.Name()), normalized, StringComparison.OrdinalIgnoreCase)
                || String.Equals(stats.name, identifier, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (exact.Length == 1) return exact[0];
            if (exact.Length > 1) { Refuse("Character name is ambiguous; use its full object name or GUID."); return null; }
            if (!partyOnly)
            {
                Guid guid;
                var direct = Guid.TryParse(identifier, out guid) ? InstanceID.GetObjectByID(guid) : GameObject.Find(identifier);
                if (direct) { var stats = direct.GetComponent<CharacterStats>(); if (stats) return stats; }
            }
            var partial = party.Where(stats => NormalizeCharacterName(stats.Name()).IndexOf(normalized, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            if (partial.Length == 1) return partial[0];
            Refuse(partial.Length > 1 ? "Character name is ambiguous; specify a full name or GUID." : "Character not found: " + identifier);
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
                { Refuse("Choose a named playable class from Fighter through Chanter."); return; }
                var stats = Character(character); if (!stats) return;
                bool sagani = stats.name.IndexOf("Sagani", StringComparison.OrdinalIgnoreCase) >= 0;
                var equipment = stats.GetComponent<Equipment>();
                if (!equipment && (stats.CharacterClass == CharacterStats.Class.Wizard || next == CharacterStats.Class.Wizard))
                { Refuse("Class conversion requires the character's native equipment component."); return; }
                // The legacy conversion damaged and disabled a ranger's companion. Keep the
                // existing animal unharmed; the native summon remains associated with its owner.
                var talents = stats.ActiveTalents.Concat(stats.Talents).Where(talent => talent && !KeepTalent(talent, sagani)).Distinct().ToArray();
                var abilities = stats.ActiveAbilities.Concat(stats.Abilities).Where(ability => ability && !KeepAbility(ability, sagani)).Distinct().ToArray();
                Equippable grimoire = null;
                if (stats.CharacterClass != next && next == CharacterStats.Class.Wizard)
                {
                    grimoire = GameResources.LoadPrefab<Equippable>("empty_grimoire_01", true);
                    if (!grimoire || !grimoire.GetComponent<Grimoire>())
                    { if (grimoire) UnityEngine.Object.Destroy(grimoire.gameObject); Refuse("The native empty grimoire is unavailable; class was not changed."); return; }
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
                Success(stats.Name() + " converted to " + next + "; level and skill investment reset for native leveling. Racial, Watcher, story, quest, and special features retained; existing animal companions remain unharmed.");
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
                Religion.Deity value; if (!NamedEnum(deity, out value)) { Refuse("Unknown named deity: " + deity); return; }
                var stats = Character(character, true); if (!stats) return; stats.Deity = value; Success(stats.Name() + " deity set to " + value + ".");
            });
        }
        [IEConsoleCommand, Cheat]
        public static void AssignPaladinOrder(string character, string order)
        {
            Action("AssignPaladinOrder", () => {
                if (!OutsideCombat()) return;
                Religion.PaladinOrder value; if (!NamedEnum(order, out value)) { Refuse("Unknown named paladin order: " + order); return; }
                var stats = Character(character, true); if (!stats) return; stats.PaladinOrder = value; Success(stats.Name() + " paladin order set to " + value + ".");
            });
        }
        [IEConsoleCommand, Cheat]
        public static void IERemove(string character, string ability)
        {
            Action("IERemove", () => {
                if (!OutsideCombat()) return;
                if (String.IsNullOrWhiteSpace(ability)) { Refuse("An ability or talent name is required."); return; }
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
                if (count == 0) Refuse("No matching ability or talent was removed."); else Success("Removed " + count + " matching ability/talent object(s) from " + stats.Name() + ".");
            });
        }
        [IEConsoleCommand, Cheat]
        public static void Skill(Guid character, CharacterStats.SkillType skill, int score)
        {
            Action("Skill", () => {
                if (!OutsideCombat()) return;
                if (character == Guid.Empty || (int)skill < (int)CharacterStats.SkillType.Stealth || (int)skill > (int)CharacterStats.SkillType.Crafting || score < 0 || score > 1000000)
                { Refuse("Skill requires a resolved character, one of the six supported skills, and invested points from 0 to 1000000."); return; }
                var stats = Scripts.GetCharacterStatsComponent(character); if (!stats) { Refuse("Character stats not found."); return; }
                switch (skill)
                {
                    case CharacterStats.SkillType.Stealth: stats.StealthSkill = score; break;
                    case CharacterStats.SkillType.Athletics: stats.AthleticsSkill = score; break;
                    case CharacterStats.SkillType.Lore: stats.LoreSkill = score; break;
                    case CharacterStats.SkillType.Mechanics: stats.MechanicsSkill = score; break;
                    case CharacterStats.SkillType.Survival: stats.SurvivalSkill = score; break;
                    case CharacterStats.SkillType.Crafting: stats.CraftingSkill = score; break;
                }
                Success(stats.Name() + " " + skill + " investment replaced with " + score + " points; temporary bonuses retained.");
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
                if (String.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(Char.IsControl)) { Refuse("The new name must contain 1 to 256 printable characters."); return; }
                var stats = Character(character); if (!stats) return; stats.OverrideName = name; Success("Character renamed to " + name + ".");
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
                if (!soulbind) { Refuse("No soulbound primary weapon was found on that character."); return; }
                Unlock(soulbind);
            });
        }
        [IEConsoleCommand, Cheat]
        public static void UnlockSoulBound()
        {
            Action("UnlockSoulBound", () => {
                if (!OutsideCombat()) return;
                var members = PartyMemberAI.GetSelectedPartyMembers().Where(member => member).ToArray();
                if (members.Length == 0) { Refuse("Select at least one party member."); return; }
                foreach (var member in members)
                {
                    var items = member.GetComponentsInChildren<EquipmentSoulbind>();
                    if (items.Length == 0) Refuse("No soulbound item found on selected character " + member.name + ".");
                    foreach (var item in items) Unlock(item);
                }
            });
        }
        private static void Unlock(EquipmentSoulbind item)
        {
            if (!item.IsBound) { Refuse(item.name + " is not bound; no level was changed."); return; }
            if (item.AreUnlocksComplete) { Refuse(item.name + " already has all soulbind levels."); return; }
            int before = item.UnlockLevel; item.DebugLevelUp();
            if (item.UnlockLevel > before) Success(item.name + " advanced one soulbind level."); else Refuse(item.name + " did not advance a soulbind level.");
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
                Success("Removed " + remove.Length + " non-ArcticFox companion summon ability(s); the existing animal was not harmed.");
            });
        }
        [IEConsoleCommand, Cheat]
        public static void AddExperienceSelected(int experience)
        {
            Action("AddExperienceSelected", () => {
                if (!OutsideCombat()) return;
                if (experience < 0 || experience > CharacterStats.MAX_EXPERIENCE) { Refuse("Experience must be between 0 and the native maximum."); return; }
                var members = PartyMemberAI.GetSelectedPartyMembers().Where(member => member).Select(member => member.GetComponent<CharacterStats>()).Where(stats => stats).ToArray();
                if (members.Length == 0) { Refuse("Select at least one character with native stats."); return; }
                foreach (var stats in members) stats.AddExperience(experience);
                Success("Added " + experience + " experience to " + members.Length + " selected character(s) through native progression.");
            });
        }
        [IEConsoleCommand, Cheat]
        public static void SwitchPOTD()
        { Action("SwitchPOTD", () => { if (!OutsideCombat()) return; GameState.Instance.Difficulty = GameState.Instance.Difficulty == GameDifficulty.PathOfTheDamned ? GameDifficulty.Hard : GameDifficulty.PathOfTheDamned; Success("Difficulty is now " + GameState.Instance.Difficulty + "; encounter changes follow native area loading."); }); }
        [IEConsoleCommand, Cheat]
        public static void OpenContainer(string identifier)
        {
            Action("OpenContainer", () => {
                if (!OutsideCombat()) return; var target = GameObject.Find(identifier); var container = target ? target.GetComponent<Container>() : null;
                if (!container) { Refuse("Container not found: " + identifier); return; }
                if (container.Open(GameState.s_playerCharacter.gameObject, true)) Success("Container opened."); else Refuse("The native container did not open.");
            });
        }
        [IEConsoleCommand, Cheat]
        public static void Jump()
        {
            Action("Jump", () => {
                if (!OutsideCombat()) return;
                if (!GameState.s_playerCharacter.IsMouseOnWalkMesh()) { Refuse("Move the mouse onto the native navigation mesh."); return; }
                var selected = PartyMemberAI.GetSelectedPartyMembers().Where(member => member).ToArray();
                if (selected.Length == 0) { Refuse("Select at least one party member."); return; }
                foreach (var member in selected) member.transform.position = GameInput.WorldMousePosition;
                Success("Moved " + selected.Length + " selected party member(s) to the mouse position.");
            });
        }
        [IEConsoleCommand, Cheat]
        public static void BSC(string prefabName, int hostile)
        {
            Action("BSC", () => {
                if (!OutsideCombat()) return;
                if (String.IsNullOrWhiteSpace(prefabName) || prefabName.Length > 256 || prefabName.IndexOfAny(new[] { '/', '\\', ':' }) >= 0)
                { Refuse("Provide a native creature prefab name without a path."); return; }
                if (!GameState.s_playerCharacter.IsMouseOnWalkMesh()) { Refuse("Move the mouse onto the native navigation mesh."); return; }
                var creature = GameResources.LoadPrefab<GameObject>(prefabName, true);
                if (!creature) { Refuse("Creature prefab not found: " + prefabName); return; }
                bool transferred = false;
                try {
                var faction = creature.GetComponent<Faction>(); var ai = creature.GetComponent<AIPackageController>();
                var team = Team.GetTeamByTag(hostile > 0 ? "monster" : "player");
                if (!faction || !ai || team == null)
                { Refuse("Prefab lacks the native creature faction, AI, or team; no creature was retained."); return; }
                creature.transform.position = GameInput.WorldMousePosition; creature.transform.rotation = GameState.s_playerCharacter.transform.rotation;
                // RelationshipToPlayer mutates the shared team's relations for every unit.
                // Set the requested native team and this unit's hostile override instead.
                faction.CurrentTeamInstance = team; faction.UnitHostileToPlayer = hostile > 0;
                ai.ChangeBehavior(AIPackageController.PackageType.DefaultAI); ai.InitAI();
                if (CameraControl.Instance) CameraControl.Instance.FocusOnPoint(creature.transform.position);
                Success("Spawned " + (hostile > 0 ? "hostile" : "friendly player-team") + " creature " + prefabName + ".");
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
                if (!stats || !table || table.AbilityUnlocks == null) { Refuse("The player or native Wizard progression table is unavailable."); return; }
                var known = new HashSet<string>(stats.GetCopyOfCoreData().KnownSkills.Where(value => value).Select(value => value.name.Replace("(Clone)", String.Empty)), StringComparer.Ordinal);
                int added = 0;
                foreach (var unlock in table.AbilityUnlocks)
                    if (unlock.Ability && known.Add(unlock.Ability.name)) { AbilityProgressionTable.AddAbilityToCharacter(unlock.Ability.name, stats, false); added++; }
                Success("Added " + added + " missing Wizard progression entries through native acquisition.");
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
                if (quests == null) { Refuse("The native active quest collection is unavailable."); return; }
                foreach (string path in quests.Keys.OrderBy(value => value, StringComparer.Ordinal)) Success(path);
                Success("Active quest count: " + quests.Count);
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
                if (!quest) { Refuse("Quest path not found: " + path); return; }
                if (!QuestManager.Instance.IsQuestActive(quest.Filename)) { Refuse("The native quest is not active; no graph state was changed."); return; }
                QuestManager.Instance.AdvanceQuest(path, true); Success("Requested native forced advancement of quest " + path + ".");
            });
        }
        [IEConsoleCommand, Cheat]
        public static void ImportStats(string filename)
        {
            Action("ImportStats", () => {
                if (!OutsideCombat()) return;
                if (String.IsNullOrWhiteSpace(filename) || filename.Length > 128 || filename.IndexOfAny(new[] { '/', '\\', ':' }) >= 0 || filename == "." || filename == "..")
                { Refuse("Provide a file base name inside this mod's Custom directory."); return; }
                string path = "Custom/" + (filename.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) ? filename : filename + ".xml");
                ConfinedFile(path);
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
                Success("Imported " + changes.Count + " character base-attribute row(s) from " + path + ". Changes enter later native saves; automatic custom-stat rules remain unchanged.");
            });
        }
        [IEConsoleCommand]
        public static void SetDefaultZoom(float value)
        {
            Action("SetDefaultZoom", () => {
                if (!CameraFeatures.IsValidResetZoom(value)) { Refuse("Default zoom must be finite and between 0.5 and 2."); return; }
                var draft = ModMain.Preferences.LegacyUtility.Clone(); draft.ZoomReset = ResetZoomMode.Custom; draft.ResetZoom = value;
                if (ModMain.ConfigureLegacyUtilities(draft)) Success("Reset zoom set to " + value.ToString("0.###", CultureInfo.InvariantCulture) + ". Save mod preferences to retain it."); else Refuse("Reset zoom configuration was refused.");
            });
        }
        [IEConsoleCommand]
        public static void DisableBackerDialogues(bool disabled)
        {
            Action("DisableBackerDialogues", () => {
                var draft = ModMain.Preferences.UI.Clone(); draft.DisableBackerDialogs = disabled;
                if (ModMain.ConfigureUI(draft)) Success("Backer dialogues " + (disabled ? "disabled" : "enabled") + ". Save mod preferences to retain it."); else Refuse("Backer dialogue configuration was refused.");
            });
        }
        [IEConsoleCommand]
        public static void ResetCustomUI()
        { Action("ResetCustomUI", () => { if (ModMain.ConfigureUI(new UISettings())) Success("UI options reset to native defaults. Other mod settings were retained. Save mod preferences to keep this change."); else Refuse("UI reset was refused."); }); }
        [IEConsoleCommand]
        public static void SelectCircles(float width)
        {
            Action("SelectCircles", () => {
                if (!Ready()) return;
                if (Single.IsNaN(width) || Single.IsInfinity(width) || width <= 0f || width > 20f) { Refuse("Circle width must be finite, greater than zero, and at most 20."); return; }
                if (!InGameHUD.Instance) { Refuse("The native HUD is unavailable."); return; }
                var draft = ModMain.Preferences.LegacyUtility.Clone();
                draft.CustomCircleWidth = true; draft.CircleWidth = width;
                if (!ModMain.ConfigureLegacyUtilities(draft)) { Refuse("Circle width setting was refused."); return; }
                Success("Selection and engagement circle width set to " + width.ToString("0.###", CultureInfo.InvariantCulture) + ". While enabled, it applies to newly loaded HUDs. Save mod preferences to retain it after restart.");
            });
        }
        [IEConsoleCommand, Cheat]
        public static void DeleteIEModSettings(bool confirmation)
        {
            Action("DeleteIEModSettings", () => {
                if (!confirmation) { Refuse("Pass true to delete only this mod's modern Settings.xml and reset its live options."); return; }
                if (ModMain.DeleteModSettings(true)) Success("This mod's Settings.xml was deleted and live options reset. Native and unrelated PlayerPrefs were retained."); else Refuse("The mod settings deletion was refused.");
            });
        }
        [IEConsoleCommand, Cheat]
        public static void PlayerPrefs_DeleteAll(bool confirmation)
        {
            Action("PlayerPrefs_DeleteAll", () => {
                if (!confirmation) { Refuse("Pass true only to delete ALL native game PlayerPrefs. This includes game settings and requires restarting the game."); return; }
                PlayerPrefs.DeleteAll(); Success("ALL native game PlayerPrefs were deleted. Restart the game before continuing; this command does not delete game saves.");
            });
        }
        [IEConsoleCommand, Cheat]
        public static void PlayerPrefs_Delete(string name)
        {
            Action("PlayerPrefs_Delete", () => {
                if (String.IsNullOrWhiteSpace(name) || name.Length > 256 || name.Any(Char.IsControl)) { Refuse("Provide a PlayerPrefs key of 1 to 256 printable characters."); return; }
                if (!PlayerPrefs.HasKey(name)) { Refuse("PlayerPrefs key not found: " + name); return; }
                PlayerPrefs.DeleteKey(name); Success("Deleted only native PlayerPrefs key '" + name + "'. Restart if this key controls startup settings.");
            });
        }
        [IEConsoleCommand]
        public static void CC()
        { Action("CC", () => { if (!OutsideCombat()) return; var mover = GameState.s_playerCharacter.GetComponent<Mover>(); if (!mover) { Refuse("The player has no native movement component."); return; } mover.UseWalkSpeed(); Success("Player movement changed to native walk speed."); }); }
        [IEConsoleCommand]
        public static void ShowAIState()
        {
            Action("ShowAIState", () => {
                if (!Ready()) return; var target = GameCursor.CharacterUnderCursor; var ai = target ? target.GetComponent<AIController>() : null;
                if (!ai || ai.StateManager == null) { Refuse("No native AI state is available under the cursor."); return; }
                var text = new StringBuilder(); ai.StateManager.BuildDebugText(text); Success(text.ToString());
            });
        }
        [IEConsoleCommand, Cheat]
        public static void ShowMouseDebug() { Action("ShowMouseDebug", () => { GameCursor.ShowDebug = !GameCursor.ShowDebug; Success("Mouse debug " + (GameCursor.ShowDebug ? "enabled." : "disabled.")); }); }
        [IEConsoleCommand, Cheat]
        public static void DD() { Action("DD", () => { QualitySettings.IncreaseLevel(); Success("Native quality level increased to " + QualitySettings.GetQualityLevel() + "."); }); }
        [IEConsoleCommand, Cheat]
        public static void TS() { Action("TS", () => { Debug.DrawLine(new Vector3(20f, 0f, 0f), new Vector3(30f, 0f, 0f)); Success("Requested the historical native debug line from (20,0,0) to (30,0,0)."); }); }
        [IEConsoleCommand]
        public static void ExtractMemorials()
        {
            Action("ExtractMemorials", () => {
                var resource = Resources.Load<TextAsset>("Data/UI/BackerMemorials");
                if (!resource) { Refuse("Native BackerMemorials text resource was not found."); return; }
                string directory = ConfinedFile("Exports");
                Directory.CreateDirectory(directory);
                string output = ConfinedFile("Exports/MemorialEntries.xml");
                using (var stream = File.Open(output, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    var bytes = new UTF8Encoding(false, true).GetBytes(resource.text); stream.Write(bytes, 0, bytes.Length);
                }
                Success("Extracted memorial text to this mod's Exports/MemorialEntries.xml; an existing export is never overwritten.");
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
