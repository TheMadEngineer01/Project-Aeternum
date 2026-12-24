using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static class CharacterFeatures
    {
        public const string Owner = "NewIEMod.Characters.CustomStats";
        private static OwnedPatchSet patches;
        private static CharacterSettings current = new CharacterSettings();
        private static CharacterStatEntry[] entries = new CharacterStatEntry[0];
        private static string modRoot, pathEdit, lastDisplayedPath, notice = "Custom character stats are disabled.";
        private static bool initialized;
        private static readonly HashSet<string> reported = new HashSet<string>(StringComparer.Ordinal);
        public static bool Active { get { return patches != null && patches.Active; } }
        public static CharacterSettings Current { get { return current.Clone(); } }
        public static string Status { get { return notice; } }

        // Raw 3.10 GOG method hashes are the keys for storefront-specific rebinding.
        private sealed class NativeContract
        {
            internal readonly string Type, Name, Hash;
            internal NativeContract(string type, string name, string hash) { Type = type; Name = name; Hash = hash; }
        }
        private static readonly Dictionary<int, NativeContract> contracts = new Dictionary<int, NativeContract> {
            {100664456, new NativeContract("CharacterStats", "Restored", "81FD6350501F5876E3E11B4EB9FEE93FFB5FA296D7947277A3D46E24BF483942")},
            {100664451, new NativeContract("CharacterStats", "Start", "CD44BF6BA9A81058685E11D0FB444B0C53E9A4F0E92C2131C1D9C86CE817F780")},
            {100664740, new NativeContract("CharacterStats", "CalculateSkillInternal", "4A5936D68E19F80DD8AEEBC21C9F4A68A3D3DC7B3DA1C5B9CC8E8A391A49ABFE")},
            {100663661, new NativeContract("PartyMemberAI", "AddToActiveParty", "818A810DB367F33E45A26D4E6572CE5697451E00DF5A42F5FFC7F71E8CFC60BB")},
            {100663662, new NativeContract("PartyMemberAI", "AddSummonToActiveParty", "81BB2817B9AA8A37452D9A4CCD94BC867EAD99763144C7D8065421A54DD636B2")},
            {100664798, new NativeContract("CharacterStats", "Name", "841912F71CD8DDA481E25207F223C03CABAE8D67936D06DE6468B77BDF950E58")},
            {100663641, new NativeContract("PartyMemberAI", "IsInPartyList", "596D15F27B7B322C9130154421395AB7E6EE9877D6DBE6E85D0E54B4076CD048")},
            {100672225, new NativeContract("GameUtilities", "FindMaster", "D6C28641D45CA87146A530F530F95666AC0E6435B13E3845DDAD6C3DB5D65C41")}
        };

        internal static MethodInfo JoinedTarget { get { return Native(100663661); } }
        internal static bool AutoImporting { get { return Active && current.AutoApplyAfterLoad; } }

        private static MethodInfo Native(int token)
        {
            NativeContract expected;
            if (!contracts.TryGetValue(token, out expected)) throw new InvalidOperationException("Undeclared character native contract.");
            var module = typeof(CharacterStats).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (!Compatibility.IsSupportedModule(module) || method == null || method.DeclaringType.FullName != expected.Type
                || method.Name != expected.Name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported character target: " + expected.Type + "." + expected.Name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "")
                    != Compatibility.RuntimeHash(method, expected.Hash))
                    throw new InvalidOperationException("Unsupported character method body: " + expected.Type + "." + expected.Name);
            return method;
        }
        private static MethodInfo Patch(string name)
        {
            var method = typeof(CharacterFeatures).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static);
            if (method == null) throw new MissingMethodException(typeof(CharacterFeatures).FullName, name);
            return method;
        }

        public static void Initialize(string modPath)
        {
            if (Active) throw new InvalidOperationException("Character features must be disabled before initialization.");
            if (String.IsNullOrWhiteSpace(modPath)) throw new ArgumentException("A mod folder is required.");
            modRoot = Path.GetFullPath(modPath);
            foreach (int token in contracts.Keys) Native(token);
            string[] attributes = { "BaseMight", "BaseConstitution", "BaseDexterity", "BasePerception", "BaseIntellect", "BaseResolve" };
            int[] attributeTokens = { 67109505, 67109506, 67109507, 67109508, 67109509, 67109510 };
            for (int index = 0; index < attributes.Length; index++)
            {
                var field = typeof(CharacterStats).GetField(attributes[index], BindingFlags.Public | BindingFlags.Instance);
                if (field == null || field.MetadataToken != Compatibility.RuntimeToken(field.Module, attributeTokens[index])
                || field.FieldType != typeof(int)
                    || !field.GetCustomAttributesData().Any(value => value.AttributeType.Name == "Persistent"))
                    throw new InvalidOperationException("Unsupported persistent base attribute field: " + attributes[index]);
            }
            patches = new OwnedPatchSet(Owner,
                new PatchBinding(Native(100664456), postfix: Patch("CharacterRestored")),
                new PatchBinding(Native(100664451), postfix: Patch("CharacterStarted")),
                new PatchBinding(Native(100664740), postfix: Patch("SkillCalculated")),
                new PatchBinding(Native(100663661), postfix: Patch("PartyAdded")),
                new PatchBinding(Native(100663662), postfix: Patch("SummonAdded")));
            entries = new CharacterStatEntry[0]; current = new CharacterSettings(); initialized = true;
        }

        public static void Apply(CharacterSettings settings, bool active) { ApplyChecked(settings, active, null); }
        internal static void ApplyChecked(CharacterSettings settings, bool active, CharacterStatEntry[] expected)
        {
            if (!initialized) throw new InvalidOperationException("Character features have not been initialized.");
            if (settings == null) throw new ArgumentNullException("settings");
            settings.Validate();
            var selected = active ? settings.Clone() : new CharacterSettings();
            // Missing/malformed files refuse enabling and keep the previous configuration intact.
            var loaded = selected.EnableCustomStats ? CharacterStatFile.Load(modRoot, selected.StatFilePath, selected.Format) : new CharacterStatEntry[0];
            if (expected != null && (loaded.Length != expected.Length || !loaded.Zip(expected, SameSelection).All(match => match)))
                throw new InvalidOperationException(Loc.Text("The target changed. Review it again."));
            var previous = current; var previousEntries = entries;
            current = selected; entries = loaded;
            try
            {
                if (current.EnableCustomStats) patches.Enable(); else patches.Disable();
                reported.Clear();
                notice = current.EnableCustomStats ? Loc.Format("ui.character-file-ready-0", (object)loaded.Length)
                    : "Custom character stats are disabled. Disabling does not undo imports; later restoration follows native character rules.";
            }
            catch (Exception transition)
            {
                current = previous; entries = previousEntries;
                try { if (previous.EnableCustomStats) patches.Enable(); else patches.Disable(); }
                catch (Exception rollback) { throw new AggregateException("Character feature transition and rollback failed.", transition, rollback); }
                throw;
            }
        }
        public static void Disable() { if (initialized) Apply(new CharacterSettings(), false); }

        public static void RefreshLoadedWorld()
        {
            if (!Active || !current.AutoApplyAfterLoad) return;
            try { ApplyNow(); }
            catch (Exception error) { ReportFailure("character stat import", error); }
        }

        public static void CreateEmptyTemplate(CharacterSettings settings)
        {
            if (!initialized) throw new InvalidOperationException("Character features have not been initialized.");
            if (settings == null) throw new ArgumentNullException("settings");
            settings.Validate();
            CharacterStatFile.CreateEmptyTemplate(modRoot, settings.StatFilePath, settings.Format);
            notice = Loc.Format("ui.created-empty-editable-template-0-add-named-entries-then-e", (object)(settings.StatFilePath));
        }

        public static int ApplyNow()
        {
            if (!Active) throw new InvalidOperationException("Enable custom character stats before importing.");
            if (GameState.IsLoading || GameState.InCombat) throw new InvalidOperationException("Import base attributes after loading and outside combat.");
            var loaded = CharacterStatFile.Load(modRoot, current.StatFilePath, current.Format);
            var changes = ResolveImports(loaded);
            var before = changes.Select(pair => new KeyValuePair<CharacterStats, int[]>(pair.Key, ReadAttributes(pair.Key))).ToArray();
            try
            {
                foreach (var pair in changes) SetAttributes(pair.Key, pair.Value);
                entries = loaded;
                notice = Loc.Format("ui.imported-0-loaded-character-s-1-validated-entries-base-att", (object)(changes.Count), (object)(loaded.Length));
#if BEPINEX
                foreach (var pair in changes) WatcherCompanionEdits.Superseded(pair.Key);
#endif
                return changes.Count;
            }
            catch
            {
                foreach (var pair in before) if (pair.Key) WriteAttributes(pair.Key, pair.Value);
                throw;
            }
        }

        private static List<KeyValuePair<CharacterStats, CharacterStatEntry>> ResolveImports(CharacterStatEntry[] loaded)
        {
            var actors = UnityEngine.Object.FindObjectsOfType<CharacterStats>().Where(Eligible).ToArray();
            var changes = new List<KeyValuePair<CharacterStats, CharacterStatEntry>>();
            if (current.Format == CharacterStatFileFormat.OriginalXml)
            {
                // Original XML imports choose the first matching loaded actor for each entry.
                foreach (var entry in loaded)
                {
                    var actor = actors.FirstOrDefault(value => CharacterStatFile.MatchesOriginal(entry, value.name, SafeName(value)));
                    if (actor) changes.Add(new KeyValuePair<CharacterStats, CharacterStatEntry>(actor, entry));
                }
            }
            else foreach (var actor in actors)
            {
                var entry = Match(actor, loaded);
                if (entry != null) changes.Add(new KeyValuePair<CharacterStats, CharacterStatEntry>(actor, entry));
            }
            return changes;
        }

        private static bool SameSelection(CharacterStatEntry first, CharacterStatEntry second)
        {
            return first.Name == second.Name && first.Attributes.SequenceEqual(second.Attributes) &&
                first.SkillBonuses.SequenceEqual(second.SkillBonuses);
        }
