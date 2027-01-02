#if BEPINEX
using System;
using System.Globalization;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal sealed partial class BepInExOptions
    {
        private string widthInput="", heightInput="", leftInput="", topInput="";
        private bool focusSearch;
        private static bool Locked { get { return ModMain.Preferences.LockToolkitWindow; } }

        // Route shortcuts through the ordinary page and window state machine.
        // Never bypass review, control capture, modal dialogs or embedded pages.
        internal bool Shortcut(string action, int page)
        {
            if (!Application.isFocused || ModMain.Preferences==null || Toolkit.Reviewing ||
                capturingBinding!=null || UIOnScreenKeyboardWindow.IsOpenThisFrame ||
                UIWindowManager.IsMessageBoxShowing() || InfinityToolkit.Hub.FeatureActive ||
                InfinityToolkit.Hub.Visible || pointerOperation!=WindowOperation.None ||
                operation!=WindowOperation.None || focus.TextFocused) return false;
            if (action=="editor") return ModMain.OpenInterfaceEditor();
            if (action=="clean") return ModMain.ToggleInterfaceClean();
            if (UIFeatures.LayoutEditorOpen || !CanShow) return false;
            if (action=="page" && (page<0 || page>=ModMain.SettingsCategories.Length)) return false;
            if (action=="open") { if (!Open) OpenMenu(); return Open; }
            if (!Open && (action=="page" || action=="search" || action=="favorites")) OpenMenu();
            if (!Open) return false;
            switch (action)
            {
                case "close": Close(); return true;
                case "minimize": Minimize(); return true;
                case "maximize": if (Locked) return false; swapSize=true; return true;
                case "compact": compactChange=true; return true;
                case "search":
                    pendingFilter=""; focusSearch=true; selectAfterRepaint="menu.filter";
                    return true;
                case "favorites":
                    int mask=ModMain.Preferences.PinnedPages;
                    if (mask==0) { Announce("Pin a page first."); return false; }
                    page=CategoryOrder(mask,ModMain.SettingsCategories.Length)[0];
                    if ((mask & (1<<page))==0) return false;
                    goto case "page";
                case "page":
                    lookupPage=ModMain.SettingsCategories[page]; lookupTarget=null; return true;
                case "textUp": case "textDown":
                    var current=ModMain.Preferences.Toolkit.Active;
                    ToolkitProfiles.ChangeDisplay(current.InterfacePercent,
                        Mathf.Clamp(current.TextPercent+(action=="textUp"?5:-5),80,150));
                    return true;
                case "next": case "previous":
                    HandleNavigation(action=="next" ? TitleMenuCommand.NextTab : TitleMenuCommand.PreviousTab);
                    return true;
                default: return false;
            }
        }

        internal static void ShowWindowSettings()
        {
            if (drawingMenu!=null) drawingMenu.switchSettings=true;
        }

        private void PlaceWindow(float x,float y,float width,float height)
        {
            if (Locked) return;
            bool modified=layout.SetMaximized(false);
            modified|=layout.SetBounds(new OptionsWindowBounds(x,y,width,height),
                ViewWidth,ViewHeight,MinimumWidth,MinimumHeight);
            if (modified) MarkLayoutChanged();
            widthInput=heightInput=leftInput=topInput="";
        }
        private void DrawWindowRecovery()
        {
            var prefs=ModMain.Preferences;
            prefs.LockToolkitWindow=OptionsGui.Toggle(prefs.LockToolkitWindow,"Lock window position and size");
            prefs.StrongToolkitFocus=OptionsGui.Toggle(prefs.StrongToolkitFocus,"High contrast focus outline");
            GUILayout.Label("High contrast adds a thicker outline. Focus color");
            prefs.FocusPalette=OptionsGui.SelectionGrid("Focus color",Mathf.Clamp(prefs.FocusPalette,0,3),
                new[]{"Default","White","Sky blue","Amber"},2);
            GUILayout.Label("Extra row spacing   "+prefs.RowSpacing);
            prefs.RowSpacing=(int)OptionsGui.SteppedSlider("Extra row spacing",Mathf.Clamp(prefs.RowSpacing,0,12),0,12,1);
            if (OptionsGui.Button("Read window settings aloud"))
            {
                var current=prefs.Toolkit.Active;
                InfinityToolkit.Narration.Play(InfinityToolkit.Hub.Root,"",
                    "Interface "+current.InterfacePercent+" percent. Text "+current.TextPercent+" percent. Window opacity "+
                    WindowOpacity+" percent. High contrast "+(prefs.StrongToolkitFocus?"on":"off")+
                    ". Extra row spacing "+prefs.RowSpacing+". Extra sidebar width "+prefs.SidebarExtra+". Extra help height "+prefs.HelpExtra+
                    ". Position and size "+(Locked?"locked.":"unlocked."));
            }
            GUILayout.Label("Extra sidebar width   "+prefs.SidebarExtra);
            prefs.SidebarExtra=(int)OptionsGui.SteppedSlider("Extra sidebar width",prefs.SidebarExtra,0,96,8);
            GUILayout.Label("Extra help height   "+prefs.HelpExtra);
            prefs.HelpExtra=(int)OptionsGui.SteppedSlider("Extra help height",prefs.HelpExtra,0,80,8);
            GUILayout.Label("Save preferences keeps these display options. Window position and size save automatically.");
            bool was=GUI.enabled;
            try
            {
                GUI.enabled=was && !Locked;
                var r=WindowBounds;
                if (OptionsGui.Button("Center window")) PlaceWindow((ViewWidth-r.width)/2,(ViewHeight-r.height)/2,r.width,r.height);
                if (OptionsGui.Button("Fit to display")) PlaceWindow(0,0,ViewWidth,ViewHeight);
                if (OptionsGui.Button("Snap left")) PlaceWindow(0,r.y,r.width,r.height);
                if (OptionsGui.Button("Snap right")) PlaceWindow(ViewWidth-r.width,r.y,r.width,r.height);
                if (OptionsGui.Button("Snap top")) PlaceWindow(r.x,0,r.width,r.height);
                if (OptionsGui.Button("Snap bottom")) PlaceWindow(r.x,ViewHeight-r.height,r.width,r.height);
                if (leftInput.Length==0 && topInput.Length==0)
                {
                    leftInput=Mathf.RoundToInt(r.x).ToString(CultureInfo.InvariantCulture);
                    topInput=Mathf.RoundToInt(r.y).ToString(CultureInfo.InvariantCulture);
                }
                GUILayout.Label("Window origin from upper left   •   X "+Mathf.RoundToInt(r.x)+"   Y "+Mathf.RoundToInt(r.y));
                leftInput=OptionsGui.PathField("Window X",leftInput) ?? "";
                topInput=OptionsGui.PathField("Window Y",topInput) ?? "";
                if (OptionsGui.Button("Apply window position"))
                {
                    float left,top;
                    if (WatcherInterfacePolicy.Number(leftInput,0,32768,out left) &&
                        WatcherInterfacePolicy.Number(topInput,0,32768,out top)) PlaceWindow(left,top,r.width,r.height);
                    else Announce("Enter nonnegative positions up to 32768.");
                }
                if (widthInput.Length==0 && heightInput.Length==0)
                {
                    widthInput=Mathf.RoundToInt(r.width).ToString(CultureInfo.InvariantCulture);
                    heightInput=Mathf.RoundToInt(r.height).ToString(CultureInfo.InvariantCulture);
                }
                GUILayout.Label("Window width and height in interface units");
                widthInput=OptionsGui.PathField("Window width",widthInput) ?? "";
                heightInput=OptionsGui.PathField("Window height",heightInput) ?? "";
                if (OptionsGui.Button("Apply window size"))
                {
                    float w,h;
                    if (WatcherInterfacePolicy.Number(widthInput,1,32768,out w) &&
                        WatcherInterfacePolicy.Number(heightInput,1,32768,out h)) PlaceWindow(r.x,r.y,w,h);
                    else Announce("Enter positive dimensions up to 32768.");
                }
            }
            finally { GUI.enabled=was; }
        }
    }
}
#endif
