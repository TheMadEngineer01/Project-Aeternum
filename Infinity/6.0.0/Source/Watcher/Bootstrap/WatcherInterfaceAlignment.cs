#if BEPINEX
using System;
using System.Collections.Generic;
using InControl;
using UnityEngine;

namespace NewIEMod
{
    public static partial class UIFeatures
    {
        private static readonly int[] groups=new int[10];
        private static readonly string[] groupNames={"Independent","Group 1","Group 2","Group 3"};
        private static bool guides,snapping,editorInput;
        private static UISettings moveStart;
        private static int moveStartIndex;

        private static bool DragEditor(UISettings s,int i,float x,float y)
        {
            var point=new Vector2(x,y);
            if (snapping && i<9 && HudCamera)
            {
                var selected=Find(paths[i]);
                if (!selected || !selected.parent) return false;
                var camera=HudCamera;
                var old=s.PositionOffsets[i];
                var world=selected.position+selected.parent.TransformVector(new Vector3(x-old.x,y-old.y,0));
                var p=camera.WorldToScreenPoint(world);
                var xs=new List<float>{0,Screen.width*.5f,Screen.width};
                var ys=new List<float>{0,Screen.height*.5f,Screen.height};
                for (int j=0;j<paths.Length;j++)
                {
                    if (j==i || groups[j]!=0 && groups[j]==groups[i]) continue;
                    var target=Find(paths[j]);
                    if (!target || !target.gameObject.activeInHierarchy) continue;
                    var q=camera.WorldToScreenPoint(target.position);
                    if (q.x<0 || q.x>Screen.width || q.y<0 || q.y>Screen.height) continue;
                    xs.Add(q.x); ys.Add(q.y);
                }
                p.x=WatcherInterfacePolicy.Snap(p.x,Screen.width,xs,10f);
                p.y=WatcherInterfacePolicy.Snap(p.y,Screen.height,ys,10f);
                var delta=selected.parent.InverseTransformVector(camera.ScreenToWorldPoint(p)-world);
                point.x+=delta.x; point.y+=delta.y;
            }
            return WatcherInterfacePolicy.MoveGroup(s.PositionOffsets,i,point,groups,locked,gridStep);
        }
        private static void DrawGuides()
        {
            var camera=HudCamera;
            if (!camera || Event.current.type!=EventType.Repaint) return;
            for (int i=0;i<=paths.Length;i++)
            {
                var p=new Vector3(Screen.width*.5f,Screen.height*.5f,0);
                if (i<paths.Length)
                {
                    var target=Find(paths[i]);
                    if (!target || !target.gameObject.activeInHierarchy) continue;
                    p=camera.WorldToScreenPoint(target.position);
                }
                var x=p.x-12; var y=Screen.height-p.y-12;
                if (x<0 || x+24>Screen.width || y<0 || y+24>Screen.height) continue;
                GUI.Label(new Rect(x,y,24,24),i==paths.Length ? "+" : (i+1).ToString(),GUI.skin.box);
            }
        }

