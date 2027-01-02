using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;

namespace NewIEMod
{
    public static partial class AbilityFeatures
    {
        private const string FigurineOwner = "NewIEMod.Infinity.Figurines";
        private static OwnedPatchSet figurinePatch;
        private static MethodInfo figurineEndUse;

        private static bool ForeignFigurinePatch()
        {
            var info = Harmony.GetPatchInfo(figurineEndUse);
            if (info != null)
                foreach (string owner in info.Owners)
                    if (owner != FigurineOwner) return true;
            return false;
        }

        private static void SetUnlimitedPatch(bool enabled)
        {
            if (!enabled)
            {
                if (figurinePatch != null && figurinePatch.Active) figurinePatch.Disable();
                return;
            }
            if (figurinePatch == null)
            {
                figurineEndUse = typeof(Consumable).GetMethod("EndUse", new[] { typeof(UnityEngine.GameObject) });
                if (figurineEndUse == null || !Compatibility.IsSupportedModule(figurineEndUse.Module) ||
                    figurineEndUse.GetMethodBody() == null)
                    throw new InvalidOperationException("Unknown consumable lifecycle.");
                using (var sha = SHA256.Create())
                {
                    var code = figurineEndUse.GetMethodBody().GetILAsByteArray();
                    if (BitConverter.ToString(sha.ComputeHash(code)).Replace("-", "") !=
                        "4446956254CFA66E56C023B7C756F34CC73DBCBB5E78E8C104199599F167C18E")
                        throw new InvalidOperationException("Unknown consumable debit.");
                }
                figurinePatch = new OwnedPatchSet(FigurineOwner,
                    new PatchBinding(figurineEndUse, transpiler: Patch("RouteFigurineCost")));
            }
            if (ForeignFigurinePatch()) throw new InvalidOperationException("Another mod edits consumable costs.");
            figurinePatch.Enable();
        }

        // Replace exactly the +1 of original.m_usageCounter += 1. Keep native
        // destruction logic, cleanup, accounting and the cast object untouched.
        private static IEnumerable<CodeInstruction> RouteFigurineCost(IEnumerable<CodeInstruction> instructions)
        {
            var rows = new List<CodeInstruction>(instructions);
            var original = typeof(Consumable).GetField("m_originalItem");
            var counter = typeof(Consumable).GetField("m_usageCounter", BindingFlags.NonPublic | BindingFlags.Instance);
            int found = -1;
            for (int i = 4; i + 2 < rows.Count; ++i)
            {
                if (rows[i - 4].opcode != OpCodes.Ldarg_0 || rows[i - 3].opcode != OpCodes.Ldfld ||
                    !Equals(rows[i - 3].operand, original) || rows[i - 2].opcode != OpCodes.Dup ||
                    rows[i - 1].opcode != OpCodes.Ldfld || !Equals(rows[i - 1].operand, counter) ||
                    rows[i].opcode != OpCodes.Ldc_I4_1 || rows[i + 1].opcode != OpCodes.Add ||
                    rows[i + 2].opcode != OpCodes.Stfld || !Equals(rows[i + 2].operand, counter)) continue;
                if (found >= 0) throw new InvalidOperationException("Ambiguous consumable debit.");
                found = i;
            }
            if (found < 0 || original == null || counter == null)
                throw new InvalidOperationException("Missing consumable debit.");
            rows[found].opcode = OpCodes.Ldarg_0;
            rows.Insert(found + 1, new CodeInstruction(OpCodes.Call, Patch("FigurineCost")));
            return rows;
        }

        private static int FigurineCost(Consumable cast)
        {
            try
            {
                if (figurineRules == null || !ModMain.Active || !cast ||
                    cast.Type != Consumable.ConsumableType.Figurine || cast.UsageType != Consumable.UsageMode.Fixed) return 1;
                var item = cast.m_originalItem;
                FigurineLease lease;
                QuickbarInventory bar;
                if (item && figurineLeases.TryGetValue(item, out lease) && lease.Unlimited && FigurineWorld() &&
                    item.UsageCount == lease.Limit && item.UsageType == lease.Recovery &&
                    EquippedFigurines().TryGetValue(item, out bar) && bar && bar == lease.Bar &&
                    item.DisplayName.StringID == lease.Id && NativeFigurines.Matches(item, lease.Recovery) &&
                    !ForeignFigurinePatch()) return 0;
            }
            catch (Exception) { /* Unresolved ownership uses the original cost. */ }
            return 1;
        }
    }
}
