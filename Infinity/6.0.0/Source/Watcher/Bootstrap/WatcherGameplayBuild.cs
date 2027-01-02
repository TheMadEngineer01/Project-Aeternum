#if BEPINEX
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using NewIEMod.Core;
using UnityEngine;
using AbilityFilter = AbilityProgressionTable.AbilityFilterFlag;
using AbilityCategory = AbilityProgressionTable.CategoryFlag;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private const string ExchangeBuild = "CharacterBuild.xml";
        private static bool inspectBuild, inspectBook;
        private static int conversion;
        private static readonly string[] Classes = Enum.GetValues(typeof(CharacterStats.Class)).Cast<CharacterStats.Class>()
            .Where(CharacterStats.IsPlayableClass)
            .Select(x => x.ToString()).Distinct().ToArray();

        private static void DrawBuild(CharacterStats target)
        {
            inspectBuild = OptionsGui.Toggle(inspectBuild, "Inspect class, identity and portable build");
            if (!inspectBuild) return;
            var portrait = target.GetComponent<Portrait>();
            GUILayout.Label(target.Gender + " · " + target.CharacterRace + " · " + target.CharacterSubrace +
                " · " + target.CharacterCulture + " · " + target.CharacterBackground);
            if (target.CharacterClass == CharacterStats.Class.Priest) GUILayout.Label(Loc.Text("Deity") + "  " + target.Deity);
            if (target.CharacterClass == CharacterStats.Class.Paladin) GUILayout.Label(Loc.Text("Order") + "  " + target.PaladinOrder);
            GUILayout.Label(Loc.Text("Portrait") + "  " + (portrait && portrait.TextureSmall ?
                NativeText(portrait.TextureSmall.name) : Loc.Text("Unavailable")));
            GUILayout.Label(Loc.Text("Class changes reset allocated points. Keep a separate save and use native level-up to rebuild."));
            GUILayout.Label(Loc.Text("Recall a reserve member through Party Management before reviewing their build."));
            var key = PersistentId(target);
            if (key == Guid.Empty || InstanceID.GetObjectByID(key) != target.gameObject || !PartyReady()) return;
            if (!GameState.Instance.TrialOfIron)
            {
                GUILayout.Label(Loc.Text("Close game Options within 15 seconds to open the selected screen. The game checks prerequisites and confirms changes."));
                DrawIdentity(target, key);
                if (target.LevelUpAvailable() && OptionsGui.Button("Open native level-up"))
                    RequestWindow(target, key, NativePage.Level, null);
            }
            if (Classes.Length > 0 && target.gameObject != GameState.s_playerCharacter.gameObject)
            {
                ModMain.DrawChoice("Preview single class", conversion, Classes, x => conversion = x, 7910);
                if (conversion >= 0 && conversion < Classes.Length)
                {
                    string next = Classes[conversion];
                    if (next != target.CharacterClass.ToString())
                    {
                GUILayout.Label(Loc.Text("Console review command") + "  ChangeClass " + key.ToString("D") + " " + next);
                        GUILayout.Label(Loc.Text("Review the exact abilities and talents to be removed. Cancel if a story grant or companion link is at risk."));
                    }
                    DrawPoints(next, target.Level);
                }
            }
            else DrawPoints(target.CharacterClass.ToString(), target.Level);
            if (target.CharacterClass == CharacterStats.Class.Wizard) DrawBook(target);
            GUILayout.Label(Loc.Text("Transfer base attributes and allocated skill points between matching builds. Level, identity, grants, equipment and story stay with the recipient."));
            if (OptionsGui.Button("Export CharacterBuild.xml")) TransferBuild(target, key, true);
            if (OptionsGui.Button("Review CharacterBuild.xml")) TransferBuild(target, key, false);
        }

        private static string cachedClass;
        private static AbilityProgressionTable classTable;
        private static void DrawPoints(string name, int level)
        {
            if (name != cachedClass || !classTable)
            {
                classTable = AbilityProgressionTable.LoadAbilityProgressionTable(name);
                cachedClass = name;
            }
            if (!classTable || classTable.AbilityPointUnlocks == null) return;
            GUILayout.Label(Loc.Text("Native ability point grants through this level"));
            foreach (var row in classTable.AbilityPointUnlocks.Where(x => x != null && x.Level <= level && x.CategoryPointPairs != null))
                GUILayout.Label(Loc.Text("Level") + " " + row.Level + "  " +
                    String.Join("  ·  ", row.CategoryPointPairs.Where(x => x != null).Select(x => x.Category + " " + x.PointsGranted)));
        }

        private static void DrawBook(CharacterStats target)
        {
            inspectBook = OptionsGui.Toggle(inspectBook, "Inspect equipped grimoire");
            if (!inspectBook) return;
            var equipment = target.GetComponent<Equipment>();
            var item = equipment && equipment.m_currentItems != null ? equipment.m_currentItems.Grimoire : null;
            var book = item ? item.GetComponent<Grimoire>() : null;
            if (!book || book.Spells == null) { GUILayout.Label(Loc.Text("No equipped grimoire.")); return; }
            GUILayout.Label(Loc.Text("Remove extra preparations before returning to four slots per level. Changes use the native grimoire screen."));
            if (!GameState.Instance.TrialOfIron && OptionsGui.Button("Open equipped grimoire"))
                RequestWindow(target, PersistentId(target), NativePage.Book, book);
            int capacity = WizardPreparationPolicy.Capacity(WizardFeatures.Active ? WizardFeatures.Current.BonusPreparationSlots : 0);
            for (int i = 0; i < book.Spells.Length; i++)
            {
                var chapter = book.Spells[i];
                if (chapter == null || chapter.SpellData == null) continue;
                var spells = chapter.SpellData.Where(x => x).ToArray();
                var names = spells.Select(x => x.name).ToArray();
                string warning = ReviewChapter(spells, i + 1)
                    ? Loc.Text("Review spell level or duplicate.") : "";
                GUILayout.Label((i + 1) + "  ·  " + spells.Length + "/" + capacity + "  " +
                    String.Join(", ", names) + " " + warning);
                if (warning.Length == 0 && EconomyManager.Instance && target.ActiveAbilities.All(a => a && a.DisplayName != null))
                    foreach (var spell in spells.Where(s => s.SpellClass == CharacterStats.Class.Wizard &&
                        !target.ActiveAbilities.Contains(s, GenericAbility.NameComparer.Instance)))
                        GUILayout.Label(Loc.Text("Learning cost") + "  " + NativeText(spell.name) + "  ·  " + spell.CostToLearn);
            }
        }

        // The native HasSpell check and its preparation patch compare the display ID within the level.
        private static bool ReviewChapter(GenericSpell[] spells, int level)
        {
            return level < 1 || level > Grimoire.MaxSpellLevel ||
                spells.Any(x => x.SpellLevel != level || x.ProhibitFromGrimoire || x.DisplayName == null) ||
                spells.Select(x => x.DisplayName.StringID).Distinct().Count() != spells.Length;
        }

        // Versioned, value-only exchange. Match grant sets by digest to avoid
        // creating, learning, removing or copying a class/story/DLC ability.
        internal sealed class BuildDraft
        {
            internal int[] Base, Skills;
            internal string Signature;

            internal static BuildDraft Capture(CharacterStats target)
            {
                var abilities = target.ActiveAbilities.Where(x => x).Select(x => "a:" + x.name)
                    .Concat(target.ActiveTalents.Where(x => x).Select(x => "t:" + x.name)).OrderBy(x => x, StringComparer.Ordinal);
                string context = String.Join("|", new object[] { target.CharacterClass, target.Level, target.CharacterRace,
                    target.CharacterSubrace, target.CharacterCulture, target.CharacterBackground, target.Deity, target.PaladinOrder,
                    target.RemainingSkillPoints, String.Join("\n", abilities) });
                using (var sha = SHA256.Create())
                    return new BuildDraft {
                        Signature = BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(context))).Replace("-", ""),
                        Base = Scores.Select(target.GetBaseAttribute).ToArray(),
                        Skills = new[] {target.StealthSkill, target.AthleticsSkill, target.LoreSkill, target.MechanicsSkill, target.SurvivalSkill}
                    };
            }

            internal bool Matches(BuildDraft other)
            {
                return other != null && other.Signature == Signature && Base.SequenceEqual(other.Base) && Skills.SequenceEqual(other.Skills);
            }

            internal string Reason(BuildDraft other)
            {
                return other==null?"Missing build.":WatcherCharacterPolicy.Compatibility(Base,Skills,Signature,other.Base,other.Skills,other.Signature);
            }
            internal bool Allows(BuildDraft other) { return Reason(other).Length==0; }

            internal string Preview()
            {
                return Loc.Text("Base attributes") + "  " + String.Join(" / ", Base) + "\n" +
                    Loc.Text("Stealth / Athletics / Lore / Mechanics / Survival") + "  " + String.Join(" / ", Skills);
            }

            internal void Write(Stream stream)
            {
                using (var writer = XmlWriter.Create(stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false, true), CloseOutput = false }))
                {
                    writer.WriteStartElement("PillarsBuild");
                    writer.WriteAttributeString("version", "1");
                    writer.WriteAttributeString("context", Signature);
                    writer.WriteAttributeString("scores", String.Join(",", Base));
                    writer.WriteAttributeString("skills", String.Join(",", Skills));
                    writer.WriteEndElement();
                }
            }

            private static int[] Values(string text, int size)
            {
                if (String.IsNullOrEmpty(text)) throw new InvalidDataException();
                var values = text.Split(',');
                if (values.Length != size) throw new InvalidDataException();
                return values.Select(x => Int32.Parse(x, NumberStyles.None, CultureInfo.InvariantCulture)).ToArray();
            }

            internal static BuildDraft Read(byte[] bytes)
            {
                if (bytes == null || bytes.Length > 4096) throw new InvalidDataException();
                using (var reader = XmlReader.Create(new MemoryStream(bytes, false), new XmlReaderSettings {
                    XmlResolver = null, DtdProcessing = DtdProcessing.Prohibit, MaxCharactersInDocument = 4096, IgnoreWhitespace = true }))
                {
                    if (reader.MoveToContent() != XmlNodeType.Element || !reader.IsEmptyElement || reader.Name != "PillarsBuild" ||
                        reader.AttributeCount != 4 || reader.GetAttribute("version") != "1") throw new InvalidDataException();
                    var result = new BuildDraft { Signature = reader.GetAttribute("context"),
                        Base = Values(reader.GetAttribute("scores"), 6), Skills = Values(reader.GetAttribute("skills"), 5) };
                    if (result.Signature == null || result.Signature.Length != 64 ||
                        !result.Signature.All(Uri.IsHexDigit) || reader.Read()) throw new InvalidDataException();
                    return result;
                }
            }

            internal void Apply(CharacterStats target)
            {
                for (int i = 0; i < Scores.Length; i++) WriteBase(target, Scores[i], Base[i]);
                target.StealthSkill = Skills[0]; target.AthleticsSkill = Skills[1]; target.LoreSkill = Skills[2];
                target.MechanicsSkill = Skills[3]; target.SurvivalSkill = Skills[4];
            }
        }

        // A valid permutation can still invalidate an attribute-gated talent. Ask the game's
        // own evaluator twice, using isolated values and preserving the recipient's known grants.
        private static bool KeepsGrantRequirements(CharacterStats target, BuildDraft draftBuild)
        {
            var current = target.GetCopyOfCoreData();
            var proposed = target.GetCopyOfCoreData();
            if (current == null || proposed == null || current.BaseStats == null || proposed.BaseStats == null ||
                ReferenceEquals(current.BaseStats, proposed.BaseStats) || proposed.BaseStats.Length != Scores.Length) return false;
            for (int i = 0; i < Scores.Length; i++) proposed.BaseStats[(int)Scores[i]] = draftBuild.Base[i];
            const AbilityFilter filters = AbilityFilter.OwnedAbilities | AbilityFilter.AutoGrantAbilities |
                AbilityFilter.UnlockedAbilities | AbilityFilter.AutoMasterAbilities | AbilityFilter.RequirementsMet;
            const AbilityCategory categories = AbilityCategory.General | AbilityCategory.Racial | AbilityCategory.Talent |
                AbilityCategory.Custom1 | AbilityCategory.Custom2 | AbilityCategory.Custom3 | AbilityCategory.Custom4 | AbilityCategory.Custom5;
            foreach (var tableName in new[] { target.CharacterClass.ToString(), "Talents" })
            {
                var table = AbilityProgressionTable.LoadAbilityProgressionTable(tableName);
                if (!table || table.AbilityUnlocks == null) return false;
                var eligible = table.GetAbilities(current, categories, filters);
                var rechecked = table.GetAbilities(proposed, categories, filters);
                // The native evaluator returns null when a valid filter matches no owned
                // rows. Before a first talent purchase there is no talent to invalidate.
                // Only accept two empty results with a populated table and independent
                // confirmation from the live character and both core snapshots.
                if (tableName == "Talents" && eligible == null && rechecked == null &&
                    table.AbilityUnlocks.Length > 0 && target.ActiveTalents != null && target.ActiveTalents.Count == 0 &&
                    current.KnownSkills != null && proposed.KnownSkills != null &&
                    !current.KnownSkills.Any(skill => !skill || skill is GenericTalent) &&
                    !proposed.KnownSkills.Any(skill => !skill || skill is GenericTalent)) continue;
                if (eligible == null || rechecked == null || eligible.Except(rechecked).Any()) return false;
            }
            return true;
        }

        private static void TransferBuild(CharacterStats target, Guid id, bool exporting)
        {
            try
            {
                var file = new EditableXmlFile(ToolkitProfiles.ProfileDirectory, ExchangeBuild, 4096);
                var bytes = file.Read();
                var original = BuildDraft.Capture(target);
                Func<bool> valid = () => target && target == actor && PartyReady() && Eligible(target) &&
                PersistentId(target) == id && InstanceID.GetObjectByID(id) == target.gameObject &&
                original.Matches(BuildDraft.Capture(target));
                if (exporting)
                {
                    Toolkit.Preference("Export CharacterBuild.xml", target.Name() + "  " + id,
                        bytes == null ? Loc.Text("No file") : BuildDraft.Read(bytes).Preview(), original.Preview(),
                        "This replaces the previous character draft. Back up that file first.", valid, () => {
                            file.Write(original.Write);
                            if (!original.Matches(BuildDraft.Read(file.Read()))) throw new InvalidDataException();
                            return Loc.Text("Export verified.");
                        });
                }
                else
                {
                    var draftBuild = BuildDraft.Read(bytes);
                    if (!original.Allows(draftBuild) || !KeepsGrantRequirements(target, draftBuild))
                    {
                        Toolkit.Status(original.Allows(draftBuild)?"A talent or ability would lose a prerequisite.":original.Reason(draftBuild));
                        return;
                    }
                    var package = ProductConfiguration.ActivePackage;
                    Guid companion = WatcherCompanionEdits.ReviewId(target);
                    Toolkit.Review("Review CharacterBuild.xml", target.Name() + "  " + id, original.Preview(), draftBuild.Preview(),
                        Loc.Text("Only existing base scores and allocated skill costs are reassigned. No progression unlocks are granted.") +
                        (companion == Guid.Empty ? "" : " " + Loc.Get("ui.companion-save-record")),
                        () => valid() && package == ProductConfiguration.ActivePackage &&
                            companion == WatcherCompanionEdits.ReviewId(target) && draftBuild.Matches(BuildDraft.Read(file.Read())) &&
                            KeepsGrantRequirements(target, draftBuild), () =>
                        {
                            try
                            {
                                draftBuild.Apply(target);
                                if (!draftBuild.Matches(BuildDraft.Capture(target))) throw new InvalidOperationException();
                            }
                            catch
                            {
                                original.Apply(target);
                                if (!original.Matches(BuildDraft.Capture(target))) throw new InvalidDataException("Partial build write. Reload your checkpoint.");
                                throw;
                            }
                            if (companion != Guid.Empty)
                                for (int i = 0; i < Scores.Length; i++)
                                    WatcherCompanionEdits.Remember(target, i, original.Base[i], draftBuild.Base[i]);
                            WatcherCompanionEdits.Superseded(target);
                            ResetDraft();
                            ClearProgression();
                            return Loc.Text("Build verified.");
                        });
                }
            }
            catch (Exception error)
            {
                ModMain.FeatureError("character build", error);
                Toolkit.Status(Loc.Text("The build is unavailable or incompatible. Match class, origin, level, skills and grants."));
            }
        }
    }
}
#endif
