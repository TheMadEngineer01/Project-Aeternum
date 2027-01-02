#if BEPINEX
using System;
using System.Collections.Generic;
using System.Linq;
using InfinityToolkit;
using UnityEngine;

namespace NewIEMod
{
    public static partial class UIFeatures
    {
        // Never disable a widget, button or input collider to adjust artwork.
        // Recycled inventory cells and ability slots are checked on every pass.
        private sealed class HudDetail
        {
            internal UIWidget Widget;
            internal bool Seen, Faded, Sized;
            internal float Alpha, Applied;
            internal Vector3 Scale, Written;
            internal void Release()
            {
                if (!Widget) return;
                if (Faded && Widget.alpha==Applied) Widget.alpha=Alpha;
                if (Sized && Widget.transform.localScale.Equals(Written)) Widget.transform.localScale=Scale;
            }
        }
        private static readonly Dictionary<UIWidget,HudDetail> details=new Dictionary<UIWidget,HudDetail>();
        private static float nextDetails;
        private static void ReleaseDetails()
        {
            foreach (var detail in details.Values) detail.Release();
            details.Clear();
            nextDetails=0;
        }
        private static void StyleArtwork(UIWidget widget,int alpha,int size=100)
        {
            if (!widget || !widget.isActiveAndEnabled || (alpha==100 && size==100)) return;
            HudDetail detail;
            if (!details.TryGetValue(widget,out detail))
            {
                detail=new HudDetail { Widget=widget };
                details.Add(widget,detail);
            }
            detail.Seen=true;
            if (alpha<100 && !detail.Faded)
            {
                detail.Faded=true;
                detail.Alpha=widget.alpha;
                detail.Applied=WatcherHudLayers.Fade(detail.Alpha,alpha);
                widget.alpha=detail.Applied;
            }
            if (size>=100 || detail.Sized) return;
            var visual=widget.transform;
            if (visual.childCount!=0 || visual.GetComponent<Collider>() || visual.GetComponent<UIAnchor>() ||
                visual.GetComponent<UIStretch>() || visual.localScale.x<=0 || visual.localScale.y<=0) return;
            detail.Sized=true;
            detail.Scale=visual.localScale;
            detail.Written=new Vector3(detail.Scale.x*(size*.01f),detail.Scale.y*(size*.01f),detail.Scale.z);
            visual.localScale=detail.Written;
        }
        private static void StylePath(Transform path,int opacity)
        {
            if (path && opacity<100) StyleArtwork(path.GetComponent<UIWidget>(),opacity);
        }
        private static void UpdateDetails()
        {
            var layers=current.Layers;
            bool artwork=conceal && layers.HasArtwork && (current.EnableCustomUI || current.ArtworkOnly);
            if ((!artwork && !layers.HasSizing) || !InWorld() || editorOpen || !UIPartyPortraitBar.Instance)
            {
                if (details.Count!=0) ReleaseDetails();
                return;
            }
            if (Time.realtimeSinceStartup<nextDetails) return;
            nextDetails=Time.realtimeSinceStartup+.15f;
            foreach (var item in details.Values) item.Seen=false;
            var bar=UIPartyPortraitBar.Instance;
            if (artwork && uiRoot)
            {
                StylePath(Find(paths[3]),layers.Center);
                if (layers.Buttons!=100)
                    for (int i=5;i<=6;i++)
                    {
                        var group=Find(paths[i]);
                        if (!group) continue;
                        for (int n=0;n<group.childCount;n++)
                            StylePath(group.GetChild(n).Find("Background"),layers.Buttons);
                    }
            }
            if ((artwork && (layers.Borders!=100 || layers.Highlights!=100)) || layers.Portrait!=100 || layers.Status!=100)
                foreach (var slot in bar.GetComponentsInChildren<UIPartyPortrait>())
                {
                    if (!slot || !slot.SelectedCharacter) continue;
                    if (artwork)
                    {
                        StyleArtwork(slot.Border,layers.Borders);
                        StylePath(slot.transform.Find("StupidPanelBack"),layers.Highlights);
                    }
                    StyleArtwork(slot.PortraitTexture,100,layers.Portrait);
                    if (slot.StatusEffectStrip && layers.Status!=100)
                        foreach (var icon in slot.StatusEffectStrip.GetComponentsInChildren<UIStatusEffectIcon>())
                            if (icon && !icon.Empty) StyleArtwork(icon.Texture,100,layers.Status);
                }
            var abilities=UIAbilityBar.Instance;
            if (abilities && (layers.Ability!=100 || artwork && layers.Inactive!=100))
                foreach (var button in abilities.GetComponentsInChildren<UIAbilityBarButton>())
                {
                    if (!button) continue;
                    if (artwork && button.Disabled && !button.Hovered)
                        StyleArtwork(button.Background,layers.Inactive);
                    StyleArtwork(button.Icon,100,layers.Ability);
                }
            var inventory=UIInventoryManager.Instance;
            if (artwork && layers.Empty!=100 && inventory && inventory.IsVisible)
                foreach (var cell in inventory.GetComponentsInChildren<UIInventoryGridItem>())
                    if (cell && cell.Empty && !cell.Selected && !cell.Locked && !cell.Blocked && cell.Background)
                        StylePath(cell.Background.transform,layers.Empty);
            foreach (var pair in details.Where(x=>!x.Key || !x.Value.Seen).ToArray())
            {
                pair.Value.Release();
                details.Remove(pair.Key);
            }
        }
        private static void DrawLayers(UISettings s)
        {
            var l=s.Layers;
            GUILayout.Label("Artwork opacity (%)   •   Hide switches take priority. Buttons retain their hit targets.");
            l.Center=CardSlider("Central trim",l.Center,0,100,5);
            l.Buttons=CardSlider("Button backgrounds",l.Buttons,0,100,5);
            l.Highlights=CardSlider("Portrait highlights",l.Highlights,0,100,5);
            l.Borders=CardSlider("Portrait borders",l.Borders,0,100,5);
            l.Empty=CardSlider("Empty inventory backgrounds",l.Empty,0,100,5);
            l.Inactive=CardSlider("Disabled ability backgrounds",l.Inactive,0,100,5);
            if (l.HasArtwork && !s.EnableCustomUI && !s.ArtworkOnly)
                GUILayout.Label("Enable artwork visibility without positioning to apply these opacity levels.");
            GUILayout.Label("Icon size (%)   •   Only independent artwork scales. Anchored icons and hit targets keep game sizing.");
            l.Portrait=CardSlider("Portrait image",l.Portrait,85,100,1);
            l.Ability=CardSlider("Ability icon",l.Ability,85,100,1);
            l.Status=CardSlider("Status effect icon",l.Status,85,100,1);
            if (OptionsGui.Button("Reset artwork opacity and icon sizes")) { l=WatcherHudLayers.Defaults; GUI.changed=true; }
            s.Layers=l;
        }

