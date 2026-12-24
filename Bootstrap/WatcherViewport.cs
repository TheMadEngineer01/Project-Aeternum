using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewIEMod
{
    // Borrow the game's fixed-height mode only on its own HUD. Never restore over another writer.
    internal static class WatcherViewport
    {
        private static readonly string[] modes = { "Game default", "Automatic", "90%", "95%", "105%", "110%", "115%" };
        private static readonly string[] sizes = { "Game default", "85%", "90%", "95%" };
        private static readonly int[] percent = {100,100,90,95,105,110,115};
        private static UIRoot root, contested;
        private static UIRoot.Scaling style;
        private static int original, written, width, height, applied;
        private static bool suspended;
        private static int hudCount, nextOwnerCheck;
        private static bool dock;
        private static UIRoot withheld;
        internal static bool DockNative { get { return dock && Owns(); } }
        private static readonly Dictionary<Transform,Vector3[]> icons = new Dictionary<Transform,Vector3[]>();
        private static int iconMode;
        private static UIInventoryManager iconParent;

        internal static int Calculate(int mode, int natural, int w, int h)
        {
            if (mode < 1 || mode >= percent.Length || natural < 1 || natural > 8192 ||
                w < 1024 || h < 720 || w > 16384 || h > 8640) return 0;
            int ratio = mode==1 ? (h >= 1800 ? 115 : h >= 1300 ? 110 : h < 900 ? 90 : 100) : percent[mode];
            int target = (natural*100+ratio/2)/ratio;
            if (target < 720 || target > 8192 || (long)target*w < 1024L*h || target == natural) return 0;
            return target;
        }
        // The native action panel stays centred. Allow the last portrait's frame,
        // minion badge and a narrow margin before the panel's 228-unit left edge.
        internal static bool NeedsDock(int count, float portraitWidth, float pitch, int target, int natural, int w, int h)
        {
            if (count < 1 || count > PartyRosterHooks.NativeSlots || target <= 0 || target >= natural || h <= 0 || w <= 0) return false;
            float right=Math.Max(120f,portraitWidth)+(count-1)*Math.Max(128f,pitch);
            return .5f*target*w/h < right+228f+8f;
        }
        private static bool MayDock(UIRoot candidate)
        {
            if (candidate==withheld) return false;
            nextOwnerCheck=Time.frameCount+120;
            if (!PartyRosterHooks.Conflict() && PartyRosterHooks.LoadCapacity()>0) return true;
            withheld=candidate;
            return false;
        }
        private static void RestoreIcons()
        {
            foreach (var pair in icons)
                if (pair.Key && pair.Key.localScale.Equals(pair.Value[1])) pair.Key.localScale=pair.Value[0];
            icons.Clear(); iconMode=0; iconParent=null;
        }
        private static void Icons(int mode)
        {
            if (mode <= 0 || mode >= sizes.Length || !UIInventoryManager.Instance || !UIInventoryManager.Instance.WindowActive())
            {
                if (iconMode!=0) RestoreIcons();
                return;
            }
            var owner=UIInventoryManager.Instance;
            if (iconMode==mode && iconParent==owner) return;
            RestoreIcons(); iconMode=mode; iconParent=owner;
            foreach (var cell in owner.GetComponentsInChildren<UIInventoryGridItem>(true))
            {
                if (!cell || !cell.Icon) continue;
                var t=cell.Icon.transform;
                if (t==cell.transform || !t.IsChildOf(cell.transform) || t.childCount!=0 || t.GetComponent<Collider>() ||
                    t.GetComponent<UIAnchor>() || icons.ContainsKey(t)) continue;
                var before=t.localScale;
                if (!(before.x>0 && before.y>0)) continue;
                float factor=(80+5*mode)*.01f;
                var after=new Vector3(before.x*factor,before.y*factor,before.z);
                icons.Add(t,new[]{before,after});
                t.localScale=after;
            }
        }
        private static bool Owns()
        {
            return root && root.scalingStyle==UIRoot.Scaling.FixedSize && root.manualHeight==written;
        }
        private static void Release()
        {
            if (Owns()) { root.manualHeight=original; root.scalingStyle=style; }
            else if (root) contested=root;
            root=null; applied=0; dock=false; hudCount=0;
        }
        internal static void Disable()
        {
            try { RestoreIcons(); } finally { Release(); }
        }
        internal static void Tick()
        {
            var s=ModMain.Preferences;
            if (suspended || s==null || !ModMain.Active || !GameState.IsInGameSession || GameState.IsLoading ||
                (!root && iconMode==0 && s.HudSizing==0 && s.TalkSizing==0 && s.BagIconSizing==0))
            {
                if (root || iconMode!=0) Disable();
                return;
            }
            try
            {
                var dialogue=UIConversationManager.Instance;
                if (!dialogue || !InGameHUD.Instance || !UIOptionsManager.Instance ||
                    (dialogue.InteractionWindow && dialogue.InteractionWindow.activeInHierarchy) ||
                    (GameState.IsCutsceneOrConversationRunning() && !dialogue.WindowActive()) ||
                    s.UI==null || s.UI.EnableCustomUI) { Disable(); return; }
                Icons(s.BagIconSizing);
                bool talking=dialogue.WindowActive();
                int requested=talking ? s.TalkSizing : s.HudSizing;
                // In 3.10 the options window and HUD layout share a camera. The
                // camera's parent owns the NGUI root. InGameHUD is a separate
                // visibility service, outside that hierarchy.
                var camera=UIOptionsManager.Instance.transform.parent;
                var parent=camera ? camera.parent : null;
                if (requested==0 || !parent || !dialogue.transform.IsChildOf(camera)) { Release(); return; }
                int w=Screen.width, h=Screen.height;
                var bar=talking ? null : UIPartyPortraitBar.Instance;
                int count=bar ? bar.ActivePortraitCount : 0;
                if (root && root.transform==parent && root.isActiveAndEnabled &&
                    applied==requested && width==w && height==h && hudCount==count && Owns())
                {
                    if (dock && Time.frameCount>=nextOwnerCheck && !MayDock(root)) Release();
                    return;
                }
                Release();
                var candidate=parent.GetComponent<UIRoot>();
                if (!candidate || !candidate.isActiveAndEnabled || candidate==contested ||
                    !parent.GetComponent<InGameUIManager>() || !UIFeatures.HudCamera) return;
                int target=Calculate(requested,candidate.activeHeight,w,h);
                if (target==0) return;
                bool crowded=bar && NeedsDock(count,bar.PortraitWidth,bar.PortraitWidth+bar.Spacing,
                    target,candidate.activeHeight,w,h);
                if (crowded && !MayDock(candidate)) return;
                dock=crowded; hudCount=count;
                width=w; height=h; root=candidate; style=root.scalingStyle; original=root.manualHeight;
                written=target; applied=requested;
                root.manualHeight=target; root.scalingStyle=UIRoot.Scaling.FixedSize;
                if (root.activeHeight!=target) { Release(); suspended=true; }
            }
            catch(Exception ex) { suspended=true; Disable(); ModMain.FeatureError("interface sizing",ex); }
        }
        private static int Check(int index, string[] values) { return index<0 || index>=values.Length ? 0 : index; }
        internal static void Draw(Settings s)
        {
            GUILayout.Label(Loc.Text("Game interface sizing"));
            if (s.UI!=null && s.UI.EnableCustomUI) GUILayout.Label(Loc.Text("Disable custom HUD positioning before changing the game scale."));
            else if (suspended || contested) GUILayout.Label(Loc.Text("Sizing paused because the game interface changed."));
            else
            {
                s.HudSizing=OptionsGui.SelectionGrid("Game panels",Check(s.HudSizing,modes),modes,3);
                s.TalkSizing=OptionsGui.SelectionGrid("Dialogue panels",Check(s.TalkSizing,modes),modes,3);
                s.BagIconSizing=OptionsGui.SelectionGrid("Inventory icons",Check(s.BagIconSizing,sizes),sizes,2);
                GUILayout.Label(Loc.Text("Storybook screens keep game sizing. Unsupported sizes use the game default."));
            }
            if (OptionsGui.Button("Restore game sizing")) { s.HudSizing=s.TalkSizing=s.BagIconSizing=0; Disable(); }
        }
    }
}
