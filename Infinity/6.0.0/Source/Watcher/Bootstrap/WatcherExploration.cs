using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;
using UnityEngine.AI;

namespace NewIEMod
{
    public sealed class ExplorationKeys
    {
        public KeyBinding Forward = new KeyBinding(), Back = new KeyBinding(), Left = new KeyBinding(), Right = new KeyBinding(), Map = new KeyBinding();
        public bool Follow;
        internal KeyBinding[] Values() { return new[] { Forward, Back, Left, Right, Map }; }
        internal void Assign(int n, KeyBinding value)
        {
            switch (n) { case 0: Forward = value; break; case 1: Back = value; break; case 2: Left = value; break; case 3: Right = value; break; case 4: Map = value; break; }
        }
    }

    internal static partial class WatcherExploration
    {
        internal static readonly string[] labels = { "Move forward", "Move back", "Move left", "Move right", "Walk from local map" };
        private static bool expanded, suppressed, waitForRelease;
        private static OwnedPatchSet hook;
        private static float retry;
        private static string feedback;
        private static ExplorationKeys Options { get { return ModMain.Preferences?.WalkKeys; } }
        private static readonly Dictionary<PartyMemberAI, AI.Player.Move> walking = new Dictionary<PartyMemberAI, AI.Player.Move>();
        private static PartyMemberAI following;
        private static AI.Player.Move followOrder;
        private static int sceneLoad;
        private static Vector3? marked;
        private static GameObject[] markedGroup;
        private static Guid markedPlayer;
        private static float expiry;
        private static bool firstTickAfterMap;
        private static NavMeshPath path;

        private static bool Conflict(int index, KeyBinding value)
        {
            if (value == null || value.keyCode == KeyCode.None) return false;
            if (!WatcherMenu.Allowed(value, Compatibility.UsesUmmCoexistence)) return true;
            var keys = Options.Values();
            for (int i = 0; i < keys.Length; ++i)
                if (i != index && keys[i] != null && keys[i].keyCode == value.keyCode && keys[i].modifiers == value.modifiers) return true;
            return ShortcutFeatures.ConflictExceptExploration(value, ModMain.Preferences.Shortcuts?.Bindings() ?? new KeyBinding[0], -1) != null;
        }
        internal static bool Reserved(KeyBinding binding)
        {
            if (binding == null || binding.keyCode == KeyCode.None || Options == null) return false;
            return Options.Values().Any(x => x != null && x.keyCode == binding.keyCode && x.modifiers == binding.modifiers);
        }
        internal static void Draw()
        {
            if (OptionsGui.Button("Exploration controls")) expanded = !expanded;
            if (!expanded) return;
            if (Options == null) ModMain.Preferences.WalkKeys = new ExplorationKeys();
            GUILayout.Label(Loc.Text("Bind unused keys. Hold the map key while clicking the local map. Close the map to walk. Mouse input cancels following."));
            DrawLocal();
            var values = Options.Values();
            for (int i = 0; i < values.Length; ++i)
            {
                int row = i;
                GUILayout.BeginHorizontal();
                try
                {
                    GUILayout.Label(Loc.Text(labels[i]));
                    BepInExOptions.DrawBinding(values[i] ?? new KeyBinding(), labels[i], binding =>
                    {
                        if (Conflict(row, binding)) { feedback = "Choose another key. This binding is reserved or in use."; return; }
                        if (row == 4) MapHook(binding.keyCode != KeyCode.None);
                        Options.Assign(row, binding);
                        WatcherShortcuts.Changed();
                        feedback = null;
                    });
                }
                finally { GUILayout.EndHorizontal(); }
                if (Conflict(row, values[row])) GUILayout.Label(Loc.Text("Choose another key. This binding is reserved or in use."));
            }
            Options.Follow = OptionsGui.Toggle(Options.Follow, "Follow selected walkers");
            if (feedback != null) GUILayout.Label(Loc.Text(feedback));
        }

        private static bool Held(int index, KeyBinding key)
        {
            return !WatcherShortcuts.Suppress && key != null && key.keyCode != KeyCode.None && key.Pressed() && !Conflict(index,key) &&
                !Input.GetKey(KeyCode.LeftWindows) && !Input.GetKey(KeyCode.RightWindows) && !Input.GetKey(KeyCode.AltGr);
        }

        internal static void Enable()
        {
            MapHook(Options?.Map != null && Options.Map.keyCode != KeyCode.None && !Conflict(4,Options.Map));
        }

