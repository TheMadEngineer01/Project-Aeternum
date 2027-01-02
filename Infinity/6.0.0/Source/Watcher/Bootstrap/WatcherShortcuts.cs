using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using NewIEMod.Core;
using InfinityToolkit;
using InControl;

namespace NewIEMod
{
    internal static partial class WatcherShortcuts
    {
        const string Keyboard = "Keyboard", Mouse = "Mouse", Pad = "Controller";
        const string Menu = "menu", Infinity = "infinity";
        static readonly string[] devices = { Keyboard, Mouse, Pad };
        static readonly string[] values = { "Walk", "FastScout", "HalfSpeed", "NormalSpeed", "OneAndHalfSpeed", "DoubleSpeed",
            "CycleSpeed", "ProtectHealth", "ProtectEndurance", "SkipRecovery", "AvoidTargeting" };
        static readonly string[] world = { "Forward", "Back", "Left", "Right", "Map" };
        static readonly string[] cheats = { "Teleport", "Damage", "Restore", "AdvanceTime", "Unlock", "Replenish" };
        static readonly string[] pages = { "controls","shortcuts","interface","inventory","characters","disposition","progression","spells",
            "abilities","wizard","combat","console","tools","profiles","items","party","world","journal","stronghold","saves" };
        static readonly string[] windows = { "open","search","favorites","compact","minimize","maximize","close","textUp","textDown","next","previous","editor","clean" };
        static readonly string[] movement = { "SpeedUp","SpeedDown","SpeedReset","ZoomIn","ZoomOut","ZoomReset","CenterParty","ScoutToggle" };
        static readonly string[] saves = { "Checkpoint","Backup","History","Recovery","Autosaves","LastSave" };
        static readonly string[] voice = { "toggle", "focus", "hover", "page", "conversation", "repeat", "stop", "faster","slower",
            "louder","quieter","history","settings","pause","skip","tooltip","journal","item","sample" };
        static readonly string[] shared = { "Overview", "Narration", "History", "Catalog", "Achievements", "Legacy History", "Digital Rewards" };
        static readonly Dictionary<string,string> labels = new Dictionary<string,string>();
        static readonly Dictionary<string,string> groups = new Dictionary<string,string>();
        static WatcherShortcutProfile saved;
        static WatcherShortcutLibrary savedLibrary;
        static bool savedFeedback, dirty;
        internal static bool Dirty { get { return dirty; } }
        internal static void ReviewClassic()
        {
            var candidate=Current();
            candidate.Keys.RemoveAll(k=>k.Device==Keyboard && cheats.Contains(k.Action));
            Gather(candidate,cheats,CheatKeySettings.Historical().Bindings());
            candidate.Name="Custom";
            if (BepInExOptions.RequestCategory("Shortcuts")) Preview(candidate);
        }
        static string note = "";
        static Settings Settings { get { return ModMain.Preferences; } }
        static WatcherShortcutLibrary Book { get { return Settings.ShortcutLibrary; } }
        static KeyBinding DefaultMenu { get { return WatcherMenu.Default(Compatibility.UsesUmmCoexistence); } }
        static void Group(string group, string[] ids, string[] names, string prefix = "")
        {
            for (int i = 0; i < ids.Length; ++i)
            {
                labels[prefix + ids[i]] = names[i];
                groups[prefix + ids[i]] = group;
            }
        }
        static WatcherShortcuts()
        {
            Group("Launchers", new[] {Menu, Infinity}, new[] {"Open Watcher", "Open Infinity Toolkit"});
            Group("Gameplay", values, ShortcutFeatures.Names);
            Group("World", world, WatcherExploration.labels);
            Group("Console", cheats, CheatFeatures.Names);
            Group("Window", windows, new[] {"Open last page","Find a page","Favorites","Compact layout","Minimize","Maximize or restore",
                "Close Toolkit","Larger text","Smaller text","Next page","Previous page","HUD editor","Clean UI"});
            Group("Watcher pages", pages, ModMain.SettingsCategories, "page.");
            Group("Infinity pages", shared, shared, "shared.");
            Group("Movement and camera", movement, new[] {"Faster","Slower","Normal speed","Zoom in","Zoom out","Reset zoom","Center party","Toggle scouting"});
            Group("Save Management", saves, new[] {"Review checkpoint","Review backup","Save history","Recovery","Autosave settings","Time since last save"}, "save.");
            Group("Accessibility", voice, new[] {"Toggle automatic narration","Read focus","Read hovered text","Read page","Read conversation or replies",
                "Repeat last spoken text","Stop speech","Increase speech rate","Decrease speech rate","Raise voice volume",
                "Lower voice volume","Narration history","Voice settings","Pause or resume current line",
                "Skip spoken line","Read tooltip","Read journal description","Read item description","Preview voice draft"}, "voice.");
        }
        static string Label(string id) { return labels.ContainsKey(id) ? Loc.Text(labels[id]) : id; }
        static bool Legacy(string id) { return values.Contains(id) || world.Contains(id) || cheats.Contains(id); }
        static bool Common(string id)
        {
            return id == Infinity || id.StartsWith("voice.", StringComparison.Ordinal)
                || id.StartsWith("shared.", StringComparison.Ordinal) && id != "shared.Legacy History"
                || windows.Contains(id) && id != "clean" && id != "editor";
        }
        static WatcherShortcutKey Key(string id, KeyBinding key)
        {
            return key == null || key.keyCode == KeyCode.None ? null :
                new WatcherShortcutKey {Action=id,Device=Keyboard,Code=key.keyCode.ToString(),Modifiers=key.modifiers};
        }
        static WatcherShortcutKey Primary(KeyCode code)
        {
            return new WatcherShortcutKey {Action=Infinity,Device=Keyboard,Code=code.ToString(),Modifiers=code==KeyCode.F7 ? 1 : 3};
        }
        static KeyBinding Binding(WatcherShortcutKey key)
        {
            return key == null ? new KeyBinding() : new KeyBinding {
                keyCode=(KeyCode)Enum.Parse(typeof(KeyCode), key.Code), modifiers=(byte)key.Modifiers };
        }
        static void Gather(WatcherShortcutProfile profile, string[] ids, KeyBinding[] bindings)
        {
            for (int n = 0; n < ids.Length; ++n)
            {
                var k = Key(ids[n], bindings[n]);
                if (k != null) profile.Keys.Add(k);
            }
        }
        static WatcherShortcutProfile Current()
        {
            var result = Book.Additional.Copy();
            Gather(result, values, Settings.Shortcuts.Bindings());
            Gather(result, world, Settings.WalkKeys.Values());
            Gather(result, cheats, Settings.Console.CheatKeys.Bindings());
            if (result.Get(Menu, Keyboard) == null) result.Keys.Add(Key(Menu, DefaultMenu));
            if (result.Get(Infinity, Keyboard) == null) result.Keys.Add(Primary(KeyCode.F7));
            return result;
        }
        static bool Supported(WatcherShortcutKey k)
        {
            if (!labels.ContainsKey(k.Action)) return false;
            if (k.Device == Keyboard)
            {
                KeyCode code;
                if (!Enum.TryParse(k.Code, out code) || !Enum.IsDefined(typeof(KeyCode),code)
                    || code.ToString()!=k.Code || !KeyBinding.IsKeyboardKey(code) || k.Double || k.Hold!=0) return false;
                if (k.Action == Infinity)
                    return (code==KeyCode.F7 || code==KeyCode.I || code==KeyCode.U || code==KeyCode.Y) && k.Matches(Primary(code));
                return true;
            }
            if (world.Contains(k.Action)) return false; // World uses held keyboard state with native map clicks.
            if (k.Device == Mouse)
                return mouseButtons.Contains(k.Code) || (k.Code=="WheelUp" || k.Code=="WheelDown") && k.Hold==0;
            return k.Device == Pad && !cheats.Contains(k.Action) && padButtons.ContainsKey(k.Code);
        }
        internal static bool Protected(KeyCode code)
        {
            return code==KeyCode.Space || code==KeyCode.Home || code==KeyCode.Backspace || code==KeyCode.R;
        }
        static string Guard(WatcherShortcutKey k)
        {
            if (!Supported(k)) return "unsupported input for this action";
            if (k.Device == Pad) return ControllerConflict(k);
            if (k.Code=="WheelUp" || k.Code=="WheelDown") return k.Modifiers==0 ? "native camera zoom" : null;
            var key=Binding(k);
            var code=key.keyCode;
            if (k.Device == Keyboard)
            {
                if (key.modifiers==3 && Protected(code))
                    return "protected narration or emergency access";
                if (key.modifiers==1 && code==KeyCode.F) return "Infinity search";
                if (Compatibility.UsesUmmCoexistence && code==KeyCode.F10 && key.modifiers==1) return "Unity Mod Manager";
                if (code==KeyCode.LeftWindows || code==KeyCode.RightWindows || code==KeyCode.LeftCommand ||
                    code==KeyCode.RightCommand || code==KeyCode.Escape || code==KeyCode.Return || code==KeyCode.Tab ||
                    code==KeyCode.KeypadEnter || code==KeyCode.Backspace || code==KeyCode.Delete || code==KeyCode.Space ||
                    code==KeyCode.DownArrow || code==KeyCode.UpArrow || code==KeyCode.LeftArrow || code==KeyCode.RightArrow ||
                    code==KeyCode.F4 && (key.modifiers & 4)!=0) return "system or Toolkit navigation";
                string conflict;
                if (discovered.TryGetValue(k.ToString(),out conflict)) return conflict;
            }
            var native = GameState.Controls?.Controls;
            if (native!=null)
                for (int i=0;i<native.Length;i++)
                    if (native[i]!=null)
                        foreach (var b in native[i])
                            if (b.KeyCode==code && b.CtrlKey==((k.Modifiers & 1)!=0) &&
                                b.ShiftKey==((k.Modifiers & 2)!=0) && b.AltKey==((k.Modifiers & 4)!=0))
                                return "game control " + (MappedControl)i;
            return null;
        }

