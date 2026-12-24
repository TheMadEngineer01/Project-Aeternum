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
    // Only the verified 3.10 roster shape is supported. Slot IDs for authored
    // cutscenes, the six special GUIDs and the normal XP rules stay unchanged.
    internal static class PartyRosterHooks
    {
        private const string Owner = "NewIEMod.PartyRoster";
        internal const int NativeSlots = 6;
        internal const int PrimarySlots = 12;
        private const int FormationSlots = PrimarySlots * 2;
        private const int StorageSlots = PrimarySlots * 5;
        private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static |
                                         BindingFlags.Instance | BindingFlags.DeclaredOnly;
        private static readonly FieldInfo Selected = typeof(PartyMemberAI).GetField("s_selectedPartyMembers", All);
        private static readonly FieldInfo Condensed = typeof(PartyMemberAI).GetField("s_condensedList", All);
        private static readonly Dictionary<int, int[]> Constants = new Dictionary<int, int[]>();
        private static PatchBinding[] bindings;
        private static OwnedPatchSet hooks;
        private static PartyMemberAI[] originalParty, originalCondensed, extendedParty, extendedCondensed;
        private static GameObject[] originalSelected, extendedSelected;

        internal static bool Active { get { return hooks != null && hooks.Active; } }

        internal static bool AtTitle()
        {
            return !GameState.IsLoading && !GameState.IsInGameSession &&
                PartyMemberAI.PartyMembers != null && PartyMemberAI.PartyMembers.All(member => !member);
        }

        internal static bool CanRestore()
        {
            return AtTitle() && PartyMemberAI.PartyMembers == extendedParty && Selected.GetValue(null) == extendedSelected &&
                Condensed.GetValue(null) == extendedCondensed && extendedSelected.All(member => !member) &&
                extendedCondensed.All(member => !member) && originalParty != null && originalSelected != null &&
                originalCondensed != null && originalParty.All(member => !member) &&
                originalSelected.All(member => !member) && originalCondensed.All(member => !member);
        }

        internal static int LoadCapacity()
        {
            if (Active)
            {
                if (PartyMemberAI.PartyMembers != extendedParty || Selected.GetValue(null) != extendedSelected ||
                    Condensed.GetValue(null) != extendedCondensed || Conflict())
                    throw new InvalidOperationException("Expanded party ownership changed.");
                return PrimarySlots;
            }
            // Defer only to an actual roster provider. An unrelated panel
            // postfix must not silently suspend the six-slot load safeguard.
            if (AppDomain.CurrentDomain.GetAssemblies().Any(a =>
                String.Equals(a.GetName().Name, "GatherYourParty", StringComparison.OrdinalIgnoreCase))) return 0;
            var setter = typeof(PartyMemberAI).GetMethod("set_Slot", All);
            var info = Harmony.GetPatchInfo(setter);
            if (info != null && info.Transpilers.Any(p => p.owner != Owner)) return 0;
            var roster = PartyMemberAI.PartyMembers;
            if (roster == null || roster.Length != NativeSlots * 5)
                throw new InvalidOperationException("Unrecognized native party storage.");
            return NativeSlots;
        }

        internal static bool Conflict()
        {
            if (AppDomain.CurrentDomain.GetAssemblies().Any(a =>
                string.Equals(a.GetName().Name, "GatherYourParty", StringComparison.OrdinalIgnoreCase))) return true;
            if (bindings == null) Prepare();
            foreach (var binding in bindings)
            {
                var info = Harmony.GetPatchInfo(binding.Target);
                if (info == null) continue;
                foreach (var owner in info.Owners)
                    if (owner != Owner && !(binding.Target.MetadataToken == Compatibility.RuntimeToken(binding.Target.Module, 100668544) && owner == "NewIEMod.UI.Layout")) return true;
            }
            return false;
        }

        internal static void Enable()
        {
            if (Active) return;
            if (!AtTitle() || Conflict()) throw new InvalidOperationException("Party size requires an unclaimed, empty roster.");
            originalParty = PartyMemberAI.PartyMembers;
            originalSelected = (GameObject[])Selected.GetValue(null);
            originalCondensed = (PartyMemberAI[])Condensed.GetValue(null);
            if (originalParty.Length != 30 || originalSelected == null || originalSelected.Length != 30 ||
                originalCondensed == null || originalCondensed.Length != 30 || originalSelected.Any(x => x) ||
                originalCondensed.Any(x => x)) throw new InvalidOperationException("Unexpected party storage.");
            // Five rows: active, pets and three summon rows. Install on the Unity
            // thread while the title is idle. Never migrate a live save's actors.
            extendedParty = new PartyMemberAI[StorageSlots];
            extendedCondensed = new PartyMemberAI[StorageSlots];
            extendedSelected = new GameObject[StorageSlots];
            hooks.Enable();
            try
            {
                Selected.SetValue(null, extendedSelected);
                Condensed.SetValue(null, extendedCondensed);
                PartyMemberAI.PartyMembers = extendedParty;
            }
            catch
            {
                Selected.SetValue(null, originalSelected);
                Condensed.SetValue(null, originalCondensed);
                PartyMemberAI.PartyMembers = originalParty;
                hooks.Disable();
                throw;
            }
        }

        internal static void Disable()
        {
            // The master switch checks this before disabling. On process exit
            // never contract an occupied roster or discard live pets/summons.
            if (!Active || !CanRestore()) return;
            hooks.Disable();
            Selected.SetValue(null, originalSelected);
            Condensed.SetValue(null, originalCondensed);
            PartyMemberAI.PartyMembers = originalParty;
            originalParty = extendedParty = originalCondensed = extendedCondensed = null;
            originalSelected = extendedSelected = null;
            PartyPanels.Restore();
        }

        private static MethodInfo Target(Type type, string name, int token)
        {
            if (!Compatibility.IsSupportedModule(type.Module)) throw new InvalidOperationException("Unsupported roster module.");
            int runtimeToken = Compatibility.RuntimeToken(type.Module, token);
            var method = type.GetMethods(All).SingleOrDefault(m => m.Name == name && m.MetadataToken == runtimeToken);
            if (method == null) throw new MissingMethodException(type.Name, name);
            return method;
        }

        private static MethodInfo Patch(string name) { return typeof(PartyRosterHooks).GetMethod(name, All); }

        private static PatchBinding Width(Type type, string name, int token, params int[] expected)
        {
            var target = Target(type, name, token);
            Constants[target.MetadataToken] = expected;
            if (type == typeof(PartyMemberAI) && name == "SwapWith")
                return new PatchBinding(target, prefix: Patch(nameof(BeforeSwap)), postfix: Patch(nameof(AfterSwap)),
                    transpiler: Patch(nameof(Rewrite)));
            return new PatchBinding(target, postfix: PartyPanels.Postfix(token), transpiler: Patch(nameof(Rewrite)));
        }

        private static void Prepare()
        {
            var p = typeof(PartyMemberAI);
            var batch = new[]
            {
                Width(p, "Reset", 100663543, 30),
                Width(p, "EnsurePartyMemberSelected", 100663596, 30),
                Width(p, "GetSelectedLeaderSlot", 100663612, 30),
                Width(p, "GetBestMember", 100663622, 6, 6),
                Width(p, "GetPartyMembersByDistance", 100663624, 6),
                Width(p, "GetClosestPrimaryMember", 100663625, 6),
                Width(p, "SwapWith", 100663638, 6, 6, 30, -6),
                Width(p, "IsInPartyList", 100663641, 30, 6),
                Width(p, "CompressPartyMembers", 100663642, 6),
                Width(p, "set_Slot", 100663645, 30, -6, 12),
                Width(p, "IsPrimaryPartyMemberSelected", 100663650, 6),
                Width(p, "IsSelectedPartyMember", 100663651, 6),
                Width(p, "get_NextAvailablePrimarySlot", 100663653, 6),
                Width(p, "get_MyAnimalSlot", 100663654, 6),
                Width(p, "GetNextAvailableSummonSlot", 100663657, 12, 6, 30, 12, 6, 30),
                Width(p, "RecalculateFormationIndexOrder", 100663665, 12, 30),
                Width(p, "GetPartyMemberAtFormationIndex", 100663666, 12),
                Width(typeof(UIFormationsManager), "OnBeforeRemovePartyMember", 100669833, 30, 6, 11),
                Width(typeof(Player), "TryPlayPartySound", 100665179, 6),
                Width(typeof(Player), "ObjectClicked", 100665185, 30),
                Width(typeof(Player), "PerformSelection", 100665194, 30),
                Width(typeof(InGameSelectionTargeting), "SelectPartyAfterCombat", 100666443, 30),
                Width(typeof(InGameSelectionTargeting), "DoSelectAll", 100666446, 30),
                Width(typeof(SceneTransition), "Update", 100678824, 6),
                Width(typeof(Trigger), "CanTrigger", 100678682, 30),
                Width(typeof(Scripts), "RemoveItemIncludingEquipped", 100672784, 6),
                Width(typeof(Scripts), "TransferItemFromParty", 100672805, 6),
                Width(typeof(UIPartyPortraitBar), "Update", 100668544, 6),
                Width(typeof(UIPartyManagementParty), "Init", 100670858, 6),
                Width(typeof(UIPartyManagementParty), "Reload", 100670859, 6),
                Width(typeof(UIPartyManagementIcon), "OnClick", 100670846, 6),
                Width(typeof(UILootPartySelector), "Init", 100670654, 6, 6),
                Width(typeof(UIRestConfirmBox), "InitPartyGrid", 100670920, 6),
                Width(typeof(UIInventoryRowPanel), "Init", 100670313, 6),
                new PatchBinding(Target(p, "CacheFormationLeader", 100663617), transpiler: Patch(nameof(GuardFormation))),
                new PatchBinding(Target(typeof(UIFormationsManager), "RecalculateRemovedPartyMemberInFormation", 100669831),
                    transpiler: Patch(nameof(GuardFormation))),
                new PatchBinding(Target(typeof(Health), "HaveRandomAlivePartyMemberSay", 100672451),
                    transpiler: Patch(nameof(ExtendReactionList))),
                new PatchBinding(Target(typeof(UIPartyPortraitBar), "Start", 100668542), prefix: Patch(nameof(PreparePortraits))),
                new PatchBinding(Target(typeof(SceneTransition), "GetMarkerPositionBySlot", 100678853), prefix: Patch(nameof(UseExtraMarker))),
                new PatchBinding(Target(typeof(PartyWaypoint), "GetMarkerPositionBySlot", 100674511), prefix: Patch(nameof(UseExtraMarker)))
            };
            hooks = new OwnedPatchSet(Owner, batch);
            bindings = batch;
        }

        private static IEnumerable<CodeInstruction> Rewrite(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToArray();
            var expected = Constants[__originalMethod.MetadataToken];
            int index = 0;
            foreach (var instruction in code)
            {
                int n = instruction.opcode == OpCodes.Ldc_I4_6 ? 6 :
                    instruction.opcode == OpCodes.Ldc_I4_S ? Convert.ToInt32(instruction.operand) : 0;
                if (n != 6 && n != 11 && n != 12 && n != 30) continue;
                if (index >= expected.Length || n != Math.Abs(expected[index]))
                    throw new InvalidOperationException("Unexpected party constant in " + __originalMethod.Name);
                if (expected[index++] < 0) continue; // Native six-GUID lookup.
                instruction.opcode = OpCodes.Ldc_I4_S;
                instruction.operand = (sbyte)(n == 6 ? PrimarySlots : n == 11 ? FormationSlots - 1 :
                    n == 12 ? FormationSlots : StorageSlots);
            }
            if (index != expected.Length) throw new InvalidOperationException("Party constants missing in " + __originalMethod.Name);
            return code;
        }

        private static void PreparePortraits(ref UIPartyPortrait[] ___m_Portraits)
        {
            // Start builds and subscribes each portrait from its own prefab.
            if (___m_Portraits != null && ___m_Portraits.Length == NativeSlots)
                Array.Resize(ref ___m_Portraits, PrimarySlots);
        }

        private static void BeforeSwap(PartyMemberAI __instance, out int __state)
        {
            __state = __instance.Slot;
        }

        private static void AfterSwap(PartyMemberAI __instance, int __0, int __state)
        {
            // SwapWith updates the dragged actor's destination alias only.
            // Refresh the displaced actor's alias at the old slot, including
            // when a drag crosses from slot 5 to slot 6.
            if ((uint)__state >= NativeSlots || (uint)__0 >= PrimarySlots || __state == __0 ||
                __instance.Slot != __0 || PartyMemberAI.PartyMembers[__0] != __instance) return;
            var displaced = PartyMemberAI.PartyMembers[__state];
            if (displaced && displaced.Slot == __state && !displaced.Secondary)
                SpecialCharacterInstanceID.Add(displaced.gameObject, SpecialCharacterInstanceID.s_slotGuids[__state]);
        }

        // Preserve the native draw, life checks, exclusions and voice cooldown.
        // An ordinary six-member group consumes exactly its usual random draws.
        private static List<int> IncludeExtraMembers(List<int> candidates)
        {
            for (int slot = NativeSlots; slot < PrimarySlots; slot++)
                if (PartyMemberAI.PartyMembers[slot]) candidates.Add(slot);
            return candidates;
        }

        private static IEnumerable<CodeInstruction> ExtendReactionList(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int end = 1 + NativeSlots * 3;
            var add = typeof(List<int>).GetMethod("Add", new[] { typeof(int) });
            if (code.Count <= end || code[0].opcode != OpCodes.Newobj ||
                !Equals(code[0].operand, typeof(List<int>).GetConstructor(Type.EmptyTypes)) ||
                code[end].opcode != OpCodes.Stloc_0)
                throw new InvalidOperationException("Unexpected party reaction list.");
            for (int slot = 0; slot < NativeSlots; slot++)
            {
                int i = 1 + slot * 3;
                if (code[i].opcode != OpCodes.Dup || !code[i + 1].LoadsConstant((long)slot) || !code[i + 2].Calls(add))
                    throw new InvalidOperationException("Unexpected party reaction candidate.");
            }
            code.Insert(end, new CodeInstruction(OpCodes.Call, Patch(nameof(IncludeExtraMembers))));
            return code;
        }

        // The engine has 24 formation vectors. Temporary summons follow their
        // owner with index -1 and cannot serve as formation leaders. The removal
        // callback runs before the departing actor's slot has been cleared.
        private static bool SkipFormationLeader(PartyMemberAI member)
        {
            return member.BeingRemoved || (uint)member.DesiredFormationIndex >= FormationSlots;
        }

        private static int CountFormationMembers()
        {
            int count = 0;
            for (int slot = 0; slot < FormationSlots; slot++)
                if (PartyMemberAI.PartyMembers[slot]) count++;
            return count;
        }

        private static IEnumerable<CodeInstruction> GuardFormation(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var code = instructions.ToArray();
            bool leader = __originalMethod.DeclaringType == typeof(PartyMemberAI);
            var source = typeof(PartyMemberAI).GetMethod(leader ? "get_BeingRemoved" : "NumMembers", All);
            var op = leader ? OpCodes.Callvirt : OpCodes.Call;
            var site = code.Single(i => i.opcode == op && Equals(i.operand, source));
            site.opcode = OpCodes.Call;
            site.operand = Patch(leader ? nameof(SkipFormationLeader) : nameof(CountFormationMembers));
            return code;
        }

        private static bool UseExtraMarker(Component __instance, int __0, bool __1, ref Vector3 __result)
        {
            // Both callers pass the owner's slot, reversed as 5 - slot on
            // arrival. Thus 6..11 map to 0..5, and -1..-6 map to 5..0.
            int index = __0 % NativeSlots;
            if (index < 0) index += NativeSlots;
            var transition = __instance as SceneTransition;
            Transform marker = null;
            if (transition)
            {
                var points = transition.PartyInteractionPoints;
                if (points != null && index < points.Length) marker = points[index];
            }
            else
            {
                var points = ((PartyWaypoint)__instance).Waypoints;
                if (points != null && index < points.Length && points[index]) marker = points[index].transform;
            }
            if (__0 == index && marker) return true;

            // Native markers form two columns and three rows. Repeat that
            // block behind the authored points without editing the scene.
            // Retain the independent right-hand offset for secondary actors.
            var root = __instance.transform;
            var point = marker ? marker.position : root.position +
                root.right * (index % 2 == 0 ? -1f : 1f) + root.forward * (index / 2 - 1);
            if (__0 != index) point -= root.forward * 3f;
            if (__1) point += marker ? marker.right : root.right;
            RaycastHit hit;
            __result = Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out hit, 4f) ? hit.point : point;
            return false;
        }
    }
}
#endif
