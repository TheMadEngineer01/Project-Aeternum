using System;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WatcherExploration
    {
        // The normal keyboard latch remains suppressed while a controller is in use.
        // This one-shot action is issued only after an explicit in-menu confirmation.
        sealed class LocalWalk
        {
            internal Guid Session;
            internal int Scene;
            internal GameObject[] Group;
            internal Vector3 Origin, Target;
            internal float Expiry;
            internal float ClosedAt = -1f;
            internal bool Confirmed;
        }
        static LocalWalk localWalk;
        static int direction, distance;
        static string pathReport;
        static readonly string[] bearings = {"Up", "Up right", "Right", "Down right", "Down", "Down left", "Left", "Up left"};
        static readonly string[] distances = {"2 m", "4 m", "6 m", "8 m", "10 m", "12 m"};
        static bool LocalContext()
        {
            return ModMain.Active && GameState.Instance && !GameState.Instance.TrialOfIron &&
                GameState.IsInGameSession && !GameState.IsLoading && !GameState.InCombat &&
                !GameState.IsCutsceneOrConversationRunning() && Application.isFocused &&
                GameState.ApplicationIsFocused && GameState.s_playerCharacter &&
                GameState.s_playerCharacter.SessionID != Guid.Empty && GameState.Instance.CurrentMap != null &&
                !UIWindowManager.IsMessageBoxShowing() && !UIOnScreenKeyboardWindow.IsOpen &&
                FadeManager.Instance && !FadeManager.Instance.IsFadeActive() &&
                (!UIWorldMapManager.Instance || !UIWorldMapManager.Instance.WindowActive());
        }

        static bool LocalValid(LocalWalk request)
        {
            return LocalContext() && request.Scene == GameState.NumSceneLoads &&
                request.Session == GameState.s_playerCharacter.SessionID && Time.unscaledTime <= request.Expiry &&
                request.Group.Length > 0 && request.Group[0] &&
                (request.Group[0].transform.position - request.Origin).sqrMagnitude < .01f &&
                request.Group.SequenceEqual(PartyMemberAI.GetSelectedPartyMembers());
        }

        static void PreviewLocal()
        {
            localWalk = null;
            pathReport = "Choose controllable walkers on the same floor during exploration.";
            var camera = Camera.main;
            if (!LocalContext() || !camera || !camera.orthographic) return;
            var group = PartyMemberAI.GetSelectedPartyMembers().ToArray();
            if (group.Length == 0 || !group[0]) return;
            Vector3 right = camera.transform.right, up = camera.transform.up;
            right.y = up.y = 0f;
            if (right.sqrMagnitude < .01f || up.sqrMagnitude < .01f) return;
            float angle = direction * Mathf.PI / 4f;
            Vector3 heading = right.normalized * Mathf.Sin(angle) + up.normalized * Mathf.Cos(angle);
            Vector3 origin = group[0].transform.position;
            Vector3 target = origin + heading.normalized * ((distance + 1) * 2);
            if (!Walk(group,target,false,true))
            {
                pathReport = feedback ?? "No complete formation path on this floor. Change direction or distance.";
                return;
            }
            localWalk = new LocalWalk { Group = group, Scene = GameState.NumSceneLoads,
                Session = GameState.s_playerCharacter.SessionID, Origin = origin, Target = target,
                Expiry = Time.unscaledTime + 30f };
            pathReport = "Reachable   ·   " + group.Length + " selected   ·   " + bearings[direction] +
                "   " + distances[distance] + "   ·   Map position " + target.x.ToString("0.0") + ", " + target.z.ToString("0.0");
        }
        static void LocalButton(string key, Action run)
        {
            if (OptionsGui.Button(key)) BepInExOptions.QueueControlsAction(key,run);
        }
        static void DrawLocal()
        {
            GUILayout.Label("Local walking   ·   Choose a direction on screen from the first selected walker. Normal exits still apply.");
            ModMain.DrawChoice("Walk direction",direction,bearings,i => {
                if (i >= 0 && i < bearings.Length) { direction = i; localWalk = null; pathReport = null; }
            }, 0x4A2814);
            ModMain.DrawChoice("Walk distance",distance,distances,i => {
                if (i >= 0 && i < distances.Length) { distance = i; localWalk = null; pathReport = null; }
            }, 0x4A2815);
            LocalButton("Preview local path", PreviewLocal);
            if (pathReport != null) GUILayout.Label(pathReport);
            if (localWalk != null)
            {
                if (localWalk.Confirmed) GUILayout.Label("Walk confirmed. Close the Toolkit within 15 seconds to start moving.");
                else LocalButton("Confirm local walk", () => {
                    if (localWalk == null || !LocalValid(localWalk)) return;
                    localWalk.Confirmed = true;
                    localWalk.Expiry = Time.unscaledTime + 15f;
                });
                LocalButton("Cancel local walk", () => { localWalk = null; pathReport = "Local walk cancelled."; });
            }
            GUILayout.Label("Camera follow   ·   " + (!Options.Follow ? "Off" : BepInExOptions.ControllerActive ?
                "Native gamepad camera" : following && !suppressed ? "Following" : "On for the next walk"));
        }
        static void TickLocal()
        {
            var intent = localWalk;
            if (intent == null) return;
            if (!LocalValid(intent)) { localWalk = null; pathReport = "Selection, area or time changed. Preview again."; return; }
            if (BepInExOptions.Open && intent.ClosedAt < 0) return;
            if (intent.ClosedAt < 0) intent.ClosedAt = Time.unscaledTime;
            if (intent.Confirmed && !BepInExOptions.Open && (GameState.Paused || !UIWindowManager.KeyInputAvailable) &&
                Time.unscaledTime - intent.ClosedAt < .5f) return;
            localWalk = null;
            pathReport = null;
            if (!intent.Confirmed) return;
            // Recheck all context and formation guards, even after a successful preview.
            if (!ShortcutFeatures.PadContext(true) || InfinityToolkit.Hub.Visible || BepInExOptions.Open || GameState.Paused || !UIWindowManager.KeyInputAvailable || GameInput.BlockAllKeys ||
                GameInput.DisableInput || GameState.s_playerCharacter.IsActionCursor() ||
                (UIAreaMapManager.Instance && UIAreaMapManager.Instance.WindowActive()) ||
                UICamera.inputHasFocus || (UIInput.current && UIInput.current.selected) || !InGameHUD.Instance ||
                Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2) ||
                !Walk(intent.Group,intent.Target,false))
                pathReport = "Local walk cancelled. Check party control, pause and obstacles.";
        }
    }
}
