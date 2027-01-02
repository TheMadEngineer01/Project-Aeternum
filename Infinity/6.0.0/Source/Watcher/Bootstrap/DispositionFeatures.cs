using System;
using System.Linq;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    // Read-only per-call overrides. Native order/deity tables and player reputation stay game-owned.
    public static partial class DispositionFeatures
    {
        public const string Owner = "NewIEMod.Characters.Disposition";
        private static OwnedPatchSet patches;
        private static DispositionSettings current = new DispositionSettings();
        private static Func<Religion, Disposition.Axis, float[], float> getBonus;
        private static readonly string[] axisNames = { "Benevolent", "Cruel", "Clever", "Stoic", "Aggressive", "Diplomatic", "Passionate", "Rational", "Honest", "Deceptive" };
        public static bool Active { get { return patches != null && patches.Active; } }
        public static DispositionSettings Current { get { return current.Clone(); } }

        public static void Initialize(string modPath)
        {
            if (!Compatibility.IsSupportedModule(typeof(Religion).Module))
                throw new InvalidOperationException("Disposition overrides require the pinned native game assembly.");
            var axes = Enum.GetValues(typeof(Disposition.Axis)).Cast<Disposition.Axis>().ToArray();
            if (axes.Length != axisNames.Length || axes.Where((axis, index) => (int)axis != index || axis.ToString() != axisNames[index]).Any())
                throw new InvalidOperationException("Native disposition axes differ from the reviewed ten-axis contract.");
            RequireField(typeof(Religion), "PositiveTraitBonus", typeof(float[]));
            RequireField(typeof(Religion), "NegativeTraitBonus", typeof(float[]));
            RequireField(typeof(Religion.DeityData), "PositiveTrait", typeof(Disposition.Axis[]));
            RequireField(typeof(Religion.DeityData), "NegativeTrait", typeof(Disposition.Axis[]));
            RequireField(typeof(Religion.PaladinOrderData), "PositiveTrait", typeof(Disposition.Axis[]));
            RequireField(typeof(Religion.PaladinOrderData), "NegativeTrait", typeof(Disposition.Axis[]));
            RequireField(typeof(CharacterStats), "CharacterClass", typeof(CharacterStats.Class));
            RequireField(typeof(CharacterStats), "Deity", typeof(Religion.Deity));
            RequireField(typeof(CharacterStats), "PaladinOrder", typeof(Religion.PaladinOrder));
            Target(typeof(CharacterStats), "get_IsPartyMember", 100664368, typeof(bool));
            Target(typeof(GenericAbility), "GatherAbilityModProduct", 100674018, typeof(float), typeof(AbilityMod.AbilityModType));
            if ((int)AbilityMod.AbilityModType.NegativeReligiousTraitMultiplier != 5)
                throw new InvalidOperationException("Native religious penalty modifier differs from its verified contract.");
            Target(typeof(Religion), "FindDeityData", 100665221, typeof(Religion.DeityData), typeof(Religion.Deity));
            Target(typeof(Religion), "FindPaladinOrderData", 100665222, typeof(Religion.PaladinOrderData), typeof(Religion.PaladinOrder));
            var curve = Target(typeof(Religion), "GetBonus", 100665225, typeof(float), typeof(Disposition.Axis), typeof(float[]));
            getBonus = (Func<Religion, Disposition.Axis, float[], float>)Delegate.CreateDelegate(typeof(Func<Religion, Disposition.Axis, float[], float>), curve);
            var bonus = Target(typeof(Religion), "GetCurrentBonusMultiplier", 100665224, typeof(float), typeof(CharacterStats), typeof(GenericAbility));
            patches = new OwnedPatchSet(Owner, new PatchBinding(bonus, prefix: typeof(DispositionFeatures).GetMethod("BonusPrefix", BindingFlags.NonPublic | BindingFlags.Static)));
        }

        public static void Apply(DispositionSettings value, bool active)
        {
            if (value == null) throw new ArgumentNullException("value");
            var requested = value.Clone();
            var before = current;
            bool wasActive = Active;
            if (patches == null) throw new InvalidOperationException("Disposition features were not initialized.");
            try
            {
                current = requested;
                if (active && (requested.NPCBonuses != NPCDispositionScope.Native || requested.PalleginaRules != PalleginaDispositionRules.Native)) patches.Enable();
                else patches.Disable();
            }
            catch (Exception transition)
            {
                current = before;
                try { if (wasActive) patches.Enable(); else patches.Disable(); }
                catch (Exception rollback) { throw new AggregateException("Disposition transition and rollback failed.", transition, rollback); }
                throw;
            }
        }

        public static void Disable()
        {
            if (patches != null) patches.Disable();
            current = new DispositionSettings();
        }

        private static bool BonusPrefix(Religion __instance, CharacterStats stats, GenericAbility abilityOrigin, ref float __result)
        {
            if (!Active || !stats || !__instance || !Available()) return true;
            if (excluded.Count > 0)
            {
                try { if (Excluded(stats)) return true; }
                catch (Exception) { return true; }
            }
            bool player = GameState.s_playerCharacter && stats.gameObject == GameState.s_playerCharacter.gameObject;
            bool npc = !player && (current.NPCBonuses == NPCDispositionScope.HistoricalAllNPCs
                || (current.NPCBonuses == NPCDispositionScope.PartyMembers && stats.IsPartyMember));
            bool specialOrder = stats.CharacterClass == CharacterStats.Class.Paladin && stats.PaladinOrder == Religion.PaladinOrder.FrermasMesCancSuolias;
            bool customOrder = specialOrder && current.PalleginaRules == PalleginaDispositionRules.Custom;
            // Independent Pallegina choices affect the player if assigned this order, just as the historical implementation did.
            // NPCs still require the selected NPC bonus scope.
            if ((!npc && !(player && customOrder)) || (stats.CharacterClass != CharacterStats.Class.Priest && stats.CharacterClass != CharacterStats.Class.Paladin)) return true;
            try
            {
                Disposition.Axis[] positive, negative;
                if (stats.CharacterClass == CharacterStats.Class.Priest)
                {
                    var data = __instance.FindDeityData(stats.Deity);
                    if (data == null) return true;
                    positive = data.PositiveTrait; negative = data.NegativeTrait;
                }
                else
                {
                    var data = __instance.FindPaladinOrderData(stats.PaladinOrder);
                    if (data == null) return true;
                    positive = customOrder ? new[] { current.Favored1, current.Favored2 } : data.PositiveTrait;
                    negative = customOrder ? new[] { current.Disfavored1, current.Disfavored2 } : data.NegativeTrait;
                }
                if (positive == null || negative == null || positive.Length < 2 || negative.Length < 2)
                {
                    // Leave unknown or incomplete vanilla traits to the game.
                    return true;
                }
                float penalty = abilityOrigin ? abilityOrigin.GatherAbilityModProduct(AbilityMod.AbilityModType.NegativeReligiousTraitMultiplier) : 1f;
                // Preserve native operation order, duplicate-axis behavior, rank caps and each game's configured bonus curve.
                float bonus = 0f;
                bonus += getBonus(__instance, positive[0], __instance.PositiveTraitBonus);
                bonus += getBonus(__instance, positive[1], __instance.PositiveTraitBonus);
                bonus += getBonus(__instance, negative[0], __instance.NegativeTraitBonus) * penalty;
                bonus += getBonus(__instance, negative[1], __instance.NegativeTraitBonus) * penalty;
                __result = bonus + 1f;
                return false;
            }
            catch (Exception error) { ModMain.FeatureError("NPC religious disposition", error); return true; }
        }

        private static MethodInfo Target(Type type, string name, int token, Type result, params Type[] parameters)
        {
            var method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, parameters, null);
            if (method == null || method.IsStatic || method.MetadataToken != Compatibility.RuntimeToken(method.Module, token)
                || method.ReturnType != result || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported disposition target: " + type.Name + "." + name);
            return method;
        }

        private static void RequireField(Type type, string name, Type fieldType)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field == null || field.IsStatic || field.FieldType != fieldType)
                throw new InvalidOperationException("Unsupported disposition field: " + type.Name + "." + name);
        }

        private static void DrawDraft(Action<DispositionSettings> configure, DispositionSettings draft)
        {
            if (configure == null || ModMain.Preferences == null) return;
            
            Choice(configure, "NPC priest / paladin bonuses", (int)draft.NPCBonuses,
                new[] { "Native: player only", "Apply to party NPCs", "Historical: all NPCs" }, (value, choice) => value.NPCBonuses = (NPCDispositionScope)choice, 1201);
            GUILayout.Label(Loc.Get("ui.holy-radiance-and-faith-and-conviction-use-the-player-s-di"));
            GUILayout.Label(Loc.Get("ui.the-historical-all-npcs-choice-also-applies-bonuses-to-non"));
            GUILayout.Label("Pallegina and other NPC members need a party or historical scope. A Watcher in this order qualifies even in player-only mode.");
            Choice(configure, "Brotherhood of the Five Suns", (int)draft.PalleginaRules,
                new[] { "Native order traits", "Custom favored / disfavored" }, (value, choice) => value.PalleginaRules = (PalleginaDispositionRules)choice, 1202);
            // UMM can consume a queued selection and invoke its callback during Layout.
            // Keep exactly the same GUILayout control tree across every event; Native makes
            // custom rows dormant instead of removing them between Layout and Repaint.
            bool priorEnabled = GUI.enabled;
            GUI.enabled = priorEnabled && draft.PalleginaRules == PalleginaDispositionRules.Custom;
            try
            {
                Choice(configure, "Favored disposition 1", (int)draft.Favored1, axisNames, (value, choice) => value.Favored1 = (Disposition.Axis)choice, 1203, true);
                Choice(configure, "Favored disposition 2", (int)draft.Favored2, axisNames, (value, choice) => value.Favored2 = (Disposition.Axis)choice, 1204, true);
                Choice(configure, "Disfavored disposition 1", (int)draft.Disfavored1, axisNames, (value, choice) => value.Disfavored1 = (Disposition.Axis)choice, 1205, true);
                Choice(configure, "Disfavored disposition 2", (int)draft.Disfavored2, axisNames, (value, choice) => value.Disfavored2 = (Disposition.Axis)choice, 1206, true);
            }
            finally { GUI.enabled = priorEnabled; }
            GUILayout.Label(Loc.Get("ui.custom-slots-are-dormant-under-native-order-traits-they-ap"));
            GUILayout.Label(Loc.Get("ui.the-mod-changes-bonus-calculations-without-editing-reputat"));
        }

        private static void Choice(Action<DispositionSettings> configure, string label, int selected, string[] choices, Action<DispositionSettings, int> change, int identity, bool customOnly = false)
        {
            ModMain.DrawChoice(label, selected, choices, choice => {
                if (choice < 0 || choice >= choices.Length || ModMain.Preferences == null) return;
                var value = proposed.Clone();
                if (customOnly && value.PalleginaRules != PalleginaDispositionRules.Custom) return;
                change(value, choice); configure(value);
            }, identity);
        }
    }
}