        internal static void EndEditorInput()
        {
            editorInput=false;
            moveStart=null;
        }
        private static bool CanEditWithController()
        {
            return editorOpen && enabled && BepInExOptions.Open && InWorld() &&
                !GameState.InCombat && !GameState.IsCutsceneOrConversationRunning() &&
                !UIWindowManager.IsMessageBoxShowing() && !UIOnScreenKeyboardWindow.IsOpenThisFrame;
        }
        internal static void DrawEditorActions()
        {
            GUILayout.Label(names[selectedLayoutElement]+"   •   Offset "+current.PositionOffsets[selectedLayoutElement]+
                "   •   Movement step "+Math.Max(gridStep,positionStep));
            GUILayout.Label("D-pad moves by the chosen step. Tilt the stick gently for fine movement or fully for larger steps. Bumpers change target. X resets this position. Y toggles the grid. Menu returns to actions. Accept keeps changes. Back cancels the movement.");
            if (OptionsGui.Button("Move using controller") && CanEditWithController() && !editorInput)
            {
                moveStart=current.Clone();
                moveStartIndex=selectedLayoutElement;
                editorInput=true;
            }
            GUILayout.Label(editorInput ? "Moving. Grid "+gridStep+"   •   Accept keeps changes. Back restores the starting layout." : "Controller movement is off.");
            if (OptionsGui.Button("End movement")) EndEditorInput();
            guides=OptionsGui.Toggle(guides,"Show alignment markers");
            if (OptionsGui.Button("Reset selected position") && !locked[selectedLayoutElement])
            {
                var next=current.Clone();
                next.PositionOffsets[selectedLayoutElement]=Vector2.zero;
                Apply(next,true);
            }
            if (OptionsGui.Button("Save current HUD layout"))
                BepInExOptions.QueueControlsAction("Save current HUD layout",()=> {
                    EndEditorInput();
                    try { if (!CloseLayoutEditor(true)) editorError="Could not save. Retry or cancel."; }
                    catch (Exception ex) { editorError="Could not save. Check Settings.xml, retry or cancel."; ModMain.FeatureError("HUD preferences",ex); }
                });
            GUILayout.Label(editorError ?? "");
        }
        private static int savedGrid=8;
        internal static bool EditorPad(InputDevice pad,TitleMenuCommand navigation)
        {
            if (!editorInput || !CanEditWithController() || pad==null) return false;
            if (pad.GetControl(InputControlType.LeftTrigger).IsPressed ||
                pad.GetControl(InputControlType.RightTrigger).IsPressed ||
                pad.GetControl(InputControlType.LeftBumper).IsPressed ||
                pad.GetControl(InputControlType.RightBumper).IsPressed) return false;
            bool menu=pad.GetControl(InputControlType.Start).WasPressed ||
                pad.GetControl(InputControlType.Menu).WasPressed ||
                pad.GetControl(InputControlType.Options).WasPressed;
            bool reset=pad.GetControl(InputControlType.Action3).WasPressed;
            bool grid=pad.GetControl(InputControlType.Action4).WasPressed;
            return EditorGesture(navigation,reset,grid,menu,
                Math.Max(Math.Abs(pad.LeftStickX.Value),Math.Abs(pad.LeftStickY.Value)));
        }
        private static bool EditorGesture(TitleMenuCommand command,bool reset,bool grid,bool menu,float strength)
        {
            if (!editorInput || !CanEditWithController()) return false;
            if (command==TitleMenuCommand.None)
            {
                if ((reset?1:0)+(grid?1:0)+(menu?1:0)!=1) return false;
                if (menu) EndEditorInput();
                else if (grid)
                {
                    if (gridStep>1) { savedGrid=gridStep; gridStep=1; }
                    else gridStep=savedGrid;
                    guides=gridStep>1;
                }
                else if (!locked[selectedLayoutElement])
                {
                    var next=current.Clone();
                    next.PositionOffsets[selectedLayoutElement]=Vector2.zero;
                    Apply(next,true);
                }
                return true;
            }
            if (strength<.30f) return false;
            int step=strength<.74f ? 1 : strength<.92f ? Math.Max(2,positionStep) : Math.Max(5,positionStep);
            switch (command)
            {
                case TitleMenuCommand.Left: MoveEditor(-1,0,step); return true;
                case TitleMenuCommand.Right: MoveEditor(1,0,step); return true;
                case TitleMenuCommand.Up: MoveEditor(0,1,step); return true;
                case TitleMenuCommand.Down: MoveEditor(0,-1,step); return true;
                default: return false;
            }
        }
        // Only consume commands from the existing captured controller while
        // explicitly moving. No parallel raw input or gameplay command polling.
        internal static bool EditorCommand(TitleMenuCommand command)
        {
            if (!editorInput) return false;
            if (!CanEditWithController()) { EndEditorInput(); return false; }
            switch (command)
            {
                case TitleMenuCommand.Left: MoveEditor(-1,0,positionStep); break;
                case TitleMenuCommand.Right: MoveEditor(1,0,positionStep); break;
                case TitleMenuCommand.Up: MoveEditor(0,1,positionStep); break;
                case TitleMenuCommand.Down: MoveEditor(0,-1,positionStep); break;
                case TitleMenuCommand.NextTab: selectedLayoutElement=(selectedLayoutElement+1)%10; break;
                case TitleMenuCommand.PreviousTab: selectedLayoutElement=(selectedLayoutElement+9)%10; break;
                case TitleMenuCommand.Back:
                    var restore=moveStart;
                    selectedLayoutElement=moveStartIndex;
                    EndEditorInput();
                    if (restore!=null) Apply(restore,true);
                    break;
                case TitleMenuCommand.Accept: EndEditorInput(); break;
            }
            return true;
        }
    }
}
#endif