        private static void MapHook(bool enable)
        {
            if (!enable) { if (hook != null && hook.Active) hook.Disable(); return; }
            if (hook == null) hook = new OwnedPatchSet("NewIEMod.AreaWalk",
                new PatchBinding(typeof(UIAreaMap).GetMethod("FocusCameraOnPointer", Type.EmptyTypes),
                    postfix: typeof(WatcherExploration).GetMethod(nameof(Mark), BindingFlags.Static | BindingFlags.NonPublic)));
            if (!hook.Active) hook.Enable();
        }

        private static bool Safe()
        {
            return ModMain.Active && GameState.Instance && GameState.IsInGameSession && GameState.s_playerCharacter &&
                !GameState.IsLoading && !GameState.InCombat && !GameState.IsCutsceneOrConversationRunning() &&
                !GameState.Instance.TrialOfIron && Application.isFocused && !BepInExOptions.ControllerActive && !BepInExOptions.Open &&
                FadeManager.Instance && !FadeManager.Instance.IsFadeActive() && !UIWindowManager.IsMessageBoxShowing() &&
                (!UIWorldMapManager.Instance || !UIWorldMapManager.Instance.WindowActive()) &&
                !UIOnScreenKeyboardWindow.IsOpen && !(UIInput.current && UIInput.current.selected);
        }

        // Use the same map transform and margins as the native camera click.
        // Reject off-layer or ambiguous targets rather than snapping across floors.
        private static void Mark(UIAreaMap __instance, Camera ___m_uiCamera)
        {
            try
            {
                // A later click, including one without the walk key, supersedes the old intent.
                if (Input.GetMouseButton(0)) ClearMark();
                if (!Safe() || !Held(4,Options.Map) || !Input.GetMouseButton(0) || !___m_uiCamera ||
                    !UIAreaMapManager.Instance || !UIAreaMapManager.Instance.WindowActive() || !LevelInfo.Instance) return;
                var view = UIAreaMapManager.Instance;
                var map = LevelInfo.Instance;
                Vector3 pos = __instance.transform.worldToLocalMatrix.MultiplyPoint3x4(___m_uiCamera.ScreenToWorldPoint(GameInput.MousePosition));
                float x = pos.x / view.AreaMapWidthFillPercentage + .5f;
                float y = pos.y / view.AreaMapHeightFillPercentage + .5f;
                marked = null;
                if (!(x >= 0f && x <= 1f && y >= 0f && y <= 1f)) return;
                var point = map.m_backgroundQuadOrigin + map.m_backgroundQuadAxisX * (map.m_backgroundQuadWidth * x)
                    + map.m_backgroundQuadAxisY * (map.m_backgroundQuadHeight * y);
                markedGroup = PartyMemberAI.GetSelectedPartyMembers().ToArray();
                if (markedGroup.Length == 0 || !markedGroup[0]) return;
                // Map positions are on the background plane. Intersect the orthographic
                // view ray with the current floor, then require a valid native path.
                var camera = Camera.main;
                if (!camera || !camera.orthographic) return;
                var dir = camera.transform.forward;
                if (Mathf.Abs(dir.y) < .01f) return;
                marked = point + dir * ((markedGroup[0].transform.position.y - point.y) / dir.y);
                markedPlayer = GameState.s_playerCharacter.SessionID;
                sceneLoad = GameState.NumSceneLoads;
                expiry = Time.unscaledTime + 15;
                firstTickAfterMap = true;
            }
            catch (Exception e) { ClearMark(); ModMain.FeatureError("map walk", e); }
        }

        private static bool Reachable(Vector3 origin, Vector3 destination, out Vector3 result)
        {
            if (path == null) path = new NavMeshPath();
            NavMeshHit from, to;
            result = origin;
            if (!NavMesh.SamplePosition(origin, out from, .6f, NavMesh.AllAreas) ||
                !NavMesh.SamplePosition(destination, out to, .65f, NavMesh.AllAreas) ||
                Mathf.Abs(to.position.y - origin.y) > .75f ||
                !GameState.s_playerCharacter.IsPositionOnWalkMesh(to.position) ||
                !NavMesh.CalculatePath(from.position, to.position, NavMesh.AllAreas, path) ||
                path.status != NavMeshPathStatus.PathComplete) return false;
            result = to.position;
            return true;
        }

