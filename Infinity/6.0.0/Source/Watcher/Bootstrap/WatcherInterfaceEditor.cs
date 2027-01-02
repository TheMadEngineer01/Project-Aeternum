#if BEPINEX
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WatcherViewport
    {
        private static readonly string[] numeric={"","",""};
        private static readonly string[] finePanels={"Game default","Automatic","90%","95%","105%","110%","115%","Custom"};
        private static readonly string[] fineIcons={"Game default","85%","90%","95%","Custom"};
        private static string SizeName(int mode,bool icon)
        {
            var options=icon ? sizes : modes;
            return mode>=85 && WatcherSizing.Valid(mode,icon) ? mode+"%" : options[Check(mode,options)];
        }
        private static int ScaleRow(string caption,int mode,string live,int row)
        {
            bool icon=row==2;
            int low=icon ? 85 : 90, high=icon ? 100 : 115;
            if (!WatcherSizing.Valid(mode,icon)) mode=0;
            var options=icon ? fineIcons : finePanels;
            int custom=options.Length-1, selected=mode>=85 ? custom : mode;
            GUILayout.Label(caption+"   •   Requested "+SizeName(mode,icon)+"   •   Active "+live);
            int choice=OptionsGui.SelectionGrid(caption,selected,options,icon ? 2 : 3);
            if (choice!=selected)
            {
                numeric[row]="";
                return choice==custom ? WatcherSizing.Percent(mode,icon,Screen.height) : choice;
            }
            if (selected!=custom) return mode;
            int value=(int)OptionsGui.SteppedSlider(caption+" %",mode,low,high,1);
            GUILayout.BeginHorizontal();
            if (OptionsGui.Button(caption+" −5%")) value-=5;
            if (OptionsGui.Button(caption+" +5%")) value+=5;
            GUILayout.EndHorizontal();
            GUILayout.Label(caption+"   "+low+"–"+high+"%");
            numeric[row]=OptionsGui.PathField(caption+" percent",numeric[row]) ?? "";
            int input;
            bool valid=int.TryParse(numeric[row],out input) && input>=low && input<=high;
            if (OptionsGui.Button(Loc.Text("Apply")+"   "+caption) && valid) value=input;
            if (value!=mode) numeric[row]="";
            return Math.Min(high,Math.Max(low,value));
        }
        internal static string SizingSummary(WatcherInterfaceProfile p)
        {
            return "Panels "+SizeName(p.Panels,false)+"   Dialogue "+SizeName(p.Dialogue,false)+
                "   Icons "+SizeName(p.Icons,true);
        }
        private static void DrawSizing(Settings s)
        {
            var dialogue=UIConversationManager.Instance;
            bool talking=dialogue && dialogue.WindowActive();
            string scaled=Owns() ? Math.Round((double)naturalHeight*100/written).ToString()+"%" : "Game default";
            int panel=s.HudSizing, talk=s.TalkSizing, icon=s.BagIconSizing;
            s.HudSizing=ScaleRow("Game panels",panel,!talking ? scaled : "Inactive",0);
            s.TalkSizing=ScaleRow("Dialogue panels",talk,talking ? scaled : "Inactive",1);
            s.BagIconSizing=ScaleRow("Inventory icons",icon,icons.Count>0 ? SizeName(iconMode,true) : "Game default",2);
            if (panel!=s.HudSizing || talk!=s.TalkSizing || icon!=s.BagIconSizing) s.InterfaceProfile="Custom";
            if (s.UI.EnableCustomUI) GUILayout.Label("Positioning pauses shared panel scaling. Inventory sizing stays available.");
            if (suspended || contested) GUILayout.Label("Sizing paused because another system changed the game interface.");
            GUILayout.Label("Automatic follows display height. Storybooks, unsafe dimensions and unsupported panels keep game sizing.");
        }
    }

    public static partial class UIFeatures
    {
        private static Texture2D artPreview;
        private static string artMessage="", xText="", yText="", fogText="";
        private static int editingIndex=-1,gridStep=1,positionStep=1,editorUndoMask;
        private static readonly bool[] locked=new bool[10];
        private static readonly List<UISettings> history=new List<UISettings>();
        private static int cursor;

        private static void RefreshAppearance()
        {
            var manager=UIOptionsManager.Instance;
            var root=manager ? manager.transform.parent : null;
            if (!root || !UIPartyPortraitBar.Instance || !GameState.IsInGameSession || GameState.IsLoading) return;
            if (uiRoot!=root || viewportWidth!=Screen.width || viewportHeight!=Screen.height)
            {
                RestoreLayout();
                uiRoot=root;
                viewportWidth=Screen.width; viewportHeight=Screen.height;
                ApplyArtwork();
            }
            if (!current.DisablePortraitHighlights) return;
            CachePortraits();
            foreach (var p in portraitTransforms)
            {
                var highlight=p.Find("StupidPanelBack");
                if (highlight && highlight.gameObject.activeSelf) ConcealArtwork(highlight.gameObject);
            }
        }

        private static void DrawPresentation(UISettings s)
        {
            DrawInspectionOptions(s);
            if (WatcherSections.Begin("Backgrounds and highlights"))
            {
                if (!s.EnableCustomUI) s.ArtworkOnly=OptionsGui.Toggle(s.ArtworkOnly,"Apply artwork visibility without positioning");
                s.HideHudTexture=OptionsGui.Toggle(s.HideHudTexture,"Hide central HUD background");
                s.HideButtonBackgrounds=OptionsGui.Toggle(s.HideButtonBackgrounds,"Hide HUD button backgrounds");
                s.DisablePortraitHighlights=OptionsGui.Toggle(s.DisablePortraitHighlights,"Hide portrait highlight panels");
                DrawLayers(s);
            }
        }
        private static void DrawFogNumber(UISettings s)
        {
            PresentationFeatures.DrawEffects(s);
            GUILayout.Label("Camera shake suppression • "+(ModMain.Preferences.SuppressCameraShake?"on":"off"));
            if (OptionsGui.Button("Review camera shake in Controls")) BepInExOptions.RequestCategory("Controls");
            GUILayout.Label("Visual fog opacity in percent   •   Discovery and line of sight stay unchanged.");
            fogText=OptionsGui.PathField("Fog percent",fogText) ?? "";
            if (OptionsGui.Button("Apply fog percent"))
            {
                float f;
                if (WatcherInterfacePolicy.Number(fogText,0,100,out f))
                { s.ChangeFogOpacity=true; s.FogOpacity=f*.01f; GUI.changed=true; }
                else fogText="";
            }
            foreach (int n in new[]{25,50,75,100})
                if (OptionsGui.Button("Visual fog "+n+"%")) { s.ChangeFogOpacity=true; s.FogOpacity=n*.01f; GUI.changed=true; }
            if (OptionsGui.Button("Reset visual fog")) { s.ChangeFogOpacity=false; s.FogOpacity=1; fogText=""; GUI.changed=true; }
        }
        private static void PreviewArtwork(UISettings s,bool border)
        {
            ReleasePreview();
            try
            {
                string folder=Path.Combine(modPath,"Custom");
                string path=pendingPaths[border ? "frame" : "buttons"].Trim();
                if (String.IsNullOrWhiteSpace(path)) throw new InvalidDataException("Enter a PNG path first.");
                byte[] bytes;
                PngDimensions size;
                using (var stream=ConfinedFile.OpenRead(folder,path))
                    bytes=PresentationAssetFile.ReadPng(stream,out size,border ? SystemInfo.maxTextureSize : 512);
                string detail=WatcherAssetBrowser.Excerpt(path)+"   "+size.Width+" × "+size.Height+" PNG";
                if (border)
                {
                    using (var stream=ConfinedFile.OpenRead(folder,Path.ChangeExtension(path,".txt")))
                    {
                        var edges=PresentationAssetFile.ReadFrameBorders(stream,size);
                        detail+="   Left "+edges.Left+"   Bottom "+edges.Bottom+"   Right "+edges.Right;
                    }
                }
                else
                {
                    int height=s.CustomButtonLayout==ButtonTextureLayout.Native ? 512 : 256;
                    if (size.Width!=512 || size.Height!=height) throw new InvalidDataException("Expected a 512 × "+height+" PNG.");
                    detail+="   "+s.CustomButtonLayout;
                }
                artPreview=DecodeTexture(path,bytes,size,false);
                artMessage=detail;
            }
            catch (Exception ex) { artMessage="Artwork unavailable. "+ex.Message; }
        }
        private static void ReleasePreview()
        {
            if (artPreview) UnityEngine.Object.Destroy(artPreview);
            artPreview=null; artMessage="";
        }
        private static void DrawArtworkPreview(UISettings s)
        {
            DrawPngBrowser(s);
            if (OptionsGui.Button("Preview button sheet"))
                BepInExOptions.QueueControlsAction("Preview button sheet",()=>PreviewArtwork(s,false));
            if (OptionsGui.Button("Preview frame and borders"))
                BepInExOptions.QueueControlsAction("Preview frame and borders",()=>PreviewArtwork(s,true));
            GUILayout.Label(artMessage);
            if (artPreview) GUILayout.Label(artPreview,GUILayout.MaxWidth(360),GUILayout.MaxHeight(200));
            if (OptionsGui.Button("Restore original artwork"))
                BepInExOptions.QueueControlsAction("Restore original artwork",()=>{
                    var next=ModMain.Preferences.UI.Clone();
                    next.UseCustomButtonTexture=false; next.ButtonTexturePath=next.FramePath="";
                    next.CustomButtonLayout=ButtonTextureLayout.Native;
                    if (ModMain.ConfigureUI(next)) ReleasePreview();
                });
        }
        private static void DrawPositionTools(UISettings s)
        {
            GUILayout.Label("HUD element   •   Positions use offsets from the native game layout.");
            selectedLayoutElement=OptionsGui.SelectionGrid("HUD layout element",selectedLayoutElement,names,2);
            int i=selectedLayoutElement;
            var point=s.PositionOffsets[i];
            if (editingIndex!=i)
            {
                editingIndex=i;
                xText=point.x.ToString("0.###",CultureInfo.InvariantCulture);
                yText=point.y.ToString("0.###",CultureInfo.InvariantCulture);
            }
            GUILayout.Label(names[i]+"   X "+point.x.ToString("0.##")+"   Y "+point.y.ToString("0.##"));
            locked[i]=OptionsGui.Toggle(locked[i],"Lock this element for this session");
            if (i<9) groups[i]=OptionsGui.SelectionGrid("Movement group",groups[i],groupNames,2);
            else GUILayout.Label("The Customize button uses screen pixels and moves separately.");
            GUILayout.Label("Grouped elements share a movement delta. A locked member stops the group.");
            guides=OptionsGui.Toggle(guides,"Show alignment markers in the HUD editor");
            snapping=OptionsGui.Toggle(snapping,"Snap dragged anchors to nearby elements and screen edges");
            GUILayout.Label("Grid spacing   "+gridStep+"   •   1 disables snapping");
            gridStep=(int)OptionsGui.SteppedSlider("Grid spacing",gridStep,1,64,1);
            GUILayout.Label("Nudge step   "+positionStep);
            positionStep=(int)OptionsGui.SteppedSlider("Nudge step",positionStep,1,50,1);
            bool before=GUI.enabled;
            try
            {
                GUI.enabled=before && !locked[i];
                GUILayout.Label("X offset");
                xText=OptionsGui.PathField("X offset",xText) ?? "";
                GUILayout.Label("Y offset");
                yText=OptionsGui.PathField("Y offset",yText) ?? "";
                float x,y;
                if (OptionsGui.Button("Apply coordinates") &&
                    WatcherInterfacePolicy.Number(xText,-10000,10000,out x) &&
                    WatcherInterfacePolicy.Number(yText,-10000,10000,out y))
                    point=WatcherInterfacePolicy.Align(x,y,gridStep);
                int step=Math.Max(positionStep,gridStep);
                if (OptionsGui.Button("Nudge left")) point.x-=step;
                if (OptionsGui.Button("Nudge right")) point.x+=step;
                if (OptionsGui.Button("Nudge up")) point.y+=step;
                if (OptionsGui.Button("Nudge down")) point.y-=step;
                if (OptionsGui.Button("Reset this element's position")) point=Vector2.zero;
                if (!point.Equals(s.PositionOffsets[i]) && WatcherInterfacePolicy.MoveGroup(s.PositionOffsets,i,point,groups,locked,gridStep))
                {
                    editingIndex=-1; GUI.changed=true;
                }
            }
            finally { GUI.enabled=before; }
            if (OptionsGui.Button("Recover all positions"))
            {
                s.PositionOffsets=new Vector2[10]; editingIndex=-1; GUI.changed=true;
            }
            if (OptionsGui.Button("Reset all HUD layout preferences"))
            {
                BepInExOptions.QueueControlsAction("Reset all HUD layout preferences",()=>{
                    if (ModMain.ConfigureUI(WatcherInterfacePolicy.ResetLayout(ModMain.Preferences.UI)))
                    {
                        ModMain.Preferences.HudBeforeClean=-1; ModMain.Preferences.InterfaceProfile="Custom";
                        editingIndex=-1; ReleasePreview();
                    }
                });
            }
        }
        private static void BeginEditorSession()
        {
            editorUndoMask=ModMain.Preferences.HudBeforeClean;
            history.Clear(); history.Add(current.Clone()); cursor=0;
        }
        private static void EndEditorSession(bool saved)
        {
            if (!saved) ModMain.Preferences.HudBeforeClean=editorUndoMask;
            EndEditorInput();
            history.Clear(); editingIndex=-1;
        }
        private static bool ResetEditorLayout()
        {
            if (!ModMain.ConfigureUI(WatcherInterfacePolicy.ResetLayout(current))) return false;
            ModMain.Preferences.HudBeforeClean=-1;
            return true;
        }
        private static void EditorTools()
        {
            if (!dragging && history.Count>0 && !WatcherInterfacePolicy.SameLayout(current,history[cursor]))
            {
                history.RemoveRange(cursor+1,history.Count-cursor-1);
                history.Add(current.Clone());
                if (history.Count>32) history.RemoveAt(0);
                cursor=history.Count-1;
            }
            GUILayout.Label("Drag a label or use the arrows. Shift moves ten units.");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Undo") && cursor>0) { Apply(history[cursor-1],true); --cursor; }
            if (GUILayout.Button("Redo") && cursor+1<history.Count) { Apply(history[cursor+1],true); ++cursor; }
            if (GUILayout.Button("Reset position") && !locked[selectedLayoutElement])
            {
                var draft=current.Clone(); draft.PositionOffsets[selectedLayoutElement]=Vector2.zero; Apply(draft,true);
            }
            GUILayout.EndHorizontal();
            var e=Event.current;
            if (e.type!=EventType.KeyDown || !Application.isFocused || e.alt || e.control || e.command ||
                BepInExOptions.Open || UIOnScreenKeyboardWindow.IsOpenThisFrame || UIWindowManager.IsMessageBoxShowing()) return;
            int dx=0,dy=0;
            switch (e.keyCode)
            {
                case KeyCode.Tab: selectedLayoutElement=(selectedLayoutElement+(e.shift?9:1))%10; break;
                case KeyCode.LeftArrow: dx=-1; break;
                case KeyCode.RightArrow: dx=1; break;
                case KeyCode.UpArrow: dy=1; break;
                case KeyCode.DownArrow: dy=-1; break;
                default: return;
            }
            e.Use();
            if (dx!=0 || dy!=0) MoveEditor(dx,dy,e.shift?10:positionStep);
        }
        private static void MoveEditor(int x,int y,int step)
        {
            int index=selectedLayoutElement;
            if (locked[index]) return;
            var next=current.Clone();
            var point=next.PositionOffsets[index];
            step=Math.Max(gridStep,step);
            if (!WatcherInterfacePolicy.MoveGroup(next.PositionOffsets,index,new Vector2(point.x+x*step,point.y+y*step),groups,locked,gridStep)) return;
            dragging=false; Apply(next,true);
        }
    }
}
#endif
