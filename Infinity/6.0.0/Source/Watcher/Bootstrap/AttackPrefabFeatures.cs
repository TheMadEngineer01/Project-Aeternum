using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static class AttackPrefabFeatures
    {
        internal const string Owner = "NewIEMod.AttackPrefabs";
        private static readonly MethodInfo CloneFields = typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly object ProcessedMarker = new object();
        private static readonly string[] DamageCaches = { "IsTactical", "AdjustedMinimum", "AdjustedMaximum" };
        private static readonly string[] StatusCaches = { "<IsCleanedUp>k__BackingField", "<MergedValue>k__BackingField" };
        private static OwnedPatchSet hooks;
        private static FieldInfo wasTactical;
        private static Action<string> log;
        private static int gameThread, editsSinceCleanup;
        private static ConditionalWeakTable<AttackBase, object> processed = new ConditionalWeakTable<AttackBase, object>();
        private static ConditionalWeakTable<AttackBase, List<AttackPrefabPatch>> accepted = new ConditionalWeakTable<AttackBase, List<AttackPrefabPatch>>();
        private static readonly HashSet<string> outputs = new HashSet<string>(StringComparer.Ordinal);
        private static readonly HashSet<string> warnings = new HashSet<string>(StringComparer.Ordinal);
        private static readonly List<Edit> owned = new List<Edit>();

        private sealed class Edit
        {
            internal AttackBase Target;
            internal Action Apply;
            internal Action Restore;
        }

        internal static AttackPrefabData Data { get; private set; }
        internal static bool Active { get { return Data != null && hooks != null && hooks.Active; } }
        internal static int OwnedCount { get { return owned.Count(edit => IsLive(edit.Target)); } }

        internal static void Initialize(Action<string> logger)
        {
            if (Active || owned.Count != 0) throw new InvalidOperationException("Remove attack-prefab customization before initialization.");
            gameThread = Thread.CurrentThread.ManagedThreadId;
            log = logger;
            var load = Native(100679139, typeof(GameResources), "LoadPrefab",
                "F4979E498B167AF9BEAF9196CB768106E8E7E7994549ABB90DF5BA455CC7D049", typeof(UnityEngine.Object),
                typeof(string), typeof(string), typeof(Type), typeof(bool));
            var asyncLoad = Native(100679146, typeof(GameResources), "LoadPrefabFromAsyncRequest",
                "9A2086D79A11490E8D6DB57198BBC63FDCD6470E43FEFF4A019BCED7F6705816", typeof(UnityEngine.Object),
                typeof(string), typeof(AssetBundleRequest), typeof(Type), typeof(bool));
            var start = Native(100663799, typeof(AttackBase), "Start",
                "42C5E44DD2EBB7A9ACF19BD166C2EBE825B48BDA7C165C15606E0F33AF8D2F46", typeof(void));
            var areaImpact = Native(100663751, typeof(AttackAOE), "OnImpactShared",
                "187365BAD6B84E4A16D971B192C7F077363B36131635C4C0778EACD026F111C9", typeof(void),
                typeof(GameObject), typeof(Vector3), typeof(GameObject));
            var directImpact = Native(100663864, typeof(AttackBase), "OnImpact",
                "57BCDDDA96951AF1C3595954BAD45EAE53CE466C1C455C2B5150D38CB3430773", typeof(void),
                typeof(GameObject), typeof(GameObject), typeof(bool));
            var bounce = Native(100664076, typeof(AttackRanged), "CheckBouncing",
                "CC90697EE9EAAD353E10D46CFA60BF94A37A88BC15FDE4D756AE21851252DE2C", typeof(void), typeof(GameObject), typeof(Vector3));
            var onHitEffect = Native(100674907, typeof(StatusEffect), "WhenHits",
                "357BAD1D8C4D01D45A038FAFF85CB1D629CC3DBB4E62A9448E6BA2698B9FBBEF", typeof(void),
                typeof(GameObject), typeof(GameObject), typeof(DamageInfo));
            Native(100664176, typeof(DamagePacket), "CheckCombatMode",
                "38957EA24C72563AF00B57A84DA9F714BCAC90FBF053FB03E565193D04388073", typeof(void));
            wasTactical = typeof(DamagePacket).GetField("IsTactical", BindingFlags.Instance | BindingFlags.NonPublic);
            if (wasTactical == null || wasTactical.MetadataToken != Compatibility.RuntimeToken(wasTactical.Module, 67109357)
                || wasTactical.FieldType != typeof(bool))
                throw new InvalidOperationException("Unsupported attack damage cache.");
            const BindingFlags lookup = BindingFlags.Static | BindingFlags.NonPublic;
            var result = typeof(AttackPrefabFeatures).GetMethod(nameof(ObserveResult), lookup);
            var spawned = typeof(AttackPrefabFeatures).GetMethod(nameof(ObserveNativeExtraClone), lookup);
            hooks = new OwnedPatchSet(Owner, new PatchBinding(load, postfix: result), new PatchBinding(asyncLoad, postfix: result),
                new PatchBinding(start, prefix: typeof(AttackPrefabFeatures).GetMethod(nameof(BeforeStart), lookup)),
                new PatchBinding(areaImpact, transpiler: spawned), new PatchBinding(directImpact, transpiler: spawned),
                new PatchBinding(bounce, transpiler: spawned), new PatchBinding(onHitEffect, transpiler: spawned));
        }

        private static MethodInfo Native(int token, Type type, string name, string hash, Type result, params Type[] parameters)
        {
            var module = typeof(AttackBase).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (!Compatibility.IsSupportedModule(module) || method == null || method.DeclaringType != type || method.Name != name
                || method.IsGenericMethod || method.ReturnType != result || method.IsStatic != (type == typeof(GameResources))
                || !method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(parameters) || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported attack-prefab target " + type.Name + "." + name + ".");
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "")
                    != Compatibility.RuntimeHash(method, hash))
                    throw new InvalidOperationException("Unsupported attack-prefab method body " + type.Name + "." + name + ".");
            return method;
        }

        internal static void Configure(AttackPrefabData data)
        {
            if (data == null)
            {
                // Stop observations before restoring edits or clearing the tracking tables.
                if (hooks != null) hooks.Disable();
                Data = null;
                for (int index = owned.Count - 1; index >= 0; index--)
                    if (IsLive(owned[index].Target)) owned[index].Restore();
                owned.Clear();
                editsSinceCleanup = 0;
                processed = new ConditionalWeakTable<AttackBase, object>();
                accepted = new ConditionalWeakTable<AttackBase, List<AttackPrefabPatch>>();
                outputs.Clear();
                warnings.Clear();
                return;
            }
            if (Data != null) throw new InvalidOperationException("Clear the previous attack-prefab file before applying another.");
            hooks.Enable();
            Data = data;
            try { RefreshWorld(); }
            catch (Exception failure)
            {
                try { Configure(null); }
                catch (Exception rollback) { throw new AggregateException("Attack-prefab configuration and recovery failed.", failure, rollback); }
                throw;
            }
        }

        internal static void RefreshWorld()
        {
            if (!CanObserve()) return;
            owned.RemoveAll(edit => !IsLive(edit.Target));
            foreach (var attack in Resources.FindObjectsOfTypeAll<AttackBase>())
                if (IsLive(attack)) SafelyObserve(attack);
        }

        private static bool CanObserve() { return Active && Thread.CurrentThread.ManagedThreadId == gameThread; }
        private static bool IsLive(AttackBase attack) { return attack && attack.gameObject.scene.IsValid(); }

        private static void ObserveResult(UnityEngine.Object __result)
        {
            if (!CanObserve()) return;
            var gameObject = __result as GameObject;
            SafelyObserve(gameObject ? gameObject.GetComponent<AttackBase>() : __result as AttackBase);
        }

        private static void BeforeStart(AttackBase __instance)
        {
            if (CanObserve() && IsLive(__instance)) SafelyObserve(__instance);
        }

        private static IEnumerable<CodeInstruction> ObserveNativeExtraClone(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToList();
            var sites = Enumerable.Range(1, code.Count - 2).Where(index =>
            {
                var field = code[index - 1].operand as FieldInfo;
                var method = code[index].operand as MethodInfo;
                return code[index - 1].opcode == OpCodes.Ldfld && field != null && field.DeclaringType == typeof(AttackBase)
                    && field.MetadataToken == Compatibility.RuntimeToken(field.Module, 67109098) && code[index].opcode == OpCodes.Call && method != null
                    && method.DeclaringType == typeof(UnityEngine.Object) && method.Name == "Instantiate"
                    && method.IsGenericMethod && method.ReturnType == typeof(AttackAOE)
                    && method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(new[] { typeof(AttackAOE) })
                    && code[index + 1].opcode == OpCodes.Dup && code[index + 1].labels.Count == 0 && code[index + 1].blocks.Count == 0;
            }).ToArray();
            if (sites.Length != 1) throw new InvalidOperationException("Native ExtraAOE clone site differs in " + __originalMethod + ".");
            string adapter = __originalMethod.DeclaringType == typeof(StatusEffect) ? nameof(ObserveEffectExtraClone) : nameof(ObserveAttackExtraClone);
            code.InsertRange(sites[0] + 1, new[] { new CodeInstruction(OpCodes.Dup), new CodeInstruction(OpCodes.Ldarg_0),
                new CodeInstruction(OpCodes.Call, typeof(AttackPrefabFeatures).GetMethod(adapter, BindingFlags.Static | BindingFlags.NonPublic)) });
            return code;
        }

        private static void ObserveEffectExtraClone(AttackAOE clone, StatusEffect effect)
        {
            if (CanObserve()) ObserveExtraClone(clone, effect?.Params?.AttackPrefab, true);
        }

        private static void ObserveAttackExtraClone(AttackAOE clone, AttackBase parent)
        {
            ObserveExtraClone(clone, parent, false);
        }

        private static void ObserveExtraClone(AttackAOE clone, AttackBase parent, bool assetBackedStatusEffect)
        {
            if (!CanObserve() || !parent || !IsLive(clone) || !parent.ExtraAOE || clone == parent.ExtraAOE) return;
            try
            {
                // The native call just created this instance. Parent hit and target gates have
                // already passed. Leave the source reference and the native impact sequence alone.
                var overlays = AcceptedParentPatches(parent, assetBackedStatusEffect).Where(patch => patch.ExtraAOE != null)
                    .Select(patch => patch.ExtraAOE).ToArray();
                Observe(clone, overlays);
            }
            catch (Exception error) { Warn(clone.name, error.Message); }
        }

        private static IEnumerable<AttackPrefabPatch> AcceptedParentPatches(AttackBase parent, bool assetBackedStatusEffect)
        {
            if (IsLive(parent))
            {
                List<AttackPrefabPatch> committed;
                return accepted.TryGetValue(parent, out committed) ? committed : Enumerable.Empty<AttackPrefabPatch>();
            }
            AttackPrefabPatch patch;
            if (!assetBackedStatusEffect || !Data.TryGetPatch(parent.name, out patch) || patch.ExtraAOE == null)
                return Enumerable.Empty<AttackPrefabPatch>();
            try
            {
                // The effect may consume a cached attack with no live parent. Validate its
                // shape against the file without writing to the source or any referenced child.
                Plan(parent, patch, new List<Edit>(), new List<KeyValuePair<AttackBase, AttackPrefabPatch>>(), parent.name, false);
                return new[] { patch };
            }
            catch (Exception error)
            {
                Warn(parent.name, error.Message);
                return Enumerable.Empty<AttackPrefabPatch>();
            }
        }

        private static void SafelyObserve(AttackBase attack)
        {
            if (!attack) return;
            try { Observe(attack); }
            catch (Exception error) { Warn(attack.name, error.Message); }
        }

        private static void Observe(AttackBase attack, IEnumerable<AttackPrefabPatch> overlays = null)
        {
            var name = attack.name;
            bool live = IsLive(attack);
            object marker;
            if (live && processed.TryGetValue(attack, out marker)) return;
            if (live) processed.Add(attack, ProcessedMarker);
            if (String.IsNullOrEmpty(name)) return;
            const string cloneSuffix = "(Clone)";
            string displayName = name.EndsWith(cloneSuffix, StringComparison.Ordinal)
                ? name.Substring(0, name.Length - cloneSuffix.Length) : name;
            bool export = Data.ShouldExport(name) && outputs.Add((live ? "live:" : "asset:") + displayName);
            if (export) Export(attack, displayName, live ? "live before" : "asset");
            if (!live) return;
            var patches = new List<AttackPrefabPatch>();
            AttackPrefabPatch direct;
            if (Data.TryGetPatch(name, out direct)) patches.Add(direct);
            if (overlays != null) patches.AddRange(overlays);
            if (patches.Count == 0) return;

            var applied = new List<Edit>();
            var contexts = new List<KeyValuePair<AttackBase, AttackPrefabPatch>>();
            try
            {
                foreach (var patch in patches)
                {
                    var edits = new List<Edit>();
                    Plan(attack, patch, edits, contexts, displayName);
                    foreach (var edit in edits)
                    {
                        edit.Apply();
                        applied.Add(edit);
                    }
                }
            }
            catch
            {
                RestoreFields(applied);
                throw;
            }
            accepted.GetOrCreateValue(attack).AddRange(patches);
            foreach (var context in contexts) accepted.GetOrCreateValue(context.Key).Add(context.Value);
            owned.AddRange(applied);
            editsSinceCleanup += applied.Count;
            if (editsSinceCleanup >= 128)
            {
                owned.RemoveAll(edit => !IsLive(edit.Target));
                editsSinceCleanup = 0;
            }
            if (export && applied.Count != 0) Export(attack, displayName, "live after");
        }

        private static void Plan(AttackBase attack, AttackPrefabPatch patch, List<Edit> edits,
            List<KeyValuePair<AttackBase, AttackPrefabPatch>> contexts, string rootName, bool followOwnedChildren = true)
        {
            if (patch.Accuracy.HasValue) Value(edits, attack, () => attack.AccuracyBonus, value => attack.AccuracyBonus = value, patch.Accuracy.Value);
            if (patch.Range.HasValue) Value(edits, attack, () => attack.AttackDistance, value => attack.AttackDistance = value, Mathf.Max(0.1f, patch.Range.Value));
            if (patch.DTBypass.HasValue) Value(edits, attack, () => attack.DTBypass, value => attack.DTBypass = value, patch.DTBypass.Value);
            if (patch.Speed != null) Value(edits, attack, () => attack.AttackSpeed, value => attack.AttackSpeed = value,
                (AttackBase.AttackSpeedType)Enum.Parse(typeof(AttackBase.AttackSpeedType), patch.Speed));
            if (patch.DefendedBy != null)
            {
                if (patch.DefendedBy == "Count") throw new InvalidOperationException("Count is a defense enum sentinel.");
                Value(edits, attack, () => attack.DefendedBy, value => attack.DefendedBy = value,
                    (CharacterStats.DefenseType)Enum.Parse(typeof(CharacterStats.DefenseType), patch.DefendedBy));
            }
            if (patch.BlastRadius.HasValue || patch.BlastAngle.HasValue)
            {
                var area = attack as AttackAOE;
                if (!area) throw new InvalidOperationException("Blast geometry requires a native area attack.");
                if (patch.BlastRadius.HasValue) Value(edits, attack, () => area.BlastRadius, value => area.BlastRadius = value, patch.BlastRadius.Value);
                if (patch.BlastAngle.HasValue) Value(edits, attack, () => area.DamageAngleDegrees, value => area.DamageAngleDegrees = value, patch.BlastAngle.Value);
            }
            if (patch.MinDamage.HasValue || patch.MaxDamage.HasValue || patch.DamageType != null) PlanDamage(attack, patch, edits);
            if (patch.StatusEffectChanges.Count != 0) PlanEffects(attack, patch, edits);
            if (patch.AfflictionChanges.Count != 0) PlanAfflictions(attack, patch, edits);
            if (patch.ExtraAOE == null || !followOwnedChildren) return;
            var child = attack.ExtraAOE;
            if (!child)
            {
                Warn(rootName, "There is no native ExtraAOE reference. Other edits remain eligible.");
                return;
            }
            // Non-owned references are eligible only once a supported native call clones them.
            if (!IsLive(child) || child.gameObject.scene != attack.gameObject.scene
                || child.transform == attack.transform || !child.transform.IsChildOf(attack.transform)) return;
            SafelyObserve(child);
            contexts.Add(new KeyValuePair<AttackBase, AttackPrefabPatch>(child, patch.ExtraAOE));
            Plan(child, patch.ExtraAOE, edits, contexts, rootName);
        }

        private static void PlanDamage(AttackBase attack, AttackPrefabPatch patch, List<Edit> edits)
        {
            var original = attack.DamageData;
            var copy = Copy(original, "DamageData");
            var fields = new List<Edit>();
            if (patch.MinDamage.HasValue) Value(fields, attack, () => copy.Minimum, value => copy.Minimum = value, patch.MinDamage.Value);
            if (patch.MaxDamage.HasValue) Value(fields, attack, () => copy.Maximum, value => copy.Maximum = value, patch.MaxDamage.Value);
            if (patch.DamageType != null)
            {
                if (patch.DamageType == "Count") throw new InvalidOperationException("Count is a damage enum sentinel.");
                Value(fields, attack, () => copy.Type, value => copy.Type = value,
                    (DamagePacket.DamageType)Enum.Parse(typeof(DamagePacket.DamageType), patch.DamageType));
            }
            foreach (var field in fields) field.Apply();
            if ((patch.MinDamage.HasValue || patch.MaxDamage.HasValue) && copy.Minimum > copy.Maximum)
                throw new InvalidOperationException("Minimum damage exceeds maximum damage.");
            AdjustDamage(copy);
            Swap(edits, attack, () => attack.DamageData, value => attack.DamageData = value, original, copy, SameFields(copy, DamageCaches),
                () => { RestoreFields(fields); AdjustDamage(copy); });
        }

        private static void AdjustDamage(DamagePacket copy)
        {
            // Tactical-mode recalculation short-circuits while the copied cache is marked current.
            wasTactical.SetValue(copy, false);
            copy.CheckCombatMode();
        }

        private static void PlanEffects(AttackBase attack, AttackPrefabPatch patch, List<Edit> edits)
        {
            var original = attack.StatusEffects;
            var copy = PrivateCopies(original);
            var restorers = new List<Action>();
            foreach (var group in patch.StatusEffectChanges.GroupBy(change => change.Index))
            {
                var effect = At(copy, group.Key, "status effect");
                var fields = new List<Edit>();
                // Repeated legacy edits at one index use the last specified value for each field.
                float? duration = group.LastOrDefault(change => change.Duration.HasValue)?.Duration;
                float? magnitude = group.LastOrDefault(change => change.Magnitude.HasValue)?.Magnitude;
                if (duration.HasValue) Value(fields, attack, () => effect.Duration, value => effect.Duration = value, duration.Value);
                if (magnitude.HasValue) Value(fields, attack, () => effect.Value, value => effect.Value = value, magnitude.Value);
                foreach (var field in fields) field.Apply();
                restorers.Add(() => { if (copy.Any(item => ReferenceEquals(effect, item))) RestoreFields(fields); });
            }
            Swap(edits, attack, () => attack.StatusEffects, value => attack.StatusEffects = value, original, copy,
                SameList(copy, StatusCaches), () => restorers.ForEach(restore => restore()));
        }

        private static void PlanAfflictions(AttackBase attack, AttackPrefabPatch patch, List<Edit> edits)
        {
            var original = attack.Afflictions;
            var copy = PrivateCopies(original);
            var restorers = new List<Action>();
            foreach (var group in patch.AfflictionChanges.GroupBy(change => change.Index))
            {
                var effect = At(copy, group.Key, "affliction");
                var fields = new List<Edit>();
                Value(fields, attack, () => effect.Duration, value => effect.Duration = value, group.Last().Duration);
                foreach (var field in fields) field.Apply();
                restorers.Add(() => { if (copy.Any(item => ReferenceEquals(effect, item))) RestoreFields(fields); });
            }
            Swap(edits, attack, () => attack.Afflictions, value => attack.Afflictions = value, original, copy,
                SameList(copy), () => restorers.ForEach(restore => restore()));
        }

        private static T At<T>(List<T> values, int index, string label) where T : class
        {
            if (values == null || index >= values.Count || values[index] == null)
                throw new InvalidOperationException("No native " + label + " at index " + index + ".");
            return values[index];
        }

        private static T Copy<T>(T value, string label) where T : class
        {
            if (value == null) throw new InvalidOperationException("No native " + label + " to customize.");
            return (T)CloneFields.Invoke(value, null);
        }

        private static List<T> PrivateCopies<T>(List<T> source) where T : class
        {
            return source?.Select(value => value == null ? null : (T)CloneFields.Invoke(value, null)).ToList();
        }

        private static Func<bool> SameList<T>(List<T> copy, params string[] ignored) where T : class
        {
            var items = copy.ToArray();
            var snapshots = items.Where(value => value != null).Select(value => SameFields(value, ignored)).ToArray();
            return () => copy.Count == items.Length && copy.Zip(items, (left, right) => ReferenceEquals(left, right)).All(same => same)
                && snapshots.All(same => same());
        }

        private static Func<bool> SameFields(object copy, params string[] ignored)
        {
            var fields = copy.GetType().GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .Where(field => !ignored.Contains(field.Name, StringComparer.Ordinal)).ToArray();
            var values = fields.Select(field => field.GetValue(copy)).ToArray();
            return () => fields.Select((field, index) => field.FieldType.IsValueType
                ? Equals(field.GetValue(copy), values[index]) : ReferenceEquals(field.GetValue(copy), values[index])).All(same => same);
        }

        private static void RestoreFields(List<Edit> fields)
        {
            for (int index = fields.Count - 1; index >= 0; index--) fields[index].Restore();
        }

        private static void Value<T>(List<Edit> edits, AttackBase attack, Func<T> read, Action<T> write, T after)
        {
            T before = read();
            if (EqualityComparer<T>.Default.Equals(before, after)) return;
            edits.Add(new Edit { Target = attack, Apply = () => write(after), Restore = () => {
                if (EqualityComparer<T>.Default.Equals(read(), after)) write(before);
            } });
        }

        private static void Swap<T>(List<Edit> edits, AttackBase attack, Func<T> read, Action<T> write, T before, T after,
            Func<bool> pristine, Action restoreFields) where T : class
        {
            edits.Add(new Edit { Target = attack, Apply = () => write(after), Restore = () => {
                if (!ReferenceEquals(read(), after)) return;
                if (pristine()) write(before);
                else restoreFields();
            } });
        }

        private static void Warn(string attack, string message)
        {
            string text = attack + ": " + message;
            if (warnings.Add(text)) log?.Invoke("Legacy attack XML skipped part or all of " + text);
        }

        private static void Export(AttackBase attack, string name, string state)
        {
            if (log == null) return;
            var text = new StringBuilder("Legacy attack XML ").Append(state).Append(" [").Append(name).Append(']');
            AppendAttack(text, attack, 0);
            log(text.ToString());
        }

        private static void AppendAttack(StringBuilder text, AttackBase attack, int depth)
        {
            if (!attack || depth > AttackPrefabFile.MaximumNestedAreas) return;
            var damage = attack.DamageData;
            if (damage != null) text.Append(" Damage=").Append(damage.Minimum).Append("–").Append(damage.Maximum).Append('/').Append(damage.Type);
            text.Append(" Accuracy=").Append(attack.AccuracyBonus).Append(" Range=").Append(attack.AttackDistance)
                .Append(" DTBypass=").Append(attack.DTBypass).Append(" Speed=").Append(attack.AttackSpeed)
                .Append(" Push=").Append(attack.PushDistance).Append(" DefendedBy=").Append(attack.DefendedBy);
            var area = attack as AttackAOE;
            if (area) text.Append(" BlastRadius=").Append(area.BlastRadius).Append(" BlastAngle=").Append(area.DamageAngleDegrees);
            if (attack.StatusEffects != null)
                for (int index = 0; index < Math.Min(attack.StatusEffects.Count, AttackPrefabFile.MaximumEffects); index++)
                {
                    var effect = attack.StatusEffects[index];
                    if (effect != null) text.Append(" StatusEffect[").Append(index).Append("]=").Append(effect.AffectsStat)
                        .Append('/').Append(effect.Duration).Append('/').Append(effect.Value);
                }
            if (attack.Afflictions != null)
                for (int index = 0; index < Math.Min(attack.Afflictions.Count, AttackPrefabFile.MaximumEffects); index++)
                {
                    var effect = attack.Afflictions[index];
                    if (effect != null) text.Append(" Affliction[").Append(index).Append("]=")
                        .Append(effect.AfflictionPrefab ? effect.AfflictionPrefab.name : "").Append('/').Append(effect.Duration);
                }
            if (attack.ExtraAOE)
            {
                text.Append(" ExtraAOE{");
                AppendAttack(text, attack.ExtraAOE, depth + 1);
                text.Append('}');
            }
        }
    }
}