        private static bool Walk(GameObject[] group, Vector3 target, bool hold, bool preview = false)
        {
            feedback = null;
            if (group.Length == 0 || group.Length > 12 || group.Distinct().Count() != group.Length) return false;
#if BEPINEX
            List<WatcherGameplay.TrapBox> known;
            if (!WatcherGameplay.CheckWalk(out known))
            { feedback = "Cannot verify a clear route past visible traps."; return false; }
#endif
            var actors = new List<PartyMemberAI>();
            var destinations = new List<Vector3>();
            var old = new List<Vector3>();
            try
            {
                foreach (var go in group)
                {
                    var member = go ? go.GetComponent<PartyMemberAI>() : null;
                    if (!member || member.Secondary || !member.Selected || !member.IsActiveInParty ||
                        !member.IsControllable || member.IsDead || member.IsUnconscious || !member.Mover || member.Mover.Frozen ||
                        member.StateManager == null || member.StateManager.IsCurrentlyAttackingState ||
                        member.StateManager.QueuedState != null) return false;
                    Vector3 reachable;
                    if (!Reachable(go.transform.position, target, out reachable)) return false;
                    int slot;
                    old.Add(member.DesiredRotationPosition);
                    try
                    {
                        member.DesiredRotationPosition = member.CalculateFormationPosition(reachable, false, out slot);
                        member.ResolveDesiredRotationPosition(reachable, actors);
                    }
                    finally { actors.Add(member); }
                    if (!Reachable(go.transform.position, member.DesiredRotationPosition, out reachable)) return false;
#if BEPINEX
                    if (!WatcherGameplay.PathClear(known, path, go.transform.position, reachable, member.Mover.Radius))
                    { feedback = "Cannot verify a clear route past visible traps."; return false; }
#endif
                    destinations.Add(reachable);
                }
            }
            finally
            {
                for (int i = 0; i < actors.Count; i++) if (actors[i]) actors[i].DesiredRotationPosition = old[i];
            }
            if (preview) return true;
            for (int i = 0; i < actors.Count; i++)
            {
                var actor = actors[i];
                var move = actor.StateManager.CurrentState as AI.Player.Move;
                bool reuse = move != null;
                if (!reuse) move = AIStateManager.StatePool.Allocate<AI.Player.Move>();
                move.Destination = destinations[i];
                move.Range = .05f;
                move.ShowDestinationCircle = !hold;
                if (!reuse) actor.StateManager.PushState(move,true);
                else move.OnEnter();
                if (hold) walking[actor] = move;
                if (i == 0 && Options.Follow && !suppressed) { following = actor; followOrder = move; }
            }
            return true;
        }

        private static void Release(bool stop)
        {
            if (following && walking.ContainsKey(following))
            {
                following = null;
                followOrder = null;
            }
            foreach (var pair in walking)
                if (stop && pair.Key && pair.Key.StateManager != null && ReferenceEquals(pair.Key.StateManager.CurrentState, pair.Value))
                    pair.Key.StateManager.PopState(pair.Value);
            walking.Clear();
        }

        private static void ClearMark()
        {
            firstTickAfterMap = false;
            marked = null; markedGroup = null; markedPlayer = Guid.Empty; expiry = 0;
        }

        private static void Interrupt(bool cancelMark)
        {
            // Do not pop a state that the engine can have repurposed for a click or a cutscene.
            Release(false);
            if (cancelMark) ClearMark();
            following = null; followOrder = null; suppressed = false; waitForRelease = true;
        }

        internal static bool CanResume(ref bool waiting, bool held)
        {
            if (!held) waiting = false;
            return !waiting;
        }

        internal static void Disable()
        {
            try { localWalk = null; pathReport = null; Interrupt(true); }
            finally { MapHook(false); }
        }

