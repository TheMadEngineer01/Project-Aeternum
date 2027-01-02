#if BEPINEX
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using NewIEMod.Core;
using UnityEngine;
using Table = AbilityProgressionTable;
using Grant = AbilityProgressionTable.UnlockableAbility;
using Job = CharacterStats.Class;
using Ally = CompanionNames.Companions;

namespace NewIEMod
{
    // Bound only while the toolkit is active. The native inn is still responsible for
    // the quote, confirmation, payment, refresh, preset replay, XP and level-up UI.
    internal static class PaidStoryRetraining
    {
        private static readonly Guid Steam = new Guid("b84f311d-8b22-4129-8669-869ce0d29c48");
        private const BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static FieldInfo rowField, allowField, actorField, loadedField;

        internal static PatchBinding Binding()
        {
            var game = typeof(UIStoreRespecRow).Module;
            if (!Compatibility.IsSupportedModule(game) ||
                (game.ModuleVersionId != Compatibility.TargetMvid && game.ModuleVersionId != Steam))
                throw new InvalidOperationException("Unknown game module for paid retraining.");
            bool steam = game.ModuleVersionId == Steam;
            var callback = VerifiedMethod(game, steam ? 100685526 : 100685521,
                "UIStoreRespecRow+<>c__DisplayClass11_0", "<OnChildClick>b__0",
                steam ? "4BD44033E66D0B3BEE7FF387CBC9D1788447B297FBD52C61F13604EDD3D78C27"
                      : "DBFFED4F579F5E65763708C538908B3650C529875E53F9A1EA25B9113F518A2E",
                typeof(UIMessageBox.Result), typeof(UIMessageBox));
            VerifiedMethod(game, 100665215, "PresetProgression", "HandlePresetProgression",
                steam ? "B68DD3E7846AC28DF7B0AB57F77AFD3F1CB977D9123A7CAA2A5CDF0B1936EE1B"
                      : "6778F98C2C0F4F0F88DB202230DDFC804F0924908449372990DB63EEB53C9809", typeof(bool));
            rowField = Field(callback.DeclaringType, "<>4__this", typeof(UIStoreRespecRow));
            allowField = Field(callback.DeclaringType, "allowAttributesAdjustment", typeof(bool));
            actorField = Field(typeof(UIStoreRespecRow), "PartyMemberStats", typeof(CharacterStats));
            loadedField = Field(typeof(PresetProgression), "m_ProgressionTable", typeof(Table));
            const BindingFlags patch = BindingFlags.NonPublic | BindingFlags.Static;
            return new PatchBinding(callback, prefix: typeof(PaidStoryRetraining).GetMethod(nameof(BeforePayment), patch),
                finalizer: typeof(PaidStoryRetraining).GetMethod(nameof(ReleaseTable), patch));
        }

        private static FieldInfo Field(Type owner, string name, Type type)
        {
            var field = owner.GetField(name, Instance);
            if (field == null || field.IsStatic || field.FieldType != type || field.DeclaringType != owner)
                throw new InvalidOperationException("Unknown retraining field " + name);
            return field;
        }

        private static MethodInfo VerifiedMethod(Module game, int token, string owner, string name, string digest, params Type[] signature)
        {
            var method = game.ResolveMethod(token) as MethodInfo;
            if (method == null || method.IsStatic || method.DeclaringType.FullName != owner || method.Name != name ||
                method.ReturnType != typeof(void) || !method.GetParameters().Select(p => p.ParameterType).SequenceEqual(signature) ||
                method.GetMethodBody() == null) throw new InvalidOperationException("Unknown retraining signature " + name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "") != digest)
                    throw new InvalidOperationException("Unknown retraining implementation " + name);
            return method;
        }

        private sealed class Lease
        {
            internal PresetProgression Preset;
            internal Table Temporary;
        }

        // Never clear the native reference or another owner's table. A completed
        // HandlePresetProgression normally clears this reference itself.
        private static void ReleaseTable(Lease __state)
        {
            if (__state == null || !__state.Temporary) return;
            try
            {
                if (__state.Preset && ReferenceEquals(loadedField.GetValue(__state.Preset), __state.Temporary))
                    loadedField.SetValue(__state.Preset, null);
            }
            finally { UnityEngine.Object.Destroy(__state.Temporary); }
        }

