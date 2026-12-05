using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static class SpellFeatures
    {
        public const string ResourceOwner = "NewIEMod.Spells.Resources";
        public const string FocusOwner = "NewIEMod.Spells.Focus";
        public const string IntellectOwner = "NewIEMod.Spells.IntellectSlots";
        public const int ResourcePatchCount = 13, FocusPatchCount = 14, IntellectPatchCount = 5;
        private static OwnedPatchSet resources, focus, intellect;
        private static SpellSettings current = new SpellSettings();
        private static FieldInfo ownerStats;
        private static MethodInfo nativeLookup, nativeCapacity, nativeTableCapacity, nativeBase, nativeStarting, nativeMaximum, nativeStatsMaximum, nativeReset;
        private static bool initialized;
        private static FieldInfo displayedStats;
        private sealed class MasteryStage
        {
            internal int Cap;
            internal WeakReference Stats;
        }
        private sealed class MasteryLedger
        {
            internal WeakReference Manager;
            internal WeakReference Stats;
            internal int EndingLevel;
            internal List<UICharacterCreationManager.AbilitySelectionState> List;
            internal UICharacterCreationManager.AbilitySelectionState[] Original, Applied;
        }
        private sealed class MasteryBefore
        {
            internal UICharacterCreationManager.AbilitySelectionState[] States;
        }
        private static readonly List<MasteryLedger> masteryLedgers = new List<MasteryLedger>();
        private static ConditionalWeakTable<UICharacterCreationManager.AbilitySelectionState, MasteryStage> masteryStages
            = new ConditionalWeakTable<UICharacterCreationManager.AbilitySelectionState, MasteryStage>();
        public static bool ResourceActive { get { return resources != null && resources.Active; } }
        public static bool FocusActive { get { return focus != null && focus.Active; } }
        public static bool IntellectActive { get { return intellect != null && intellect.Active; } }
        public static bool IsApplied { get { return ResourceActive || FocusActive || IntellectActive; } }
        public static SpellSettings Current { get { return current.Clone(); } }

        public static void Initialize(string modPath)
        {
            if (IsApplied) throw new InvalidOperationException("Spell owners must be removed before initialization.");
            if (String.IsNullOrWhiteSpace(modPath)) throw new ArgumentException("A mod folder is required.");
            foreach (int token in contracts.Keys) Native(token);
            ownerStats = typeof(GenericAbility).GetField("m_ownerStats", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (ownerStats == null || ownerStats.MetadataToken != Compatibility.RuntimeToken(ownerStats.Module, 67116477)
                || ownerStats.FieldType != typeof(CharacterStats)
                || Grimoire.MaxSpellLevel != SpellPolicy.SpellTierCount)
                throw new InvalidOperationException("Unsupported native spell owner or tier contract.");
            nativeLookup = Native(100674322); nativeCapacity = Native(100674317); nativeTableCapacity = Native(100674321);
            nativeBase = Native(100673870); nativeStarting = Native(100673871); nativeMaximum = Native(100673872);
            nativeStatsMaximum = Native(100664710); nativeReset = Native(100673866);
            displayedStats = Native(100685324).DeclaringType.GetField("targetStats", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (displayedStats == null || displayedStats.FieldType != typeof(CharacterStats))
                throw new InvalidOperationException("Unsupported native displayed mastery context.");
            resources = new OwnedPatchSet(ResourceOwner,
                new PatchBinding(nativeLookup, postfix: Patch("MasteryThreshold")),
                new PatchBinding(Native(100674318), postfix: Patch("CasterThreshold")),
                new PatchBinding(Native(100674320), postfix: Patch("LevelTrigger")),
                new PatchBinding(Native(100685309), transpiler: Patch("MasteryConsumer")),
                new PatchBinding(Native(100669343), prefix: Patch("BeforeMasteryStates"), postfix: Patch("AfterMasteryStates")),
                new PatchBinding(Native(100685324), postfix: Patch("DisplayedMastery")),
                new PatchBinding(Native(100669321), prefix: Patch("MasteryClick"), postfix: Patch("AfterMasteryClick")),
                new PatchBinding(Native(100669351), prefix: Patch("MasteryManagerDestroyed")),
                new PatchBinding(Native(100664522), postfix: Patch("RecoverCombatTiers")),
                new PatchBinding(Native(100674119), prefix: Patch("BeforeSpellCooldown"), postfix: Patch("AfterSpellCooldown")));
            var focusBindings = new List<PatchBinding> {
                new PatchBinding(nativeBase, postfix: Patch("BaseFocus")),
                new PatchBinding(nativeStarting, postfix: Patch("StartingFocus"), transpiler: Patch("FocusConsumer")),
                new PatchBinding(nativeMaximum, postfix: Patch("MaximumFocus"), transpiler: Patch("FocusConsumer")) };
            foreach (int token in new[] { 100673866, 100673869, 100664710, 100664530, 100674526, 100673853, 100673855, 100673861, 100673862 })
                focusBindings.Add(new PatchBinding(Native(token), transpiler: Patch("FocusConsumer")));
            focus = new OwnedPatchSet(FocusOwner, focusBindings.ToArray());
            var intellectBindings = new List<PatchBinding> { new PatchBinding(nativeCapacity, postfix: Patch("BonusSlots")) };
            foreach (int token in new[] { 100666989, 100674118, 100674122, 100674319 })
                intellectBindings.Add(new PatchBinding(Native(token), transpiler: Patch("CapacityConsumer")));
            intellect = new OwnedPatchSet(IntellectOwner, intellectBindings.ToArray());
            current = new SpellSettings(); initialized = true;
        }
        public static void Configure(SpellSettings value, bool active)
        {
            if (!initialized) throw new InvalidOperationException("Spell features have not been initialized.");
            if (value == null) throw new ArgumentNullException("value");
            value.Validate();
            var previous = current;
            var selected = active ? value.Clone() : new SpellSettings();
            bool changedResource = previous.ResourceMode != selected.ResourceMode || previous.EncounterSchedule != selected.EncounterSchedule;
            PruneMasteryLedgers();
            // Ownership conflict refusal occurs before any selected settings or patch owner changes.
            if (changedResource) RestoreMasteryLedgers(true);
            try
            {
                current = selected; Install(current);
                if (changedResource) PlanOpenMasteryStates();
            }
            catch (Exception transition)
            {
                RestoreMasteryLedgers(false);
                current = previous;
                try { Install(previous); PlanOpenMasteryStates(); }
                catch (Exception rollback) { throw new AggregateException("Spell policy transition and rollback failed.", transition, rollback); }
                throw;
            }
        }
        private static void Install(SpellSettings value)
        {
            if (value.ResourceMode == SpellResourceMode.GameDefault) resources.Disable(); else resources.Enable();
            if (value.FocusMode == CipherFocusMode.GameDefault) focus.Disable(); else focus.Enable();
            if (value.IntellectSlots == IntellectSpellSlotMode.GameDefault) intellect.Disable(); else intellect.Enable();
        }
        public static void Remove()
        {
            if (!initialized) return;
            current = new SpellSettings();
            var failures = new List<Exception>();
            try { RestoreMasteryLedgers(false); } catch (Exception error) { failures.Add(error); }
            foreach (var owner in new[] { resources, focus, intellect })
                try { owner.Disable(); } catch (Exception error) { failures.Add(error); }
            if (failures.Count != 0) throw new AggregateException("Spell owners could not all be removed.", failures);
        }

        private static bool OriginalScheduleSelected
        { get { return current.ResourceMode == SpellResourceMode.OriginalMasterySchedule && current.EncounterSchedule != EncounterSpellSchedule.NoChange; } }
        private static bool Tier(int value) { return value >= 1 && value <= SpellPolicy.SpellTierCount; }
        private static bool LegacyCaster(CharacterStats.Class value)
        { return value == CharacterStats.Class.Priest || value == CharacterStats.Class.Wizard || value == CharacterStats.Class.Druid; }
        private static CharacterStats Owner(GenericAbility ability)
        { return ability == null ? null : (CharacterStats)ownerStats.GetValue(ability); }
        private static string MasteryIdentity(GenericAbility ability)
        {
            if (ability == null || ability.DisplayName == null || ability.name == null)
                throw new InvalidOperationException("A native mastery ability lacks its name-comparer identity.");
            // Exact identity used by native GenericAbility.NameComparer.Equals.
            return ability.DisplayName.StringID.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":" + ability.name.Replace("(Clone)", "");
        }
        private static void RestoreMasteryLedgers(bool strict)
        {
            for (int index = masteryLedgers.Count - 1; index >= 0; index--)
            {
                var ledger = masteryLedgers[index];
                var manager = ledger.Manager.Target as UICharacterCreationManager;
                if (manager == null || !ReferenceEquals(manager.SpellMasterySelectionStates, ledger.List)
                    || !ReferenceEquals(manager.TargetCharacter == null ? null : manager.TargetCharacter.GetComponent<CharacterStats>(), ledger.Stats.Target)
                    || manager.EndingLevel != ledger.EndingLevel)
                { masteryLedgers.RemoveAt(index); continue; }
                if (!ledger.List.SequenceEqual(ledger.Applied))
                {
                    var conflict = new InvalidOperationException("Native mastery-state membership changed outside the spell owner; it will not be overwritten.");
                    if (strict) throw conflict;
                    ModMain.FeatureError("mastery state ownership", conflict); masteryLedgers.RemoveAt(index); continue;
                }
                var state = manager.SpellMasterySelectionStateIndex >= 0 && manager.SpellMasterySelectionStateIndex < ledger.List.Count
                    ? ledger.List[manager.SpellMasterySelectionStateIndex] : null;
                ledger.List.Clear(); ledger.List.AddRange(ledger.Original);
                manager.SpellMasterySelectionStateIndex = state == null ? 0 : Math.Max(0, Array.IndexOf(ledger.Original, state));
                masteryLedgers.RemoveAt(index);
            }
            masteryStages = new ConditionalWeakTable<UICharacterCreationManager.AbilitySelectionState, MasteryStage>();
        }
        private static void PruneMasteryLedgers()
        {
            for (int index = masteryLedgers.Count - 1; index >= 0; index--)
            {
                var ledger = masteryLedgers[index]; var manager = ledger.Manager.Target as UICharacterCreationManager;
                if (manager == null || !ReferenceEquals(manager.SpellMasterySelectionStates, ledger.List)
                    || !ReferenceEquals(manager.TargetCharacter == null ? null : manager.TargetCharacter.GetComponent<CharacterStats>(), ledger.Stats.Target)
                    || manager.EndingLevel != ledger.EndingLevel)
                    masteryLedgers.RemoveAt(index);
            }
        }
        private static void MasteryManagerDestroyed(UICharacterCreationManager __instance)
        {
            try
            {
                for (int index = masteryLedgers.Count - 1; index >= 0; index--)
                    if (ReferenceEquals(masteryLedgers[index].Manager.Target, __instance)) masteryLedgers.RemoveAt(index);
                if (masteryLedgers.Count == 0)
                    masteryStages = new ConditionalWeakTable<UICharacterCreationManager.AbilitySelectionState, MasteryStage>();
            }
            catch (Exception error) { ModMain.FeatureError("mastery state release", error); }
        }
        private static void PlanOpenMasteryStates()
        {
            if (!OriginalScheduleSelected) return;
            var manager = UICharacterCreationManager.Instance;
            if (manager == null || manager.TargetCharacter == null || manager.SpellMasterySelectionStates == null
                || manager.SpellMasterySelectionStates.Count == 0) return;
            PlanMasteryStates(manager, 0);
        }
        private static void BeforeMasteryStates(UICharacterCreationManager __instance, out MasteryBefore __state)
        {
            __state = null;
            try
            {
                PruneMasteryLedgers();
                // Generation owns its input membership. In particular, an applied empty list
                // may also have just been cleared by the native caller. Release the old ledger
                // without reintroducing rows before the native method appends its new states.
                MasteryManagerDestroyed(__instance);
                if (OriginalScheduleSelected && __instance != null && __instance.SpellMasterySelectionStates != null)
                    __state = new MasteryBefore { States = __instance.SpellMasterySelectionStates.ToArray() };
            }
            catch (Exception error) { ModMain.FeatureError("mastery state capture", error); }
        }
        private static void AfterMasteryStates(UICharacterCreationManager __instance, MasteryBefore __state)
        {
            try
            {
                if (!OriginalScheduleSelected || __state == null || __instance == null) return;
                var list = __instance.SpellMasterySelectionStates;
                if (list == null || list.Count < __state.States.Length || !list.Take(__state.States.Length).SequenceEqual(__state.States))
                    throw new InvalidOperationException("Native mastery generation changed pre-existing state membership.");
                PlanMasteryStates(__instance, __state.States.Length);
            }
            catch (Exception error) { ModMain.FeatureError("mastery state planning", error); }
        }
        private static void PlanMasteryStates(UICharacterCreationManager manager, int begin)
        {
            var stats = manager.TargetCharacter == null ? null : manager.TargetCharacter.GetComponent<CharacterStats>();
            if (stats == null || !LegacyCaster(stats.CharacterClass)) return;
            var list = manager.SpellMasterySelectionStates;
            var original = list.ToArray();
            int maximum = CharacterStats.MaxMasteredAbilitiesAllowed(stats.CharacterClass, manager.EndingLevel);
            if (begin < 0 || begin > original.Length || original.Length > maximum)
                throw new InvalidOperationException("Unsupported native mastery-state count.");
            var selected = new HashSet<string>(StringComparer.Ordinal);
            foreach (var state in original)
            {
                if (state == null || state.Points != 1 || state.SelectedAbilities == null || state.SelectedAbilities.Count > 1)
                    throw new InvalidOperationException("Unsupported native mastery selection-state contract.");
                foreach (var value in state.SelectedAbilities)
                {
                    var ability = value == null || value.Ability == null ? null : value.Ability.GetComponent<GenericAbility>();
                    selected.Add(MasteryIdentity(ability));
                }
            }
            int[] levels = SpellPolicy.EncounterLevels(current.EncounterSchedule);
            var candidates = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var ability in stats.ActiveAbilities)
            {
                var spell = ability as GenericSpell;
                if (spell == null || !Tier(spell.SpellLevel) || spell.MasteryLevel != 0
                    || stats.FindMasteredAbilityInstance(spell) != null || manager.EndingLevel < levels[spell.SpellLevel - 1]) continue;
                string identity = MasteryIdentity(spell);
                if (!selected.Contains(identity))
                {
                    int previous;
                    if (!candidates.TryGetValue(identity, out previous) || spell.SpellLevel < previous) candidates[identity] = spell.SpellLevel;
                }
            }
            var applied = new List<UICharacterCreationManager.AbilitySelectionState>();
            var stages = new List<KeyValuePair<UICharacterCreationManager.AbilitySelectionState, MasteryStage>>();
            int pending = 0;
            for (int index = 0; index < original.Length; index++)
            {
                var state = original[index]; int cap = maximum - original.Length + index + 1;
                bool keep = index < begin || state.SelectedAbilities.Count != 0 || candidates.Values.Count(tier => tier <= cap) > pending;
                if (!keep) continue;
                if (index >= begin && state.SelectedAbilities.Count == 0) pending++;
                applied.Add(state);
                stages.Add(new KeyValuePair<UICharacterCreationManager.AbilitySelectionState, MasteryStage>(state,
                    new MasteryStage { Cap = cap, Stats = new WeakReference(stats) }));
            }
            // Every native field/identity and the entire plan are validated before editing membership.
            var currentState = manager.SpellMasterySelectionStateIndex >= 0 && manager.SpellMasterySelectionStateIndex < original.Length
                ? original[manager.SpellMasterySelectionStateIndex] : null;
            var plannedStages = new ConditionalWeakTable<UICharacterCreationManager.AbilitySelectionState, MasteryStage>();
            foreach (var stage in stages) plannedStages.Add(stage.Key, stage.Value);
            list.Clear(); list.AddRange(applied);
            masteryStages = plannedStages;
            manager.SpellMasterySelectionStateIndex = currentState == null ? 0 : Math.Max(0, applied.IndexOf(currentState));
            masteryLedgers.Add(new MasteryLedger { Manager = new WeakReference(manager), Stats = new WeakReference(stats), EndingLevel = manager.EndingLevel,
                List = list, Original = original, Applied = applied.ToArray() });
        }
        private static void DisplayedMastery(object __instance, GenericAbility __0, ref bool __result)
        {
            try
            {
                if (!OriginalScheduleSelected || !__result) return;
                var spell = __0 as GenericSpell; var manager = UICharacterCreationManager.Instance;
                var stats = displayedStats.GetValue(__instance) as CharacterStats;
                if (spell == null || !Tier(spell.SpellLevel) || manager == null || stats == null || !LegacyCaster(stats.CharacterClass)) return;
                var state = manager.GetCurrentSpellMasterySelectionState(); MasteryStage stage;
                if (state == null || !masteryStages.TryGetValue(state, out stage) || !ReferenceEquals(stage.Stats.Target, stats)) return;
                int cap = stage.Cap;
                bool wasSelected = state != null && state.SelectedAbilities != null && state.SelectedAbilities.Any(value => value != null && value.Ability != null
                    && MasteryIdentity(value.Ability.GetComponent<GenericAbility>()) == MasteryIdentity(spell));
                bool result = spell.SpellLevel <= cap && (wasSelected || manager.EndingLevel >= SpellPolicy.EncounterLevels(current.EncounterSchedule)[spell.SpellLevel - 1]);
                __result = result;
            }
            catch (Exception error) { ModMain.FeatureError("displayed mastery eligibility", error); }
        }
        private static bool MasteryClick(UICharacterCreationEnumSetter __instance)
        {
            try
            {
                if (!OriginalScheduleSelected || __instance == null || __instance.SetType != UICharacterCreationEnumSetter.EnumType.ABILITY_MASTERY) return true;
                var manager = UICharacterCreationManager.Instance;
                if (manager == null) return true;
                var state = manager.GetCurrentSpellMasterySelectionState();
                if (state == null) return false; // Native Set has no point to act on in an omitted stage.
                if (state.SelectedAbilities == null || __instance.UnlockableAbility == null || __instance.UnlockableAbility.Ability == null) return true;
                // Current-selected deselection is always permitted, including a choice made
                // deliberately before the source threshold setting was changed.
                if (state.SelectedAbilities.Contains(__instance.UnlockableAbility)) return true;
                var spell = __instance.UnlockableAbility.Ability.GetComponent<GenericSpell>();
                var stats = manager.TargetCharacter == null ? null : manager.TargetCharacter.GetComponent<CharacterStats>();
                MasteryStage stage;
                if (stats == null || !LegacyCaster(stats.CharacterClass) || !masteryStages.TryGetValue(state, out stage)
                    || !ReferenceEquals(stage.Stats.Target, stats)) return true;
                if (state.Points != 1 || state.SelectedAbilities.Count > state.Points || spell == null || !Tier(spell.SpellLevel)) return false;
                return spell.MasteryLevel == 0 && stats.FindMasteredAbilityInstance(spell) == null && spell.SpellLevel <= stage.Cap
                    && manager.EndingLevel >= SpellPolicy.EncounterLevels(current.EncounterSchedule)[spell.SpellLevel - 1];
            }
            catch (Exception error) { ModMain.FeatureError("mastery click eligibility", error); return true; }
        }
        private static void AfterMasteryClick(UICharacterCreationEnumSetter __instance)
        {
            try
            {
                if (!OriginalScheduleSelected || __instance == null || __instance.SetType != UICharacterCreationEnumSetter.EnumType.ABILITY_MASTERY) return;
                var manager = UICharacterCreationManager.Instance;
                var state = manager == null ? null : manager.GetCurrentSpellMasterySelectionState(); MasteryStage stage;
                if (state == null || state.SelectedAbilities == null || state.SelectedAbilities.Count != 0 || !masteryStages.TryGetValue(state, out stage)) return;
                // A previously deliberate selection is retained across a policy change.
                // Once deselected, re-plan its now-empty requirement so a locked stage
                // cannot block advancement. Retained native state objects stay intact.
                RestoreMasteryLedgers(true); PlanOpenMasteryStates();
            }
            catch (Exception error) { ModMain.FeatureError("mastery deselection planning", error); }
        }
        private static void MasteryThreshold(CharacterStats.Class __0, int __1, ref int __result)
        {
            try
            {
                if (OriginalScheduleSelected && Tier(__1) && LegacyCaster(__0))
                    __result = SpellPolicy.EncounterLevels(current.EncounterSchedule)[__1 - 1];
            }
            catch (Exception error) { ModMain.FeatureError("spell mastery threshold", error); }
        }
        private static void CasterThreshold(GameObject __0, int __1, ref int __result)
        {
            try
            {
                // The Original getter applied its selected schedule to any actor with CharacterStats.
                if (OriginalScheduleSelected && Tier(__1) && __0 != null && __0.GetComponent<CharacterStats>() != null)
                    __result = SpellPolicy.EncounterLevels(current.EncounterSchedule)[__1 - 1];
            }
            catch (Exception error) { ModMain.FeatureError("spell caster threshold", error); }
        }
        private static void LevelTrigger(SpellMax __instance, CharacterStats.Class __0, int __1, int __2, ref int __result)
        {
            try
            {
                if (!OriginalScheduleSelected || !LegacyCaster(__0)) return;
                int[] levels = SpellPolicy.EncounterLevels(current.EncounterSchedule); int result = 0;
                for (int tier = 0; tier < levels.Length; tier++)
                    if ((int)Invoke(nativeTableCapacity, __instance, __0, __2, tier + 1) > 0 && levels[tier] > __1 && levels[tier] <= __2)
                    { result = tier + 1; break; }
                __result = result;
            }
            catch (Exception error) { ModMain.FeatureError("spell level threshold", error); }
        }
        private static void RecoverCombatTiers(CharacterStats __instance)
        {
            try
            {
                if (__instance == null) return;
                int mask;
                if (current.ResourceMode == SpellResourceMode.RewriteRefundAndRecovery) mask = 255;
                else if (current.ResourceMode == SpellResourceMode.BluesTierRecovery && LegacyCaster(__instance.CharacterClass))
                    mask = SpellPolicy.RecoveryTierMask(current.EncounterSchedule, __instance.Level);
                else return;
                int[] counts = __instance.SpellCastCount;
                if (counts == null || counts.Length != SpellPolicy.SpellTierCount) throw new InvalidOperationException("Unsupported native spell-use counter array.");
                // Validate the entire destination before changing any element.
                for (int tier = 0; tier < counts.Length; tier++)
                    if ((mask & (1 << tier)) != 0) counts[tier] = 0;
            }
            catch (Exception error) { ModMain.FeatureError("spell tier recovery", error); }
        }
        private sealed class RefundSnapshot
        {
            internal CharacterStats Stats;
            internal int[] Counts;
            internal int Tier, Before;
        }
        private static void BeforeSpellCooldown(GenericSpell __instance, out RefundSnapshot __state)
        {
            __state = null;
            try
            {
                if (current.ResourceMode != SpellResourceMode.RewriteRefundAndRecovery || GameState.InCombat || __instance == null
                    || !Tier(__instance.SpellLevel)) return;
                var stats = Owner(__instance);
                if (stats == null || stats.SpellCastCount == null || stats.SpellCastCount.Length != SpellPolicy.SpellTierCount) return;
                int tier = __instance.SpellLevel - 1;
                __state = new RefundSnapshot { Stats = stats, Counts = stats.SpellCastCount, Tier = tier, Before = stats.SpellCastCount[tier] };
            }
            catch (Exception error) { ModMain.FeatureError("spell refund capture", error); }
        }
        private static void AfterSpellCooldown(GenericSpell __instance, RefundSnapshot __state)
        {
            try
            {
                if (__state == null || current.ResourceMode != SpellResourceMode.RewriteRefundAndRecovery || GameState.InCombat
                    || __instance == null || Owner(__instance) != __state.Stats || !ReferenceEquals(__state.Counts, __state.Stats.SpellCastCount)) return;
                if (SpellPolicy.NativeCounterIncrementWasConsumed(__state.Before, __state.Counts[__state.Tier]))
                    __state.Counts[__state.Tier] = __state.Before;
                // Free/mastered casts and foreign counter changes are not blindly decremented.
            }
            catch (Exception error) { ModMain.FeatureError("spell refund", error); }
        }
        private static void BonusSlots(SpellMax __instance, GameObject __0, int __1, ref int __result)
        {
            try
            {
                if (current.IntellectSlots == IntellectSpellSlotMode.GameDefault || __0 == null || !Tier(__1)) return;
                var stats = __0.GetComponent<CharacterStats>(); if (stats == null) return;
                int capacity = current.IntellectSlots == IntellectSpellSlotMode.Original
                    ? (int)Invoke(nativeTableCapacity, __instance, stats.CharacterClass, stats.ScaledLevel, __1) : __result;
                int result = SpellPolicy.AddIntellectSlots(current.IntellectSlots, __result, capacity, __1, stats.Intellect);
                __result = result;
            }
            catch (Exception error) { ModMain.FeatureError("Intellect spell slots", error); }
        }
        private static void BaseFocus(FocusTrait __instance, ref float __result)
        {
            try
            {
                if (current.FocusMode != CipherFocusMode.Original) return;
                var stats = Owner(__instance);
                float result = SpellPolicy.OriginalBaseFocus(current.StartingFocus, stats != null, stats == null ? 0 : stats.ScaledLevel);
                Finite(result); __result = result;
            }
            catch (Exception error) { ModMain.FeatureError("cipher base focus", error); }
        }
        private static void MaximumFocus(FocusTrait __instance, ref float __result)
        {
            try
            {
                if (current.FocusMode != CipherFocusMode.Original) return;
                var stats = Owner(__instance);
                float result = SpellPolicy.OriginalMaximumFocus(current.StartingFocus, stats != null,
                    stats == null ? 0 : stats.Level, stats == null ? 0 : stats.ScaledLevel, __instance.MaxFocusBonus);
                Finite(result); __result = result;
            }
            catch (Exception error) { ModMain.FeatureError("cipher maximum focus", error); }
        }
        private static void StartingFocus(FocusTrait __instance, ref float __result)
        {
            try
            {
                if (current.FocusMode != CipherFocusMode.Rewrite) return;
                float result = SpellPolicy.RewriteStartingFocus(current.StartingFocus, __result, ReadMaximum(__instance), __instance.MaxFocusBonus);
                Finite(result); __result = result;
            }
            catch (Exception error) { ModMain.FeatureError("cipher starting focus", error); }
        }
        private static void Finite(float value)
        { if (Single.IsNaN(value) || Single.IsInfinity(value)) throw new InvalidOperationException("Nonfinite native focus result."); }

        // Reflection dispatch prevents the native tiny getter/reset definitions being inlined again,
        // and dispatches through their real patched definitions, including foreign owners.
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadLookup(SpellMax value, CharacterStats.Class casterClass, int spellLevel)
        { return (int)Invoke(nativeLookup, value, casterClass, spellLevel); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int ReadCapacity(SpellMax value, GameObject caster, int spellLevel)
        { return (int)Invoke(nativeCapacity, value, caster, spellLevel); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static float ReadBase(FocusTrait value)
        { return (float)Invoke(nativeBase, value); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static float ReadStarting(FocusTrait value)
        { return (float)Invoke(nativeStarting, value); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static float ReadMaximum(FocusTrait value)
        { return (float)Invoke(nativeMaximum, value); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static float ReadStatsMaximum(CharacterStats value)
        { return (float)Invoke(nativeStatsMaximum, value); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static void ReadReset(FocusTrait value)
        { Invoke(nativeReset, value); }
        private static object Invoke(MethodInfo method, object instance, params object[] arguments)
        {
            if (ReferenceEquals(instance, null)) throw new NullReferenceException();
            try { return method.Invoke(instance, arguments); }
            catch (TargetInvocationException error)
            {
                if (error.InnerException != null) ExceptionDispatchInfo.Capture(error.InnerException).Throw();
                throw;
            }
        }
        private static IEnumerable<CodeInstruction> MasteryConsumer(IEnumerable<CodeInstruction> instructions)
        { return Replace(instructions, nativeLookup, Patch("ReadLookup"), 1); }
        private static IEnumerable<CodeInstruction> CapacityConsumer(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var token = Compatibility.BaselineToken(__originalMethod.Module, __originalMethod.MetadataToken);
            if (token != 100666989 && token != 100674118 && token != 100674122 && token != 100674319)
                throw new InvalidOperationException("Undeclared native spell-capacity consumer.");
            return Replace(instructions, nativeCapacity, Patch("ReadCapacity"), token == 100666989 ? 2 : 1);
        }
        private static IEnumerable<CodeInstruction> FocusConsumer(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            switch (Compatibility.BaselineToken(__originalMethod.Module, __originalMethod.MetadataToken))
            {
                case 100673871: case 100673872: return Replace(instructions, nativeBase, Patch("ReadBase"), 1);
                case 100673866: return Replace(instructions, nativeStarting, Patch("ReadStarting"), 1);
                case 100673869: case 100664710: return Replace(instructions, nativeMaximum, Patch("ReadMaximum"), 1);
                case 100664530: case 100674526: return Replace(instructions, nativeStatsMaximum, Patch("ReadStatsMaximum"), 1);
                case 100673853: case 100673855: case 100673861: case 100673862: return Replace(instructions, nativeReset, Patch("ReadReset"), 1);
                default: throw new InvalidOperationException("Undeclared native focus consumer.");
            }
        }
        private static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> instructions, MethodInfo native, MethodInfo adapter, int expected)
        {
            var code = instructions.ToList();
            var reads = code.Where(item => (item.opcode == OpCodes.Call || item.opcode == OpCodes.Callvirt) && Equals(item.operand, native)).ToArray();
            if (reads.Length != expected) throw new InvalidOperationException("Unsupported spell consumer call topology: " + native.Name);
            foreach (var read in reads) { read.opcode = OpCodes.Call; read.operand = adapter; }
            return code;
        }

        public static void DrawUI(Action<SpellSettings> configure)
        {
            if (configure == null) throw new ArgumentNullException("configure");
            var draft = ModMain.Preferences.Spells.Clone();
            ModMain.DrawChoice("Spell resource implementation", (int)draft.ResourceMode,
                new[] { "Game default", "Original thresholds within native mastery limits", "Blues tier recovery after combat", "Rewrite refund outside combat / recover all tiers" }, choice => {
                    var selected = ModMain.Preferences.Spells.Clone(); selected.ResourceMode = (SpellResourceMode)choice; configure(selected);
                }, 2101);
            bool enabled = GUI.enabled;
            try
            {
                GUI.enabled = enabled && (ModMain.Preferences.Spells.ResourceMode == SpellResourceMode.OriginalMasterySchedule
                    || ModMain.Preferences.Spells.ResourceMode == SpellResourceMode.BluesTierRecovery);
                ModMain.DrawChoice("Legacy per-encounter schedule", (int)draft.EncounterSchedule,
                    new[] { "No change (Original native; Blues 9 / 11 / 13)", "9 / 12", "6 / 9 / 12", "8 / 10 / 12 / 14", "6 / 9 / 12 / 14",
                        "6 / 8 / 10 / 12 / 14", "4 / 6 / 8 / 10 / 12 / 14", "4 / 8 / 12 / 16 (Blues)", "All tiers per encounter", "All tiers per rest" }, choice => {
                            var selected = ModMain.Preferences.Spells.Clone();
                            if (selected.ResourceMode != SpellResourceMode.OriginalMasterySchedule && selected.ResourceMode != SpellResourceMode.BluesTierRecovery) return;
                            selected.EncounterSchedule = (EncounterSpellSchedule)choice; configure(selected);
                        }, 2102);
            }
            finally { GUI.enabled = enabled; }
            ModMain.DrawChoice("Cipher focus implementation", (int)draft.FocusMode,
                new[] { "Game default", "Original base and maximum focus", "Rewrite starting focus" }, choice => {
                    var selected = ModMain.Preferences.Spells.Clone(); selected.FocusMode = (CipherFocusMode)choice; configure(selected);
                }, 2103);
            enabled = GUI.enabled;
            try
            {
                GUI.enabled = enabled && ModMain.Preferences.Spells.FocusMode != CipherFocusMode.GameDefault;
                ModMain.DrawChoice("Cipher starting focus", (int)draft.StartingFocus,
                    new[] { "Quarter / native starting focus", "Half", "Three quarters", "Full", "None (maximum-focus bonus remains)" }, choice => {
                        var selected = ModMain.Preferences.Spells.Clone(); if (selected.FocusMode == CipherFocusMode.GameDefault) return;
                        selected.StartingFocus = (CipherStartingFocus)choice; configure(selected);
                    }, 2104);
            }
            finally { GUI.enabled = enabled; }
            ModMain.DrawChoice("Intellect bonus spell slots", (int)draft.IntellectSlots,
                new[] { "Game default", "Original positive table-capacity rule", "Rewrite positive final-capacity rule" }, choice => {
                    var selected = ModMain.Preferences.Spells.Clone(); selected.IntellectSlots = (IntellectSpellSlotMode)choice; configure(selected);
                }, 2105);
            GUILayout.Label("Original thresholds filter the displayed mastery choices within native stage/count limits. Empty stages are omitted. Early schedules do not create slots before level 9 or exceed native tier stages; deliberately acquired masteries remain saved.");
            GUILayout.Label("If you change Original mastery thresholds while a level-up window is open, close and reopen that window to refresh the displayed choices. Stale ineligible choices are refused when clicked.");
            GUILayout.Label("Blues restores qualifying Priest, Wizard and Druid tier uses after combat using raw character level. Its per-rest schedule adds no recovery below the historical level-256 sentinel; existing mastered spell cooldowns remain native.");
            GUILayout.Label("Rewrite refunds an actual out-of-combat spell-tier use and restores every tier after combat. Free or mastered casts are not blindly decremented.");
            GUILayout.Label("Tier recovery changes shared spell-tier counters. Ability-file cooldown fields remain intact, but spells sharing a recovered tier share the recovery.");
            GUILayout.Label("Original focus preserves raw-Level maximum calculations for Three quarters and None; other fractions use ScaledLevel. Rewrite changes starting focus and retains native maximum. Both keep the maximum-focus bonus, including None.");
            GUILayout.Label("Focus choices apply on native initialization, level-up, combat-end and exploration resets. Menu changes do not directly overwrite current focus.");
            GUILayout.Label("Intellect adds one slot at Intellect 14 + spell tier, then one per four further points. Original tests table capacity before native bonuses; Rewrite tests the final native capacity.");
            GUILayout.Label("Disabling removes these policy patches. It does not undo spell uses already recovered or masteries deliberately acquired; bonus-slot capacity is derived while enabled.");
        }

        private sealed class NativeContract
        {
            internal readonly string Type, Name, Hash;
            internal NativeContract(string type, string name, string hash) { Type = type; Name = name; Hash = hash; }
        }
        private static readonly Dictionary<int, NativeContract> contracts = new Dictionary<int, NativeContract> {
            {100664522, new NativeContract("CharacterStats", "HandleGameUtilitiesOnCombatEnd", "AF47DC0A6917ED56BE738BAFF0EB859966F202178446BECA1578F8C5B85ECFD6")},
            {100664530, new NativeContract("CharacterStats", "GetStatValue", "E0ECCAFD609E3F3533A1156EF69B5D15C83F752A54E2F876D35AC2E73F034A66")},
            {100664710, new NativeContract("CharacterStats", "get_MaxFocus", "7E740B64B85B08843124295CCB0EF911FF7F6A47E3CB3747E219D87E20450181")},
            {100669343, new NativeContract("UICharacterCreationManager", "CalculateSpellMasterySelectionStates", "8F18516098FDBCFA1B530886B0DBD0C6292B986A6EE54F17371922803D87BC55")},
            {100669321, new NativeContract("UICharacterCreationEnumSetter", "Set", "4EF1B255139AA1968F04899FEC038700ABDD19106D738AA6E5E53E94800DEDC7")},
            {100669351, new NativeContract("UICharacterCreationManager", "OnDestroy", "F9E56FFF66B7D7D7194108A4ADE06D2C398CF3010C41FBC073ED5B33FE5E04E6")},
            {100666989, new NativeContract("UIAbilityBarButton", "Update", "71638F6D24DF97027D5B539CFF1A6EF7D06A4914F2CD5E7C2A14B73B1E038265")},
            {100673853, new NativeContract("FocusTrait", "Init", "077082B77528CF1BA9166E82CE275A59997FF7348FC17264323C840193BA40B9")},
            {100673855, new NativeContract("FocusTrait", "Update", "160212906CA5F9AE3EDC2D4B58BE3B3E4F1B7EC0091CFD3E60B36C983D78951F")},
            {100673861, new NativeContract("FocusTrait", "OnCombatEnd", "7ABDB6BA01C4A0BE6E3D2949DC60F3D44CF295AED6FBF3973B9C8A0E07511158")},
            {100673862, new NativeContract("FocusTrait", "OnLevelUp", "7ABDB6BA01C4A0BE6E3D2949DC60F3D44CF295AED6FBF3973B9C8A0E07511158")},
            {100673866, new NativeContract("FocusTrait", "ResetFocus", "754CF65CA9EC11B0BEEBCE6941A9BB425E2B82313F75A71884016AFD42B38FB0")},
            {100673869, new NativeContract("FocusTrait", "set_Focus", "615CD07C68F787E6DF8B1F27D9B399364609FF37BB3EB8379FE832FA74B68EC0")},
            {100673870, new NativeContract("FocusTrait", "get_BaseFocus", "7120F5F0EE185A400BD316CACC2C44714E8A9F7B8D7A94F6E2227349A2BDE5D3")},
            {100673871, new NativeContract("FocusTrait", "get_StartingFocus", "E304526C18EC974B3E4BC0232C877AAC8386B3C6CC1DF09FA4183F820E2A77E9")},
            {100673872, new NativeContract("FocusTrait", "get_MaxFocus", "EF438F9FE23E8B9EFE2A4FE9BAE49B3419DF0ACF755D4D1F74A744F1B83ED10F")},
            {100674118, new NativeContract("GenericSpell", "CalculateWhyNotReady", "46A02FDE3FEE9B06F0B51A01B04907309340F71B9A2DC56B428A89063425E1FB")},
            {100674119, new NativeContract("GenericSpell", "ActivateCooldown", "D7DD6139F944673571ADA6229DE0D838AFBEC80C8EA870A50388A21D976E263E")},
            {100674122, new NativeContract("GenericSpell", "UsesLeft", "C13374347D090F44A2171C7A749BDDDB3852B2A3E80ABF2D070A7FC7EA55FCE5")},
            {100674317, new NativeContract("SpellMax", "GetSpellCastMax", "247F0007327B17BB5224059C384DD58AA248B3C1EAEEF62BE59F61AC816C9016")},
            {100674318, new NativeContract("SpellMax", "GetPerEncounterCharacterLevel", "90C80E4A7152D292F908F6F928161AAB83740DA254A2814BB0FD2A8393566FE7")},
            {100674319, new NativeContract("SpellMax", "GetMaxSpellLevel", "1A19AE10B36447CD8AA93DB552B91CBB875D0156E1175C64218EB2AA8D3538B1")},
            {100674320, new NativeContract("SpellMax", "GetSpellLevelNowTriggeredPerEncounter", "D8E4FD60EB41831EBBE5E486139EF48FBF77A24AED8880C75AF5A81CCA29DFC7")},
            {100674321, new NativeContract("SpellMax", "SpellCastMaxLookup", "F480B1F8279C450253876FD39431D13125AFF5408E0EFBD315B641952D6AF97D")},
            {100674322, new NativeContract("SpellMax", "SpellPerEncounterLevelLookup", "6EAF1328B08B675EB059A7E1FCA06F1A1B60C3C1E9DB79C0FA4F780B8E66C8AF")},
            {100674526, new NativeContract("PrerequisiteData", "Check", "896DE0BCDC6AE44C1750D1EDB2231062A176BAE603C579140C49E563AB3A95DE")},
            {100685309, new NativeContract("UICharacterCreationManager/<>c__DisplayClass80_0", "<CalculateSpellMasterySelectionStates>b__0", "2C789946D8E0DB79A5C906C52595741BCB2E0FDC2033EB0E5623994D201AE121")},
            {100685324, new NativeContract("UICharacterCreationPopulateEnumSetters/<>c__DisplayClass4_0", "<Initialize>b__0", "06DC28735C3EEC5A6D8358846ECAC4D5692E3F07DD9ED09A3C627AECCD6E0DE1")}
        };
        private static MethodInfo Patch(string name)
        { return typeof(SpellFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        private static MethodInfo Native(int token)
        {
            NativeContract expected;
            if (!contracts.TryGetValue(token, out expected)) throw new InvalidOperationException("Undeclared native spell target.");
            var module = typeof(GameState).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (!Compatibility.IsSupportedModule(module) || method == null || method.DeclaringType.FullName.Replace('+', '/') != expected.Type
                || method.Name != expected.Name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported native spell target: " + expected.Type + "." + expected.Name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "") != Compatibility.RuntimeHash(method, expected.Hash))
                    throw new InvalidOperationException("Unsupported native spell body: " + expected.Type + "." + expected.Name);
            return method;
        }
    }
}
