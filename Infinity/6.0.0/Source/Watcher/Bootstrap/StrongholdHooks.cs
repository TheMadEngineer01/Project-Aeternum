using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NewIEMod.Core;

namespace NewIEMod
{
    // Hooks bind only while the corresponding rule is configured. All default paths
    // go through the game, including timers, checks, rewards, assignments and costs.
    internal static partial class StrongholdHooks
    {
        private static readonly BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
        private static readonly BindingFlags Instance = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static readonly FieldInfo Delayed = typeof(Stronghold).GetField("m_VisitorsToArriveDelayed", Instance);
        private static readonly FieldInfo DilemmaStreak = typeof(Stronghold).GetField("m_CurrentUnresolvedDilemmaStreak", Instance);
        private static OwnedPatchSet tiers, capacity, defense, visitors;
        [ThreadStatic] private static Arrival activeArrival;
        private static StrongholdSettings Current { get { return StrongholdPanel.Current; } }

        private static MethodInfo Patch(string name)
        {
            return typeof(StrongholdHooks).GetMethod(name, Static) ?? throw new MissingMethodException(name);
        }

        private static PatchBinding Edit(Type type, string method, string patch)
        {
            return new PatchBinding(type.GetMethod(method, Instance), transpiler: Patch(patch));
        }

        public static void Configure(StrongholdSettings rules)
        {
            if (rules != null && rules.AdventureTier != 0)
            {
                if (tiers == null) tiers = new OwnedPatchSet("NewIEMod.CaedNua.Offers",
                    Edit(typeof(StrongholdEvent), "ProcessSpawnAdventure", nameof(OfferHook)));
                tiers.Enable();
            }
            else if (tiers != null && tiers.Active) tiers.Disable();
            if (rules != null && rules.Capacity > 0)
            {
                if (capacity == null) capacity = new OwnedPatchSet("NewIEMod.CaedNua.Roster",
                    Edit(typeof(Stronghold), "WhyCantHireHireling", nameof(CapacityHook)),
                    Edit(typeof(UIStrongholdHirelingCapacityLabel), "Reload", nameof(CapacityHook)));
                capacity.Enable();
            }
            else if (capacity != null && capacity.Active) capacity.Disable();
            if (rules != null && (rules.AwayVictory || rules.ProtectBuildings || rules.ProtectHirelings))
            {
                if (defense == null) defense = new OwnedPatchSet("NewIEMod.CaedNua.Defense",
                    Edit(typeof(StrongholdAttack), "AutoResolve", nameof(DefenseHook)),
                    new PatchBinding(typeof(Stronghold).GetMethod(nameof(Stronghold.GatherDamageables), Instance),
                        postfix: Patch(nameof(FilterTargets))));
                defense.Enable();
            }
            else if (defense != null && defense.Active) defense.Disable();
            if (rules != null && rules.HasPriority)
            {
                if (visitors == null) visitors = new OwnedPatchSet("NewIEMod.CaedNua.Arrivals",
                    new PatchBinding(typeof(StrongholdEvent).GetMethod("ProcessRandomEvent", Instance),
                        prefix: Patch(nameof(ChooseArrival)), finalizer: Patch(nameof(EndArrival))),
                    new PatchBinding(typeof(StrongholdVisitor).GetMethod(nameof(StrongholdVisitor.GetAppearanceWeight), Instance),
                        postfix: Patch(nameof(FilterVisitor))),
                    Edit(typeof(StrongholdEvent), "HandleGuestHireling", nameof(GuestHook)));
                visitors.Enable();
            }
            else if (visitors != null && visitors.Active) visitors.Disable();
        }

        private static void RequireSingle(int count)
        {
            if (count != 1) throw new InvalidOperationException("Unexpected Caed Nua method layout.");
        }