        private static bool BeforePayment(object __instance, UIMessageBox.Result __0, out Lease __state)
        {
            __state = null;
            if (__0 != UIMessageBox.Result.AFFIRMATIVE) return true;
            var row = rowField.GetValue(__instance) as UIStoreRespecRow;
            var actor = row ? actorField.GetValue(row) as CharacterStats : null;
            if (!actor) return Refuse();
            var identity = actor.GetComponent<CompanionInstanceID>();
            if ((bool)allowField.GetValue(__instance)) return !identity || Refuse();
            if (!identity) return Refuse();
            string presetName;
            Job born;
            if (!StoryClass(identity.Companion, out born, out presetName)) return Refuse();
            if (born == actor.CharacterClass) return true;
            var preset = actor.GetComponent<PresetProgression>();
            var member = actor.GetComponent<PartyMemberAI>();
            var id = actor.GetComponent<InstanceID>();
            if (!preset || preset.ProgressionTableName != presetName || preset.MinLevel < 1 || preset.MaxLevel < preset.MinLevel ||
                !ReferenceEquals(loadedField.GetValue(preset), null) || !member || member.IsAdventurer || !member.IsActiveInParty ||
                member.Secondary || !member.IsInSlot || (int)member.SummonType != 0 || !id || id.Guid == Guid.Empty ||
                InstanceID.GetObjectByID(id.Guid) != actor.gameObject || actor.GetComponent<Player>() ||
                GameUtilities.FindAnimalCompanion(actor.gameObject) || !GameState.IsInGameSession || GameState.InCombat ||
                GameState.IsLoading || !GameState.s_playerCharacter || !GameState.PlayerInventory ||
                !UIStoreManager.Instance || !UIStoreManager.Instance.WindowActive() || actor.Level < 1 ||
                row.Cost() != UIStoreRespecPage.CostOf(actor.Level) || !row.CanAfford() ||
                PartyMemberAI.OnlyPrimaryPartyMembers.Count(m => m && m.IsActiveInParty && m.GetComponent<CompanionInstanceID>() &&
                    m.GetComponent<CompanionInstanceID>().Companion == identity.Companion) != 1) return Refuse();

            Grant[] grants;
            CharacterStats.CoreData query;
            if (!Project(actor, born, presetName, out query, out grants)) return Refuse();
            // Only the actor's previously-empty cache is leased, not a prefab or
            // a save field. The native preset itself and its serialized name stay intact.
            __state = new Lease { Preset = preset, Temporary = ScriptableObject.CreateInstance<Table>() };
            var copy = __state.Temporary;
            copy.hideFlags = HideFlags.HideAndDontSave;
            copy.AbilityPointUnlocks = new Table.AbilityPointUnlock[0];
            copy.SkillPointUnlocks = new Table.SkillPointUnlock[0];
            copy.CategoryNames = new Table.CategoryName[0];
            copy.AbilityUnlocks = grants;
            var replay = copy.GetAbilities(query, Table.AllCategoryFlags, Table.DefaultAutoGrantFilterFlags);
            if (replay == null || !replay.SequenceEqual(grants)) return Refuse();
            loadedField.SetValue(preset, copy);
            return true;
        }

        private static bool Refuse()
        {
            ConsoleCommands.Message(Loc.Text("Retraining canceled. The companion could not be verified. No payment was taken."), Color.yellow);
            return false;
        }

