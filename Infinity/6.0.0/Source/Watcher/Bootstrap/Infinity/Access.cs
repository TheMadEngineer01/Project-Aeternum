using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using UnityEngine;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        public static Action GameOptions;
        internal static Func<bool> NativeFeaturePad { get; set; }
        static Action handoff;
        static string requestedFeature;
        // Called by recovery and direct menu actions. Only select a page after
        // the actual host has acquired its input gate on the next GUI layout.
        public static void RequestFeature(string name)
        {
            if (Project==null || PanelActive || OriginalOpen() || handoff!=null ||
                OpenTools==null || Array.IndexOf(Tabs(),name)<0) return;
            requestedUntil=0;
            requestedFeature=name;
            handoff=OpenTools;
            ResetPad();
        }
        static float requestedUntil;
        static bool delayRequest;
        public static void RequestShared()
        {
            if (Project==null || Visible) return;
            handoff=null;
            requestedUntil=Time.realtimeSinceStartup+1f;
            delayRequest=true;
        }
        public static void RequestPanel() { RequestShared(); }
        static string lastPage="Overview";
        static bool focusSpeech, inSidebar, alignRow, rebuilding;
        static KeyCode heldShortcut;
        sealed class Row
        {
            internal string Text;
            internal bool Action, Sidebar;
            internal int Index;
        }
        static List<Row> drawn=new List<Row>(), building=new List<Row>();
        static Row chosen;
        static int cursor=-1, rowIndex;
        static bool collecting;

        static void ClearAccessFocus()
        {
            chosen=null;
            cursor=-1;
            drawn.Clear();
            building.Clear();
            rebuilding=true;
            alignRow=confirmHistory=false;
            historyNotice="";
        }
        static void EndAccess()
        {
            ClearAccessFocus();
            lastPage="Overview";
#if !INFINITY_UMM
            ShortcutTyping=false;
            shortcutRequest=null;
#endif
            Narration.WatcherLast=Narration.WatcherSpeaker=null;
            handoff=GameOptions=null;
            requestedFeature=null;
            NativeFeaturePad=null;
            requestedUntil=0;
            delayRequest=false;
            heldShortcut=KeyCode.None;
            focusSpeech=false;
            ResetPad();
        }
        static void BeginAccessFrame()
        {
            rowIndex=0;
            collecting=Event.current.type==EventType.Repaint;
            rebuilding=false;
            if (collecting) building.Clear();
        }
        static void EndAccessFrame()
        {
            if (Event.current.type==EventType.Layout) chosen=null;
            if (!collecting || rebuilding || !PanelActive) return;
            List<Row> old=drawn;
            drawn=building;
            building=old;
            if (cursor>=drawn.Count) cursor=-1;
            if (FeatureActive && cursor<0 && drawn.Count>0)
            {
                // Enter the first available control only after its page has been measured.
                cursor=0;
                for (int i=0;i<drawn.Count;++i)
                    if (drawn[i].Action) { cursor=i; break; }
                alignRow=true;
            }
        }
        static string Prefix(string text) { return cursor==rowIndex ? "> "+text : text; }
        static bool Option(bool value,string text)
        {
            bool changed=GUILayout.Toggle(value,Prefix(text));
            return Track(W(value ? "On" : "Off")+". "+text,true) ? !value : changed;
        }
        static bool Track(string text,bool actionable)
        {
            int index=rowIndex++;
            if (!PanelActive || rebuilding) return false;
            if (collecting)
            {
                building.Add(new Row {Text=text, Action=actionable && GUI.enabled, Sidebar=inSidebar, Index=index});
                if (alignRow && cursor==index)
                {
                    Rect r=GUILayoutUtility.GetLastRect();
                    Vector2 position=inSidebar ? navigationScroll : scroll;
                    float height=FeatureActive ? featureViewport : Math.Max(40,frame.height-92);
                    if (r.y<position.y || r.height>=height) position.y=Math.Max(0,r.y-4);
                    else if (r.y+r.height>position.y+height) position.y=r.y+r.height-height;
                    if (inSidebar) navigationScroll=position; else scroll=position;
                    alignRow=false;
                }
            }
            // Never carry a queued activation onto another control after a live redraw.
            if (Event.current.type!=EventType.Layout || chosen==null || index!=chosen.Index) return false;
            Row row=chosen;
            chosen=null;
            return GUI.enabled && actionable && row.Action && row.Sidebar==inSidebar && row.Text==text;
        }
        static void ReadPage()
        {
            var phrases=new List<Narration.Phrase>();
            var text=new StringBuilder(W(page));
            foreach (Row row in drawn)
            {
                if (row.Sidebar || String.IsNullOrEmpty(row.Text)) continue;
                if (text.Length+row.Text.Length>3500)
                { phrases.Add(new Narration.Phrase("",text.ToString())); text.Length=0; }
                if (text.Length!=0) text.Append(". ");
                text.Append(row.Text);
            }
            if (text.Length!=0) phrases.Add(new Narration.Phrase("",text.ToString()));
            Narration.Sequence(Root,phrases);
        }
        static void ReadFocus()
        {
            if (cursor<0 || cursor>=drawn.Count) ReadPage();
            else Narration.Play(Root,"",drawn[cursor].Text);
        }
        static void Step(int direction)
        {
            if (drawn.Count==0) return;
            int next=cursor<0 ? (direction<0 ? drawn.Count-1 : 0) :
                Math.Max(0,Math.Min(drawn.Count-1,cursor+direction));
            if (next==cursor) return;
            cursor=next;
            chosen=null;
            alignRow=true;
            if (focusSpeech) ReadFocus();
        }
        static void Activate()
        {
            if (cursor<0 || cursor>=drawn.Count) { Step(1); return; }
            if (drawn[cursor].Action) chosen=drawn[cursor];
            else ReadFocus();
        }
        static void MovePage(int direction)
        {
            string[] tabs=Tabs();
            Select(tabs[(Array.IndexOf(tabs,page)+tabs.Length+direction)%tabs.Length]);
            if (focusSpeech) Narration.Play(Root,"",W(page));
        }
        static string ShortcutText() { return shortcut==KeyCode.F7 ? "Ctrl + F7" : "Ctrl + Shift + "+shortcut; }
        public static string PrimaryShortcut { get { return ShortcutText(); } }
        static bool Blocked()
        {
            try { return InputBlocked!=null && InputBlocked(); }
            catch (Exception) { return true; }
        }
        static bool Launcher()
        {
            try { return MenuReady!=null && MenuReady() && !Blocked(); }
            catch (Exception) { return false; }
        }
        static bool OriginalOpen()
        {
            try { return ToolsVisible!=null && ToolsVisible(); }
            catch (Exception) { return true; }
        }
        static bool CanUseTools()
        {
            return OpenTools!=null && (Project!="Aeternum" || Launcher());
        }
        static void Primary()
        {
            if (Visible || OriginalOpen() || Blocked() || requestedUntil>0 || handoff!=null) return;
            // The Watcher host is only available at the title or in game Options.
            // Preserve access to shared features during exploration and on inspection hosts.
            if (!CanUseTools()) { Launch(); return; }
            requestedFeature=null;
            handoff=OpenTools;
            ResetPad();
        }
        static void Launch()
        {
            if (Visible || OriginalOpen() || Blocked()) return;
            requestedUntil=0;
            handoff=null;
            Visible=true;
            ResetPad();
            Select(Array.IndexOf(Tabs(),lastPage)>=0 ? lastPage : "Overview");
        }
        static readonly System.Reflection.PropertyInfo FocusProperty=typeof(Application).GetProperty("isFocused");
        static bool IsFocused()
        {
            try { return GameFocused!=null ? GameFocused() : FocusProperty==null || (bool)FocusProperty.GetValue(null,null); }
            catch (Exception) { return false; }
        }
        static void AccessInput(Event e)
        {
            if (!IsFocused())
            {
                heldShortcut=KeyCode.None;
                requestedFeature=null;
                handoff=null;
                requestedUntil=0;
                chosen=null;
                ResetPad();
                return;
            }
#if !INFINITY_UMM
            if (e.type==EventType.Layout)
            {
                ShortcutTyping=PanelActive && GUIUtility.keyboardControl!=0;
                RunWatcherShortcut();
            }
#endif
            if (e.type==EventType.KeyUp && e.keyCode==heldShortcut) heldShortcut=KeyCode.None;
            if (e.type==EventType.Layout)
            {
                if (requestedUntil>0)
                {
                    if (Visible || Time.realtimeSinceStartup>requestedUntil) requestedUntil=0;
                    else if (delayRequest) delayRequest=false;
                    else if (!Blocked()) Launch();
                }
                if (heldShortcut!=KeyCode.None && !Input.GetKey(heldShortcut)) heldShortcut=KeyCode.None;
                if (handoff!=null)
                {
                    Action target=handoff;
                    string destination=requestedFeature;
                    requestedFeature=null;
                    handoff=null;
                    if (!Visible && !OriginalOpen() && OpenTools==target && CanUseTools() && !Blocked())
                    {
                        try
                        {
                            target();
                            if (destination!=null && OriginalOpen()) ShowFeature(destination);
                        }
                        catch (ExitGUIException) { throw; }
                        catch (Exception) { if (!OriginalOpen()) Launch(); }
                    }
                    return;
                }
                if (PanelActive && !(FeatureActive && NativeFeaturePad!=null && NativeFeaturePad())) ReadPad();
                else ResetPad();
            }
            // Pillars and Deadfire draw their own themed button with native hit testing.
            if (!Visible && handoff==null && requestedUntil==0 && !OriginalOpen() &&
                (OpenTools==null || (Project!="Aeternum" && Project!="Meridian")) &&
                Launcher() && DrawLauncher()) Primary();
            if (e.type!=EventType.KeyDown || e.command || e.alt || Input.GetKey(KeyCode.RightAlt) ||
                Input.GetKey(KeyCode.LeftWindows) || Input.GetKey(KeyCode.RightWindows)) return;
            if (e.control && e.shift && e.keyCode==KeyCode.Backspace) { Interrupt(); e.Use(); return; }
#if !INFINITY_UMM
            if ((NewIEMod.WatcherShortcuts.Suppress || NewIEMod.BepInExOptions.CapturingLegacy) &&
                !(e.control && e.shift && NewIEMod.WatcherShortcuts.Protected(e.keyCode))) return;
#endif
            if (!String.IsNullOrEmpty(Input.compositionString)) return;
            if (!PanelActive && Project!="Tsunami" && VisibleReader.Typing()) return;
            if (!PanelActive && Project!="Tsunami" && e.control && e.shift &&
                (e.keyCode==KeyCode.Space || e.keyCode==KeyCode.R) && GUIUtility.keyboardControl==0)
            {
                string content=VisibleReader.Current(Project,e.keyCode==KeyCode.R);
                if (!String.IsNullOrEmpty(content)) { Init(); Narration.Play(Root,"",content); e.Use(); }
                return;
            }
            bool reset=e.control && e.shift && e.keyCode==KeyCode.Home;
            bool toggle=e.control && e.shift==(shortcut!=KeyCode.F7) && e.keyCode==shortcut;
            if (reset || toggle)
            {
                if (!Visible && OriginalOpen())
                {
                    if (reset && FeatureActive) { Reset(); Select("Overview"); e.Use(); return; }
                    if (toggle && CloseTools!=null && heldShortcut==KeyCode.None)
                    {
                        heldShortcut=e.keyCode;
                        CloseTools();
                        if (!OriginalOpen()) e.Use();
                    }
                    return;
                }
                if (!Visible && (Blocked() || GUIUtility.keyboardControl!=0)) return;
                if (heldShortcut==KeyCode.None)
                {
                    heldShortcut=e.keyCode;
                    if (reset)
                    {
                        handoff=null; requestedUntil=0; Reset();
                        if (!Visible && CanUseTools()) RequestFeature("Overview");
                        else { Visible=true; Select("Overview"); }
                    }
                    else if (Visible) Close(); else Primary();
                }
                e.Use();
                return;
            }
            if (!PanelActive) return;
            if (e.keyCode==KeyCode.Escape) { Close(); e.Use(); return; }
            if (e.control && !e.shift && e.keyCode==KeyCode.F) { GUI.FocusControl("InfinitySearch"); e.Use(); return; }
            if (GUIUtility.keyboardControl!=0) return;
            if (e.control && e.shift && e.keyCode==KeyCode.Space) { ReadFocus(); e.Use(); return; }
            if (e.control || e.shift) return;
            switch (e.keyCode)
            {
                case KeyCode.UpArrow: Step(-1); break;
                case KeyCode.DownArrow: Step(1); break;
                case KeyCode.LeftArrow: MovePage(-1); break;
                case KeyCode.RightArrow: MovePage(1); break;
                case KeyCode.Return: case KeyCode.KeypadEnter: Activate(); break;
                default: return;
            }
            e.Use();
        }
        [StructLayout(LayoutKind.Sequential)]
        struct InputState
        {
            internal uint Packet;
            internal ushort Buttons;
            internal byte LT,RT;
            internal short LX,LY,RX,RY;
        }
        [DllImport("xinput1_4.dll",EntryPoint="XInputGetState")]
        static extern uint AccessPadState(uint index,out InputState state);
        static int pad=-1;
        static bool armed, padUnavailable;
        static float nextPad;
        static int repeatButton;
        static float repeatAfter;
        static void ResetPad() { pad=-1; armed=false; nextPad=0f; repeatButton=0; }
        static void PadSample(int device,int buttons)
        {
            if (pad!=device) { pad=device; armed=false; chosen=null; repeatButton=0; }
            if (buttons==0) { armed=true; repeatButton=0; return; }
            // Only a clean vertical press may repeat. A held confirmation, a chord,
            // a device change or a focus transition always requires a release.
            if (!armed)
            {
                if (buttons!=repeatButton || GUIUtility.keyboardControl!=0) { repeatButton=0; return; }
                if (Time.realtimeSinceStartup<repeatAfter) return;
                repeatAfter=Time.realtimeSinceStartup+.105f;
                Step(buttons==1 ? -1 : 1);
                return;
            }
            armed=false;
            if (buttons==0x2000) { Close(); return; }
            if (GUIUtility.keyboardControl!=0) return;
            switch (buttons)
            {
                case 1: case 2:
                    repeatButton=buttons;
                    repeatAfter=Time.realtimeSinceStartup+.36f;
                    Step(buttons==1 ? -1 : 1);
                    break;
                case 4: if (FeatureActive) Close(); else MovePage(-1); break;
                case 8: if (!FeatureActive) MovePage(1); else if (cursor<0) Step(1); break;
                case 256: MovePage(-1); break;
                case 512: MovePage(1); break;
                case 4096: Activate(); break;
                case 16384: ReadFocus(); break;
            }
        }
        static void ReadPad()
        {
            if (padUnavailable || nextPad>Time.realtimeSinceStartup) return;
            try
            {
                InputState state;
                if (pad>=0)
                {
                    if (AccessPadState((uint)pad,out state)==0) { PadSample(pad,state.Buttons); return; }
                    chosen=null;
                    ResetPad();
                }
                for (int i=0;i<4;i++)
                    if (AccessPadState((uint)i,out state)==0) { PadSample(i,state.Buttons); return; }
                nextPad=Time.realtimeSinceStartup+.50f;
            }
            catch (Exception) { padUnavailable=true; }
        }
    }
}
