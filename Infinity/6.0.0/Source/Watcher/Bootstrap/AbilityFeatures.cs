using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static partial class AbilityFeatures
    {
        public const string Owner = "NewIEMod.Abilities";
        private static OwnedPatchSet patches;
        private static AbilitySettings current = new AbilitySettings();
        private static AbilityModEntry[] entries = new AbilityModEntry[0];
        private static List<Lease> owned = new List<Lease>();
        private static string modRoot, pathEdit, displayedPath, notice = "Ability customization is disabled.";
        private static bool initialized, changing;
        private static readonly HashSet<string> reported = new HashSet<string>(StringComparer.Ordinal);
        private static readonly MethodInfo memberwise = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
        private static FieldInfo closureStats, effectParams, effectDuration, effectOverride, effects, abilityMods, ownerStats;
        private static FieldInfo abilityInitialized;
        private sealed class Subscription
        {
            internal GenericAbility Ability;
            internal Stronghold Stronghold;
            internal Stronghold.AdvanceTurnDelegate Handler;
            internal int OwnedCount;
            internal Subscription Clone() { return (Subscription)MemberwiseClone(); }
        }
        private static List<Subscription> subscriptions = new List<Subscription>();
        private static readonly HashSet<GameObject> privateTalents = new HashSet<GameObject>();
        private sealed class InitState
        {
            internal Subscription Subscription;
            internal int BeforeCount, BeforeOwned;
        }
        public static bool Active { get { return (patches != null && patches.Active) || AttackPrefabFeatures.Active; } }
        public static AbilitySettings Current { get { return current.Clone(); } }
        public static string Status { get { return notice; } }
        public static int OwnedFieldCount { get { return owned.Count + AttackPrefabFeatures.OwnedCount; } }
        public static bool GroupingActive { get { return Active && current.ToolbarGrouping != AbilityToolbarGrouping.Native; } }
        public static bool ChanterActive { get { return Active && current.ChanterCombatStartMaxPhrases; } }
        public static bool ModsActive { get { return Active && (current.EnableAbilityMods || current.VeilEnabled); } }
        private static bool JsonModsActive { get { return ModsActive && (!current.UsesLegacyAttackXml || !current.EnableAbilityMods); } }

        private sealed class Contract
        {
            internal readonly string Type, Name, Hash;
            internal Contract(string type, string name, string hash) { Type = type; Name = name; Hash = hash; }
        }
        private static readonly Dictionary<int, Contract> contracts = new Dictionary<int, Contract> {
            {100685069, new Contract("UIAbilityBarButtonSet+<>c__DisplayClass48_0", "<SetButtonsAnticlassSpells>b__0", "873883A525D244FC08A521FEA486B5329015A4EC51DAAE174B5094BBC09B1404")},
            {100667069, new Contract("UIAbilityBarButtonSet", "ShowOnSpellBar", "3F658237D36E161442AD963EAE77C8662FB7ACF5C55BB8232B17CE9443A98EFF")},
            {100673791, new Contract("ChanterTrait", "OnCombatStart", "350900B02230398021B1CFFFAD539A5034178E56063F77A2BEB83A13CF9B46AE")},
            {100673795, new Contract("ChanterTrait", "FindMaxRoarCost", "30AD5DAB9061D6352068D4F47FD1FC4CE67E07E0B1A97AC4AA34FB696BDABD0D")},
            {100663959, new Contract("AttackBase", "get_PhraseCost", "32A77FF705CAEBE596A969697538A875579046516D2925766FA653203E14D40C")},
            {100664456, new Contract("CharacterStats", "Restored", "81FD6350501F5876E3E11B4EB9FEE93FFB5FA296D7947277A3D46E24BF483942")},
            {100664476, new Contract("CharacterStats", "InstantiateAbility", "121EBE2ECF95DE6D7D692273955F8DCDFAADBC1AD4ECBD23656F4D1084415E9A")},
            {100673947, new Contract("GenericAbility", "Init", "AA9B344428BD8D1ECD53C9F5CBA708867EFEFC11F73DA1B6F436CC0DF7D4FBC9")},
            {100673953, new Contract("GenericAbility", "Restored", "A9C66368F5968D5F42462DD1C2440B3E02C8D4499775ACACA9F36136AC38495A")},
            {100674013, new Contract("GenericAbility", "AddAbilityMod", "4BA998181B9CD0D74E371935105E4C4E3CBC78F0D8F1AF232320A910FFF6DF02")}
            ,{100674050, new Contract("GenericAbility", "HandleGameOnStrongholdTurn", "1A26AF423EC42116C121B8C85F28ABD0C895B7D112B2376C4B370A9F200786DD")}
            ,{100674972, new Contract("StatusEffect", "set_Duration", "276EFB535611B02D7AF3504BAB8A836C08D19219B21249950F02D9FCBFF8742B")}
            ,{100675048, new Contract("GenericTalent", "Purchase", "BAD5C417D99C96DF01B9498E80FBF2E75B506BE02E5C7EF40FD5272937DBAFC3")}
            ,{100675049, new Contract("GenericTalent", "Remove", "1E3A209EDA9FB4CE4FC8F0DA3F97321AEA02460EE00442D6477BD4C20C87C3A1")}
        };
        private static MethodInfo Native(int token)
        {
            var expected = contracts[token]; var module = typeof(CharacterStats).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (!Compatibility.IsSupportedModule(module) || method == null || method.DeclaringType.FullName != expected.Type
                || method.Name != expected.Name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported ability target: " + expected.Type + "." + expected.Name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "")
                    != Compatibility.RuntimeHash(method, expected.Hash))
                    throw new InvalidOperationException("Unsupported ability method body: " + expected.Type + "." + expected.Name);
            return method;
        }
        private static FieldInfo Field(Type type, string name)
        {
            for (Type scope = type; scope != null; scope = scope.BaseType)
            {
                var field = scope.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
                if (field != null) return field;
            }
            throw new MissingFieldException(type.FullName, name);
        }
        private static FieldInfo Require(Type type, string name, int token, Type valueType)
        {
            var field = Field(type, name);
            if (field.MetadataToken != Compatibility.RuntimeToken(field.Module, token) || field.IsStatic || field.FieldType != valueType)
                throw new InvalidOperationException("Unsupported ability field: " + type.FullName + "." + name);
            return field;
        }
        private static MethodInfo Patch(string name) { return typeof(AbilityFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        public static void Initialize(string modPath) { Initialize(modPath, null); }
        internal static void Initialize(string modPath, Action<string> logger)
        {
            if (Active || owned.Count != 0) throw new InvalidOperationException("Remove ability features before initialization.");
            modRoot = Path.GetFullPath(modPath);
            AttackPrefabFeatures.Initialize(logger);
            foreach (int token in contracts.Keys) Native(token);
            closureStats = Field(Native(100685069).DeclaringType, "stats");
            if (closureStats.FieldType != typeof(CharacterStats)) throw new InvalidOperationException("Unsupported native toolbar closure.");
            effectParams = Require(typeof(StatusEffect), "m_params", 67116887, typeof(StatusEffectParams));
            effectDuration = Require(typeof(StatusEffect), "<m_duration>k__BackingField", 67116897, typeof(float));
            effectOverride = Require(typeof(StatusEffect), "<m_durationOverride>k__BackingField", 67116898, typeof(float));
            effects = Require(typeof(GenericAbility), "m_effects", 67116453, typeof(BindingList<StatusEffect>));
            abilityMods = Require(typeof(GenericAbility), "m_abilityMods", 67116468, typeof(List<AbilityMod>));
            ownerStats = Require(typeof(GenericAbility), "m_ownerStats", 67116477, typeof(CharacterStats));
            abilityInitialized = Require(typeof(GenericAbility), "m_initialized", 67116485, typeof(bool));
            Require(typeof(Stronghold), "OnAdvanceTurn", 67116006, typeof(Stronghold.AdvanceTurnDelegate));
            Require(typeof(GenericAbility), "Cooldown", 67116429, typeof(float));
            Require(typeof(GenericAbility), "CooldownType", 67116430, typeof(GenericAbility.CooldownMode));
            Require(typeof(GenericAbility), "Modal", 67116433, typeof(bool));
            Require(typeof(GenericAbility), "DurationOverride", 67116444, typeof(float));
            Require(typeof(GenericAbility), "StatusEffects", 67116451, typeof(StatusEffectParams[]));
            Require(typeof(GenericTalent), "AbilityMods", 67116968, typeof(AbilityMod[]));
            Require(typeof(GenericTalent), "Abilities", 67116967, typeof(GenericAbility[]));
            Require(typeof(AbilityMod), "StatusEffects", 67116303, typeof(StatusEffectParams[]));
            Require(typeof(StatusEffectParams), "Value", 67116837, typeof(float));
            Require(typeof(StatusEffectParams), "Duration", 67116851, typeof(float));
            Require(typeof(AttackBase), "DamageData", 67109082, typeof(DamagePacket));
            Require(typeof(DamagePacket), "Minimum", 67109346, typeof(float));
            Require(typeof(DamagePacket), "Maximum", 67109347, typeof(float));
            Require(typeof(AttackBase), "AttackDistance", 67109053, typeof(float));
            Require(typeof(AttackBase), "AttackSpeed", 67109058, typeof(AttackBase.AttackSpeedType));
            Require(typeof(AttackBase), "PushDistance", 67109072, typeof(float));
            Require(typeof(AttackBase), "AccuracyBonus", 67109074, typeof(int));
            Require(typeof(AttackBase), "DefendedBy", 67109085, typeof(CharacterStats.DefenseType));
            Require(typeof(AttackBase), "DTBypass", 67109087, typeof(float));
            Require(typeof(AttackBase), "m_durationOverride", 67109142, typeof(float));
            Require(typeof(AttackBase), "m_friendlyRadiusOverride", 67109143, typeof(float));
            Require(typeof(AttackAOE), "BlastRadius", 67109039, typeof(float));
            Require(typeof(AttackAOE), "DamageAngleDegrees", 67109040, typeof(float));
            foreach (string callback in new[] { "Awake", "Start", "OnEnable", "OnDisable", "OnDestroy" })
                if (typeof(GenericTalent).GetMethod(callback, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly) != null)
                    throw new InvalidOperationException("Private talent copies require the pinned data-only native talent component.");
            patches = new OwnedPatchSet(Owner,
                new PatchBinding(Native(100685069), postfix: Patch("AnticlassPredicate")),
                new PatchBinding(Native(100667069), postfix: Patch("SpellBar")),
                new PatchBinding(Native(100673791), postfix: Patch("ChanterCombatStarted")),
                new PatchBinding(Native(100664456), prefix: Patch("CharacterRestoring"), postfix: Patch("CharacterRestored")),
                new PatchBinding(Native(100664476), postfix: Patch("AbilityInstantiated")),
                new PatchBinding(Native(100673947), prefix: Patch("AbilityInitializing"), postfix: Patch("AbilityInitialized")),
                new PatchBinding(Native(100673953), prefix: Patch("AbilityInitializing"), postfix: Patch("AbilityInitialized")),
                new PatchBinding(Native(100674013), postfix: Patch("AbilityModAdded")),
                new PatchBinding(Native(100675048), postfix: Patch("TalentPurchased")),
                new PatchBinding(Native(100675049), prefix: Patch("TalentRemoving"), postfix: Patch("TalentRemoved")));
            current = new AbilitySettings(); entries = new AbilityModEntry[0]; initialized = true;
        }

        // Each lease retains the exact baseline field and the value owned by this module.
        // Reference leases also seal their private copied graph, so a foreign mutation
        // inside that graph prevents dropping the foreign change when removing ownership.
        private sealed class Lease
        {
            internal object Target, Before, After;
            internal FieldInfo Field;
            internal IList Slots;
            internal int Index = -1;
            internal CharacterStats Actor;
            internal object[] Graph;
            internal Dictionary<object, Dictionary<FieldInfo, object>> Snapshot;
            internal Dictionary<IList, object[]> Collections;
            internal bool Alive { get { if (Slots != null) return Actor && Index >= 0 && Index < Slots.Count;
                var unity = Target as UnityEngine.Object; return ReferenceEquals(unity, null) || unity; } }
            internal object Read() { return Slots != null ? Slots[Index] : Field.GetValue(Target); }
            internal bool Matches()
            {
                if (!Alive || !Equal(Read(), After)) return false;
                if (Snapshot == null) return true;
                foreach (var row in Snapshot)
                    foreach (var cell in row.Value) if (!Equal(cell.Key.GetValue(row.Key), cell.Value)) return false;
                foreach (var row in Collections)
                {
                    if (row.Key.Count != row.Value.Length) return false;
                    for (int index = 0; index < row.Value.Length; index++) if (!Equal(row.Key[index], row.Value[index])) return false;
                }
                return true;
            }
            internal void Seal()
            {
                if (Graph == null && !(After is IList)) return;
                Snapshot = new Dictionary<object, Dictionary<FieldInfo, object>>();
                Collections = new Dictionary<IList, object[]>();
                var afterList = After as IList; if (afterList != null) Collections[afterList] = afterList.Cast<object>().ToArray();
                foreach (object target in (Graph ?? new object[0]).Where(value => value != null).Distinct())
                {
                    Snapshot[target] = AllFields(target.GetType()).Where(field => !(target is AbilityMod)
                        || (field.Name != "<SourceType>k__BackingField" && field.Name != "<EquipmentOrigin>k__BackingField"))
                        .ToDictionary(field => field, field => field.GetValue(target));
                    foreach (var value in Snapshot[target].Values.OfType<IList>()) Collections[value] = value.Cast<object>().ToArray();
                }
            }
            internal void Write(object value)
            {
                // Preserve the native setter's applied AI-duration synchronization.
                if (Slots != null) Slots[Index] = value;
                else if (Field == effectDuration) ((StatusEffect)Target).Duration = (float)value;
                else Field.SetValue(Target, value);
            }
        }
        private static IEnumerable<FieldInfo> AllFields(Type type)
        {
            bool unity = typeof(UnityEngine.Object).IsAssignableFrom(type);
            for (; type != null && type != typeof(object); type = unity ? null : type.BaseType)
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!field.IsStatic) yield return field;
        }
        private static bool Equal(object left, object right)
        { return ReferenceEquals(left, right) || (left != null && left.GetType().IsValueType && left.Equals(right)); }
        private static bool SameField(Lease lease, object target, FieldInfo field)
        { return ReferenceEquals(lease.Target, target) && lease.Field == field; }
        private sealed class Plan
        {
            internal readonly List<Lease> Changes = new List<Lease>();
            internal readonly Dictionary<StatusEffectParams, StatusEffectParams> Params = new Dictionary<StatusEffectParams, StatusEffectParams>();
            internal readonly Dictionary<AbilityMod, AbilityMod> Mods = new Dictionary<AbilityMod, AbilityMod>();
            internal readonly List<GameObject> Created = new List<GameObject>();
            internal GenericTalent TalentBaseline(IList slots, int index)
            {
                var lease = owned.LastOrDefault(value => ReferenceEquals(value.Slots, slots) && value.Index == index);
                return (GenericTalent)(lease != null && lease.Matches() ? lease.Before : slots[index]);
            }
            internal GenericTalent PrivateTalent(CharacterStats actor, IList slots, int index, GenericTalent original)
            {
                var pending = Changes.LastOrDefault(value => ReferenceEquals(value.Slots, slots) && value.Index == index);
                if (pending != null) return (GenericTalent)pending.After;
                // GenericTalent declares no Unity lifecycle callbacks in the pinned native
                // module. A new inactive component copies only its declared data fields;
                // no cached prefab object or prefab array is ever modified.
                var gameObject = new GameObject(original.gameObject.name); gameObject.SetActive(false);
                gameObject.hideFlags = HideFlags.HideAndDontSave; Created.Add(gameObject);
                var copy = gameObject.AddComponent<GenericTalent>();
                foreach (var field in typeof(GenericTalent).GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    if (!field.IsStatic) field.SetValue(copy, field.GetValue(original));
                var lease = new Lease { Target = slots, Slots = slots, Index = index, Actor = actor, Before = original, After = copy, Graph = new object[] { copy } };
                Changes.Add(lease); return copy;
            }
            internal object Baseline(object target, FieldInfo field)
            {
                var prior = owned.LastOrDefault(value => SameField(value, target, field));
                return prior != null && prior.Matches() ? prior.Before : field.GetValue(target);
            }
            internal object Read(object target, FieldInfo field)
            {
                var change = Changes.LastOrDefault(value => SameField(value, target, field));
                return change == null ? Baseline(target, field) : change.After;
            }
            internal T Read<T>(object target, string field) { return (T)Read(target, AbilityFeatures.Field(target.GetType(), field)); }
            internal void Set(object target, string field, object value, params object[] graph)
            { Set(target, AbilityFeatures.Field(target.GetType(), field), value, graph); }
            internal void Set(object target, FieldInfo field, object value, params object[] graph)
            {
                var change = Changes.LastOrDefault(row => SameField(row, target, field));
                if (change == null) { change = new Lease { Target = target, Field = field, Before = Baseline(target, field) }; Changes.Add(change); }
                change.After = value; change.Graph = graph.Length == 0 ? null : graph;
            }
            internal void PrivateScalar(object target, string field, object baseline, object value)
            {
                var native = AbilityFeatures.Field(target.GetType(), field);
                native.SetValue(target, value); // A freshly allocated private copy, not a native reachable object.
                Changes.Add(new Lease { Target = target, Field = native, Before = baseline, After = value });
            }
            internal StatusEffectParams[] CopyParams(StatusEffectParams[] source, AbilityModEntry entry, bool modalDuration)
            {
                if (source == null) return null;
                var copies = new StatusEffectParams[source.Length];
                for (int index = 0; index < source.Length; index++)
                {
                    var original = source[index]; if (original == null) continue;
                    var copy = (StatusEffectParams)memberwise.Invoke(original, null); copies[index] = copy;
                    var edit = entry.StatusEffectMods != null && index < entry.StatusEffectMods.Length ? entry.StatusEffectMods[index] : null;
                    if (edit != null && edit.Value.HasValue) PrivateScalar(copy, "Value", original.Value, edit.Value.Value);
                    if (modalDuration || (edit != null && edit.Duration.HasValue))
                        PrivateScalar(copy, "Duration", original.Duration, modalDuration ? 0f : edit.Duration.Value);
                    // Later file entries can supersede a talent's earlier parameter edit.
                    // Redirect every original-to-copy edge to the final private copy.
                    foreach (var key in Params.Where(pair => ReferenceEquals(pair.Value, original)).Select(pair => pair.Key).ToArray()) Params[key] = copy;
                    Params[original] = copy;
                    foreach (var lease in owned)
                    {
                        if (ReferenceEquals(lease.Before, original) && lease.After is StatusEffectParams)
                            Params[(StatusEffectParams)lease.After] = copy;
                        var priorArray = lease.Before as IEnumerable<StatusEffectParams>;
                        var copiedArray = lease.After as IEnumerable<StatusEffectParams>;
                        if (priorArray == null || copiedArray == null) continue;
                        var before = priorArray.ToArray(); var after = copiedArray.ToArray();
                        for (int oldIndex = 0; oldIndex < Math.Min(before.Length, after.Length); oldIndex++)
                        {
                            if (ReferenceEquals(before[oldIndex], original) && after[oldIndex] != null) Params[after[oldIndex]] = copy;
                            if (ReferenceEquals(after[oldIndex], original) && before[oldIndex] != null) Params[before[oldIndex]] = copy;
                        }
                    }
                }
                return copies;
            }
        }
        private static bool WantsPatches(AbilitySettings value)
        { return value.ToolbarGrouping != AbilityToolbarGrouping.Native || value.ChanterCombatStartMaxPhrases
                || value.VeilEnabled || (value.EnableAbilityMods && !value.UsesLegacyAttackXml); }
        public static void Configure(AbilitySettings settings, bool master)
        {
            if (!initialized) throw new InvalidOperationException("Ability features have not been initialized.");
            if (settings == null) throw new ArgumentNullException("settings"); settings.Validate();
            var selected = master ? settings.Clone() : new AbilitySettings();
            var loadedJson = selected.EnableAbilityMods && !selected.UsesLegacyAttackXml
                ? AbilityModFile.Load(modRoot, selected.AbilityModsFile) : new AbilityModEntry[0];
            var loadedXml = selected.EnableAbilityMods && selected.UsesLegacyAttackXml
                ? AttackPrefabFile.Load(modRoot, selected.AttackPrefabDataFile) : null;
            var previousXml = AttackPrefabFeatures.Data;
            if (previousXml != null) AttackPrefabFeatures.Configure(null);
            try
            {
                ConfigureFormats(selected, loadedJson, loadedXml);
                WatcherCommunity.Configure(selected.MindWavePreview);
            }
            catch (Exception failure)
            {
                if (previousXml != null)
                {
                    try { AttackPrefabFeatures.Configure(previousXml); }
                    catch (Exception rollback) { throw new AggregateException("Ability transition and attack-prefab recovery failed.", failure, rollback); }
                }
                throw;
            }
        }

        private static void ConfigureFormats(AbilitySettings selected, AbilityModEntry[] loaded, AttackPrefabData attackData)
        {
            var previous = current; var previousEntries = entries; var previousOwned = owned;
            var previousSubscriptions = subscriptions.Select(value => value.Clone()).ToList();
            var eventBefore = CaptureStrongholdEvents();
            var plan = loaded.Length != 0 || selected.VeilEnabled ? BuildPlan(loaded, selected.InfinityVeil) : new Plan();
            var touched = previousOwned.Concat(plan.Changes).Where(value => value.Alive)
                .GroupBy(value => Tuple.Create(value.Target, value.Field, value.Index)).Select(group => group.First())
                .Select(value => new Lease { Target = value.Target, Field = value.Field, Slots = value.Slots, Index = value.Index,
                    Actor = value.Actor, Before = value.Read() }).ToArray();
            changing = true;
            try
            {
                if (WantsPatches(selected)) patches.Enable(); else patches.Disable();
                RestoreOwned();
                foreach (var change in plan.Changes) if (change.Alive) change.Write(change.After);
                foreach (var change in plan.Changes) change.Seal();
                current = selected; entries = loaded; owned = plan.Changes; reported.Clear();
                SyncStrongholdSubscriptions();
                if (attackData != null) AttackPrefabFeatures.Configure(attackData);
                foreach (var value in plan.Created) privateTalents.Add(value);
                notice = attackData != null ? Loc.Format("ui.attack-file-ready-0", (object)attackData.Changes.Count)
                    : selected.EnableAbilityMods ? Loc.Format("ui.ability-file-ready-0-1", (object)loaded.Length, (object)owned.Count)
                    : "Ability files are disabled; owned runtime fields have been restored where still owned.";
            }
            catch (Exception failure)
            {
                var recovery = new List<Exception>();
                foreach (var change in touched.Reverse()) try { if (change.Alive) change.Write(change.Before); } catch (Exception error) { recovery.Add(error); }
                foreach (var row in eventBefore) try { if (row.Key) row.Key.OnAdvanceTurn = row.Value; } catch (Exception error) { recovery.Add(error); }
                subscriptions = previousSubscriptions;
                foreach (var value in plan.Created) try { if (value) UnityEngine.Object.DestroyImmediate(value); } catch (Exception error) { recovery.Add(error); }
                current = previous; entries = previousEntries; owned = previousOwned;
                try { if (WantsPatches(previous)) patches.Enable(); else patches.Disable(); } catch (Exception error) { recovery.Add(error); }
                if (recovery.Count != 0) { recovery.Insert(0, failure); throw new AggregateException("Ability transition and recovery failed.", recovery); }
                throw;
            }
            finally { changing = false; }
            SafeRetirePrivateTalents();
        }
        public static void Remove() { if (initialized) Configure(new AbilitySettings(), false); }
        private static void RestoreOwned()
        {
            // Decide ownership for all references before resetting copied scalar fields.
            var restore = owned.Select(value => value.Matches()).ToArray();
            for (int index = owned.Count - 1; index >= 0; index--)
                if (restore[index] && owned[index].Alive) owned[index].Write(owned[index].Before);
        }
        public static int ReloadAndApply()
        {
            if (!Active || !current.EnableAbilityMods) throw new InvalidOperationException("Enable ability customization first.");
            if (GameState.IsLoading || GameState.InCombat) throw new InvalidOperationException("Reload ability files after loading and outside combat.");
            Configure(current, true); return OwnedFieldCount;
        }
        public static void RefreshLoadedWorld()
        {
            if (!ModsActive || changing) return;
            if (current.EnableAbilityMods && current.UsesLegacyAttackXml) AttackPrefabFeatures.RefreshWorld();
            else Refresh(null);
        }
        private static CharacterStats Actor(GenericAbility ability)
        {
            if (!ability) return null;
            var stats = (CharacterStats)ownerStats.GetValue(ability);
            if (!stats && ability.Owner) stats = ability.Owner.GetComponent<CharacterStats>();
            return stats ? stats : ability.GetComponentInParent<CharacterStats>();
        }
        private static CharacterStats[] LoadedActors(CharacterStats extra)
        {
            var values = Resources.FindObjectsOfTypeAll<CharacterStats>().Where(value => value && value.gameObject.scene.IsValid()).ToList();
            if (extra && extra.gameObject.scene.IsValid() && !values.Contains(extra)) values.Add(extra);
            return values.ToArray();
        }
        private static Plan BuildPlan(AbilityModEntry[] source, int veil, CharacterStats extra = null)
        {
            var plan = new Plan();
            if (source.Length == 0 && veil == 0) return plan;
            try
            {
            foreach (var stats in LoadedActors(extra))
            {
                // Cached talent parameters can be shared by actors with different entry
                // scopes. Only this actor's runtime edges may use its private copies.
                plan.Params.Clear(); plan.Mods.Clear();
                var abilities = stats.ActiveAbilities.Where(value => value && value.gameObject.scene.IsValid()).ToList();
                foreach (var ability in stats.GetComponentsInChildren<GenericAbility>(true)) if (!abilities.Contains(ability)) abilities.Add(ability);
                var slots = (IList)stats.ActiveTalents;
                bool player = stats.GetComponent<Player>(), party = stats.IsPartyMember;
                foreach (var entry in source)
                {
                    if (!entry.AppliesTo(player, party)) continue;
                    for (int index = 0; index < slots.Count; index++)
                    {
                        var original = plan.TalentBaseline(slots, index);
                        if (!original || !Matches(entry, original.DisplayName)) continue;
                        var talent = original.Type == GenericTalent.TalentType.ModExistingAbility
                            && (entry.StatusEffectMods != null || (entry.Modal ?? false)) ? plan.PrivateTalent(stats, slots, index, original) : original;
                        ApplyTalent(plan, stats, abilities, talent, entry);
                    }
                    foreach (var ability in abilities)
                        if (Matches(entry, ability.DisplayName)) ApplyAbility(plan, ability, entry);
                }
                if (veil != 0 && (player || party)) PlanVeil(plan, abilities, veil);
                foreach (var ability in abilities) BindRuntimeEffects(plan, ability);
            }
            return plan;
            }
            catch (Exception failure)
            {
                var recovery = new List<Exception>();
                foreach (var value in plan.Created) try { if (value) UnityEngine.Object.DestroyImmediate(value); } catch (Exception error) { recovery.Add(error); }
                if (recovery.Count != 0) { recovery.Insert(0, failure); throw new AggregateException("Failed to retire unpublished talent copies after plan refusal.", recovery); }
                throw;
            }
        }
        private static bool Matches(AbilityModEntry entry, DatabaseString display)
        { return display != null && String.Equals(entry.Name, display.GetText(), StringComparison.InvariantCultureIgnoreCase); }
        private static void ApplyAbility(Plan plan, GenericAbility ability, AbilityModEntry entry)
        {
            var attack = ability.GetComponent<AttackBase>(); var aoe = ability.GetComponent<AttackAOE>();
            if (attack)
            {
                if (entry.MinimumDamage.HasValue || entry.MaximumDamage.HasValue)
                {
                    var original = plan.Read<DamagePacket>(attack, "DamageData");
                    if (original == null) throw new InvalidDataException("Matched attack has no DamageData: " + entry.Name);
                    var copy = (DamagePacket)memberwise.Invoke(original, null);
                    if (entry.MinimumDamage.HasValue) plan.PrivateScalar(copy, "Minimum", original.Minimum, (float)entry.MinimumDamage.Value);
                    if (entry.MaximumDamage.HasValue) plan.PrivateScalar(copy, "Maximum", original.Maximum, (float)entry.MaximumDamage.Value);
                    if (copy.Minimum > copy.Maximum) throw new InvalidDataException("Resulting damage minimum exceeds maximum for " + entry.Name);
                    plan.Set(attack, "DamageData", copy, copy);
                }
                if (entry.AccuracyBonus.HasValue) plan.Set(attack, "AccuracyBonus", entry.AccuracyBonus.Value);
                if (entry.Range.HasValue) plan.Set(attack, "AttackDistance", (float)entry.Range.Value);
                if (entry.DTBypass.HasValue) plan.Set(attack, "DTBypass", (float)entry.DTBypass.Value);
                if (entry.Speed.HasValue) plan.Set(attack, "AttackSpeed", (AttackBase.AttackSpeedType)entry.Speed.Value);
                if (entry.Push.HasValue) plan.Set(attack, "PushDistance", (float)entry.Push.Value);
                if (!String.IsNullOrWhiteSpace(entry.DefendedBy)) plan.Set(attack, "DefendedBy", ParseDefense(entry.DefendedBy));
            }
            if (aoe)
            {
                if (entry.BlastRadius.HasValue) plan.Set(aoe, "BlastRadius", (float)entry.BlastRadius.Value);
                if (entry.BlastAngle.HasValue) plan.Set(aoe, "DamageAngleDegrees", (float)entry.BlastAngle.Value);
            }
            if (entry.StatusEffectMods != null)
            {
                var original = plan.Read<StatusEffectParams[]>(ability, "StatusEffects");
                if (original != null) { var copies = plan.CopyParams(original, entry, false); plan.Set(ability, "StatusEffects", copies, copies.Cast<object>().ToArray()); }
                if (aoe)
                {
                    var originalAOE = plan.Read<List<StatusEffectParams>>(aoe, "StatusEffects");
                    if (originalAOE != null)
                    {
                        var copies = plan.CopyParams(originalAOE.ToArray(), entry, false);
                        plan.Set(aoe, "StatusEffects", new List<StatusEffectParams>(copies), copies.Cast<object>().ToArray());
                    }
                }
            }
            if (entry.Modal.HasValue) plan.Set(ability, "Modal", entry.Modal.Value);
            bool modal = plan.Read<bool>(ability, "Modal");
            if (modal) { plan.Set(ability, "CooldownType", GenericAbility.CooldownMode.None); plan.Set(ability, "Cooldown", 0f); }
            if (!String.IsNullOrWhiteSpace(entry.UseType)) plan.Set(ability, "CooldownType", ParseUse(entry.UseType));
            if (entry.Uses.HasValue) plan.Set(ability, "Cooldown", (float)entry.Uses.Value);
            bool duration = plan.Read<float>(ability, "DurationOverride") > 0f && entry.DurationOverride.HasValue;
            if (duration)
            {
                plan.Set(ability, "DurationOverride", (float)entry.DurationOverride.Value);
                if (attack)
                {
                    plan.Set(attack, "m_durationOverride", (float)entry.DurationOverride.Value);
                    plan.Set(attack, "m_friendlyRadiusOverride", ability.FriendlyRadius);
                }
            }
            var runtime = (BindingList<StatusEffect>)effects.GetValue(ability);
            if (runtime == null) return;
            for (int index = 0; index < runtime.Count; index++)
            {
                var effect = runtime[index]; if (effect == null) continue;
                // Rewrite indexes the runtime list alongside the ability's parameter array.
                var originalParams = plan.Read<StatusEffectParams[]>(ability, "StatusEffects");
                if (entry.StatusEffectMods != null && originalParams != null && index < originalParams.Length
                    && index < entry.StatusEffectMods.Length && entry.StatusEffectMods[index].Duration.HasValue)
                    plan.Set(effect, effectDuration, entry.StatusEffectMods[index].Duration.Value);
                if (modal) plan.Set(effect, effectDuration, 0f);
                if (duration)
                {
                    plan.Set(effect, effectDuration, (float)entry.DurationOverride.Value);
                    plan.Set(effect, effectOverride, (float)entry.DurationOverride.Value);
                }
            }
        }
        private static void ApplyTalent(Plan plan, CharacterStats stats, List<GenericAbility> live, GenericTalent talent, AbilityModEntry entry)
        {
            if (talent.Type == GenericTalent.TalentType.ModExistingAbility)
            {
                if (entry.StatusEffectMods == null && !(entry.Modal ?? false)) return;
                var original = plan.Read<AbilityMod[]>(talent, "AbilityMods"); if (original == null) return;
                var currentMods = talent.AbilityMods; var copies = new AbilityMod[original.Length];
                for (int index = 0; index < original.Length; index++)
                {
                    var source = original[index]; if (source == null) continue;
                    var copy = (AbilityMod)memberwise.Invoke(source, null);
                    copy.StatusEffects = plan.CopyParams(source.StatusEffects, entry, entry.Modal ?? false);
                    copies[index] = copy; plan.Mods[source] = copy;
                    if (currentMods != null && index < currentMods.Length && currentMods[index] != null) plan.Mods[currentMods[index]] = copy;
                }
                plan.Set(talent, "AbilityMods", copies, copies.Cast<object>().Concat(copies.Where(value => value != null && value.StatusEffects != null)
                    .SelectMany(value => value.StatusEffects).Cast<object>()).ToArray());
                var slot = plan.Changes.LastOrDefault(value => ReferenceEquals(value.After, talent) && value.Slots != null);
                if (slot != null) slot.Graph = new object[] { talent }.Concat(copies.Cast<object>()).Concat(copies.Where(value => value != null && value.StatusEffects != null)
                    .SelectMany(value => value.StatusEffects).Cast<object>()).ToArray();
                foreach (var ability in live)
                {
                    var mods = (List<AbilityMod>)plan.Read(ability, abilityMods); if (mods == null) continue;
                    var replaced = mods.Select(value => value != null && plan.Mods.ContainsKey(value) ? plan.Mods[value] : value).ToList();
                    if (!mods.SequenceEqual(replaced)) plan.Set(ability, abilityMods, replaced, replaced.Cast<object>().ToArray());
                }
            }
            else
            {
                // Talent.Abilities can point at shared prefab assets. Apply its parameter
                // edits to equivalent owned runtime instances, preserving entry scopes.
                // Future instances pass through native Init/InstantiateAbility hooks.
                var templates = talent.Abilities ?? new GenericAbility[0];
                foreach (var ability in live.Where(value => templates.Any(template => template && GenericAbility.NameComparer.Instance.Equals(template, value))))
                {
                    if (entry.StatusEffectMods != null || (entry.Modal ?? false))
                    {
                        var original = plan.Read<StatusEffectParams[]>(ability, "StatusEffects");
                        if (original != null) { var copies = plan.CopyParams(original, entry, entry.Modal ?? false); plan.Set(ability, "StatusEffects", copies, copies.Cast<object>().ToArray()); }
                    }
                    // Rewrite's talent override is intentionally nested under a non-null
                    // StatusEffectMods array, and does not modify attack/runtime overrides.
                    if (entry.StatusEffectMods != null && entry.DurationOverride.HasValue && plan.Read<float>(ability, "DurationOverride") > 0f)
                        plan.Set(ability, "DurationOverride", (float)entry.DurationOverride.Value);
                }
            }
        }
        private static void BindRuntimeEffects(Plan plan, GenericAbility ability)
        {
            var runtime = (BindingList<StatusEffect>)effects.GetValue(ability); if (runtime == null) return;
            foreach (var effect in runtime)
            {
                if (effect == null) continue;
                var parameters = (StatusEffectParams)plan.Read(effect, effectParams); StatusEffectParams replacement;
                if (parameters != null && plan.Params.TryGetValue(parameters, out replacement)) plan.Set(effect, effectParams, replacement, replacement);
            }
        }
        private static CharacterStats.DefenseType ParseDefense(string value)
        {
            switch (value.ToUpperInvariant())
            {
                case "DEFLECT": return CharacterStats.DefenseType.Deflect;
                case "FORTITUDE": return CharacterStats.DefenseType.Fortitude;
                case "REFLEX": return CharacterStats.DefenseType.Reflex;
                case "WILL": return CharacterStats.DefenseType.Will;
                default: return CharacterStats.DefenseType.None;
            }
        }
        private static GenericAbility.CooldownMode ParseUse(string value)
        {
            switch (value.ToUpperInvariant())
            {
                case "PERENCOUNTER": return GenericAbility.CooldownMode.PerEncounter;
                case "PERREST": return GenericAbility.CooldownMode.PerRest;
                case "CHARGED": return GenericAbility.CooldownMode.Charged;
                case "PERSTRONGHOLDTURN": return GenericAbility.CooldownMode.PerStrongholdTurn;
                default: return GenericAbility.CooldownMode.None;
            }
        }
        private static void Refresh(CharacterStats extra)
        {
            if (!JsonModsActive || changing) return;
            if (entries.Length == 0 && owned.Count == 0 && !current.VeilEnabled) return;
            changing = true;
            try
            {
                var plan = BuildPlan(entries, current.InfinityVeil, extra); var before = owned;
                var priorSubscriptions = subscriptions.Select(value => value.Clone()).ToList();
                var eventBefore = CaptureStrongholdEvents();
                var touched = before.Concat(plan.Changes).Where(value => value.Alive)
                    .GroupBy(value => Tuple.Create(value.Target, value.Field, value.Index)).Select(group => group.First())
                    .Select(value => new Lease { Target = value.Target, Field = value.Field, Slots = value.Slots, Index = value.Index,
                        Actor = value.Actor, Before = value.Read() }).ToArray();
                try
                {
                    RestoreOwned();
                    foreach (var change in plan.Changes) if (change.Alive) change.Write(change.After);
                    foreach (var change in plan.Changes) change.Seal();
                    owned = plan.Changes;
                    SyncStrongholdSubscriptions();
                    foreach (var value in plan.Created) privateTalents.Add(value);
                }
                catch (Exception failure)
                {
                    var recovery = new List<Exception>();
                    foreach (var change in touched.Reverse()) try { if (change.Alive) change.Write(change.Before); } catch (Exception error) { recovery.Add(error); }
                    foreach (var row in eventBefore) try { if (row.Key) row.Key.OnAdvanceTurn = row.Value; } catch (Exception error) { recovery.Add(error); }
                    owned = before; subscriptions = priorSubscriptions;
                    foreach (var value in plan.Created) try { if (value) UnityEngine.Object.DestroyImmediate(value); } catch (Exception error) { recovery.Add(error); }
                    if (recovery.Count != 0) { recovery.Insert(0, failure); throw new AggregateException("Ability refresh and recovery failed.", recovery); }
                    throw;
                }
            }
            catch (Exception error) { Report("runtime ability customization", error); }
            finally { changing = false; }
            SafeRetirePrivateTalents();
        }
        private static void Report(string context, Exception error)
        {
            string key = context + ":" + error.GetType().FullName + ":" + error.Message;
            if (reported.Count < 64 && reported.Add(key)) ModMain.FeatureError(context, error);
        }
        private static void CharacterRestoring(CharacterStats __instance) { Refresh(__instance); }
        private static void CharacterRestored(CharacterStats __instance) { Refresh(__instance); }
        private static void AbilityInitializing(GenericAbility __instance, out InitState __state)
        {
            __state = null;
            try
            {
                SafeAbilityRefresh(__instance);
                var subscription = subscriptions.FirstOrDefault(value => ReferenceEquals(value.Ability, __instance));
                if (subscription != null && subscription.Stronghold)
                    __state = new InitState { Subscription = subscription, BeforeCount = HandlerCount(subscription), BeforeOwned = subscription.OwnedCount };
            }
            catch (Exception error) { Report("ability initialization ownership", error); }
        }
        private static void AbilityInitialized(GenericAbility __instance, InitState __state)
        {
            try
            {
                // Native Init adds this same handler when the file selected stronghold-turn
                // cooldown before initialization. Claim only additions observed around that
                // native call; nested Restored/Init callbacks cannot claim the same one twice.
                if (__state != null && __state.Subscription.Stronghold)
                {
                    var subscription = subscriptions.FirstOrDefault(value => ReferenceEquals(value.Ability, __instance));
                    if (subscription != null) subscription.OwnedCount = Math.Max(subscription.OwnedCount,
                        __state.BeforeOwned + Math.Max(0, HandlerCount(subscription) - __state.BeforeCount));
                }
                SafeAbilityRefresh(__instance);
            }
            catch (Exception error) { Report("ability initialization ownership", error); }
        }
        private static void AbilityInstantiated(CharacterStats __instance, GenericAbility __result) { if (__result) Refresh(__instance); }
        private static void AbilityModAdded(GenericAbility __instance) { SafeAbilityRefresh(__instance); }
        private static void TalentPurchased(GameObject __0)
        { try { if (__0) Refresh(__0.GetComponent<CharacterStats>()); } catch (Exception error) { Report("purchased talent customization", error); } }
        private static bool TalentRemoving(GenericTalent __instance, GameObject __0)
        {
            try
            {
                if (!JsonModsActive || !__0) return true;
                var actor = __0.GetComponent<CharacterStats>(); if (!actor) return true;
                var local = actor.ActiveTalents.FirstOrDefault(value => value && !ReferenceEquals(value, __instance)
                    && privateTalents.Contains(value.gameObject) && GenericTalent.NameComparer.Instance.Equals(value, __instance));
                if (!local) return true;
                local.Remove(__0); return false;
            }
            catch (Exception error) { Report("private talent removal", error); return true; }
        }
        private static void TalentRemoved(GameObject __0)
        { try { if (__0) Refresh(__0.GetComponent<CharacterStats>()); } catch (Exception error) { Report("removed talent customization", error); } }
        private static void SafeAbilityRefresh(GenericAbility ability)
        { try { Refresh(Actor(ability)); } catch (Exception error) { Report("ability owner resolution", error); } }
        private static Dictionary<Stronghold, Stronghold.AdvanceTurnDelegate> CaptureStrongholdEvents()
        {
            var result = new Dictionary<Stronghold, Stronghold.AdvanceTurnDelegate>();
            foreach (var value in subscriptions) if (value.Stronghold && !result.ContainsKey(value.Stronghold)) result.Add(value.Stronghold, value.Stronghold.OnAdvanceTurn);
            if (GameState.Stronghold && !result.ContainsKey(GameState.Stronghold)) result.Add(GameState.Stronghold, GameState.Stronghold.OnAdvanceTurn);
            return result;
        }
        private static int HandlerCount(Subscription value)
        { return value.Stronghold && value.Stronghold.OnAdvanceTurn != null ? value.Stronghold.OnAdvanceTurn.GetInvocationList().Count(handler => handler.Equals(value.Handler)) : 0; }
        private static void RemoveSubscription(Subscription value)
        {
            if (value.Stronghold)
                for (int index = 0; index < value.OwnedCount; index++) value.Stronghold.OnAdvanceTurn -= value.Handler;
            value.OwnedCount = 0;
        }
        private static void SyncStrongholdSubscriptions()
        {
            var wanted = owned.Where(value => value.Field != null && value.Field.Name == "CooldownType" && value.Target is GenericAbility
                && (GenericAbility.CooldownMode)value.After == GenericAbility.CooldownMode.PerStrongholdTurn
                && (GenericAbility.CooldownMode)value.Before != GenericAbility.CooldownMode.PerStrongholdTurn && value.Matches())
                .Select(value => (GenericAbility)value.Target).Where(value => value).Distinct().ToArray();
            foreach (var old in subscriptions.ToArray())
                if (!old.Ability || !wanted.Contains(old.Ability) || old.Stronghold != GameState.Stronghold)
                { RemoveSubscription(old); subscriptions.Remove(old); }
            if (!GameState.Stronghold) return;
            foreach (var ability in wanted)
            {
                var value = subscriptions.FirstOrDefault(row => ReferenceEquals(row.Ability, ability));
                if (value == null)
                {
                    value = new Subscription { Ability = ability, Stronghold = GameState.Stronghold,
                        Handler = (Stronghold.AdvanceTurnDelegate)Delegate.CreateDelegate(typeof(Stronghold.AdvanceTurnDelegate), ability, Native(100674050)) };
                    subscriptions.Add(value);
                }
                if ((bool)abilityInitialized.GetValue(ability) && HandlerCount(value) == 0)
                { value.Stronghold.OnAdvanceTurn += value.Handler; value.OwnedCount++; }
            }
        }
        private static void RetirePrivateTalents()
        {
            var referenced = new HashSet<GameObject>(LoadedActors(null).SelectMany(actor => actor.ActiveTalents).Where(value => value).Select(value => value.gameObject));
            foreach (var lease in owned)
            {
                var before = lease.Before as GenericTalent; var after = lease.After as GenericTalent;
                if (before) referenced.Add(before.gameObject); if (after) referenced.Add(after.gameObject);
            }
            foreach (var value in privateTalents.ToArray())
                if (!value || !referenced.Contains(value)) { if (value) UnityEngine.Object.Destroy(value); privateTalents.Remove(value); }
        }
        private static void SafeRetirePrivateTalents()
        { try { RetirePrivateTalents(); } catch (Exception error) { Report("retiring unused private talent copies", error); } }
        private static bool OriginalCaster(CharacterStats.Class value)
        { return value == CharacterStats.Class.Wizard || value == CharacterStats.Class.Priest || value == CharacterStats.Class.Druid || value == CharacterStats.Class.Chanter || value == CharacterStats.Class.Cipher; }
        private static bool RewriteCaster(CharacterStats.Class value)
        { return value == CharacterStats.Class.Wizard || value == CharacterStats.Class.Priest || value == CharacterStats.Class.Druid; }
        private static void AnticlassPredicate(object __instance, GenericAbility __0, ref bool __result)
        {
            try
            {
                if (!Active || current.ToolbarGrouping == AbilityToolbarGrouping.Native) return;
                var stats = (CharacterStats)closureStats.GetValue(__instance); var spell = __0 as GenericSpell;
                if (!stats || !spell) return;
                if (current.ToolbarGrouping == AbilityToolbarGrouping.OriginalAndBlues)
                { if (OriginalCaster(stats.CharacterClass)) __result = false; }
                else __result = spell.MasteryLevel == 0 && spell.StatusEffectGrantingSpell == null
                    && (!RewriteCaster(spell.SpellClass) || !CharacterStats.IsPlayableClass(spell.SpellClass))
                    && !GenericAbility.AbilityTypeIsAnyEquipment(spell.EffectType);
            }
            catch (Exception error) { Report("ability anticlass grouping", error); }
        }
        private static void SpellBar(GenericAbility __0, CharacterStats __1, int __2, ref bool __result)
        {
            try
            {
                if (!Active || current.ToolbarGrouping == AbilityToolbarGrouping.Native || !__0 || !__1 || __0.Passive || __0.MasteryLevel > 0) return;
                var spell = __0 as GenericSpell; if (!spell || spell.StatusEffectGrantingSpell != null
                    || GenericAbility.AbilityTypeIsAnyEquipment(spell.EffectType)) return;
                if (current.ToolbarGrouping == AbilityToolbarGrouping.OriginalAndBlues)
                {
                    if (OriginalCaster(__1.CharacterClass) && spell.SpellClass != __1.CharacterClass && __2 > 0 && spell.SpellLevel == __2) __result = true;
                }
                else if (RewriteCaster(spell.SpellClass) && RewriteCaster(__1.CharacterClass) && spell.SpellLevel == __2)
                {
                    if (spell.SpellClass != CharacterStats.Class.Wizard || spell.WhyNotReady != GenericAbility.NotReadyValue.NotInGrimoire) __result = true;
                }
            }
            catch (Exception error) { Report("ability level grouping", error); }
        }
        private static void ChanterCombatStarted(ChanterTrait __instance)
        {
            try
            {
                if (Active && current.ChanterCombatStartMaxPhrases && __instance) __instance.PhraseCount = __instance.PhraseCountMax;
            }
            catch (Exception error) { Report("chanter combat-start phrases", error); }
        }
        public static void CreateEmptyTemplate(AbilitySettings settings)
        {
            if (!initialized) throw new InvalidOperationException("Ability features have not been initialized.");
            settings.Validate();
            string selectedPath = settings.SelectedDataFile;
            if (!selectedPath.Replace('\\', '/').StartsWith("Custom/", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Create editable ability templates inside Custom/.");
            string template = settings.UsesLegacyAttackXml
                ? "<AbilityActionData>\n  <AbilityChanges />\n  <AbilityExports />\n  <ExportAll>false</ExportAll>\n</AbilityActionData>\n"
                : "{\"moddedAbilities\":[]}\n";
            byte[] bytes = AbilityModFile.Encode(template);
            ConfinedFile.CreateNew(modRoot, selectedPath, stream => stream.Write(bytes, 0, bytes.Length));
            notice = Loc.Format("ui.created-empty-ability-template-0", (object)(selectedPath));
        }
        public static void DrawUI(Action<AbilitySettings> configure)
        {
            if (configure == null || ModMain.Preferences == null) return;
            Toggle(configure, "Mind Wave preview on the target (experimental)",
                ModMain.Preferences.Abilities.MindWavePreview, (value, on) => value.MindWavePreview = on);
            if (ModMain.Preferences.Abilities.MindWavePreview)
            {
                GUILayout.Label(WatcherCommunity.Status);
                GUILayout.Label("Experimental targeting guide. Actual hits still depend on the game.");
            }
            var draft = ModMain.Preferences.Abilities.Clone();
            RecoveryMenu(draft, configure);
            ModMain.DrawChoice("Spell toolbar grouping", (int)draft.ToolbarGrouping,
                new[] { "Native class groups", "Original / Blues caster groups", "Rewrite druid / priest / wizard groups" }, choice => {
                    var value = ModMain.Preferences.Abilities.Clone(); value.ToolbarGrouping = (AbilityToolbarGrouping)choice; configure(value);
                }, 1401);
            GUILayout.Label(Loc.Get("ui.original-blues-routes-cross-class-spells-into-the-level-ba"));
            Toggle(configure, "Chanter: start combat with maximum invocation phrases", draft.ChanterCombatStartMaxPhrases, (value, enabled) => value.ChanterCombatStartMaxPhrases = enabled);
            GUILayout.Label(Loc.Get("ui.blues-behavior-after-native-combat-start-setup-grant-enoug"));
            showFiles = OptionsGui.Toggle(showFiles, "Advanced file customization (optional)");
            if (!showFiles && !draft.EnableAbilityMods) return;
            ModMain.DrawChoice("Ability file format", (int)draft.AbilityModsFormat, new[] { "Rewrite ability / talent JSON", "BluesKutya attack XML" }, choice =>
            {
                var value = ModMain.Preferences.Abilities.Clone();
                value.AbilityModsFormat = (AbilityModsFormat)choice;
                configure(value);
            }, 1402);
            ReviewAbilityFile(draft,configure);
            if (displayedPath != draft.SelectedDataFile) { displayedPath = draft.SelectedDataFile; pathEdit = displayedPath; }
            GUILayout.BeginHorizontal(); GUILayout.Label(Loc.Get("ui.ability-file"), GUILayout.Width(190)); pathEdit = OptionsGui.PathField("Ability file path", pathEdit ?? "", GUILayout.MinWidth(250));
            if (OptionsGui.Button("Use path", GUILayout.Width(95))) { var value = ModMain.Preferences.Abilities.Clone(); value.SelectedDataFile = pathEdit; configure(value); }
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (OptionsGui.Button("Create empty template")) try { CreateEmptyTemplate(ModMain.Preferences.Abilities); } catch (Exception error) { notice = error.Message; Report("ability template", error); }
            bool priorEnabled = GUI.enabled;
            GUI.enabled = priorEnabled && Active && ModMain.Preferences.Abilities.EnableAbilityMods;
            try { if (OptionsGui.Button("Reload file and apply")) try { ReloadAndApply(); } catch (Exception error) { notice = error.Message; Report("ability reload", error); } }
            finally { GUI.enabled = priorEnabled; }
            GUILayout.EndHorizontal();
            GUILayout.Label(Loc.Text(notice));
            if (draft.UsesLegacyAttackXml)
            {
                GUILayout.Label(Loc.Get("ui.xml-matches-exact-attack-prefab-names-named-and-all-attack"));
                GUILayout.Label(Loc.Get("ui.a-valid-file-is-required-to-switch-formats-while-enabled-d"));
                return;
            }
            GUILayout.Label(Loc.Get("ui.the-complete-rewrite-schema-uses-localized-ability-talent"));
            GUILayout.Label(Loc.Get("ui.edits-use-private-runtime-parameter-copies-shared-talent-a"));
            GUILayout.Label(Loc.Get("ui.file-limits-1-mib-1000-named-entries-256-positional-effect"));
        }
        private static void Toggle(Action<AbilitySettings> configure, string label, bool selected, Action<AbilitySettings, bool> change)
        {
            bool value = OptionsGui.Toggle(selected, label);
            if (value != selected) { var draft = ModMain.Preferences.Abilities.Clone(); change(draft, value); configure(draft); }
        }
    }
}
