#if BEPINEX
using System;
using System.IO;
using System.Linq;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static class WatcherPreferenceBackup
    {
        internal static string Copy(string root,string name,byte[] bytes)
        {
            if (bytes==null) return "No previous file.";
            string copy=name+".before-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss")+"-"+Guid.NewGuid().ToString("N").Substring(0,8)+".xml";
            ConfinedFile.CreateNew(root,copy,stream=>stream.Write(bytes,0,bytes.Length));
            using (var input=ConfinedFile.OpenRead(root,copy))
            {
                if (input.Length!=bytes.Length) throw new InvalidDataException("Backup length changed.");
                var check=new byte[8192];
                int offset=0;
                while (offset<bytes.Length)
                {
                    int n=input.Read(check,0,Math.Min(check.Length,bytes.Length-offset));
                    if (n==0) throw new EndOfStreamException();
                    for (int i=0;i<n;i++) if (check[i]!=bytes[offset+i]) throw new InvalidDataException("Backup contents changed.");
                    offset+=n;
                }
            }
            return "Verified backup • "+copy;
        }
    }
    internal static partial class ToolkitProfiles
    {
        private static GameplayProfile original, switching, previousProfile;
        private static string selectedSlot, requestedSlot, newName="";
        private static bool includeTravel=true,includeDisplay=true,includeProgress=true;
        private static bool Dirty { get { return draft!=null && !draft.Same(original); } }

        private static void SelectProfile(GameplayProfile profile,string slot)
        {
            original=profile.Copy();
            draft=original.Copy();
            selectedSlot=slot;
            switching=null; requestedSlot=null; newName="";
        }
        private static void RequestProfile(GameplayProfile profile,string slot=null)
        {
            profile.Validate();
            if (Dirty) { switching=profile.Copy(); requestedSlot=slot; }
            else SelectProfile(profile,slot);
        }
        private static GameplayProfile FindSlot(string name)
        {
            return ModMain.Preferences.Toolkit.Saved.FirstOrDefault(p=>String.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase));
        }
        private static void ManageSlot(string operation)
        {
            var source=FindSlot(selectedSlot);
            var preferences=ModMain.Preferences.Toolkit;
            var old=preferences.Saved;
            if (source==null) { Toolkit.Status("Choose a stored profile first."); return; }
            var copy=source.Copy();
            bool delete=operation=="Delete", duplicate=operation=="Duplicate";
            if (!delete)
            {
                copy.Name=newName;
                try { copy.Validate(); }
                catch (InvalidDataException) { Toolkit.Status("Choose a unique name of 1–40 characters."); return; }
                if (FindSlot(newName)!=null) { Toolkit.Status("That profile name is already in use."); return; }
                if (duplicate && old.Length>=16) { Toolkit.Status("All 16 slots are full."); return; }
            }
            Toolkit.Preference(operation+" stored profile",source.Name,source.Summary(),delete?"Remove this slot":copy.Name,
                "This affects only the saved list in memory. Save preferences to retain the change.",
                ()=>ReferenceEquals(old,preferences.Saved) && source==FindSlot(selectedSlot),()=>{
                    preferences.Saved=delete?old.Where(x=>x!=source).ToArray():
                        duplicate?old.Concat(new[]{copy}).ToArray():old.Select(x=>x==source?copy:x).ToArray();
                    if (delete) selectedSlot=null;
                    else if (!duplicate)
                    {
                        if (draft.Name==source.Name) draft.Name=copy.Name;
                        if (original.Name==source.Name) original.Name=copy.Name;
                        selectedSlot=copy.Name;
                    }
                    newName="";
                    return "Slot updated. Save preferences to retain the change.";
                });
        }
        internal static GameplayProfile Merge(GameplayProfile live,GameplayProfile incoming,bool travel,bool display,bool progress)
        {
            incoming.Validate(); live.Validate();
            var result=incoming.Copy();
            if (!travel) { result.SpeedPercent=live.SpeedPercent; result.Walk=live.Walk; result.FastScout=live.FastScout; }
            if (!display) { result.InterfacePercent=live.InterfacePercent; result.TextPercent=live.TextPercent; result.NoShake=live.NoShake; }
            if (!progress) { result.HealBelow=live.HealBelow; result.XpPercent=live.XpPercent; }
            result.Validate();
            return result;
        }
        private static void DrawProfileManager()
        {
            GUILayout.Label("Draft • "+(Dirty?"edited":"unchanged")+"   "+ModMain.Preferences.Toolkit.Saved.Length+" of 16 stored");
            GUILayout.Label("Starting values • "+original.Name+"\n"+original.Summary());
            GUILayout.Label("Draft values\n"+draft.Summary());
            if (OptionsGui.Button("Read profile comparison aloud"))
                InfinityToolkit.Narration.Play(InfinityToolkit.Hub.Root,"","Active. "+Current().Summary()+
                    ". Starting profile. "+original.Name+". "+original.Summary()+". Draft. "+draft.Name+". "+draft.Summary());
            string[] changes=typeof(GameplayProfile).GetFields().Where(field=>!System.Object.Equals(field.GetValue(original),field.GetValue(draft)))
                .Select(field=>field.Name).ToArray();
            GUILayout.Label(changes.Length==0?"No changes.":"Changed • "+String.Join(", ",changes));
            GUILayout.Label("Apply updates this session. Store updates a named slot. Save preferences keeps the active settings and slots after restart.");
            if (switching!=null)
            {
                GUILayout.Label("Switch to "+switching.Name+"? Current draft • "+draft.Name);
                if (OptionsGui.Button("Save draft and switch"))
                {
                    try { draft.Validate(); Store(true); }
                    catch (InvalidDataException) { Toolkit.Status("Correct the draft name and values first."); }
                }
                var destination=switching;
                if (OptionsGui.Button("Discard draft and switch"))
                    BepInExOptions.QueueControlsAction("Profile name",()=>{
                        if (switching==destination) SelectProfile(destination,requestedSlot);
                    });
                if (OptionsGui.Button("Cancel switch"))
                    BepInExOptions.QueueControlsAction("Profile name",()=>{
                        if (switching==destination) { switching=null; requestedSlot=null; }
                    });
                return;
            }
            if (FindSlot(selectedSlot)!=null)
            {
                GUILayout.Label("Stored • "+selectedSlot+"\n"+FindSlot(selectedSlot).Summary());
                newName=OptionsGui.PathField("New profile name",newName)??"";
                foreach(string op in new[]{"Rename","Duplicate","Delete"})
                    if (OptionsGui.Button(op+" stored profile")) ManageSlot(op);
            }
            GUILayout.Label("Apply only selected groups. Disposition is optional. Session permissions, achievements and save edits stay separate.");
            includeTravel=OptionsGui.Toggle(includeTravel,"Apply movement and scouting");
            includeDisplay=OptionsGui.Toggle(includeDisplay,"Apply display and camera");
            includeProgress=OptionsGui.Toggle(includeProgress,"Apply healing and party XP");
            if (previousProfile!=null && OptionsGui.Button("Review previous configuration")) ReviewProfile(previousProfile);
        }
    }
}
#endif
