using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using InControl;
using InfinityToolkit;

namespace NewIEMod
{
    internal static partial class WatcherShortcuts
    {
        static readonly Dictionary<string,InputControlType> padButtons=new Dictionary<string,InputControlType> {
            {"A",InputControlType.Action1},{"B",InputControlType.Action2},{"X",InputControlType.Action3},{"Y",InputControlType.Action4},
            {"Left stick",InputControlType.LeftStickButton},{"Paddle 1",InputControlType.Paddle1},{"Paddle 2",InputControlType.Paddle2},
            {"Paddle 3",InputControlType.Paddle3},{"Paddle 4",InputControlType.Paddle4} };
        static readonly InputControlType[] shoulders={InputControlType.LeftBumper,InputControlType.RightBumper,
            InputControlType.LeftTrigger,InputControlType.RightTrigger};
        static readonly string[] mouseButtons={"Mouse2","Mouse3","Mouse4","Mouse5","Mouse6"};
        static readonly KeyCode[] keyboard=((KeyCode[])Enum.GetValues(typeof(KeyCode))).Where(KeyBinding.IsKeyboardKey).Distinct().ToArray();
        static readonly Dictionary<WatcherShortcutKey,WatcherShortcutGesture> gestures=new Dictionary<WatcherShortcutKey,WatcherShortcutGesture>();
        static string capturing, device=Keyboard, sample="";
        static bool testing, previousController;
        static int gesture, hold=500, suppress=-1;
        static float captureUntil;
        static InputDevice lastPad;
        internal static bool Busy { get { return testing || capturing!=null; } }
        internal static bool Suppress { get { return Busy || Time.frameCount<=suppress; } }
        internal static bool PadCommand
        {
            get
            {
                if (Suppress) return true;
                if (Settings==null || Book==null) return false;
                var pad=Controller();
                if (pad==null) return false;
                int mods=PadMods(pad);
                return Book.Additional.Keys.Any(k=>k.Device==Pad && k.Modifiers==mods &&
                    pad.GetControl(padButtons[k.Code]).IsPressed && ControllerConflict(k)==null);
            }
        }
        static InputDevice Controller()
        {
            var pad=InputManager.ActiveDevice;
            return pad==null || ReferenceEquals(pad,InputDevice.Null) ? null : pad;
        }
        static int PadMods(InputDevice pad)
        {
            int mask=0;
            if (pad!=null) for (int i=0;i<shoulders.Length;++i) if (pad.GetControl(shoulders[i]).IsPressed) mask|=1<<i;
            return mask;
        }
        static string ControllerConflict(WatcherShortcutKey k)
        {
            var input=padButtons[k.Code];
            if (k.Modifiers==0 && (k.Code=="A" || k.Code=="B")) return "Toolkit accept or back";
            var controls=GameState.Controls;
            if (controls==null) return null;
            var plain=controls.GamepadControls;
            if (plain!=null && k.Modifiers==0)
                for (int i=0;i<plain.Length;i++)
                    if (plain[i]!=null && plain[i].Contains(input)) return "controller "+(MappedControl)i;
            var modified=controls.ModifiedGamepadControls;
            if (modified!=null)
                for (int i=0;i<modified.Length;i++)
                {
                    if (modified[i]==null) continue;
                    foreach (var chord in modified[i])
                    {
                        int bit=Array.IndexOf(shoulders,chord.ModifierKey);
                        if (chord.Key==input && bit>=0 && (k.Modifiers & (1<<bit))!=0) return "controller "+(MappedControl)i;
                    }
                }
            return null;
        }
        static void Cancel()
        {
            if (Busy) suppress=Time.frameCount+1;
            capturing=null;
            testing=false;
            sampled=null;
            gestures.Clear();
        }
        static void Begin(string id)
        {
            Cancel();
            capturing=id;
            testing=id==null;
            captureUntil=Time.realtimeSinceStartup+20;
            sample="";
            note="";
            GUIUtility.keyboardControl=0;
        }
        static WatcherShortcutKey Edge(InputDevice pad,int mods,int padMods)
        {
            if (pad!=null)
                foreach (var pair in padButtons)
                    if (pad.GetControl(pair.Value).WasPressed) return new WatcherShortcutKey { Device=Pad,Code=pair.Key,Modifiers=padMods };
            float delta=Input.mouseScrollDelta.y;
            if (delta!=0) return new WatcherShortcutKey {Device=Mouse, Code=delta>0 ? "WheelUp" : "WheelDown", Modifiers=mods};
            for (int i=2;i<=6;i++)
                if (Input.GetMouseButtonDown(i)) return new WatcherShortcutKey {Device=Mouse,Code="Mouse"+i,Modifiers=mods};
            if (Input.anyKeyDown)
                foreach (var code in keyboard)
                    if (Input.GetKeyDown(code)) return new WatcherShortcutKey {Device=Keyboard,Code=code.ToString(),Modifiers=mods};
            return null;
        }
        static bool Poll(WatcherShortcutKey k,InputDevice pad,int mods,int padMods,out string state)
        {
            bool down,edge;
            if (k.Device==Pad)
            {
                var button=pad?.GetControl(padButtons[k.Code]);
                down=button!=null && button.IsPressed;
                edge=button!=null && button.WasPressed;
                mods=padMods;
            }
            else if (k.Code=="WheelUp" || k.Code=="WheelDown")
                down=edge=k.Code=="WheelUp" ? Input.mouseScrollDelta.y>0 : Input.mouseScrollDelta.y<0;
            else
            {
                var code=(KeyCode)Enum.Parse(typeof(KeyCode),k.Code);
                down=Input.GetKey(code);
                edge=Input.GetKeyDown(code);
            }
            WatcherShortcutGesture g;
            if (!gestures.TryGetValue(k,out g)) gestures[k]=g=new WatcherShortcutGesture();
            bool hit=g.Poll(k,down,edge,mods,Time.realtimeSinceStartup,true);
            state=hit ? "recognized" : g.Pending ? (k.Double ? "waiting for second press" : "holding") : down ? "held" : "released";
            return hit;
        }
        static WatcherShortcutKey sampled;
        static void Capture(InputDevice pad,int mods,int padMods)
        {
            if (Time.realtimeSinceStartup>captureUntil || Input.GetKeyDown(KeyCode.Escape) ||
                (pad!=null && padMods==0 && pad.GetControl(InputControlType.Action2).WasPressed))
            { Cancel(); note="Input cancelled. Assignments unchanged."; return; }
            var input=Edge(pad,mods,padMods);
            if (input!=null)
            {
                captureUntil=Time.realtimeSinceStartup+20;
                if (input.Device==Keyboard && input.Modifiers==3 &&
                    Protected((KeyCode)Enum.Parse(typeof(KeyCode),input.Code)))
                {
                    note="Reserved for narration and recovery. Choose another input.";
                    return;
                }
                if (testing)
                {
                    var match=Current().Keys.FirstOrDefault(k=>k.Matches(input)) ?? input;
                    if (sampled==null || !sampled.Matches(input)) { sampled=match; gestures.Clear(); }
                    if (sampled.Action==null) sampled.Action="open";
                    if (!gestures.ContainsKey(sampled))
                    {
                        var g=gestures[sampled]=new WatcherShortcutGesture();
                        g.Poll(sampled,false,false,0,Time.realtimeSinceStartup,true);
                    }
                }
                else if (input.Device==device)
                {
                    input.Action=capturing;
                    if (device!=Keyboard) { input.Double=gesture==1; input.Hold=gesture==2 ? hold : 0; }
                    Cancel();
                    if (!Supported(input)) { note="Unsupported input or gesture. Assignment unchanged."; return; }
                    Assign(input.Action,device,input);
                    return;
                }
                else note="Waiting for "+device+". Other input ignored.";
            }
            if (testing && sampled!=null)
            {
                string state;
                Poll(sampled,pad,mods,padMods,out state);
                var current=Current();
                var match=current.Keys.FirstOrDefault(k=>k.Matches(sampled));
                var why=match!=null ? Conflict(current,match) : Guard(sampled);
                sample=sampled.Device+"   /   "+sampled+"   /   "+state+"   /   "+
                    (match==null ? "unassigned" : Label(match.Action))+(why==null ? "" : "   /   "+why);
            }
        }
        internal static void Tick(BepInExOptions options)
        {
            try
            {
                ReviewingSave();
                if (!BepInExOptions.Open || ModMain.SettingsTab!=1) confirmation=null;
                if (Settings==null || Book==null) return;
                if (!Application.isFocused || GameState.IsLoading || UIOnScreenKeyboardWindow.IsOpenThisFrame ||
                    UIWindowManager.IsMessageBoxShowing() || Input.GetKey(KeyCode.LeftWindows) || Input.GetKey(KeyCode.RightWindows) ||
                    Input.GetKey(KeyCode.AltGr)) { Cancel(); return; }
                var pad=Controller();
                bool controller=BepInExOptions.ControllerActive;
                if (!ReferenceEquals(lastPad,pad) || previousController!=controller)
                {
                    bool lose=Busy && lastPad!=null && !ReferenceEquals(lastPad,pad);
                    lastPad=pad;
                    previousController=controller;
                    gestures.Clear();
                    Discover(); CheckAll();
                    if (lose) { Cancel(); note="Controller changed. Assignment unchanged."; return; }
                    if (!Busy) Switch(controller);
                }
                int mods=KeyBinding.CurrentModifiers(), padMods=PadMods(pad);
                if (Busy)
                {
                    if (!BepInExOptions.Open || ModMain.SettingsTab!=1 || Hub.FeatureActive) { Cancel(); return; }
                    Capture(pad,mods,padMods); return;
                }
                if (Suppress || options.ShortcutTyping || UICamera.inputHasFocus || (UIInput.current && UIInput.current.selected)
                    || !String.IsNullOrEmpty(Input.compositionString) || CheatFeatures.ConsoleOpen || UIFeatures.LayoutEditorOpen
                    || Toolkit.Reviewing || Cutscene.CutsceneActive || Hub.ShortcutTyping)
                { gestures.Clear(); return; }
                WatcherShortcutKey hit=null;
                foreach (var k in Book.Additional.Keys)
                {
                    if (k.Device==Keyboard && (k.Action==Menu || k.Action==Infinity)) continue;
                    string state;
                    if (!Poll(k,pad,mods,padMods,out state)) continue;
                    if (hit!=null) { note="Multiple commands pressed. Release and retry."; return; }
                    hit=k;
                }
                if (hit==null) return;
                var error=Conflict(Current(),hit);
                if (error!=null) { note=error; return; }
                suppress=Time.frameCount;
                if (!Execute(options,hit)) note=Label(hit.Action)+" unavailable in this context.";
                else note="";
            }
            catch (Exception ex) { Cancel(); ModMain.FeatureError("shortcut input",ex); }
        }
        static bool Execute(BepInExOptions options,WatcherShortcutKey k)
        {
            string id=k.Action;
            if (id==Menu) return options.Shortcut(BepInExOptions.Open ? "close" : "open",-1);
            if (id==Infinity) return Hub.Shortcut("primary");
            if (id.StartsWith("voice.",StringComparison.Ordinal) || id.StartsWith("shared.",StringComparison.Ordinal))
                return Hub.Shortcut(id);
            if (Hub.Visible || Hub.FeatureActive && id!="close") return false;
            if (windows.Contains(id)) return options.Shortcut(id,-1);
            if (id.StartsWith("page.",StringComparison.Ordinal)) return options.Shortcut("page",Array.IndexOf(pages,id.Substring(5)));
            if (id=="save.History" || id=="save.Recovery" || id=="save.Autosaves")
                return options.Shortcut("page",Array.IndexOf(pages,"saves"));
            if (id=="save.Checkpoint" || id=="save.Backup")
                return ModMain.Active && (BepInExOptions.Open || SafeWorld(k)) && ReviewSave(options,id.Substring(5));
            if (id=="save.LastSave")
                return ModMain.Active && (BepInExOptions.Open || SafeWorld(k)) && WatcherSaves.Command("LastSave");
            if (!SafeWorld(k)) return false;
            int n=Array.IndexOf(values,id);
            if (n>=0) return ShortcutFeatures.Execute(n);
            n=Array.IndexOf(cheats,id);
            if (n>=0) return CheatFeatures.Execute(n);
            return movement.Contains(id) && WatcherWorldControls.Command(id);
        }
        static bool SafeWorld(WatcherShortcutKey k)
        {
            return ModMain.Active && !GameState.IsCutsceneOrConversationRunning() && !Hub.Visible && !Hub.FeatureActive &&
                (k.Device==Pad ? ShortcutFeatures.PadContext(ModMain.Active) : ShortcutFeatures.ContextAllows(ModMain.Active));
        }
    }
}