        // Read public keyboard shortcuts exposed by installed plugins, without
        // editing their settings or reading unrelated configuration values.
        static readonly Dictionary<string,string> discovered = new Dictionary<string,string>();
        static void Discover()
        {
            discovered.Clear();
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                if (assembly.GetName().Name != "UnityModManager") continue;
                try
                {
                    var type=assembly.GetType("UnityModManagerNet.UnityModManager");
                    var flags=BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
                    var param=type.GetProperty("Params",flags)?.GetValue(null,null) ?? type.GetField("Params",flags)?.GetValue(null);
                    Detect(param,"Unity Mod Manager");
                    var mods=type.GetField("modEntries",flags)?.GetValue(null) as System.Collections.IEnumerable;
                    if (mods!=null) foreach (var mod in mods)
                    {
                        var info=mod.GetType().GetField("Info")?.GetValue(mod);
                        Detect(mod,"mod " + (info?.GetType().GetField("DisplayName")?.GetValue(info) ?? "shortcut"));
                    }
                }
                catch (Exception ex) { ModMain.FeatureError("manager shortcuts",ex); }
            }
        }
        static void Detect(object item, string owner)
        {
            if (item == null) return;
            var k = item.GetType().GetField("Hotkey")?.GetValue(item) ?? item.GetType().GetProperty("Hotkey")?.GetValue(item,null);
            if (k==null) return;
            var code=k.GetType().GetField("keyCode")?.GetValue(k);
            var mods=k.GetType().GetField("modifiers")?.GetValue(k);
            if (code is KeyCode && (KeyCode)code!=KeyCode.None && mods!=null)
                discovered[new WatcherShortcutKey {Code=code.ToString(),Modifiers=Convert.ToInt32(mods)}.ToString()] = owner;
        }

