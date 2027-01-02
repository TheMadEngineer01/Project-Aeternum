#if !INFINITY_UMM
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace InfinityToolkit
{
    internal static partial class PillarsReward
    {
        static Action queuedAdd;
        internal static void RegisterAdditions()
        {
            queuedAdd=null;
            ResetRestore();
            NewIEMod.PartyEditor.ClearAddition();
            Hub.CheckAddition=NewIEMod.PartyEditor.CheckAddition;
            Hub.AddRewards=(ids,extra,done)=>QueueAddition(ids,extra,false,done);
            Hub.UndoLabel=NewIEMod.PartyEditor.LastAdditionLabel;
            Hub.UndoAddition=done=>QueueAddition(null,false,true,done);
        }
        internal static void PumpAddition()
        {
            var work=queuedAdd;
            queuedAdd=null;
            if (work!=null) work();
        }
        static void QueueAddition(string[] ids,bool extra,bool undo,Action<bool,string> done)
        {
            if (NewIEMod.PartyEditor.DeliveryStopped)
            { done(false,NewIEMod.PartyEditor.DeliveryReport); return; }
            if (queuedAdd!=null || working || pending!=null || !Ready())
            { done(false,"Wait for a stable party and finish other reviews."); return; }
            var run=NewIEMod.PartyEditor.PrepareAddition(ids,extra,undo);
            if (run==null) { done(false,"Check the item, inventory space and active party before trying again."); return; }
            queuedAdd=()=>{
                if ((!Hub.Visible && Hub.FeatureName!="Digital Rewards") || working || pending!=null || !Ready())
                { done(false,"The session changed before the operation began."); return; }
                working=true;
                try { run(done); }
                catch (Exception) { done(false,"Could not confirm the outcome. Check the pre-edit save."); }
                finally { working=false; }
            };
        }
        internal static Item AddPrefab(Spec row)
        {
            if (row==null || !Ready()) return null;
            bool pet=row.Audit=="AET-006" || row.Audit=="AET-008";
            if (!pet && row.Audit!="AET-005" && row.Audit!="AET-007") return null;
            var root=Root(row);
            var gear=root ? root.GetComponent<Equippable>() : null;
            if (!gear || !gear.IsPrefab || gear.DisplayName==null || gear.DisplayName.StringID!=row.Title ||
                gear.IsQuestItem || gear.IsSummoned || gear.CantUnequip || gear.MaxStackSize!=1 ||
                gear.GetComponent<Grimoire>() || gear.GetComponent<EquipmentSoulbind>() || gear.GetComponent<ScriptEvent>()) return null;
            if (pet ? !gear.PetSlot : row.Audit=="AET-005" ? !gear.NeckSlot : !(gear.RingLeftHandSlot || gear.RingRightHandSlot)) return null;
            return gear;
        }
        internal static int CountAddition(Spec row)
        {
            var count=Scan(row);
            return count.Full ? count.Total : -1;
        }
    }
}
namespace NewIEMod
{
    using Reward=InfinityToolkit.PillarsReward;
    using State=InfinityToolkit.AddState;
    internal static partial class PartyEditor
    {
        sealed class Addition
        {
            internal Reward.Spec Spec;
            internal Item Prefab;
            internal int Before;
            internal Equippable Copy;
            internal InventoryItem Stack;
            internal Guid CopyId;
            internal bool Original;
        }
        sealed class WatcherChange
        {
            internal OrderContext Context;
            internal BagView Bag;
            internal List<Addition> Lines=new List<Addition>();
            internal bool Current()
            {
                return !Toolkit.Reviewing && Context.Current() && Bag.SameExcept(null) && GameState.IsInGameSession &&
                    !GameState.CurrentSceneIsTransitionScene() && GameState.Instance.CurrentMap!=null &&
                    !GameState.CannotSaveBecauseInCombat;
            }
            internal string Key()
            {
                return Context.Session.ToString("N")+"/"+Context.Loads+"/"+Context.Player.GetInstanceID()+"/"+
                    Bag.Owner.Bag.GetInstanceID()+"/"+Context.File;
            }
        }
        static WatcherChange lastAddition;
        internal static string DeliveryReport;
        internal static bool DeliveryStopped { get { return DeliveryBlocked(); } }
        static bool DeliveryBlocked()
        {
            return DeliveryReport!=null;
        }
        internal static void ClearAddition() { lastAddition=null; }
        internal static string LastAdditionLabel()
        {
            return lastAddition==null ? null : "Undo last addition   /   "+lastAddition.Lines.Count+" to remove";
        }
        static WatcherChange CaptureAddition()
        {
            if (!ModMain.Active || Toolkit.Reviewing || !Ready() || GameState.Instance.TrialOfIron) return null;
            var state=OrderContext.Capture();
            if (state==null || !state.Current()) return null;
            var actor=state.Active.SingleOrDefault(x=>x.Valid && x.Bag==GameState.PlayerInventory);
            if (actor==null) return null;
            var change=new WatcherChange { Context=state,Bag=new BagView(actor,true) };
            return change.Current()?change:null;
        }
        internal static State CheckAddition(string id)
        {
            try
            {
                if (!ModMain.Active) return new State { Block="Enable IE Mod in the BepInEx host first." };
                var change=CaptureAddition();
                if (change==null) return new State { Block="Use a standard save in exploration. Close inventory, shop and party windows." };
                var spec=Reward.Lookup(id);
                var item=Reward.AddPrefab(spec);
                if (!item) return new State { Block="The exact item, title and equipment slot could not be verified." };
                int count=Reward.CountAddition(spec);
                var state=new State { Count=count,Context=change.Key(),Extra=false };
                if (count<0 || !change.Bag.Compatible(item)) state.Block="An inventory or item identity is ambiguous.";
                else if (change.Bag.Fit(item,1)!=1) state.Block="Free a slot in the Watcher’s bag.";
                // DestroyItem removes by matching item. Never put a duplicate in the target bag.
                else if (count>0) state.Block="Already present in the checked locations.";
                return state;
            }
            catch (Exception) { return new State { Block="Wait for the current inventory to settle." }; }
        }
        static bool ExactCopy(BagView bag,Addition line)
        {
            if (bag.Count(line.Spec.Key)!=1 || !line.Copy || line.Stack==null || !line.Stack.BaseItem ||
                !line.Prefab || line.CopyId==Guid.Empty) return false;
            var now=bag.ByPrefab[line.Spec.Key][0];
            return ReferenceEquals(now.Stack,line.Stack) && ReferenceEquals(now.Live,line.Copy) &&
                now.Original==line.Original && line.Copy.StoredInventory==bag.Owner.Bag &&
                line.Copy.Location==Item.ItemLocation.Stored && !line.Copy.EquippedOwner && !line.Copy.IsPrefab &&
                !line.Copy.GetComponent<ScriptEvent>() && !line.Copy.GetComponent<EquipmentSoulbind>() &&
                !line.Copy.GetComponent<Grimoire>() && !line.Copy.IsQuestItem &&
                line.Copy.Prefab==line.Prefab && PersistentId(line.Copy)==line.CopyId && !ChangedGear(line.Copy,line.Prefab);
        }
        static bool AdditionLineReady(WatcherChange plan,Addition line,bool undo)
        {
            if (!plan.Current() || Reward.AddPrefab(line.Spec)!=line.Prefab || !plan.Bag.Compatible(line.Prefab) ||
                Reward.CountAddition(line.Spec)!=line.Before+(undo?1:0)) return false;
            return undo ? ExactCopy(plan.Bag,line) :
                // Fit reserves capacity on a view. Do not spend the same reservation at each recheck.
                plan.Bag.Count(line.Spec.Key)==0 && new BagView(plan.Bag.Owner,true).Fit(line.Prefab,1)==1;
        }
        static bool AllReady(WatcherChange plan,bool undo)
        {
            return plan.Current() && plan.Lines.Count>0 && plan.Lines.Count<=4 &&
                (undo || plan.Bag.Limit-plan.Bag.Contents.Count>=plan.Lines.Count) &&
                plan.Lines.All(line=>AdditionLineReady(plan,line,undo));
        }
        static bool ValidDelivery(string[] ids,bool extra,bool undo)
        {
            if (extra) return false;
            if (undo) return ids==null;
            return ids!=null && ids.Length>=1 && ids.Length<=4 && ids.Distinct().Count()==ids.Length &&
                ids.All(id=>id=="AET-005" || id=="AET-006" || id=="AET-007" || id=="AET-008");
        }
        internal static Action<Action<bool,string>> PrepareAddition(string[] ids,bool extra,bool undo)
        {
            if (!ValidDelivery(ids,extra,undo)) return null;
            var plan=CaptureAddition();
            if (plan==null) return null;
            if (undo)
            {
                if (lastAddition==null || !lastAddition.Current() || lastAddition.Key()!=plan.Key()) return null;
                plan.Lines.AddRange(lastAddition.Lines.AsEnumerable().Reverse());
            }
            else
            {

                foreach (var id in ids)
                {
                    var state=CheckAddition(id);
                    if (state.Context!=plan.Key() || state.Block!=null || state.Count!=0) return null;
                    var spec=Reward.Lookup(id);
                    var item=Reward.AddPrefab(spec);
                    if (!item) return null;
                    plan.Lines.Add(new Addition { Spec=spec,Prefab=item,Before=state.Count });
                }
            }
            if (!AllReady(plan,undo)) return null;
            return done=>RunAddition(plan,undo,done);
        }
        static bool SaveAddition(WatcherChange plan,string title,bool trackReward=true)
        {
            SaveGameInfo.WaitUntilSafeToSaveLoad();
            if (!plan.Current()) return false;
            var before=plan.Context;
            string leaf=before.Session.ToString("D")+" "+title+".savegame";
            if (String.IsNullOrEmpty(leaf) || Path.GetFileName(leaf)!=leaf || !leaf.EndsWith(".savegame",StringComparison.Ordinal)) return false;
            string path=Path.Combine(GameResources.SaveGamePath,leaf);
            if (File.Exists(path) || SaveGameInfo.CachedSaveGameInfo.Any(i=>i!=null && i.FileName==leaf)) return false;
            var map=GameState.ApplicationLoadedLevelName;
            var mode=GameState.Instance.TacticalMode;
            if (!GameResources.SaveGame(leaf,title)) return false;
            SaveGameInfo.WaitUntilSafeToSaveLoad();
            if (!File.Exists(path) || new FileInfo(path).Length<=0 || GameState.LoadedFileName!=leaf ||
                SaveGameInfo.CachedSaveGameInfo.Count(i=>i!=null && i.FileName==leaf && i.UserSaveName==title &&
                    i.SessionID==before.Session && i.MapName==map && i.TacticalMode==mode && !i.TrialOfIron)!=1) return false;
            // A successful save updates LoadedFileName. Accept only that transition.
            var after=CaptureAddition();
            if (after==null || !ReferenceEquals(before.Player,after.Context.Player) ||
                before.Session!=after.Context.Session || before.Loads!=after.Context.Loads ||
                before.Active.Count!=after.Context.Active.Count || !plan.Bag.SameExcept(null) ||
                plan.Bag.Owner.Bag!=after.Bag.Owner.Bag || before.Stash.Bag!=after.Context.Stash.Bag ||
                !before.Active.Select(a=>a.Id).SequenceEqual(after.Context.Active.Select(a=>a.Id))) return false;
            plan.Context=after.Context; plan.Bag=after.Bag;
            if (trackReward) Reward.TrackCheckpoint(title,leaf);
            return true;
        }
        static bool ApplyAddition(WatcherChange plan,Addition line,bool undo)
        {
            if (!AdditionLineReady(plan,line,undo)) return false;
            var bag=plan.Bag;
            int remaining=undo ? bag.Owner.Bag.DestroyItem(line.Prefab,1) :
                GameState.PlayerInventory.AddItemAndLog(line.Prefab,1,null);
            if (remaining!=0 || !plan.Context.Current() || !bag.SameExcept(line.Spec.Key)) return false;
            plan.Bag=new BagView(bag.Owner,true);
            if (Reward.CountAddition(line.Spec)!=line.Before+(undo?0:1)) return false;
            if (undo) return plan.Bag.Count(line.Spec.Key)==0;
            if (plan.Bag.Count(line.Spec.Key)!=1) return false;
            var found=plan.Bag.ByPrefab[line.Spec.Key][0];
            line.Copy=found.Live as Equippable;
            line.CopyId=PersistentId(line.Copy);
            line.Stack=found.Stack;
            line.Original=found.Original;
            return ExactCopy(plan.Bag,line);
        }
        static void RunAddition(WatcherChange plan,bool undo,Action<bool,string> done)
        {
            string label="Infinity "+(undo?"Undo ":"Items ")+Guid.NewGuid().ToString("N").Substring(0,12);
            int verified=0;
            bool checkpoint=false;
            try
            {
                if (!AllReady(plan,undo) || !SaveAddition(plan,label))
                { done(false,"No item changes. A separate completed checkpoint could not be verified.");return; }
                checkpoint=true;
                DeliveryReport=null;
                lastAddition=null;
                if (AllReady(plan,undo))
                    foreach (var line in plan.Lines)
                    {
                        if (!ApplyAddition(plan,line,undo)) break;
                        ++verified;
                    }
                if (verified==plan.Lines.Count && plan.Current() &&
                    plan.Lines.All(x=>Reward.CountAddition(x.Spec)==x.Before+(undo?0:1) && (undo || ExactCopy(plan.Bag,x))))
                {
                    if (!undo) lastAddition=plan;
                    done(true,(undo?"Removed ":"Added ")+verified+" in the Watcher’s bag. Checkpoint "+label+".");
                    return;
                }
            }
            catch (Exception) { }
            if (checkpoint)
            {
                DeliveryReport="Delivery stopped. Reload "+label+" before another addition. Counts after rescan";
                foreach (var line in plan.Lines)
                {
                    int count=-1;
                    try { count=Reward.CountAddition(line.Spec); } catch(Exception) { }
                    DeliveryReport+="\n"+line.Spec.Key+"   "+line.Before+" → "+(count<0?"unknown":count.ToString());
                }
                done(false,DeliveryReport); return;
            }
            done(false,checkpoint?"Verified "+verified+" of "+plan.Lines.Count+". A change may be partial. Reload "+label+".":
                "Checkpoint unverified. No item change requested. Check your save list.");
        }
    }
}
#endif
