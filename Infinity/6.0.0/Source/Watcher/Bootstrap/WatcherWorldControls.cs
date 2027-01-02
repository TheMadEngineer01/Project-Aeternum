using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using UnityEngine;
using NewIEMod.Core;

namespace NewIEMod
{
    internal static class WatcherWorldControls
    {
        static Settings Prefs { get { return ModMain.Preferences; } }
        static WatcherTuning State { get { return Prefs.Tuning; } }
        static WatcherTuning previous;
        static Guid owner;
        static int loads;
        static float lastZoom, nextCheck;
        static bool focused, minimized, wasSneaking, wasFighting, resume, entering, initialized;
        static OwnedPatchSet pan;
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr handle);
        static bool Playable
        {
            get { return ModMain.Active && GameState.Instance && GameState.IsInGameSession && GameState.s_playerCharacter &&
                !GameState.IsLoading && !Cutscene.CutsceneActive && !GameState.IsCutsceneOrConversationRunning() &&
                !GameState.CurrentSceneIsTransitionScene() && (!FadeManager.Instance || !FadeManager.Instance.IsFadeActive()); }
        }
        static bool Safe { get { return Playable && !GameState.InCombat; } }
        internal static float Engagement(float width) { return State.Display.SeparateWidth ? State.Display.Engagement : width; }
        internal static float Background(MusicManager.SoundCategory channel)
        {
            var d=State.Display;
            if (minimized && d.MuteMinimized) return 0;
            switch(channel)
            {
                case MusicManager.SoundCategory.MUSIC: return d.Music*.01f;
                case MusicManager.SoundCategory.VOICE: return d.Dialogue*.01f;
                case MusicManager.SoundCategory.EFFECTS: return d.Effects*.01f;
                default: return 1;
            }
        }
        static bool IsMinimized()
        {
            if (Application.platform != RuntimePlatform.WindowsPlayer) return false;
            using (var app=System.Diagnostics.Process.GetCurrentProcess()) return IsIconic(app.MainWindowHandle);
        }
        static void PanX(ref Vector3 __result) { if (Playable) __result *= State.Camera.Pan * (State.Camera.ReverseX ? -1 : 1); }
        static void PanY(ref Vector3 __result) { if (Playable) __result *= State.Camera.Pan * (State.Camera.ReverseY ? -1 : 1); }
        static PatchBinding Axis(string axis)
        {
            var getter=typeof(CameraControl).GetMethod("get_CameraPanDelta"+axis,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
            if (getter==null || getter.ReturnType!=typeof(Vector3) || getter.GetParameters().Length!=0)
                throw new InvalidOperationException("Unsupported camera axis");
            return new PatchBinding(getter,postfix:typeof(WatcherWorldControls).GetMethod("Pan"+axis,BindingFlags.Static|BindingFlags.NonPublic));
        }
        static void AdjustPan()
        {
            var c=State.Camera;
            if (!c.ReverseX && !c.ReverseY && c.Pan==1) { if (pan!=null && pan.Active) pan.Disable(); return; }
            if (pan==null) pan=new OwnedPatchSet("NewIEMod.Watcher.Pan",Axis("X"),Axis("Y"));
            if (!pan.Active) pan.Enable();
        }
        internal static void Disable()
        {
            owner=Guid.Empty; initialized=resume=entering=wasFighting=wasSneaking=false;
            lastZoom=nextCheck=0; minimized=false;
            try { WatcherVisuals.Clear(); }
            finally { if (pan!=null && pan.Active) pan.Disable(); }
        }
        static bool Zoom(float requested)
        {
            var z=SyncCameraOrthoSettings.Instance;
            if (!z || GameState.Option==null || !Playable) return false;
            float current=z.GetZoomLevel();
            float next=State.Zoom(requested,GameState.Option.MinZoom,GameState.Option.MaxZoom,current);
            if (Mathf.Abs(next-current)>.0001f) z.SetZoomLevel(next,true);
            return true;
        }
        internal static bool Command(string id)
        {
            if (!Playable) return false;
            switch (id)
            {
                case "SpeedUp": case "SpeedDown": case "SpeedReset":
                    return Safe && ModMain.ConfigureExplorationSpeed(id=="SpeedReset" ? 1 :
                        Mathf.Clamp(Prefs.ExplorationSpeed+(id=="SpeedUp" ? .25f : -.25f),TimeFeatures.MinimumMultiplier,TimeFeatures.MaximumMultiplier));
                case "ScoutToggle":
                    if (!Safe) return false;
                    resume=false;
                    Stealth.GlobalSetInStealthMode(!Stealth.AnyStealthInStealthMode()); return true;
                case "CenterParty":
                    var camera=CameraControl.Instance;
                    if (!camera) return false;
                    var group=PartyMemberAI.OnlyPrimaryPartyMembers.Where(m=>m && m.IsActiveInParty && m.gameObject.activeInHierarchy).ToArray();
                    if (group.Length==0) return false;
                    Vector3 center=Vector3.zero;
                    foreach (var m in group) center+=m.transform.position;
                    camera.FocusOnPoint(center/group.Length,.3f); return true;
                case "ZoomReset":
                    if (!SyncCameraOrthoSettings.Instance) return false;
                    if (CameraFeatures.ResetActive) return Zoom(CameraFeatures.ResetValue);
                    SyncCameraOrthoSettings.Instance.ResetZoomLevel(); return true;
                case "ZoomIn": case "ZoomOut":
                    var z=SyncCameraOrthoSettings.Instance;
                    return z && Zoom(z.GetZoomLevel()+(id=="ZoomIn" ? -1 : 1)*State.Camera.Step);
                default: return false;
            }
        }
        internal static void Tick()
        {
            if (Time.realtimeSinceStartup < nextCheck) return;
            nextCheck=Time.realtimeSinceStartup+.2f;
            Prefs.Tuning.Normalize();
            var t=State;
            bool blur=!Application.isFocused;
            bool iconic=blur && t.Display.MuteMinimized && IsMinimized();
            if (initialized && focused && blur && t.Display.PauseOnBlur && Playable && TimeController.IsSafeToPause && TimeController.Instance)
                TimeController.Instance.SafePaused=true;
            bool refresh=!initialized || focused==blur || iconic!=minimized || !previous.Display.Equals(t.Display);
            focused=!blur; minimized=iconic;
            if ((TimeFeatures.Speeds.Any || t.Speed.Any) && !TimeFeatures.Speeds.Equals(t.Speed))
                TimeFeatures.Apply(Prefs.ExplorationSpeed,Prefs.LegacyUtility.GameSpeed,t.Speed);
            if (!initialized || !previous.Camera.Equals(t.Camera)) AdjustPan();
            if (!initialized || !previous.Motion.Equals(t.Motion)) MovementFeatures.RefreshTuning();
            if (refresh)
            {
                if (UtilityFeatures.AudioActive) UtilityFeatures.RefreshAudio();
                CircleWidthFeatures.RefreshWidths();
            }
            previous=t; initialized=true;
            if (!GameState.IsInGameSession || !GameState.s_playerCharacter || GameState.IsLoading || GameState.CurrentSceneIsTransitionScene())
            {
                WatcherVisuals.Clear();
                if (!GameState.IsLoading && !GameState.IsInGameSession) { owner=Guid.Empty; lastZoom=0; }
                return;
            }
            Guid session=GameState.s_playerCharacter.SessionID;
            if (session!=owner || loads!=GameState.NumSceneLoads)
            {
                WatcherVisuals.Clear();
                bool travel=session==owner && session!=Guid.Empty;
                if (!travel) { lastZoom=0; wasSneaking=false; }
                resume=travel && wasSneaking && t.Motion.OnTravel;
                entering=true; wasFighting=false; owner=session; loads=GameState.NumSceneLoads;
            }
            WatcherVisuals.Tick(t.Display);
            if (GameState.InCombat)
            {
                if (!wasFighting) resume=t.Motion.AfterCombat && wasSneaking;
                wasFighting=true;
            }
            if (!Playable) return;
            var z=SyncCameraOrthoSettings.Instance;
            if (z)
            {
                if (entering && t.Camera.Remember && lastZoom>0) Zoom(lastZoom);
                else if (t.Camera.Bounds) Zoom(z.GetZoomLevel());
                lastZoom=t.Camera.Remember ? z.GetZoomLevel() : 0;
            }
            if (!Safe) return;
            if ((entering && (t.Motion.OnArrival || (resume && t.Motion.OnTravel))) ||
                (resume && wasFighting && t.Motion.AfterCombat))
                if (!Stealth.AnyStealthInStealthMode()) Stealth.GlobalSetInStealthMode(true);
            entering=resume=wasFighting=false;
            wasSneaking=Stealth.AnyStealthInStealthMode();
        }
        internal static float Slider(string name,float v,float lo,float hi,float step)
        {
            GUILayout.Label(name+"  "+v.ToString("0.###"));
            return OptionsGui.SteppedSlider(name,v,lo,hi,step);
        }
        static void Run(string id,string label)
        {
            if (OptionsGui.Button(label) && !Command(id)) GUILayout.Label("Unavailable during this scene.");
        }
        internal static void DrawDisplay()
        {
            var d=State.Display;
            WatcherVisuals.Colors(ref d);
            if (Prefs.LegacyUtility.CustomCircleWidth)
            {
                d.SeparateWidth=OptionsGui.Toggle(d.SeparateWidth,"Set engagement width separately");
                if (d.SeparateWidth) d.Engagement=Slider("Engagement width",d.Engagement,.005f,.2f,.005f);
            }
            if (Prefs.BackgroundAudio)
            {
                d.Music=Slider("Background music %",d.Music,0,100,5);
                d.Dialogue=Slider("Background dialogue %",d.Dialogue,0,100,5);
                d.Effects=Slider("Background effects %",d.Effects,0,100,5);
                d.MuteMinimized=OptionsGui.Toggle(d.MuteMinimized,"Mute when minimized on Windows");
            }
            d.PauseOnBlur=OptionsGui.Toggle(d.PauseOnBlur,"Pause when the game loses focus. Resume manually.");
            Prefs.Tuning.Display=d;
        }
        internal static void DrawCamera()
        {
            var c=State.Camera;
            c.Bounds=OptionsGui.Toggle(c.Bounds,"Limit zoom within the game's supported range");
            if (c.Bounds)
            {
                c.Min=Slider("Minimum zoom",c.Min,.5f,1.95f,.05f);
                c.Max=Slider("Maximum zoom",Mathf.Max(c.Max,c.Min+.05f),c.Min+.05f,2,.05f);
            }
            c.Step=Slider("Zoom step",c.Step,.05f,.5f,.05f);
            c.Pan=Slider("Pan sensitivity",c.Pan,.25f,2,.05f);
            c.ReverseX=OptionsGui.Toggle(c.ReverseX,"Reverse horizontal panning");
            c.ReverseY=OptionsGui.Toggle(c.ReverseY,"Reverse vertical panning");
            c.Remember=OptionsGui.Toggle(c.Remember,"Remember zoom through area changes");
            Prefs.Tuning.Camera=c;
            if (!Playable) return;
            Run("ZoomIn","Zoom in"); Run("ZoomOut","Zoom out"); Run("ZoomReset","Reset zoom now"); Run("CenterParty","Center party");
            foreach (var m in PartyMemberAI.OnlyPrimaryPartyMembers)
                if (m && m.IsActiveInParty && m.gameObject.activeInHierarchy && m.GetComponent<CharacterStats>() &&
                    OptionsGui.Button("Center on "+m.GetComponent<CharacterStats>().Name()) && CameraControl.Instance && Playable)
                    CameraControl.Instance.FocusOnObject(m.gameObject,.3f);
        }
        internal static void DrawMovement()
        {
            var m=State.Motion;
            m.Walk=Slider("Walk multiplier when walking",m.Walk,.5f,1.5f,.05f);
            m.Run=Slider("Run multiplier when running",m.Run,.5f,1.5f,.05f);
            m.Scout=Slider("Fast scouting multiplier when clear",m.Scout,.5f,1.5f,.05f);
            m.OnArrival=OptionsGui.Toggle(m.OnArrival,"Scout on entering an area");
            m.OnTravel=OptionsGui.Toggle(m.OnTravel,"Resume scouting after travel");
            m.AfterCombat=OptionsGui.Toggle(m.AfterCombat,"Resume scouting after combat");
            Prefs.Tuning.Motion=m;
            if (Safe) Run("ScoutToggle","Toggle scouting for the party");
        }
        internal static void DrawSpeed()
        {
            if (Safe) { Run("SpeedUp","Increase exploration speed"); Run("SpeedDown","Decrease exploration speed"); Run("SpeedReset","Return to normal speed"); }
        }
    }
}