        private static bool Project(CharacterStats actor, Job born, string name, out CharacterStats.CoreData query, out Grant[] grants)
        {
            grants = null;
            query = actor.GetCopyOfCoreData();
            if (query == null || query.IsHiredAdventurer || query.IsPlayerCharacter || query.Class != actor.CharacterClass ||
                query.Class < Job.Fighter || query.Class > Job.Chanter || query.KnownSkills == null ||
                query.SkillValues == null || query.KnownSkills.Any(x => !x)) return false;
            var wind = actor.FindAbilityInstance("Second_Wind");
            if (!wind || wind.Owner != actor.gameObject || actor.ActiveAbilities.Count(x => x && Key(x.name) == "Second_Wind") != 1)
                return false;

            query.Level = 1;
            query.SkillValues = new int[query.SkillValues.Length];
            query.KnownSkills = query.KnownSkills.Where(x => Retained(x as GenericAbility)).ToList();
            var preset = Table.LoadAbilityProgressionTable(name);
            var table = Table.LoadAbilityProgressionTable(query.Class.ToString());
            if (!preset || !table || preset == table || preset.AbilityUnlocks == null || table.AbilityUnlocks == null ||
                table.AbilityPointUnlocks == null || preset.GetAbilities(query, Table.AllCategoryFlags, Table.DefaultAutoGrantFilterFlags) != null)
                return false;
            var birth = query.Copy();
            if (birth == null || ReferenceEquals(birth, query)) return false;
            birth.Class = born;
            if (preset.GetAbilities(birth, Table.AllCategoryFlags, Table.DefaultAutoGrantFilterFlags) == null) return false;

            var rows = new List<Grant>();
            var automatic = table.GetAbilities(query, Table.AllCategoryFlags, Table.DefaultAutoGrantFilterFlags);
            if (automatic != null) rows.AddRange(automatic);
            foreach (var level in table.AbilityPointUnlocks.Where(x => x.Level == 1))
            {
                if (level.CategoryPointPairs == null) return false;
                foreach (var pair in level.CategoryPointPairs)
                {
                    if (pair.PointsGranted < 1) return false;
                    var choices = table.GetAbilities(query, pair.Category, Table.DefaultUnlockFilterFlags);
                    if (choices == null) return false;
                    var selected = choices.Where(x => x != null && x.Ability && actor.FindAbilityInstance(x.Ability.name)).ToArray();
                    if (selected.Length != pair.PointsGranted) return false;
                    rows.AddRange(selected);
                }
            }
            if (rows.Count == 0 || rows.Any(x => !Legal(actor, x)) || rows.Select(x => x.Ability.name).Distinct().Count() != rows.Count)
                return false;
            grants = rows.Select(x => new Grant {
                Category = x.Category, UnlockStyle = Grant.AbilityUnlockStyle.AutoGrant, ActivationObject = x.ActivationObject,
                Ability = x.Ability, RequirementsOperator = x.RequirementsOperator, RequirementSets = x.RequirementSets
            }).ToArray();
            return true;
        }

        private static bool Legal(CharacterStats actor, Grant row)
        {
            if (row == null || !row.Ability || row.RemovesAbility || row.ActivationObject != Table.AbilityActivationObject.Self ||
                row.RequirementSets == null || row.Ability.GetComponent<GenericTalent>() || row.Ability.GetComponent<GenericSpell>() ||
                row.Ability.GetComponent<Summon>()) return false;
            var native = row.Ability.GetComponent<GenericAbility>();
            var owned = actor.FindAbilityInstance(row.Ability.name);
            return native && !Retained(native) && owned && owned.Owner == actor.gameObject && Key(owned.name) == row.Ability.name &&
                actor.ActiveAbilities.Count(x => x && Key(x.name) == row.Ability.name) == 1;
        }

        private static string Key(string value)
        { return value != null && value.EndsWith("(Clone)", StringComparison.Ordinal) ? value.Substring(0, value.Length - 7) : value; }

        private static bool Retained(GenericAbility ability)
        {
            return ability && (Key(ability.name) == "Second_Wind" || ConsoleCommands.IsPreservedClassFeature(
                ability.name, ability.EffectType == GenericAbility.AbilityType.Racial, ability.IsWatcherAbility, false));
        }

        private static bool StoryClass(Ally who, out Job job, out string name)
        {
            switch (who)
            {
                case Ally.Eder: job = Job.Fighter; name = "Eder"; return true;
                case Ally.Aloth: job = Job.Wizard; name = "Aloth"; return true;
                case Ally.Priest: job = Job.Priest; name = "Durance"; return true;
                case Ally.Kana: job = Job.Chanter; name = "Kana"; return true;
                case Ally.Sagani: job = Job.Ranger; name = "Sagani"; return true;
                case Ally.Pallegina: job = Job.Paladin; name = "Pallegina"; return true;
                case Ally.Hiravias: job = Job.Druid; name = "Hiravias"; return true;
                case Ally.Mother: job = Job.Cipher; name = "GM"; return true;
                case Ally.Caroc: job = Job.Rogue; name = "PX1_Caroc"; return true;
                case Ally.Monk: job = Job.Monk; name = "PX1_Zahua"; return true;
                case Ally.Maneha: job = Job.Barbarian; name = "PX2_Maneha"; return true;
                default: job = Job.Undefined; name = null; return false;
            }
        }
    }
}
#endif
