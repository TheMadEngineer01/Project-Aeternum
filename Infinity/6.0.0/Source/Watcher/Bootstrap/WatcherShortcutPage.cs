using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WatcherShortcuts
    {
        static readonly HashSet<string> expanded=new HashSet<string>{"Launchers","Gameplay"};
        static readonly string[] filters={"All","Assigned","Unassigned","Conflicts"};
        static int filter;
        static string query="";
        static bool profilesOpen;
        static void Text(string s) { GUILayout.Label(Loc.Text(s)); }
        static void Button(string title,string key,Action apply,params GUILayoutOption[] options)
        {
            if (OptionsGui.ChoiceButton(title,key,options)) BepInExOptions.QueueControlsAction(key,apply);
        }
        static void Button(string title,Action apply) { Button(title,title,apply); }
        static void Confirm(string title,Action apply)
        {
            Button(confirmation==title ? "Confirm "+title : title,title,()=>{ if (ConfirmAction(title)) apply(); });
        }
        static void DrawProfiles(WatcherShortcutProfile current)
        {
            var names=presets.Concat(Book.Profiles.Select(p=>p.Name)).ToArray();
            if (!names.Contains(selected)) selected=names[0];
            GUILayout.BeginHorizontal();
            Button("Profile   /   "+selected,"Choose shortcut profile",()=>{
                confirmation=null;
                selected=names[(Array.IndexOf(names,selected)+1)%names.Length];
            });
            Button("Compare and restore",()=>Preview(Find(selected)));
            GUILayout.EndHorizontal();
            Text("New profile name");
            profileName=OptionsGui.PathField("Shortcut profile name",profileName);
            GUILayout.BeginHorizontal();
            Button("Create from current",()=>Manage("Create"));
            Button("Duplicate",()=>Manage("Duplicate"));
            if (!presets.Contains(selected))
            {
                Button("Rename",()=>Manage("Rename"));
                string target=selected;
                Confirm("Delete "+target,()=>{ if (target==selected) Manage("Delete"); });
            }
            GUILayout.EndHorizontal();
            bool automatic=OptionsGui.Toggle(Book.SwitchDevices,"Switch profiles on device changes at the menu");
            if (automatic!=Book.SwitchDevices) { Book.SwitchDevices=automatic; Changed(); }
            if (automatic)
            {
                GUILayout.BeginHorizontal();
                Button("Keyboard   /   "+Book.KeyboardProfile,"Set keyboard profile",()=>{ Book.KeyboardProfile=selected; Changed(); });
                Button("Controller   /   "+Book.ControllerProfile,"Set controller profile",()=>{ Book.ControllerProfile=selected; Changed(); });
                GUILayout.EndHorizontal();
                Text("Choose a profile, then assign it to a device. Save preferences first. Conflicts and unsaved edits block switching.");
            }
            Text("Local profile exchange uses InfinityToolkit/Aeternum/Shortcuts.xml under the game's user data folder.");
            GUILayout.BeginHorizontal();
            Button("Preview import",()=>Exchange(false,false));
            Confirm("Export current",()=>Exchange(false,true));
            GUILayout.EndHorizontal();
            Text("Shared exchange uses LocalAppData/InfinityToolkit/Shortcuts.xml. Only common commands are exchanged.");
            GUILayout.BeginHorizontal();
            Button("Preview shared commands",()=>Exchange(true,false));
            Confirm("Export shared commands",()=>Exchange(true,true));
            GUILayout.EndHorizontal();
        }
        static void DrawPreview(WatcherShortcutProfile current)
        {
            var candidate=preview;
            Text(candidate.Name+"   /   "+candidate.Differences(current)+" changed assignments");
            int conflicts=0;
            foreach (var k in candidate.Keys)
            {
                string why=Conflict(candidate,k);
                if (why!=null) { Text("Conflict   /   "+why); ++conflicts; }
            }
            GUILayout.BeginHorizontal();
            Button("Cancel preview",()=>preview=null);
            if (conflicts==0) Button("Apply to session",()=>Apply(candidate));
            GUILayout.EndHorizontal();
            foreach (string id in labels.Keys)
                foreach (string d in devices)
                {
                    var before=current.Get(id,d);
                    var after=candidate.Get(id,d);
                    if (before==null ? after!=null : !before.Equal(after))
                        Text(Label(id)+"   /   "+d+"   /   "+(before?.ToString() ?? "Unassigned")+" → "+(after?.ToString() ?? "Unassigned"));
                }
        }
        static void ResetGroup(string group)
        {
            var p=Current();
            p.Keys.RemoveAll(k=>groups[k.Action]==group);
            p.Name="Custom";
            Preview(p);
        }
        static void DrawRow(string id,WatcherShortcutKey k,string conflict)
        {
            string label=Label(id);
            GUILayout.BeginHorizontal();
            try
            {
                GUILayout.Label(label,GUILayout.Width(225));
                if (id==Infinity && device==Keyboard)
                    Button(k.ToString(),"Cycle Infinity shortcut",()=>CycleInfinity());
                else Button(k==null ? "Assign" : k.ToString(),"Bind "+label,()=>Begin(id));
                Button(id==Menu || id==Infinity ? "Default" : "Clear","Clear "+label,()=>Assign(id,device,null),GUILayout.Width(88));
            }
            finally { GUILayout.EndHorizontal(); }
            if (conflict!=null) Text("Blocked   /   "+conflict);
        }
        static bool Available(string id)
        {
            return device==Keyboard || !world.Contains(id) && (device!=Pad || !cheats.Contains(id));
        }
        static string ConflictOf(WatcherShortcutProfile current,string id)
        {
            var k=current.Get(id,device);
            return k==null ? null : Conflict(current,k);
        }
        static bool Visible(WatcherShortcutProfile current,string id)
        {
            return Available(id) && (query.Length==0 || Label(id).IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 ||
                groups[id].IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0) &&
                (filter==0 || (filter==1 && current.Get(id,device)!=null) || (filter==2 && current.Get(id,device)==null) ||
                (filter==3 && ConflictOf(current,id)!=null));
        }
        internal static void Draw()
        {
            var current=Current();
            Text(current.Name+"   /   "+(dirty ? "Session changes. Save preferences to keep them." : "No unsaved shortcut edits."));
            if (!String.IsNullOrEmpty(note)) Text(note);
            if (Busy)
            {
                Text(testing ? "Input test. Toolkit actions are suspended." : "Press a "+device+" input for "+Label(capturing)+".");
                Text("Escape or controller B cancels. Hold controller modifiers before pressing the action button.");
                if (sample!="") Text(sample);
                Button("End input",()=>Cancel());
                return;
            }
            if (preview!=null) { DrawPreview(current); return; }
            Text("Ctrl+Shift+Home recovers Infinity. Ctrl+Shift+Space, R and Backspace are reserved for narration.");
            GUILayout.BeginHorizontal();
            Button("Device   /   "+device,"Change shortcut device",()=>device=devices[(Array.IndexOf(devices,device)+1)%devices.Length]);
            Button("Show   /   "+filters[filter],"Filter assignments",()=>filter=(filter+1)%filters.Length);
            Button("Test input",()=>{ sampled=null; Begin(null); });
            GUILayout.EndHorizontal();
            if (device!=Keyboard)
            {
                Text(device==Pad ? "Use LB, RB, LT or RT with face buttons, left stick or supported paddles. Native mappings may block a chord." :
                    "Use middle or side buttons, or a modified wheel. Ctrl, Shift and Alt can be combined.");
                GUILayout.BeginHorizontal();
                Button("Gesture   /   "+new[]{"Press","Double press","Hold"}[gesture],"Choose gesture",()=>gesture=(gesture+1)%3);
                if (gesture==2) Button("Hold   /   "+hold+" ms","Adjust hold",()=>hold=hold==2000 ? 250 : hold+250);
                GUILayout.EndHorizontal();
            }
            Text("Find an action");
            query=OptionsGui.PathField("Find a shortcut",query);
            GUILayout.BeginHorizontal();
            Button(profilesOpen ? "Hide profiles" : "Profiles and exchange","Shortcut profiles",()=>{
                confirmation=null; profilesOpen=!profilesOpen;
            });
            Button("Revert unsaved",()=>Apply(saved.Copy(),true));
            Button("Reset all keys…",()=>Preview(Preset("Game Defaults")));
            GUILayout.EndHorizontal();
            if (confirmation!=null) Button("Cancel confirmation",()=>confirmation=null);
            if (profilesOpen) DrawProfiles(current);
            bool feedback=OptionsGui.Toggle(Settings.Shortcuts.Feedback,"Show brief shortcut feedback");
            if (feedback!=Settings.Shortcuts.Feedback) { Settings.Shortcuts.Feedback=feedback; Changed(); }
            int count=0;
            foreach (string group in groups.Values.Distinct())
            {
                var rows=labels.Keys.Where(id=>groups[id]==group && Visible(current,id)).ToArray();
                if (rows.Length==0) continue;
                count+=rows.Length;
                bool show=expanded.Contains(group) || query.Length!=0 || filter==3;
                GUILayout.BeginHorizontal();
                Button((show ? "−  " : "+  ")+group+"   /   "+rows.Length,"Shortcut group "+group,()=>{
                    if (!expanded.Add(group)) expanded.Remove(group);
                });
                Button("Reset group…","Reset "+group+" keys",()=>ResetGroup(group),GUILayout.Width(145));
                GUILayout.EndHorizontal();
                if (show)
                    foreach (var id in rows) DrawRow(id,current.Get(id,device),ConflictOf(current,id));
            }
            if (count==0) Text("No matching actions on this device.");
            Text("Changes apply to this session. Save preferences writes all Toolkit pages. MenuKey.xml is retained as a legacy fallback.");
        }
    }
}
