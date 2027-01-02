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
    internal static partial class WorldEditor
    {
        private const string TravelOwner = "NewIEMod.World.NextExitTime";
        private static readonly string[] TravelRates = { "50%", "75%", "100%", "125%", "150%", "175%", "200%" };
        private static int travelPercent = 100;
        private static MapData travelSelection;
        private static OwnedPatchSet travelHooks;
        private static Route pendingTravel;

        private static bool CanAdjustTravel()
        {
            return ModMain.Active && GameState.Instance && !GameState.Instance.TrialOfIron &&
                !GameState.InCombat && !GameState.IsLoading && GameState.IsInGameSession &&
                !GameState.IsCutsceneOrConversationRunning() && GameState.s_playerCharacter &&
                GameState.s_playerCharacter.SessionID != Guid.Empty;
        }

        private static void DrawTravelRate(MapData destination)
        {
            if (!ReferenceEquals(destination, travelSelection)) travelPercent = 100;
            travelSelection = destination;
            if (!CanAdjustTravel() || pendingTravel != null) { travelPercent = 100; return; }
            ModMain.DrawChoice("Next journey duration", (travelPercent - 50) / 25, TravelRates, i =>
            {
                if (i >= 0 && i < TravelRates.Length && route == null && pendingTravel == null &&
                    ReferenceEquals(Maps.Selected, destination) && CanAdjustTravel()) travelPercent = 50 + i * 25;
            }, 0x4A2813);
            GUILayout.Label(Loc.Text("Applies only to the next reviewed trip. A shorter or longer journey can change timed events."));
        }

        private static bool PrepareTravelBudget(Route trip, UIWorldMapManager manager, ref string warning)
        {
            if (pendingTravel != null) return false;
            if (travelPercent == 100) return true;
            var clock = WorldTime.Instance;
            if (!CanAdjustTravel() || !clock || !ReferenceEquals(travelSelection, trip.Destination)) return false;
            var interval = manager.MasterLinks.TravelTimeBetween(trip.Origin, trip.Destination);
            if (interval == null) return false;
            trip.Budget = WatcherTravelBudget.Prepare(interval.TotalSeconds(), travelPercent);
            if (trip.Budget == null) return false;
            trip.Session = trip.Player.SessionID;
            trip.Loads = GameState.NumSceneLoads;
            var adjusted = WatcherGameplay.TravelHours(trip.Budget.Adjusted, clock.SecondsPerMinute, clock.MinutesPerHour);
            if (adjusted == null) return false;
            warning += string.Format(Loc.Text("Adjusted game hours at {0}% · {1}"), travelPercent, adjusted) + "\n";
            return true;
        }

        private static bool CurrentTrip(Route trip)
        {
            return CanAdjustTravel() && Eligible(trip) && trip.Session == trip.Player.SessionID &&
                trip.Loads == GameState.NumSceneLoads;
        }

        private static MethodInfo TravelHook(string name)
        {
            return typeof(WorldEditor).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        private static MethodInfo TravelTarget(Type type, string name, params Type[] args)
        {
            var m = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic |
                BindingFlags.DeclaredOnly, null, args, null);
            if (m == null || !Compatibility.IsSupportedModule(m.Module)) throw new MissingMethodException(type.Name, name);
            var patches = Harmony.GetPatchInfo(m);
            if (patches != null && patches.Owners.Any(owner => owner != TravelOwner))
                throw new InvalidOperationException("Another mod changes world travel. Use the native duration.");
            return m;
        }

        private static bool ArmTravelBudget(Route trip, UIWorldMapIcon icon)
        {
            if (pendingTravel != null || trip == null || trip.Budget == null || !CurrentTrip(trip) ||
                !icon || !icon.CanTravel || !ReferenceEquals(icon.GetData(), trip.Destination)) return false;
            InstallTravelHooks();
            trip.Icon = icon;
            pendingTravel = trip;
            return true;
        }

        private static void InstallTravelHooks()
        {
            var preview = TravelTarget(typeof(UIWorldMapIcon), "OnClick", typeof(GameObject));
            var consent = TravelTarget(typeof(UIWorldMapIcon), "OnConfirmDialog", typeof(UIMessageBox.Result), typeof(UIMessageBox));
            var debit = TravelTarget(typeof(UIWorldMapManager), "OnContinueTransition", typeof(object), typeof(EventArgs));
            TravelTarget(typeof(UIWorldMapMasterLinks), "TravelTimeTo", typeof(MapData));
            TravelTarget(typeof(UIWorldMapMasterLinks), "TravelTimeBetween", typeof(MapData), typeof(MapData));
            if (travelHooks == null)
                travelHooks = new OwnedPatchSet(TravelOwner,
                    new PatchBinding(preview, transpiler: TravelHook(nameof(TravelIntervals))),
                    new PatchBinding(consent, prefix: TravelHook(nameof(TravelConsent))),
                    new PatchBinding(debit, transpiler: TravelHook(nameof(TravelIntervals))));
            travelHooks.Enable();
        }

        // Only edit the two UI reads. Never patch the path matrix, alter the world
        // clock directly, bypass confirmation or intercept scripted transitions.
        private static IEnumerable<CodeInstruction> TravelIntervals(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var read = typeof(UIWorldMapMasterLinks).GetMethod("TravelTimeTo", new[] { typeof(MapData) });
            bool preview = __originalMethod.DeclaringType == typeof(UIWorldMapIcon);
            int count = 0;
            foreach (var op in instructions)
            {
                yield return op;
                if (read == null || read.ReturnType != typeof(EternityTimeInterval) ||
                    op.opcode != OpCodes.Callvirt || !Equals(read, op.operand)) continue;
                count++;
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                if (!preview) yield return new CodeInstruction(OpCodes.Ldarg_2);
                yield return new CodeInstruction(OpCodes.Call, TravelHook(preview ? nameof(QuoteTravel) : nameof(SpendTravel)));
            }
            if (count != 1) throw new InvalidOperationException("Unexpected travel interval sites.");
        }

        private static EternityTimeInterval QuoteTravel(EternityTimeInterval native, UIWorldMapIcon icon)
        {
            var trip = pendingTravel;
            if (trip == null) return native;
            try
            {
                if (trip.Budget.Quote(icon && icon == trip.Icon && ReferenceEquals(icon.GetData(), trip.Destination) &&
                    CurrentTrip(trip), native?.TotalSeconds() ?? -1))
                    return new EternityTimeInterval(trip.Budget.Adjusted);
            }
            catch (Exception error) { pendingTravel = null; ModMain.FeatureError("travel preview", error); }
            return native;
        }

        private static void TravelConsent(UIWorldMapIcon __instance, UIMessageBox.Result __0)
        {
            var trip = pendingTravel;
            if (trip == null) return;
            try
            {
                trip.Budget.Confirm(__instance && __instance == trip.Icon && __0 == UIMessageBox.Result.AFFIRMATIVE &&
                    FadeManager.Instance && !FadeManager.Instance.IsFadeActive() && CurrentTrip(trip) &&
                    ReferenceEquals(__instance.GetData(), trip.Destination));
            }
            catch (Exception error) { pendingTravel = null; ModMain.FeatureError("travel confirmation", error); }
        }

        private static EternityTimeInterval SpendTravel(EternityTimeInterval native, UIWorldMapManager manager, EventArgs args)
        {
            var trip = pendingTravel;
            if (trip == null) return native;
            pendingTravel = null;
            try
            {
                var transition = args as TransitionEventArgs;
                if (trip.Budget.Spend(manager && manager == UIWorldMapManager.Instance && transition != null &&
                    ReferenceEquals(transition.TargetMap, trip.Destination) && CurrentTrip(trip),
                    native?.TotalSeconds() ?? -1))
                    return new EternityTimeInterval(trip.Budget.Adjusted);
            }
            catch (Exception error) { ModMain.FeatureError("travel duration", error); }
            return native;
        }

        private static void ClearTravelBudget()
        {
            pendingTravel = null;
            if (travelHooks != null && travelHooks.Active) travelHooks.Disable();
        }

        // Defer unpatching until after the game's dialog/transition callback.
        private static void UpdateTravelBudget()
        {
            var trip = pendingTravel;
            if (trip == null)
            {
                if (travelHooks != null && travelHooks.Active) ClearTravelBudget();
                return;
            }
            if (trip.Budget.Closed || !trip.Icon || !CurrentTrip(trip) ||
                (trip.Budget.Quoted && (!UIWorldMapManager.Instance || !UIWorldMapManager.Instance.WindowActive())))
                ClearTravelBudget();
        }
    }
}
#endif