#if BEPINEX
        private static string DisplayValue(string text)
        {
            // Keep a file-supplied name on one line and out of rich-text markup.
            return new string((text ?? "").Select(c => Char.IsControl(c) ? ' ' : c == '<' ? '\u2039' : c == '>' ? '\u203a' : c).ToArray());
        }

        private static bool SameEntry(CharacterStatEntry first, CharacterStatEntry second)
        {
            return SameSelection(first, second);
        }

        private static string DescribeImport(string[] actors, int[][] scores, CharacterStatEntry[] file)
        {
            var labels = new[] { Loc.Text("Might"), Loc.Text("Constitution"), Loc.Text("Dexterity"),
                Loc.Text("Perception"), Loc.Text("Intellect"), Loc.Text("Resolve") };
            var rows = new List<string>();
            for (int i = 0; i < actors.Length; i++)
                rows.Add(actors[i] + "  \u00B7  " + String.Join(", ", labels.Select((label, index) => label + " " + scores[i][index])));
            // Preserve the file's field names for unambiguous comparison with the editor.
            var skills = new[] { "Athletics", "Lore", "Mechanics", "Stealth", "Survival" };
            foreach (var row in file)
            {
                var values = row.Attributes.Concat(row.SkillBonuses).ToArray();
                var selected = labels.Concat(skills).Select((label, index) => values[index].HasValue
                    ? label + " " + values[index].Value : null).Where(s => s != null);
                rows.Add("[" + DisplayValue(row.Name) + "]  " + String.Join(", ", selected));
            }
            return rows.Count == 0 ? Loc.Text("Empty") : String.Join("\n", rows);
        }

        private static bool SamePolicy(CharacterSettings a, CharacterSettings b)
        {
            return a != null && b != null && a.EnableCustomStats == b.EnableCustomStats &&
                a.AutoApplyAfterLoad == b.AutoApplyAfterLoad && a.Scope == b.Scope && a.Format == b.Format &&
                String.Equals(a.StatFilePath, b.StatFilePath, StringComparison.Ordinal);
        }

        private static string DescribePolicy(CharacterSettings rule, CharacterStatEntry[] rows)
        {
            if (!rule.EnableCustomStats) return Loc.Get("ui.disabled-4535006d5d34");
            var format = rule.Format == CharacterStatFileFormat.OriginalXml
                ? "Original XML (six base attributes)" : "Rewrite JSON (optional attributes + skill bonuses)";
            var scope = rule.Scope == CharacterStatScope.AllLoadedCharacters
                ? "All loaded characters (Original NPC import reach)" : "Party, hireling roster and their ranger companions";
            return DisplayValue(rule.StatFilePath) + "\n" + Loc.Text(format) + "\n" + Loc.Text(scope) + "\n" +
                Loc.Text("Automatically import base attributes after completed area/save loads") + " " +
                Loc.Get(rule.AutoApplyAfterLoad ? "ui.enabled-e8c89c33e900" : "ui.disabled-4535006d5d34") + "\n" +
                DescribeImport(new string[0], new int[0][], rows);
        }

        private static void ReviewPolicy(CharacterSettings draft)
        {
            if (Toolkit.Reviewing) return;
            try
            {
                var before = ModMain.Preferences.Characters.Clone();
                var previous = entries;
                var enabled = ModMain.Active;
                var priorFile = before.EnableCustomStats && !Active
                    ? CharacterStatFile.Load(modRoot, before.StatFilePath, before.Format) : previous;
                var requested = draft.Clone();
                requested.Validate();
                var proposed = CharacterStatFile.Load(modRoot, requested.StatFilePath, requested.Format);
                bool Valid()
                {
                    if (!SamePolicy(before, ModMain.Preferences.Characters) || ModMain.Active != enabled ||
                        previous != entries || GameState.IsLoading) return false;
                    try
                    {
                        var check = CharacterStatFile.Load(modRoot, requested.StatFilePath, requested.Format);
                        return check.Length == proposed.Length && check.Zip(proposed, SameEntry).All(match => match);
                    }
                    catch (Exception error) { ReportFailure("character policy verification", error); return false; }
                }

                string ApplyPolicy()
                {
                    if (!ModMain.ConfigureReviewedCharacters(requested, proposed) ||
                        !SamePolicy(requested, ModMain.Preferences.Characters) ||
                        (enabled && (!Active || !SamePolicy(current, requested))))
                        return Loc.Text("The action could not be verified. Check the current state before continuing or reload your earlier save.");
                    return Loc.Get("ui.character-policy-ready");
                }

                Toolkit.Preference(Loc.Get("ui.review-character-policy"), DisplayValue(requested.StatFilePath),
                    DescribePolicy(before, priorFile), DescribePolicy(requested, proposed),
                    Loc.Get("ui.character-policy-purpose"), Valid, ApplyPolicy);
            }
            catch (Exception error) { ReportFailure("character policy review", error); }
        }

        private static void ReviewImport()
        {
            if (Toolkit.Reviewing) return;
            if (!Active || !ModMain.Active || GameState.IsLoading || GameState.InCombat || !GameState.IsInGameSession ||
                !GameState.Instance || GameState.Instance.TrialOfIron || GameState.IsCutsceneOrConversationRunning())
            {
                Toolkit.Status(Loc.Text("This save cannot be edited right now."));
                return;
            }
            var settings = current;
            var previous = entries;
            var loaded = CharacterStatFile.Load(modRoot, settings.StatFilePath, settings.Format);
            var matches = ResolveImports(loaded);
            var targets = matches.Select(pair => pair.Key).Distinct().ToArray();
            var names = targets.Select(SafeName).ToArray();
            var labels = targets.Select((actor, i) => DisplayValue(names[i]) + " #" + actor.GetInstanceID()).ToArray();
            var before = targets.Select(ReadAttributes).ToArray();
            var proposed = before.Select(values => (int[])values.Clone()).ToArray();
            // Original XML may match the same actor more than once. Preserve the
            // original file order and show the final effective score for each actor.
            foreach (var pair in matches)
            {
                var values = proposed[Array.IndexOf(targets, pair.Key)];
                var fields = pair.Value.Attributes;
                for (int i = 0; i < values.Length; i++)
                    if (fields[i].HasValue) values[i] = fields[i].Value;
            }

            bool StillValid()
            {
                if (!Active || current != settings || entries != previous) return false;
                var fresh = CharacterStatFile.Load(modRoot, settings.StatFilePath, settings.Format);
                if (fresh.Length != loaded.Length || !loaded.Zip(fresh, SameEntry).All(equal => equal)) return false;
                var resolved = ResolveImports(fresh);
                if (resolved.Count != matches.Count) return false;
                for (int i = 0; i < resolved.Count; i++)
                    if (matches[i].Key != resolved[i].Key || !SameEntry(matches[i].Value, resolved[i].Value)) return false;
                for (int i = 0; i < targets.Length; i++)
                    if (!targets[i] || SafeName(targets[i]) != names[i] || !ReadAttributes(targets[i]).SequenceEqual(before[i])) return false;
                return true;
            }

            string CommitImport()
            {
                try
                {
                    foreach (var pair in matches) SetAttributes(pair.Key, pair.Value);
                    for (int i = 0; i < targets.Length; i++)
                        if (!ReadAttributes(targets[i]).SequenceEqual(proposed[i]))
                            throw new InvalidOperationException("Imported attributes did not match the reviewed values.");
                    entries = loaded;
                    notice = Loc.Format("ui.imported-0-loaded-character-s-1-validated-entries-base-att", matches.Count, loaded.Length);
#if BEPINEX
                    foreach (var target in targets) WatcherCompanionEdits.Superseded(target);
#endif
                    return Loc.Text("Verified") + "  \u00B7  " + notice;
                }
                catch
                {
                    entries = previous;
                    for (int i = 0; i < targets.Length; i++)
                        if (targets[i]) WriteAttributes(targets[i], before[i]);
                    throw;
                }
            }

            Toolkit.Review(Loc.Get("ui.review-file-and-attribute-changes"), DisplayValue(settings.StatFilePath),
                DescribeImport(labels, before, previous), DescribeImport(labels, proposed, loaded),
                Loc.Get("ui.base-attributes-exclude-native-race-and-culture-bonuses-im") + "\n" +
                Loc.Get("ui.review-stat-import-effects"), StillValid, CommitImport);
        }
