using System;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WorldEditor
    {
        static bool ReviewedRoute(UIWorldMapManager manager, Route trip)
        {
            return manager && Eligible(trip) && Connected(manager,trip) &&
                trip.Session != Guid.Empty && trip.Session == trip.Player.SessionID &&
                trip.Loads == GameState.NumSceneLoads && TimeUnchanged(manager,trip) &&
                manager.MasterLinks.TravelTimeBetween(trip.Origin,trip.Destination)?.TotalSeconds() == trip.OriginalTime;
        }
        static void DrawJourney(UIWorldMapManager manager)
        {
            var trip = route;
            if (trip == null) return;
            float remaining = trip.Expiry - Time.realtimeSinceStartup;
            if (remaining <= 0 || !ReviewedRoute(manager,trip))
            {
                RejectRoute();
                GUILayout.Label("Journey expired or changed. Choose a route again.");
                return;
            }
            GUILayout.Label(MapLabel(trip.Origin) + " → " + MapLabel(trip.Destination));
            GUILayout.Label("Use a normal exit within " + Mathf.CeilToInt(remaining) + " seconds. Confirm travel in the game.");
            var clock = WorldTime.Instance;
            if (clock && trip.OriginalTime.HasValue)
            {
                int seconds = trip.OriginalTime.Value;
                string normal = WatcherGameplay.TravelHours(seconds,clock.SecondsPerMinute,clock.MinutesPerHour);
                string adjusted = WatcherGameplay.TravelHours(trip.Budget == null ? seconds : trip.Budget.Adjusted,
                    clock.SecondsPerMinute,clock.MinutesPerHour);
                if (normal != null && adjusted != null) GUILayout.Label("Game hours   ·   Normal " + normal + "   ·   Reviewed " + adjusted);
                else GUILayout.Label("Duration unavailable.");
            }
            else GUILayout.Label("Duration unavailable.");
            GUILayout.Label("Travel can trigger timed quests, stronghold events and autosaves.");
        }
    }
}
