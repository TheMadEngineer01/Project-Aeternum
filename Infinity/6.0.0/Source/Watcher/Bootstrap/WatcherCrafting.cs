#if BEPINEX
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WatcherCrafting
    {
        private const string Owner = "NewIEMod.Inventory.CraftingPrices";
        private static readonly int[] Percents = { 25, 50, 75, 100, 125, 150, 200 };
        private static readonly string[] Labels = Percents.Select(n => n + "%").ToArray();
        private static OwnedPatchSet patches;
        private static Guid session;
        private static int crafting = 100, enchanting = 100;
        private static bool expanded;

        private static MethodInfo Hook(string name)
        {
            return typeof(WatcherCrafting).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        private static PatchBinding Bind(MethodInfo target)
        {
            if (target == null || target.IsStatic || !Compatibility.IsSupportedModule(target.Module))
                throw new InvalidOperationException("Unsupported crafting screen or transaction.");
            var existing = Harmony.GetPatchInfo(target);
            if (existing != null && existing.Transpilers.Any(p => p.owner != InventoryFeatures.EnchantOwner && p.owner != Owner))
                throw new InvalidOperationException("Another mod already changes the crafting cost path.");
            return new PatchBinding(target, transpiler: Hook(nameof(ReplaceCost)));
        }

        private static OwnedPatchSet BindAll()
        {
            return new OwnedPatchSet(Owner,
                Bind(InventoryContracts.Method(100669764)),
                Bind(typeof(Recipe).GetMethod(nameof(Recipe.CanCreate), new[] { typeof(Item), typeof(int) })),
                Bind(typeof(Recipe).GetMethod(nameof(Recipe.Create), new[] { typeof(Item) })));
        }

        // Currency and ingredients share GetCostMultiplier. Change only the unit currency read.
        // Retaining the original conversion also preserves its null handling and branch labels.
        private static IEnumerable<CodeInstruction> ReplaceCost(IEnumerable<CodeInstruction> instructions)
        {
            var cost = typeof(Recipe).GetField(nameof(Recipe.Cost));
            var convert = typeof(CurrencyValue).GetMethod("op_Implicit", new[] { typeof(CurrencyValue) });
            var code = instructions.ToList();
            int index = code.FindIndex(i => i.opcode == OpCodes.Ldfld && Equals(i.operand, cost));
            if (cost == null || cost.FieldType != typeof(CurrencyValue) || convert == null || convert.ReturnType != typeof(float) ||
                index < 0 || index + 1 >= code.Count || code[index + 1].opcode != OpCodes.Call ||
                !Equals(code[index + 1].operand, convert) || code.Count(i => Equals(i.operand, cost)) != 1)
                throw new InvalidOperationException("Unrecognized recipe price calculation.");
            code[index].opcode = OpCodes.Call;
            code[index].operand = Hook(nameof(UnitCost));
            return code;
        }

        private static int Rate(Recipe.ModificationType type, int ordinary, int enchant)
        {
            switch (type)
            {
                case Recipe.ModificationType.None: return ordinary;
                case Recipe.ModificationType.Weapon:
                case Recipe.ModificationType.Armor:
                case Recipe.ModificationType.Shield:
                case Recipe.ModificationType.List: return enchant;
                default: return 100;
            }
        }

        private static CurrencyValue Adjust(CurrencyValue cost, int percent)
        {
            float native = cost;
            if (percent == 100 || Array.IndexOf(Percents, percent) < 0 || !(native > 0f) ||
                native > 1000000f || native != Math.Truncate(native)) return cost;
            int scaled = Math.Max(1, ((int)native * percent + 50) / 100);
            return scaled == native ? cost : (CurrencyValue)(float)scaled;
        }

        private static bool ActiveSession()
        {
            return ModMain.Active && GameState.Instance && GameState.IsInGameSession && !GameState.IsLoading &&
                !GameState.Instance.TrialOfIron && GameState.s_playerCharacter && GameState.s_playerCharacter.SessionID != Guid.Empty;
        }

        private static CurrencyValue UnitCost(Recipe recipe)
        {
            var original = recipe.Cost;
            if (session == Guid.Empty || !ActiveSession() || GameState.s_playerCharacter.SessionID != session) return original;
            return Adjust(original, Rate(recipe.ModifiableItem, crafting, enchanting));
        }

        private static void Reset()
        {
            session = Guid.Empty;
            crafting = enchanting = 100;
        }

        internal static void Disable()
        {
            Reset();
            GameResources.OnPreloadGame -= Reset;
            if (patches != null && patches.Active) patches.Disable();
            patches = null;
        }

        private static bool Editable()
        {
            return ActiveSession() && !GameState.InCombat && !Cutscene.CutsceneActive &&
                !GameState.IsCutsceneOrConversationRunning() && PartyEditor.PartyReady() &&
                (!UICraftingManager.Instance || !UICraftingManager.Instance.IsVisible);
        }

        private static void SetRate(int ordinary, int enchant)
        {
            try
            {
                if (ordinary == 100 && enchant == 100) { Disable(); return; }
                if (patches == null) patches = BindAll();
                patches.Enable();
                GameResources.OnPreloadGame -= Reset;
                GameResources.OnPreloadGame += Reset;
                session = GameState.s_playerCharacter.SessionID;
                crafting = ordinary;
                enchanting = enchant;
            }
            catch (Exception error)
            {
                ModMain.FeatureError("crafting costs", error);
                try { Disable(); }
                catch (Exception cleanup) { ModMain.FeatureError("crafting cost rollback", cleanup); }
                Toolkit.Status(Loc.Text("The temporary rule could not be applied. Check the mod log."));
            }
        }

        private static void DrawRate(string label, bool enchant, int key)
        {
            var player = GameState.s_playerCharacter;
            var current = player.SessionID;
            int oldCrafting = crafting, oldEnchanting = enchanting;
            ModMain.DrawChoice(label, Array.IndexOf(Percents, enchant ? enchanting : crafting), Labels, i =>
            {
                if (i < 0 || i >= Percents.Length || !Editable() || player != GameState.s_playerCharacter ||
                    current != player.SessionID || oldCrafting != crafting || oldEnchanting != enchanting) return;
                SetRate(enchant ? oldCrafting : Percents[i], enchant ? Percents[i] : oldEnchanting);
            }, key);
        }

        internal static void Draw()
        {
            if (!Editable()) return;
            if (session != Guid.Empty && session != GameState.s_playerCharacter.SessionID) Reset();
            expanded = OptionsGui.Toggle(expanded, "Crafting and enchanting prices");
            if (!expanded) return;
            GUILayout.Label(Loc.Text("Copper per recipe, rounded to at least one for paid recipes. Ingredients and requirements stay unchanged. Loading a save restores normal prices."));
            PreviewCosts();
            DrawRate("Crafting price", false, 7946);
            DrawRate("Enchanting price", true, 7947);
            if (OptionsGui.Button("Restore normal recipe prices")) SetRate(100, 100);
        }
    }
}
#endif