#endif

        private static string SafeName(CharacterStats stats)
        {
            // Native Name respects hireling OverrideName and localized character display strings.
            return stats.Name();
        }
        private static bool Eligible(CharacterStats stats)
        {
            if (!stats || !stats.gameObject.scene.IsValid()) return false;
            if (current.Scope == CharacterStatScope.AllLoadedCharacters) return true;
            if (stats.GetComponent<Player>() || stats.IsPartyMember || PartyMemberAI.IsInPartyList(stats.GetComponent<PartyMemberAI>(), true)) return true;
            var master = GameUtilities.FindMaster(stats.gameObject);
            if (!master) return false;
            var masterStats = master.GetComponent<CharacterStats>();
            return masterStats && (masterStats.GetComponent<Player>() || masterStats.IsPartyMember
                || PartyMemberAI.IsInPartyList(masterStats.GetComponent<PartyMemberAI>(), true));
        }
        private static CharacterStatEntry Match(CharacterStats stats, CharacterStatEntry[] source)
        {
            bool player = stats.GetComponent<Player>();
            bool hireling = !player && !stats.GetComponent<CompanionInstanceID>() && !GameUtilities.FindMaster(stats.gameObject);
            string display = stats.DisplayName == null ? null : stats.DisplayName.ToString();
            var historical = CharacterStatFile.MatchRewrite(source, player, hireling, stats.OverrideName, display, stats.name);
            if (historical != null || player) return historical;
            // Keep Rewrite's exact display/internal precedence, then support a native
            // gender-specific or explicitly overridden display name as an additional fallback.
            string nativeName = SafeName(stats);
            return source.FirstOrDefault(entry => entry.Name == nativeName);
        }
        private static int[] ReadAttributes(CharacterStats stats)
        { return new[] { stats.BaseMight, stats.BaseConstitution, stats.BaseDexterity, stats.BasePerception, stats.BaseIntellect, stats.BaseResolve }; }
        private static void WriteAttributes(CharacterStats stats, int[] values)
        {
            stats.BaseMight = values[0]; stats.BaseConstitution = values[1]; stats.BaseDexterity = values[2];
            stats.BasePerception = values[3]; stats.BaseIntellect = values[4]; stats.BaseResolve = values[5];
        }
        private static void SetAttributes(CharacterStats stats, CharacterStatEntry entry)
        {
            var values = ReadAttributes(stats); var selected = entry.Attributes;
            for (int index = 0; index < values.Length; index++) if (selected[index].HasValue) values[index] = selected[index].Value;
            WriteAttributes(stats, values);
        }
        private static void ApplyRestoredCharacter(CharacterStats stats)
        {
            try
            {
                if (!Active || !current.AutoApplyAfterLoad || current.Format != CharacterStatFileFormat.RewriteJson || !Eligible(stats)) return;
                var entry = Match(stats, entries); if (entry != null) SetAttributes(stats, entry);
            }
            catch (Exception error) { ReportFailure("restored character stat import", error); }
        }
        private static void CharacterRestored(CharacterStats __instance) { ApplyRestoredCharacter(__instance); }
        private static void CharacterStarted(CharacterStats __instance) { ApplyRestoredCharacter(__instance); }
        private static void PartyAdded(PartyMemberAI __result) { if (__result) ApplyRestoredCharacter(__result.GetComponent<CharacterStats>()); }
        private static void SummonAdded(GameObject __0) { if (__0) ApplyRestoredCharacter(__0.GetComponent<CharacterStats>()); }

        private static void SkillCalculated(CharacterStats __instance, CharacterStats.SkillType __0, ref int __result)
        {
            try
            {
                if (!Active || current.Format != CharacterStatFileFormat.RewriteJson || !Eligible(__instance)) return;
                var entry = Match(__instance, entries); if (entry == null) return;
                int bonus;
                switch (__0)
                {
                    case CharacterStats.SkillType.Athletics: bonus = entry.Athletics ?? 0; break;
                    case CharacterStats.SkillType.Lore: bonus = entry.Lore ?? 0; break;
                    case CharacterStats.SkillType.Mechanics: bonus = entry.Mechanics ?? 0; break;
                    case CharacterStats.SkillType.Stealth: bonus = entry.Stealth ?? 0; break;
                    case CharacterStats.SkillType.Survival: bonus = entry.Survival ?? 0; break;
                    default: return;
                }
                // All native effective skill reads go through this function. Other raw bonus
                // reads only reconstruct or add/remove native modifiers, whose fields stay intact.
                __result = checked(__result + bonus);
            }
            catch (Exception error) { ReportFailure("character skill bonus", error); }
        }
        private static void ReportFailure(string context, Exception error)
        {
            notice = Loc.Format("ui.character-feature-failed-0", (object)(error.Message));
            if (reported.Count < 64 && reported.Add(context + ":" + error.GetType().FullName + ":" + error.Message))
                ModMain.FeatureError(context, error);
        }

        public static void DrawUI(Action<CharacterSettings> configure)
        {
            if (configure == null) throw new ArgumentNullException("configure");
#if BEPINEX
            var commitSetting = configure;
            configure = draft => {
                if (draft.EnableCustomStats) ReviewPolicy(draft);
                else commitSetting(draft);
            };
#endif
            var selected = ModMain.Preferences.Characters;
            bool enabled = OptionsGui.Toggle(selected.EnableCustomStats, "Enable custom character attributes and skill bonuses");
            if (enabled != selected.EnableCustomStats) { var draft = selected.Clone(); draft.EnableCustomStats = enabled; configure(draft); }
            selected = ModMain.Preferences.Characters;
            ModMain.DrawChoice("Stat file format", (int)selected.Format, new[] { "Rewrite JSON (optional attributes + skill bonuses)", "Original XML (six base attributes)" }, index => {
                var draft = ModMain.Preferences.Characters.Clone(); draft.Format = (CharacterStatFileFormat)index;
                if (draft.StatFilePath == "Custom/companionStats.json" || draft.StatFilePath == "Custom/custom.xml")
                    draft.StatFilePath = index == 0 ? "Custom/companionStats.json" : "Custom/custom.xml";
                configure(draft);
            }, 1301);
            ModMain.DrawChoice("Character scope", (int)selected.Scope, new[] { "Party, hireling roster and their ranger companions", "All loaded characters (Original NPC import reach)" }, index => {
                var draft = ModMain.Preferences.Characters.Clone(); draft.Scope = (CharacterStatScope)index; configure(draft);
            }, 1302);
            if (lastDisplayedPath != selected.StatFilePath) { lastDisplayedPath = selected.StatFilePath; pathEdit = selected.StatFilePath; }
            GUILayout.BeginHorizontal(); GUILayout.Label(Loc.Get("ui.file-under-custom-or-data-examples"), GUILayout.Width(180f));
            pathEdit = OptionsGui.PathField("Character stat file path", pathEdit, GUILayout.MinWidth(300f));
            if (OptionsGui.Button("Select file", GUILayout.Width(90f)))
            {
                try
                {
                    var draft = selected.Clone();
                    draft.StatFilePath = pathEdit;
                    draft.ValidateFileSelection();
                    configure(draft);
                }
                catch (ArgumentException error) { ReportFailure("character stat file selection", error); }
            }
            GUILayout.EndHorizontal();
            if (OptionsGui.Button("Create empty template if file is absent", GUILayout.Width(300f)))
            {
                try { CreateEmptyTemplate(ModMain.Preferences.Characters); }
                catch (Exception error) { ReportFailure("character template creation", error); }
            }
            bool automatic = OptionsGui.Toggle(selected.AutoApplyAfterLoad, selected.Format == CharacterStatFileFormat.OriginalXml
                ? "Automatically import base attributes after completed area/save loads"
                : "Automatically import base attributes after restores, recruitment and completed area loads");
            if (automatic != selected.AutoApplyAfterLoad) { var draft = selected.Clone(); draft.AutoApplyAfterLoad = automatic; configure(draft); }
#if BEPINEX
            if (OptionsGui.Button("Review file and attribute changes", GUILayout.Width(300f)))
            {
                try { ReviewImport(); }
                catch (Exception error) { ReportFailure("manual character stat import", error); }
            }
#else
            if (OptionsGui.Button("Reload file and apply attributes now", GUILayout.Width(300f)))
            {
                try { ApplyNow(); }
                catch (Exception error) { ReportFailure("manual character stat import", error); }
            }
#endif
            GUILayout.Label(Loc.Text(notice));
            GUILayout.Label(Loc.Get("ui.base-attributes-exclude-native-race-and-culture-bonuses-im"));
            GUILayout.Label(Loc.Get("ui.native-companion-restoration-can-reset-base-attributes-to"));
            GUILayout.Label(Loc.Get("ui.rewrite-skill-values-add-untyped-bonuses-after-native-rank"));
            GUILayout.Label(Loc.Get("ui.original-xml-applies-six-required-attributes-to-the-first"));
            GUILayout.Label(Loc.Get("ui.editable-files-belong-in-custom-neutral-examples-are-in-da"));
        }
    }
}