        static string Conflict(WatcherShortcutProfile profile, WatcherShortcutKey k)
        {
            string why = profile.Conflict(k,Guard);
            return why==null ? null : Label(k.Action)+"   /   "+k+"   /   "+Label(why);
        }
        internal static string Reserved(KeyBinding key)
        {
            var k=Key("",key);
            if (k==null || Settings==null || Book==null) return null;
            var other=Book.Additional.Keys.FirstOrDefault(v => v.Matches(k));
            return other==null ? GuardLegacy(k) : Label(other.Action);
        }
        static string GuardLegacy(WatcherShortcutKey key)
        {
            key.Action=values[0];
            return Guard(key);
        }

        static void ActivateMenus()
        {
            var profile=Current();
            var menu=profile.Get(Menu,Keyboard);
            var primary=profile.Get(Infinity,Keyboard);
            WatcherMenu.Session(Conflict(profile,menu)==null ? Binding(menu) : DefaultMenu);
            Hub.WatcherPrimary=Conflict(profile,primary)==null ? Binding(primary).keyCode : KeyCode.F7;
        }
        internal static void Start()
        {
            Cancel();
            preview=null;
            reviewSave=confirmation=null;
            Discover();
            if (Settings.WalkKeys==null) Settings.WalkKeys=new ExplorationKeys();
            try
            {
                Book.Additional.Validate(Supported);
                if (Book.Additional.Keys.Any(k=>k.Device==Keyboard && Legacy(k.Action)) || Book.Profiles.Count>16)
                    throw new InvalidDataException();
                var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var p in Book.Profiles)
                {
                    p.Validate(Supported);
                    if (!names.Add(p.Name) || presets.Contains(p.Name,StringComparer.OrdinalIgnoreCase)) throw new InvalidDataException();
                }
                if (!Book.Migrated)
                {
                    Book.Additional.Set(Menu,Keyboard,Key(Menu,WatcherMenu.Active));
                    Book.Migrated=true;
                }
                ActivateMenus();
                Saved();
                CheckAll();
            }
            catch (Exception ex)
            {
                Settings.ShortcutLibrary=new WatcherShortcutLibrary {Migrated=true};
                ActivateMenus();
                Saved();
                note="Invalid additional shortcuts. Defaults are active. The original file is unchanged until you save.";
                ModMain.FeatureError("shortcut recovery",ex);
            }
        }
        internal static void Saved()
        {
            confirmation=null;
            saved=Current();
            savedLibrary=Book.Copy();
            savedFeedback=Settings.Shortcuts.Feedback;
            dirty=false;
            note="";
        }
        internal static void Changed()
        {
            confirmation=null;
            dirty=true;
            note="";
            gestures.Clear();
            ModMain.ClearShortcutWarning();
        }
        static void CheckAll()
        {
            var current=Current();
            note=current.Keys.Select(k=>Conflict(current,k)).FirstOrDefault(s=>s!=null) ?? "";
        }
        internal static string CycleInfinity()
        {
            var current=Current();
            var code=Hub.WatcherPrimary;
            var k=Primary(code==KeyCode.F7 ? KeyCode.I : code==KeyCode.I ? KeyCode.U : code==KeyCode.U ? KeyCode.Y : KeyCode.F7);
            var conflict=Conflict(current,k);
            if (conflict!=null) { note=conflict; return conflict; }
            Book.Additional.Set(Infinity,Keyboard,k);
            Hub.WatcherPrimary=Binding(k).keyCode;
            Changed();
            return "Shortcut applied for this session. Save preferences to keep it.";
        }
    }
}