        // Read only native text currently rendered on screen. Do not invoke
        // Use, select hidden objects, evaluate requirements or synthesize hover.
        private static readonly List<GameObject> visibleObjects=new List<GameObject>();
        private static bool scannedObjects;
        private static string ObjectText(GameObject target)
        {
            if (!target || !target.activeInHierarchy || !InWorld() || GameState.IsCutsceneOrConversationRunning() ||
                VisibleReader.Typing()) return "";
            var anchor=target.GetComponent<UIAnchorToWorld>();
            if (anchor && (!anchor.isActiveAndEnabled || !anchor.Anchor || !anchor.Anchor.activeInHierarchy ||
                anchor.Anchor.GetComponent<CharacterStats>())) return "";
            return VisibleReader.WatcherTooltip(target);
        }
        private static void AddVisibleObjects<T>() where T:Behaviour
        {
            foreach (var obj in UnityEngine.Object.FindObjectsOfType<T>())
            {
                if (visibleObjects.Count>=24) break;
                if (obj && obj.isActiveAndEnabled && !visibleObjects.Contains(obj.gameObject) &&
                    ObjectText(obj.gameObject).Length>0) visibleObjects.Add(obj.gameObject);
            }
        }
        private static void DrawObjectInspection()
        {
            if (OptionsGui.Button("Find visible object labels"))
                BepInExOptions.QueueControlsAction("Find visible object labels",()=>{
                    visibleObjects.Clear();
                    scannedObjects=true;
                    if (!InWorld() || GameState.IsCutsceneOrConversationRunning()) return;
                    AddVisibleObjects<UILockedDoorTooltip>();
                    AddVisibleObjects<UILootTooltip>();
                    AddVisibleObjects<UIAnchorToWorld>();
                });
            if (!scannedObjects) return;
            int available=0;
            for (int i=0;i<visibleObjects.Count;i++)
            {
                var item=visibleObjects[i];
                string text=ObjectText(item);
                if (text.Length==0) continue;
                available++;
                if (OptionsGui.Button("Inspect object "+(i+1)+"   •   "+(text.Length<=64 ? text : text.Substring(0,64)+"…")))
                    CaptureInspection(ObjectText(item));
            }
            if (available==0) GUILayout.Label("No visible object text. Highlight a door, loot or a world label in game and try again.");
        }
    }
}
#endif
