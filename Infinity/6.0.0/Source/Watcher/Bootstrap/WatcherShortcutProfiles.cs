using System;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WatcherShortcuts
    {
        static readonly string[] presets = {"Game Defaults","Classic IE Mod","Keyboard & Mouse","Controller","Steam Deck","Accessibility","Exploration"};
        static WatcherShortcutProfile preview;
        static string confirmation, profileName="", selected="Game Defaults";
        static bool ConfirmAction(string title)
        {
            if (confirmation!=title) { confirmation=title; return false; }
            confirmation=null;
            return true;
        }
        static void ControllerDefault(WatcherShortcutProfile profile,string action,string button,int preferred)
        {
            var key=new WatcherShortcutKey { Action=action,Device=Pad,Code=button,Modifiers=preferred };
            // Prefer the familiar pair, then try other two-shoulder combinations.
            // If all are in use, keep the conflict visible and refuse activation.
            foreach (int mods in new[]{preferred,3,12,5,10,6,9})
            {
                key.Modifiers=mods;
                if (profile.Conflict(key,Guard)==null) { profile.Keys.Add(key); return; }
            }
            key.Modifiers=preferred;
            profile.Keys.Add(key);
        }
        static WatcherShortcutProfile Preset(string name)
        {
            var p=new WatcherShortcutProfile {Name=name};
            p.Keys.Add(Key(Menu,DefaultMenu));
            p.Keys.Add(Primary(KeyCode.F7));
            Action<string,string,string,int> add=(id,device,code,mod) =>
                p.Keys.Add(new WatcherShortcutKey {Action=id,Device=device,Code=code,Modifiers=mod});
            switch (name)
            {
                case "Classic IE Mod": Gather(p,cheats,CheatKeySettings.Historical().Bindings()); break;
                case "Keyboard & Mouse":
                    add("search",Keyboard,"F8",1); add("next",Mouse,"Mouse4",1); add("previous",Mouse,"Mouse3",1); break;
                case "Controller": case "Steam Deck":
                    int mods = name=="Controller" ? 3 : 12;
                    ControllerDefault(p,"next","X",mods); ControllerDefault(p,"previous","Y",mods);
                    ControllerDefault(p,"open","A",mods); ControllerDefault(p,"voice.focus","B",mods); break;
                case "Accessibility":
                    add("voice.toggle",Keyboard,"F6",3); add("voice.repeat",Keyboard,"F8",3);
                    add("voice.settings",Keyboard,"F9",3); add("voice.page",Keyboard,"F11",3); break;
                case "Exploration":
                    add("Walk",Keyboard,"W",3); add("FastScout",Keyboard,"S",3); add("CycleSpeed",Keyboard,"E",3); break;
            }
            return p;
        }
        static WatcherShortcutProfile Find(string name)
        {
            return presets.Contains(name) ? Preset(name) : Book.Profiles.FirstOrDefault(p=>p.Name==name)?.Copy();
        }
        static void Manage(string action)
        {
            var item=Book.Profiles.FirstOrDefault(p=>p.Name==selected);
            var name=profileName.Trim();
            if (action!="Delete" && (!WatcherShortcutProfile.ValidName(name) ||
                presets.Concat(Book.Profiles.Select(p=>p.Name)).Concat(new[] {"Custom"}).Contains(name,StringComparer.OrdinalIgnoreCase)))
            { note="Choose a unique profile name using letters, numbers, spaces, hyphens or underscores."; return; }
            if (action=="Delete" || action=="Rename")
            {
                if (item==null) { note="Built-in profiles cannot be changed."; return; }
                string replacement=action=="Delete" ? "" : name;
                if (Book.ControllerProfile==selected) Book.ControllerProfile=replacement;
                if (Book.KeyboardProfile==selected) Book.KeyboardProfile=replacement;
                if (Book.Additional.Name==selected) Book.Additional.Name=replacement=="" ? "Custom" : name;
                if (action=="Delete") { Book.Profiles.Remove(item); selected=presets[0]; }
                else { item.Name=name; selected=name; }
            }
            else
            {
                if (Book.Profiles.Count>=16) { note="Up to sixteen saved profiles are supported."; return; }
                var profile=action=="Duplicate" ? Find(selected) : Current();
                if (profile==null) return;
                profile.Name=name;
                Book.Profiles.Add(profile);
                selected=name;
            }
            Changed();
            preview=null; profileName="";
        }
        static void Exchange(bool common,bool write)
        {
            try
            {
                string root=common ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "InfinityToolkit") : Path.Combine(Application.persistentDataPath,"InfinityToolkit","Aeternum");
                if (write) Directory.CreateDirectory(root);
                var file=new EditableXmlFile(root,"Shortcuts.xml",131072);
                var bytes=file.Read();
                if (write)
                {
                    var profile=Current();
                    if (common) profile.Keys.RemoveAll(k=>!Common(k.Action));
                    profile.Validate(Supported);
                    file.Write(stream=>new XmlSerializer(typeof(WatcherShortcutProfile)).Serialize(stream,profile));
                    note="Exported to "+Path.Combine(root,"Shortcuts.xml");
                }
                else
                {
                    var imported=WatcherShortcutProfile.Read(bytes,k=>Supported(k) && (!common || Common(k.Action)));
                    if (common)
                    {
                        var merged=Current();
                        merged.Keys.RemoveAll(k=>Common(k.Action));
                        merged.Keys.AddRange(imported.Keys);
                        imported=merged;
                    }
                    imported.Name="Custom";
                    Preview(imported);
                }
            }
            catch (Exception e)
            {
                preview=null;
                note="Profile file unavailable or invalid. Current shortcuts unchanged.";
                ModMain.FeatureError("shortcut profile",e);
            }
        }
        static void Preview(WatcherShortcutProfile next)
        {
            if (next==null) return;
            confirmation=null;
            next.Validate(Supported);
            if (next.Get(Menu,Keyboard)==null) next.Keys.Add(Key(Menu,DefaultMenu));
            if (next.Get(Infinity,Keyboard)==null) next.Keys.Add(Primary(KeyCode.F7));
            preview=next;
            note="";
        }
        static void Replace(KeyBinding[] target, string[] ids, WatcherShortcutProfile profile)
        {
            for (int n=0;n<ids.Length;++n)
            {
                var binding=Binding(profile.Get(ids[n],Keyboard));
                target[n].Change(binding.keyCode,binding.modifiers);
            }
        }
        static bool Apply(WatcherShortcutProfile next,bool reverting=false,bool individual=false)
        {
            next.Validate(Supported);
            var prior=Current();
            foreach (var k in next.Keys)
            {
                if (individual && k.Equal(prior.Get(k.Action,k.Device))) continue;
                var error=Conflict(next,k);
                if (error!=null && !reverting) { note=error; return false; }
            }
            var oldKeys=Settings.Shortcuts;
            var oldWorld=Settings.WalkKeys;
            var oldConsole=Settings.Console;
            var oldBook=Settings.ShortcutLibrary;
            bool consoleChanged=cheats.Any(id=>{
                var a=prior.Get(id,Keyboard);
                var b=next.Get(id,Keyboard);
                return a==null ? b!=null : !a.Equal(b);
            });
            var keys=oldKeys.Copy();
            var walk=new ExplorationKeys {Follow=oldWorld.Follow};
            var console=oldConsole.Clone();
            var book=reverting ? savedLibrary.Copy() : oldBook.Copy();
            if (reverting) keys.Feedback=savedFeedback;
            Replace(keys.Bindings(),values,next);
            Replace(walk.Values(),world,next);
            Replace(console.CheatKeys.Bindings(),cheats,next);
            book.Additional=next.Copy();
            book.Additional.Keys.RemoveAll(k=>Legacy(k.Action) && k.Device==Keyboard);
            try
            {
                Settings.ShortcutLibrary=book;
                Settings.WalkKeys=walk;
                Settings.Shortcuts=keys;
                ActivateMenus();
                if (ModMain.Active) WatcherExploration.Enable();
                if (consoleChanged && !ModMain.ConfigureConsole(console))
                    throw new InvalidOperationException("Console settings refused.");
            }
            catch (Exception e)
            {
                Settings.ShortcutLibrary=oldBook;
                Settings.WalkKeys=oldWorld;
                Settings.Shortcuts=oldKeys;
                ActivateMenus();
                try { if (ModMain.Active) WatcherExploration.Enable(); }
                catch (Exception rollback) { ModMain.FeatureError("map shortcut rollback",rollback); }
                ModMain.FeatureError("shortcut apply",e);
                note="Shortcut change refused. Review the current settings.";
                return false;
            }
            ShortcutFeatures.Reset();
            Changed();
            if (reverting) { dirty=false; CheckAll(); }
            preview=null;
            return true;
        }
        static void Assign(string id,string device,WatcherShortcutKey key)
        {
            var next=Current();
            if (key==null && device==Keyboard)
            {
                if (id==Menu) key=Key(id,DefaultMenu);
                if (id==Infinity) key=Primary(KeyCode.F7);
            }
            next.Set(id,device,key);
            next.Name="Custom";
            Apply(next,false,true);
        }
        static void Switch(bool controller)
        {
            if (!Book.SwitchDevices || dirty || preview!=null || Busy || !BepInExOptions.CanShow) return;
            string name=controller ? Book.ControllerProfile : Book.KeyboardProfile;
            var candidate=Find(name);
            if (candidate==null || candidate.Differences(Current())==0) return;
            if (Apply(candidate))
            {
                dirty=false;
                note="Device profile applied for this session. Save preferences to keep it.";
            }
        }
    }
}
