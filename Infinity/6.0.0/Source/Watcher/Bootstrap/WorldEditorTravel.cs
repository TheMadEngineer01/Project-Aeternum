using System;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WorldEditor
    {
        // The settings menu cannot be open at the same time as the travel window.
        // Carry a destination, never travel permission, to the next exit in this area.
        private sealed class Route
        {
            internal WorldMap World;
            internal MapData Origin, Destination;
            internal Player Player;
            internal string Scene;
            internal float Expiry;
            internal int FirstMapFrame = -1;
#if BEPINEX
            internal WatcherTravelBudget Budget;
            internal UIWorldMapIcon Icon;
            internal Guid Session;
            internal int Loads;
            internal int? OriginalTime;
#endif
        }

        private static Route route;

        private static bool Visible(MapData map)
        {
            return map != null && !String.IsNullOrEmpty(map.SceneName) && !map.IsBeta && map.IsVisibleToUser;
        }

        private static string MapLabel(MapData map)
        {
            string title = map.DisplayName == null ? null : map.DisplayName.GetText();
            return String.IsNullOrEmpty(title) ? map.SceneName : title + "  ·  " + map.SceneName;
        }

        private static bool Eligible(Route trip)
        {
            return GameState.Instance && !GameState.IsLoading && trip.Player && GameState.s_playerCharacter == trip.Player &&
                trip.World && WorldMap.Instance == trip.World && ReferenceEquals(GameState.Instance.CurrentMap, trip.Origin) &&
                trip.Origin != null && Visible(trip.Destination) && trip.Destination.SceneName == trip.Scene &&
                trip.Origin.SceneName != trip.Scene && trip.Destination.Visibility == MapData.VisibilityType.Unlocked &&
                trip.World.LoadedMaps != null && trip.World.LoadedMaps.Any(m => ReferenceEquals(m, trip.Destination));
        }

        private static void DrawDestinations()
        {
            var world = WorldMap.Instance;
            var manager = UIWorldMapManager.Instance;
            if (route != null)
            {
                DrawJourney(manager);
                if (OptionsGui.Button("Cancel travel request")) ResetTravel();
                return;
            }
            if (!world || !manager || world.LoadedMaps == null || GameState.Instance.CurrentMap == null)
            { Unavailable(); return; }
            GUILayout.Label(Loc.Text("Choose an unlocked destination, then use a normal area exit within five minutes. The game asks you to confirm travel."));
            var destination = Maps.Draw(world, () => manager.GetAllIcons()
                .Where(icon => icon && String.IsNullOrEmpty(icon.VirtualForTag))
                .Select(icon => icon.GetData()).Where(Visible).Distinct(), MapLabel);
            if (!Visible(destination)) return;
            var origin = GameState.Instance.CurrentMap;
            string visit = destination.HasBeenVisited ? Loc.Text("Visited") : Loc.Text("Not yet visited");
            GUILayout.Label(MapLabel(destination) + "  ·  " + visit);
            if (origin.SceneName == destination.SceneName) { GUILayout.Label(Loc.Text("Current area")); return; }
            if (destination.Visibility != MapData.VisibilityType.Unlocked)
            { GUILayout.Label(Loc.Text("Locked destination")); return; }
#if BEPINEX
            DrawTravelRate(destination);
#endif
            if (!OptionsGui.Button("Review destination")) return;
            var trip = new Route { World = world, Origin = origin, Destination = destination,
                Scene = destination.SceneName, Player = GameState.s_playerCharacter };
            if (!Eligible(trip) || !Connected(manager, trip))
            { Toolkit.Status(Loc.Text("No native route from this area.")); return; }
            string duration = String.Empty;
#if BEPINEX
            trip.Session = trip.Player.SessionID;
            trip.Loads = GameState.NumSceneLoads;
            trip.OriginalTime = manager.MasterLinks.TravelTimeBetween(origin, destination)?.TotalSeconds();
            duration = WatcherGameplay.TravelWarning(manager, origin, destination);
            if (!PrepareTravelBudget(trip, manager, ref duration))
            { Toolkit.Status(Loc.Text("This travel time cannot be adjusted. Choose 100% to use the normal duration.")); return; }
            // The review owns the rate now. Even a cancelled review cannot carry it forward.
            travelPercent = 100;
#endif
            Toolkit.Review(Loc.Text("Next exit"), trip.Scene, MapLabel(origin), MapLabel(destination),
                duration + Loc.Text("This requests the normal travel prompt once. Travel advances time and can trigger events and autosaves."),
                () => route == null && Eligible(trip) && ReferenceEquals(Maps.Selected, destination) &&
                    UIWorldMapManager.Instance == manager && ReviewedRoute(manager, trip),
                () => {
                    trip.Expiry = Time.realtimeSinceStartup + 300f;
                    route = trip;
                    return Loc.Text("Next exit") + "  ·  " + trip.Scene;
                });
        }

        private static bool Connected(UIWorldMapManager manager, Route trip)
        {
            return manager && manager.MasterLinks && manager.MasterLinks.GetConnected(trip.Origin, trip.Destination) &&
                manager.MasterLinks.LastStopBetween(trip.Origin, trip.Destination);
        }

        private static void RejectRoute()
        {
            ResetTravel();
            Toolkit.Status(Loc.Text("Travel request expired or route unavailable. Use the normal travel map."));
        }

        private static void ResetTravel()
        {
            route = null;
#if BEPINEX
            travelPercent = 100;
            travelSelection = null;
            ClearTravelBudget();
#endif
        }

        private static bool TimeUnchanged(UIWorldMapManager manager, Route trip)
        {
#if BEPINEX
            if (trip.Budget != null) return CurrentTrip(trip) &&
                manager.MasterLinks.TravelTimeBetween(trip.Origin, trip.Destination)?.TotalSeconds() == trip.Budget.Seconds;
#endif
            return true;
        }

        internal static void Update()
        {
#if BEPINEX
            UpdateTravelBudget();
#endif
            var trip = route;
            if (trip == null) return;
            try
            {
                if (!ModMain.Active || Time.realtimeSinceStartup >= trip.Expiry || GameState.InCombat ||
                    GameState.IsInCutscene || !Eligible(trip))
                { RejectRoute(); return; }
                var manager = UIWorldMapManager.Instance;
                if (!ReviewedRoute(manager,trip)) { RejectRoute(); return; }
                if (!manager.WindowActive() || !InGameHUD.TravelEnabled)
                {
                    if (trip.FirstMapFrame >= 0) RejectRoute();
                    return;
                }
                if (trip.FirstMapFrame < 0) { trip.FirstMapFrame = Time.frameCount; return; }
                // Let the opening input settle. Never accept or replace another modal dialog.
                if (Time.frameCount <= trip.FirstMapFrame + 1) return;
                if (!UIWindowManager.Instance || UIWindowManager.Instance.TopActiveWindow != manager ||
                    !FadeManager.Instance || FadeManager.Instance.IsFadeActive() || GameState.IsCutsceneOrConversationRunning() ||
                    !Connected(manager, trip) || !manager.CurrentIconManager)
                { RejectRoute(); return; }
                var icons = manager.CurrentIconManager.GetIcons();
                var icon = icons.SingleOrDefault(item => item && item.isActiveAndEnabled &&
                    String.IsNullOrEmpty(item.VirtualForTag) && ReferenceEquals(item.GetData(), trip.Destination) &&
                    String.Equals(item.GetName(), trip.Scene, StringComparison.OrdinalIgnoreCase));
                if (!icon || !icon.CanTravel || icon.GetComponentInParent<UIWorldMapIcons>() != manager.CurrentIconManager)
                { RejectRoute(); return; }
#if BEPINEX
                if (trip.Budget != null)
                {
                    if (!TimeUnchanged(manager, trip) || !ArmTravelBudget(trip, icon))
                    { RejectRoute(); return; }
                }
#endif
                route = null;
                icon.OnClick(icon.gameObject);
#if BEPINEX
                if (trip.Budget != null && !trip.Budget.Quoted)
                { RejectRoute(); return; }
#endif
                Toolkit.Status(Loc.Text("Travel confirmation requested.") + "  ·  " + trip.Scene);
            }
            catch (Exception error)
            {
                RejectRoute();
                ModMain.FeatureError("world travel prompt", error);
            }
        }
    }
}
