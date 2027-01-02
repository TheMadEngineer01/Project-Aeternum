using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;

namespace InfinityToolkit
{
    internal static partial class PillarsReward
    {
        internal static bool LimitedPrefab(string key)
        {
            foreach (var entry in Records)
                if (IsLimited(entry.Audit) && String.Equals(entry.Key,key,StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }
        static Guid RawIdentity(GameObject root)
        {
            // InstanceID.Guid can allocate a missing ID. Read the serialized values instead.
            var key=root ? root.GetComponent<InstanceID>() : null;
            if (!key) return Guid.Empty;
            if (String.IsNullOrEmpty(key.UniqueID)) return key.m_Guid;
            Guid value;
            return Guid.TryParse(key.UniqueID,out value) && (key.m_Guid==Guid.Empty || value==key.m_Guid) ? value : Guid.Empty;
        }
        static GameObject Root(Spec spec)
        {
            var root=GameResources.LoadPrefab<GameObject>(spec.Key,false);
            return root && spec.Matches(root.name,RawIdentity(root)) ? root : null;
        }
        static bool Ready()
        {
            return GameState.Instance && GameState.IsInGameSession && !GameState.IsLoading &&
                GameState.s_playerCharacter && GameState.PlayerInventory && !GameState.CurrentSceneIsTransitionScene();
        }
        static bool? Processed(string field)
        {
            if (!Ready() || !BackerUnlockTracker.Instance) return null;
            var flag=typeof(BackerUnlockTracker).GetField(field,BindingFlags.NonPublic|BindingFlags.Instance);
            return flag==null || flag.FieldType!=typeof(bool) ? (bool?)null : (bool)flag.GetValue(BackerUnlockTracker.Instance);
        }
        static string Tracker(Spec marker)
        {
            bool pair=marker.Audit=="AET-009";
            bool? result=Processed(pair?"PreorderUnlocked":marker.Audit=="AET-002"?"Tier1Unlocked":"Tier2Unlocked");
            return marker.Key+(Root(marker) ? " marker matched" : " marker missing or unresolved")+
                (pair ? ". Shared preorder pair flag" : ". Tier flag")+
                (result==null ? " unavailable." : result.Value ? " set." : " clear.")+
                " A flag cannot prove delivery of an individual item.";
        }
        sealed class Count
        {
            internal bool Full=true;
            internal int Packs, Stash, Equipment, Quick;
            internal int Total { get { return Packs+Stash+Equipment+Quick; } }
            readonly HashSet<int> seen=new HashSet<int>();
            readonly Spec spec;
            internal Count(Spec row) { spec=row; }
            bool Exact(Item item)
            {
                if (!item || !item.Prefab) { Full=false;return false; }
                var prefab=item.Prefab;
                if (!String.Equals(prefab.name,spec.Key,StringComparison.OrdinalIgnoreCase)) return false;
                if (!spec.Matches(prefab.name,RawIdentity(prefab.gameObject)) || prefab.DisplayName==null ||
                    prefab.DisplayName.StringID!=spec.Title) { Full=false;return false; }
                if (!seen.Add(item.GetInstanceID())) { Full=false;return false; }
                return true;
            }
            internal int Bag(BaseInventory bag)
            {
                if (!bag || bag.ItemList==null) { Full=false;return 0; }
                int n=0;
                foreach (var slot in bag.ItemList)
                    if (!InventoryItem.IsNullOrEmpty(slot) && Exact(slot.BaseItem))
                    {
                        if (slot.StackSize<=0) Full=false;
                        else n=checked(n+slot.StackSize);
                    }
                return n;
            }
            internal void Gear(Equipment gear)
            {
                if (!gear || gear.CurrentItems==null) { Full=false;return; }
                foreach (var item in gear.CurrentItems) if (item && Exact(item)) ++Equipment;
            }
        }
        static Count Scan(Spec row)
        {
            var c=new Count(row);
            var player=GameState.PlayerInventory;
            bool found=false;
            foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
            {
                if (!member) { c.Full=false; continue; }
                found |= player==member.Inventory;
                c.Packs+=c.Bag(member.Inventory);
                c.Quick+=c.Bag(member.GetComponent<QuickbarInventory>());
                c.Gear(member.GetComponent<Equipment>());
            }
            c.Stash=c.Bag(player.StashInventory);
            c.Packs+=c.Bag(player.CraftingInventory)+c.Bag(player.QuestInventory);
            c.Full &= found;
            return c;
        }
        static RewardStatus Snapshot(string audit,Spec spec)
        {
            if (GameState.IsLoading) return new RewardStatus { Note="Wait for loading to finish." };
            if (audit=="AET-010") spec=Lookup("AET-009");
            if (audit=="AET-001") return new RewardStatus { Definition="Backer achievement context only.",
                History=Tracker(Lookup("AET-002"))+" "+Tracker(Lookup("AET-003")), Inventory="Two separate tiers. No platform query." };
            if (audit=="AET-014") return new RewardStatus { Definition="Cross-game package metadata.",
                Note="Inspect MER-003 in Deadfire. This package cannot prove a Pillars I preorder." };
            if (spec==null) return null;
            if (spec.Type=="Portrait")
            {
                var portrait=Ready()?GameState.s_playerCharacter.GetComponent<Portrait>():null;
                return PortraitFiles(spec,portrait ? portrait.TextureSmallPath:null);
            }
            var root=Root(spec);
            var r=new RewardStatus { Definition=root ? "Prefab name and serialized ID matched." : "Expected prefab and ID could not be matched.",
                Inventory="No verified item definition.", History="No item-specific delivery tracker." };
            if (spec.Type=="Marker") { r.History=Tracker(spec); r.Inventory="Marker only.";return r; }
            if (IsLimited(audit))
                r.History=Tracker(Lookup(audit=="AET-005"?"AET-002":audit=="AET-006"?"AET-003":"AET-009"));
            if (!root) return r;
            var item=root.GetComponent<Item>();
            if (!item) { r.Inventory="Supporting prefab. No inventory item on its root.";return r; }
            if (!item.IsPrefab || item.DisplayName==null || item.DisplayName.StringID!=spec.Title)
            { r.Note="The native title key is missing or different. Identity remains unresolved.";return r; }
            r.Definition+=" Title key "+spec.Title+".";
            if (!Ready()) {r.Inventory="Load a stable party first.";return r;}
            var c=Scan(spec);
            r.Inventory="Bags and shared supplies "+c.Packs+"   /   stash "+c.Stash+"   /   quick slots "+c.Quick+
                "   /   equipped "+c.Equipment+(c.Full?"":"   /   incomplete");
            r.Note="Primary party only. Excludes inactive companions, vendors and world containers.";
            if (audit=="AET-005" || audit=="AET-006")
                r.Note+=" No verified tier recovery. Missing markers cannot establish account rights.";
            if (audit=="AET-008" || audit=="AET-146")
                r.Note+=" The ordinary and astral piglets share a GUID. Their prefab and title keys distinguish them.";
#if !INFINITY_UMM
            if (audit=="AET-007")
            {
                var review=Prepare(spec);
                if (review!=null) r.Action=c.Total==0 ? "Review a single ring copy" : "Review undo of this ring copy";
                else r.Note+=" Review needs the matching pair marker, saved flag, companion piglet and a complete local party without reserves.";
            }
#endif
            return r;
        }
        static Plan Prepare(Spec row)
        {
#if INFINITY_UMM
            return null;
#else
            if (row==null || row.Audit!="AET-007" || !Ready() || GameState.Instance.TrialOfIron || GameState.InCombat) return null;
            var tracker=BackerUnlockTracker.Instance;
            var pig=Lookup("AET-008");
            if (!tracker || !Root(row) || !Root(pig) || !Root(Lookup("AET-009")) ||
                Processed("PreorderUnlocked")!=true) return null;
            var pair=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
                tracker.Tier1PreOrderEquippableUnlock1,tracker.Tier1PreOrderEquippableUnlock2 };
            if (!pair.Contains(row.Key) || !pair.Contains(pig.Key)) return null;
            var second=Scan(pig);
            var first=Scan(row);
            if (!second.Full || second.Total!=1 || !first.Full || first.Total>1) return null;
            return NewIEMod.PartyEditor.ReviewRing(row,first.Total);
#endif
        }
    }
}

#if !INFINITY_UMM
namespace NewIEMod
{
    using Reward=InfinityToolkit.PillarsReward;
    internal static partial class PartyEditor
    {
        static readonly Dictionary<Guid,Guid> ringCopies=new Dictionary<Guid,Guid>();
        internal static Reward.Plan ReviewRing(Reward.Spec row,int count)
        {
            if (Toolkit.Reviewing) return null;
            var context=OrderContext.Capture();
            if (context==null || !context.Current() || context.Reserves.Count!=0) return null;
            var owner=context.Active.SingleOrDefault(x=>x.Valid && x.Bag==GameState.PlayerInventory);
            if (owner==null) return null;
            Guid proved;
            bool known=ringCopies.TryGetValue(context.Session,out proved);
            bool remove=count==1;
            if (!Reward.Reviewable(row.Audit,true,true,true,count,remove,known) || (known && proved==Guid.Empty)) return null;
            CatalogEntry entry;
            var item=FindPrefab(row.Key,out entry);
            if (!item || PersistentId(item)!=row.Id || row.Audit!="AET-007") return null;
            var policy=new SpecialEntry(row.Key,row.Title,SpecialGroup.Restricted);
            var order=new SpecialOrder { Context=context, Bag=new BagView(owner),Remove=remove };
            var line=new SpecialLine { Policy=policy,Row=entry,Item=item,RemovalId=proved };
            order.Lines.Add(line);
            if (!order.Valid()) return null;
            return new Reward.Plan(row.Audit,(remove?"Remove this tracked copy from":"Add one local copy to")+
                " the Watcher’s bag   /   "+row.Key+"   /   "+row.Id+
                ". Pickup notifications may run. No other copies can be recovered in this session.",
                ()=>order.Valid() && Reward.RecheckRing(row,remove),done=>{
                    string title="Infinity Ring "+Guid.NewGuid().ToString("N").Substring(0,12);
                    if (!order.Valid() || !Reward.RecheckRing(row,remove) || !SaveWatcherPoint(title))
                    { done("Checkpoint unavailable. No ring changes."); return; }
                    var fresh=OrderContext.Capture();
                    if (fresh==null || context.Session!=fresh.Session || context.Loads!=fresh.Loads ||
                        context.Player!=fresh.Player || !order.Bag.SameExcept(null))
                    { done("The party changed. No ring changes. Checkpoint "+title); return; }
                    order.Context=fresh;
                    if (!order.Valid() || !Reward.RecheckRing(row,remove))
                    { done("The ring changed. No action. Checkpoint "+title); return; }
                    ringCopies[context.Session]=Guid.Empty; // Stop repeated attempts on any partial result.
                    string result=order.Apply();
                    Guid identity;
                    if (!remove && CanRemoveSpecial(new BagView(owner),item,out identity) &&
                        identity!=Guid.Empty && GearLedger.ContainsKey(identity)) ringCopies[context.Session]=identity;
                    done(result+" Checkpoint "+title+". Reload this save if the outcome is uncertain.");
                });
        }
    }
}
namespace InfinityToolkit
{
    internal static partial class PillarsReward
    {
        internal static bool RecheckRing(Spec row,bool remove)
        {
            return Ready() && Scan(row).Total==(remove?1:0) && Prepare(row)!=null;
        }
    }
}
#endif