        private static IEnumerable<CodeInstruction> OfferHook(IEnumerable<CodeInstruction> instructions)
        {
            var add = typeof(Stronghold).GetMethod(nameof(Stronghold.AddAdventure), Instance);
            int count = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Callvirt && Equals(instruction.operand, add))
                {
                    count++;
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = Patch(nameof(Offer));
                }
                yield return instruction;
            }
            RequireSingle(count);
        }

        private static void Offer(Stronghold h, StrongholdAdventure.Type rolled)
        {
            var rules = Current;
            if (rules == null || rules.AdventureTier == 0 || !StrongholdPanel.Ready(h))
            {
                h.AddAdventure(rolled);
                return;
            }
            var tier = (StrongholdAdventure.Type)rules.AdventureTier;
            var offers = h.GetAdventuresAvailable;
            int before = offers.Count;
            h.AddAdventure(tier);
            if (!rules.RepeatTier && offers.Count == before + 1 && offers[before].AdventureType == tier)
            {
                // Never remove a Harmony patch while its caller is running. The
                // dormant hook uses the original roll until the next configuration.
                rules.AdventureTier = 0;
                StrongholdPanel.SaveRuleChange();
            }
        }

        private static IEnumerable<CodeInstruction> CapacityHook(IEnumerable<CodeInstruction> instructions)
        {
            var field = typeof(Stronghold).GetField(nameof(Stronghold.MaxHirelings));
            int count = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, field))
                {
                    count++;
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = Patch(nameof(ReadCapacity));
                }
                yield return instruction;
            }
            RequireSingle(count);
        }

        internal static IEnumerable<StrongholdHireling> Roster(Stronghold h)
        {
            return (h.StandardHirelings ?? Array.Empty<StrongholdHireling>())
                .Concat(h.GuestHirelings ?? Array.Empty<StrongholdGuestHireling>())
                .Where(x => x != null && x.HirelingPrefab && !String.IsNullOrEmpty(x.HiredGlobalVariableName));
        }

        internal static int Limit(Stronghold h)
        {
            return Math.Max(h.MaxHirelings, Roster(h).Select(x => x.HiredGlobalVariableName).Distinct().Count());
        }

        private static int ReadCapacity(Stronghold h)
        {
            var rules = Current;
            if (rules == null || rules.Capacity <= h.MaxHirelings || !StrongholdPanel.Ready(h)) return h.MaxHirelings;
            return rules.Capacity <= Limit(h) ? rules.Capacity : h.MaxHirelings;
        }

        internal static int Capacity(Stronghold h) { return ReadCapacity(h); }

        private static IEnumerable<CodeInstruction> DefenseHook(IEnumerable<CodeInstruction> instructions)
        {
            // Immediately before native AutoResolve stores its rolled damage budget.
            var code = instructions.ToList();
            int count = 0;
            for (int i = 0; i < code.Count; i++)
            {
                if (i >= 2 && code[i - 2].opcode == OpCodes.Ldc_I4_2 && code[i - 1].opcode == OpCodes.Add
                    && code[i].opcode == OpCodes.Stloc_1 && code[i].labels.Count == 0)
                {
                    count++;
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Call, Patch(nameof(DamageBudget)));
                }
                yield return code[i];
            }
            RequireSingle(count);
        }

        private static int DamageBudget(int damage, Stronghold h)
        {
            if (Current != null && Current.AwayVictory && StrongholdPanel.Ready(h)
                && GameState.Instance.CurrentMap != null && !GameState.Instance.CurrentMapIsStronghold) return 0;
            return damage;
        }

        private static void FilterTargets(Stronghold __instance, SortedList<int, List<Stronghold.Damageables>> __result)
        {
            var rules = Current;
            if (rules == null || __result == null || !StrongholdPanel.Ready(__instance)
                || (!rules.ProtectBuildings && !rules.ProtectHirelings)) return;
            for (int i = __result.Count - 1; i >= 0; i--)
            {
                var list = __result.Values[i];
                list.RemoveAll(item => item.isUpgrade ? rules.ProtectBuildings : rules.ProtectHirelings);
                if (list.Count == 0) __result.RemoveAt(i);
            }
            // Unspent damage can become debt under the native auto-resolution rules.
        }

        internal const string Initial = "Azzuro:initial", Return = "Azzuro:return";
        internal static string GuestId(StrongholdGuestHireling guest) { return "Guest:" + guest.HiredGlobalVariableName; }
        internal static string VisitorId(StrongholdVisitor visitor) { return "Visitor:" + visitor.Tag; }

        private const string MerchantDilemma = "b_merchant_dilemma";

        // The first request is a prestigious visitor. Only later trade offers
        // are rare-item merchants. Resolve by the authored condition, never by
        // a translated display name, and do not change the story variable.
        internal static bool IsInitialMerchant(StrongholdVisitor visitor)
        {
            return visitor != null && visitor.VisitorType == StrongholdVisitor.Type.PrestigiousVisitor
                && visitor.DilemmaResolutionGlobalVariable != null
                && visitor.DilemmaResolutionGlobalVariable.Name == MerchantDilemma;
        }

        internal static bool IsReturningMerchant(StrongholdVisitor visitor)
        {
            return visitor != null && visitor.VisitorType == StrongholdVisitor.Type.RareItemMerchant
                && visitor.AppearanceConditionalVariable == MerchantDilemma;
        }

        private sealed class Arrival
        {
            internal Stronghold Owner;
            internal StrongholdVisitor Visitor;
            internal StrongholdVisitor[] Returns;
            internal StrongholdGuestHireling Guest;
            internal string Id;
            internal int Score;
            internal Guid Campaign;
        }

        private static bool EligibleDilemma(Stronghold h, StrongholdVisitor visitor)
        {
            // GetRandomNewVisitor first checks the unresolved streak across the
            // requested type, before looking at appearance weights. Skip a blocked
            // preference so it cannot consume an opportunity for the next rule.
            if (!(DilemmaStreak?.GetValue(h) is int streak)) return false;
            return streak < h.MaximumUnresolvedDilemmaStreak || visitor.HasUnresolvedDilemma()
                || !h.Visitors.Any(v => v != null && v.VisitorType == visitor.VisitorType
                    && !h.HasVisitor(v) && !h.IsVisitorDead(v) && !h.VisitorIsBusy(v) && v.HasUnresolvedDilemma());
        }

        private static bool Eligible(Stronghold h, StrongholdVisitor visitor)
        {
            return visitor != null && visitor.VisitorPrefab && !visitor.AppearOnlyByScript
                && !String.IsNullOrEmpty(visitor.Tag) && !h.HasVisitor(visitor)
                && !h.IsVisitorDead(visitor) && !h.VisitorIsBusy(visitor)
                && visitor.GetAppearanceWeight(h) > 0f && EligibleDilemma(h, visitor)
                && (visitor.VisitorType != StrongholdVisitor.Type.PrisonerRequest || h.PrisonerCount() > 0);
        }

        // The game's single random-event roll is raised by Prestige + Security - 30.
        // Preserve natural reachability. Only the explicit Azzuro preference permits
        // a below-threshold merchant, never a scripted, dead or disallowed visitor.
        private static Arrival Candidate(Stronghold h, string id)
        {
            int low = 0;
            var selection = new Arrival { Owner = h, Id = id };
            bool merchant = id == Initial || id == Return;
            if (merchant)
            {
                int stage = GlobalVariables.Instance.GetVariable(MerchantDilemma);
                if (id == Initial)
                {
                    if (stage != 0) return null;
                    var first = h.Visitors.Where(IsInitialMerchant).Take(2).ToArray();
                    if (first.Length != 1 || !Eligible(h, first[0])) return null;
                    selection.Visitor = first[0];
                    low = 111;
                }
                else
                {
                    if (stage != 1) return null;
                    selection.Returns = h.Visitors.Where(v => IsReturningMerchant(v) && Eligible(h, v)).ToArray();
                    if (selection.Returns.Length == 0) return null;
                    low = 121;
                }
            }
            else if (id.StartsWith("Guest:", StringComparison.Ordinal))
            {
                var guest = h.GuestHirelings.FirstOrDefault(g => g != null && GuestId(g) == id);
                if (guest == null || !guest.HirelingPrefab || h.HasHireling(guest)
                    || h.GetPrestige() < guest.MinimumPrestige
                    || (!String.IsNullOrEmpty(guest.CanHireGlobalVariableName)
                        && GlobalVariables.Instance.GetVariable(guest.CanHireGlobalVariableName) <= 0)) return null;
                selection.Guest = guest;
                low = 71;
            }
            else
            {
                var v = h.Visitors.FirstOrDefault(item => item != null && VisitorId(item) == id);
                if (IsInitialMerchant(v) || !Eligible(h, v)) return null;
                switch (v.VisitorType)
                {
                    case StrongholdVisitor.Type.BadVisitor: low = 51; break;
                    case StrongholdVisitor.Type.PrisonerRequest: low = 81; break;
                    case StrongholdVisitor.Type.Supplicant: low = 101; break;
                    case StrongholdVisitor.Type.PrestigiousVisitor: low = 111; break;
                    case StrongholdVisitor.Type.RareItemMerchant:
                        if (!IsReturningMerchant(v) || GlobalVariables.Instance.GetVariable(MerchantDilemma) != 1) return null;
                        merchant = true;
                        low = 121;
                        break;
                    default: return null;
                }
                selection.Visitor = v;
            }
            int shift = h.GetPrestige() + h.GetSecurity() - 30;
            if (shift > low + 8 || (shift + 100 < low && !(merchant && Current.AllowAzzuroPrestigeOverride))) return null;
            selection.Score = Math.Max(low, shift + 1) - shift;
            return selection;
        }

        private static void ChooseArrival(StrongholdEvent __instance, Stronghold stronghold, out Arrival __state)
        {
            __state = null;
            var h = stronghold;
            if (activeArrival != null || Current == null || StrongholdPanel.ActiveQueue.Length == 0 || !StrongholdPanel.Ready(h)
                || !GlobalVariables.Instance || !h.HasUpgrade(StrongholdUpgrade.Type.MainKeep)
                || h.GetVisitors.Count != 0 || h.GuestHirelingAvailable != null
                || h.Visitors == null || h.GuestHirelings == null
                || !(Delayed?.GetValue(h) is List<StrongholdVisitorArrival> pending) || pending.Count != 0) return;
            foreach (string id in StrongholdPanel.ActiveQueue)
            {
                var next = Candidate(h, id);
                if (next == null) continue;
                next.Campaign = StrongholdPanel.Campaign;
                __state = activeArrival = next;
                __instance.RandomValue1 = next.Score;
                __instance.RandomValue2 = 1;
                break;
            }
        }

        private static void FilterVisitor(StrongholdVisitor __instance, Stronghold stronghold, ref float __result)
        {
            var choice = activeArrival;
            if (choice == null || choice.Owner != stronghold) return;
            if (choice.Returns != null && __instance.VisitorType == StrongholdVisitor.Type.RareItemMerchant
                && !choice.Returns.Contains(__instance)) __result = 0f;
            if (choice.Visitor != null
                && __instance.VisitorType == choice.Visitor.VisitorType && __instance != choice.Visitor)
                __result = 0f;
        }

        private static IEnumerable<CodeInstruction> GuestHook(IEnumerable<CodeInstruction> instructions)
        {
            var field = typeof(Stronghold).GetField(nameof(Stronghold.GuestHirelings));
            int count = 0;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.opcode == OpCodes.Ldfld && Equals(instruction.operand, field))
                {
                    count++;
                    yield return new CodeInstruction(OpCodes.Ldarg_2);
                    yield return new CodeInstruction(OpCodes.Call, Patch(nameof(GuestPool)));
                }
            }
            RequireSingle(count);
        }

        private static StrongholdGuestHireling[] GuestPool(StrongholdGuestHireling[] original, Stronghold h)
        {
            var choice = activeArrival;
            return choice != null && choice.Owner == h && choice.Guest != null ? new[] { choice.Guest } : original;
        }

        private static void EndArrival(Arrival __state, Exception __exception)
        {
            if (__state == null || !ReferenceEquals(activeArrival, __state)) return;
            activeArrival = null;
            var h = __state.Owner;
            if (__exception != null || !h || Current == null || __state.Campaign != StrongholdPanel.Campaign ||
                StrongholdPanel.ActiveQueue.Length < 2 || !StrongholdPanel.ActiveQueue.Contains(__state.Id)) return;
            bool arrived = __state.Guest != null ? h.GuestHirelingAvailable == __state.Guest
                : __state.Visitor != null ? h.HasVisitor(__state.Visitor)
                : __state.Returns != null && h.GetVisitors.Any(v => __state.Returns.Contains(v));
            if (!arrived) return;
            Current.SetQueue(__state.Campaign, StrongholdPanel.ActiveQueue.Where(id => id != __state.Id).Concat(new[] { __state.Id }).ToArray());
            StrongholdPanel.SaveRuleChange();
        }
    }
}
