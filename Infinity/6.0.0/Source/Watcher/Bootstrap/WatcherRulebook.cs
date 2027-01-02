using System;
using System.IO;
using System.Linq;
using System.Text;
using NewIEMod.Core;
using UnityEngine;
namespace NewIEMod
{
    [Serializable]
    internal sealed class WatcherRuleFile
    {
        public int Version;
        public string Game;
        public LootRule[] Rules;
    }

    internal static partial class WatcherLoot
    {
        static string filter="", recovery, imported;
        internal static void NewCampaign()
        {
            recovery=null;
            ClearEditor();
        }
        static bool RoomForMinimums(LootRule rule)
        {
            var bag=selected.Pile.GetComponent<Inventory>();
            var items=Resolve(rule);
            if (!bag || items==null || bag.ItemList==null) return false;
            var guaranteed=new System.Collections.Generic.List<object>();
            System.Collections.Generic.List<WatcherLootPolicy.Roll> pool;
            if (!selected.Source || !DirectPool(selected.Source.LootList,out guaranteed,out pool)) guaranteed.Clear();
            var retained=guaranteed.ToArray();
            return WatcherLootPolicy.Compose(retained,items.Select(x=>(object)x.gameObject).ToArray(),
                rule.Drops.Select(x=>x.Quantity).ToArray(),items.Select(x=>Existing(x,bag,retained)).ToArray(),bag.GetFreeSpace())!=null;
        }
        static LootRule edit, removal;
        static LootPreferences snapshot;
        static bool bulk;
        const string exchange="ContainerRules.json";
        static string Root { get { return Path.Combine(Application.persistentDataPath,"InfinityToolkit","Aeternum"); } }
        static void Exchange(bool write,bool accept)
        {
            try
            {
                if (write)
                {
                    Directory.CreateDirectory(Root);
                    string json=JsonUtility.ToJson(new WatcherRuleFile { Version=1,Game="Aeternum",Rules=Preferences.Rules },true);
                    byte[] bytes=new UTF8Encoding(false,true).GetBytes(json);
                    if (bytes.Length>262144 || !WatcherRuleSchema.Valid(json)) throw new InvalidDataException();
                    ConfinedFile.CreateNew(Root,exchange,stream=>stream.Write(bytes,0,bytes.Length));
                    status="Exported "+Path.Combine(Root,exchange); return;
                }
                string text;
                using(var stream=ConfinedFile.OpenRead(Root,exchange))
                using(var reader=new StreamReader(stream,new UTF8Encoding(false,true),false))
                {
                    if (stream.Length<2 || stream.Length>262144) throw new InvalidDataException();
                    text=reader.ReadToEnd();
                }
                if (!WatcherRuleSchema.Valid(text)) throw new InvalidDataException();
                var data=JsonUtility.FromJson<WatcherRuleFile>(text);
                if (data==null || data.Version!=1 || data.Game!="Aeternum" || data.Rules==null || data.Rules.Length==0 ||
                    !WatcherLootPolicy.Valid(new LootPreferences{Rules=data.Rules}) || data.Rules.Any(r=>Resolve(r)==null))
                    throw new InvalidDataException();
                if (accept && imported==text && snapshot==Preferences)
                {
                    var next=WatcherLootPolicy.All(data.Rules,false);
                    Commit(next); imported=null; return;
                }
                imported=text; snapshot=Preferences;
                status="Dry run passed for "+data.Rules.Length+" rules. Import replaces the list and disables every rule. Check each chest in its area.";
                foreach (var r in data.Rules) status+="\n"+r.Map+" / "+r.ObjectName+"   "+String.Join(", ",r.Drops.Select(d=>d.Id+" × "+d.Quantity).ToArray());
            }
            catch { imported=null; status="No changes. Check the file, version, item definitions and target identities. Export requires a new file at "+Path.Combine(Root,exchange); }
        }
        static void Rules(LootPreferences prefs)
        {
            if (snapshot!=prefs) { removal=edit=null; imported=null; bulk=false; snapshot=prefs; }
            if (imported!=null)
            {
                if (OptionsGui.Button("Cancel import")) imported=null;
                else if (OptionsGui.Button("Replace rules and keep them off")) Exchange(false,true);
                return;
            }
            if (removal!=null)
            {
                GUILayout.Label("Remove first-opening rule for "+removal.Map+" / "+removal.ObjectName+"? Existing loot stays in the save.");
                if (OptionsGui.Button("Keep rule")) removal=null;
                else if (OptionsGui.Button("Confirm removal")) Commit(WatcherLootPolicy.Remove(prefs,removal));
                return;
            }
            if (bulk)
            {
                GUILayout.Label("Enable every configured rule on all matching unopened containers in eligible saves?");
                if (OptionsGui.Button("Cancel bulk activation")) bulk=false;
                else if (OptionsGui.Button("Confirm activation of all rules")) Commit(WatcherLootPolicy.All(prefs.Rules,true));
                return;
            }
            if (OptionsGui.Button("Dry run JSON import")) { Exchange(false,false); return; }
            if (prefs.Rules.Length==0) return;
            if (OptionsGui.Button("Export rules to a new JSON file")) { Exchange(true,false); return; }
            if (prefs.Enabled && OptionsGui.Button("Suspend all rules")) { Commit(WatcherLootPolicy.All(prefs.Rules,false)); return; }
            if (OptionsGui.Button("Review activation of all rules")) { bulk=true; return; }
            GUILayout.Label("Filter configured rules by area, container or ID");
            filter=OptionsGui.PathField("watcher.rule.filter",filter)??"";
            foreach (var r in prefs.Rules)
            {
                if ((r.Map+" "+r.ObjectName+" "+r.ContainerId).IndexOf(filter,StringComparison.OrdinalIgnoreCase)<0) continue;
                string title=r.Map+" / "+r.ObjectName+" / "+r.ContainerId.Substring(0,8);
                bool enabled=prefs.Enabled && !r.Suspended;
                GUILayout.Label(title+(enabled?"   Enabled":"   Off")+(r.Replace?"   Replace":"   Keep")+"\n"+
                    String.Join(", ",r.Drops.Select(x=>x.Id+" × "+x.Quantity).ToArray()));
                if (OptionsGui.Button((enabled?"Suspend ":"Enable only this rule • ")+title))
                {
                    if (!enabled && Resolve(r)==null) { status="Item definitions unavailable or changed. Rule stays off."; return; }
                    Commit(WatcherLootPolicy.One(prefs,r,!enabled)); return;
                }
                if (Live() && OptionsGui.Button("Edit or duplicate "+title))
                {
                    Scan(); edit=r;
                    status="Choose the original chest to edit or a new eligible chest to duplicate. Review the destination before enabling.";
                    return;
                }
                if (OptionsGui.Button("Remove "+title)) { removal=r; return; }
            }
        }
        static void CopyDraft(Location destination)
        {
            if (edit==null) return;
            if (!destination.Future || !Current(destination) || Resolve(edit)==null)
            { status="No changes. Select an eligible unopened chest and check the installed definitions."; selected=null; return; }
            replace=edit.Replace;
            foreach(var c in edit.Drops) { choices.Add(c.Copy()); labels.Add(c.Id); }
            edit=null;
        }
        static void PreviewContents()
        {
            var bag=selected.Pile.GetComponent<Inventory>();
            if (!bag) return;
            GUILayout.Label("Available slots   "+bag.GetFreeSpace()+". Placement adds new copies. First opening only fills a shortfall.");
            System.Collections.Generic.List<object> guaranteed=null;
            System.Collections.Generic.List<WatcherLootPolicy.Roll> pool;
            bool known=selected.Future && selected.Source && selected.Source.LootList && DirectPool(selected.Source.LootList,out guaranteed,out pool);
            if (!known) guaranteed=new System.Collections.Generic.List<object>();
            GUILayout.Label(known?"Guaranteed entries   "+guaranteed.Count+". Random results are unknown.":"Future results are unknown. No roll has been made.");
            foreach (var choice in choices)
            {
                LootChoice resolved;
                var item=PartyEditor.LootDefinition(choice.Id,out resolved,true);
                if (!item || !WatcherLootPolicy.SameItem(choice,resolved)) { GUILayout.Label(choice.Id+" definition changed."); continue; }
                int have=Existing(item,bag,new object[0]);
                int retained=Existing(item,bag,guaranteed.ToArray());
                if (have<0 || retained<0) { GUILayout.Label(choice.Id+"   Existing stack identity is uncertain."); continue; }
                GUILayout.Label(choice.Id+"  •  Present "+have+"  •  Add now "+choice.Quantity+
                    (choice.Unique?"  •  Unique":"  •  First opening adds at most "+Math.Max(0,choice.Quantity-retained)));
            }
        }
    }
}