        internal static void Tick()
        {
            if (localWalk != null)
            {
                try { TickLocal(); }
                catch (Exception error)
                { localWalk = null; pathReport = "Local walk unavailable."; ModMain.FeatureError("local walk",error); }
            }
            if (Options == null || !Safe() || sceneLoad != GameState.NumSceneLoads)
            {
                Interrupt(true); sceneLoad = GameState.NumSceneLoads;
                return;
            }
            if (UIAreaMapManager.Instance && UIAreaMapManager.Instance.WindowActive()) { Interrupt(false); return; }
            if (GameState.s_playerCharacter.IsActionCursor() || GameState.Paused ||
                Input.GetMouseButton(0) || Input.GetMouseButton(1) || Input.GetMouseButton(2))
            { Interrupt(true); return; }
            // HideWindow can precede the native key-availability refresh by one tick.
            // Keep only this map click for that tick. Never dispatch while input is blocked.
            bool closingMap = firstTickAfterMap && marked.HasValue;
            firstTickAfterMap = false;
            if (!ShortcutFeatures.ContextAllows(true))
            {
                bool pendingRefresh = closingMap && !UIWindowManager.KeyInputAvailable &&
                    GameState.ApplicationIsFocused && GameState.Instance.CurrentMap != null && InGameHUD.Instance &&
                    !Cutscene.CutsceneActive && !GameInput.BlockAllKeys && !GameInput.DisableInput && !UICamera.inputHasFocus &&
                    markedPlayer == GameState.s_playerCharacter.SessionID && Time.unscaledTime <= expiry &&
                    markedGroup.SequenceEqual(PartyMemberAI.GetSelectedPartyMembers());
                Interrupt(!pendingRefresh);
                return;
            }
            if (marked.HasValue)
            {
                var target = marked.Value;
                marked = null;
                suppressed = false;
                if (Time.unscaledTime <= expiry && markedPlayer == GameState.s_playerCharacter.SessionID &&
                    markedGroup.SequenceEqual(PartyMemberAI.GetSelectedPartyMembers()) && !Walk(markedGroup,target,false))
                    feedback = feedback ?? "No complete path on this floor.";
                ClearMark();
            }
            if (waitForRelease && !CanResume(ref waitForRelease,
                Options.Values().Take(4).Any(key => key != null && key.keyCode != KeyCode.None && Input.GetKey(key.keyCode)))) return;
            int x = (Held(3,Options.Right) ? 1 : 0) - (Held(2,Options.Left) ? 1 : 0);
            int z = (Held(0,Options.Forward) ? 1 : 0) - (Held(1,Options.Back) ? 1 : 0);
            bool pressing = (x | z) != 0;
            if (!pressing)
            {
                if (walking.Count != 0) Release(true);
                suppressed = false;
            }
            else if (Time.unscaledTime >= retry)
            {
                retry = Time.unscaledTime + .12f;
                var leader = PartyMemberAI.FirstSelectedPartyMember;
                var camera = Camera.main;
                if (!leader || !camera || walking.Keys.Any(m => !m || !m.Selected)) { Release(true); return; }
                var offset = camera.transform.right * x + camera.transform.up * z;
                offset.y = 0;
                if (!Walk(PartyMemberAI.GetSelectedPartyMembers().ToArray(), leader.transform.position + offset.normalized * 1.4f,true))
                    Release(true);
            }
            // A held direction can issue several short orders. Manual camera input
            // must still win during the idle frames between those orders.
            if (!following && (!pressing || suppressed || !Options.Follow)) return;
            if (!Options.Follow || !CameraControl.Instance || !CameraControl.Instance.PlayerControlEnabled ||
                CameraControl.Instance.IsFollowingUnit() || Mathf.Abs(Input.mouseScrollDelta.y) > 0 ||
                (Input.anyKey && !pressing) || GameInput.GetControl(MappedControl.PAN_CAMERA) ||
                GameInput.GetControl(MappedControl.PAN_CAMERA_LEFT) || GameInput.GetControl(MappedControl.PAN_CAMERA_RIGHT) ||
                GameInput.GetControl(MappedControl.PAN_CAMERA_UP) || GameInput.GetControl(MappedControl.PAN_CAMERA_DOWN) ||
                GameInput.GetControl(MappedControl.ZOOM_IN) || GameInput.GetControl(MappedControl.ZOOM_OUT) ||
                GameInput.GetControl(MappedControl.RESET_ZOOM))
            { following = null; followOrder = null; suppressed = true; return; }
            if (!following) return;
            var manager = following.StateManager;
            if (!following.Selected || manager == null || !ReferenceEquals(manager.CurrentState, followOrder))
            {
                AI.Player.Move owned;
                bool betweenSteps = pressing && following.Selected && manager != null &&
                    manager.CurrentState is AI.Player.Wait && manager.QueuedState == null &&
                    walking.TryGetValue(following, out owned) && ReferenceEquals(owned, followOrder);
                following = null;
                followOrder = null;
                suppressed = !betweenSteps;
                return;
            }
            CameraControl.Instance.FocusOnPointNotCancel(following.transform.position,.12f);
        }
    }
}
