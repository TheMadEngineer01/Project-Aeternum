using System;
using System.Collections.Generic;
using UnityEngine;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        // Never infer a creation target from a receipt flag, a localization key or a search result.
        static string AddGroup(string id)
        {
            switch (Project)
            {
                case "Aeternum":
                    switch (id) {
                        case "AET-005": case "AET-006": return "Kickstarter";
                        case "AET-007": case "AET-008": return "Preorder";
                    } break;
                case "Meridian":
                    switch (id) {
                        case "MER-004": case "MER-005": case "MER-006": return "Fig";
                        case "MER-007": case "MER-008": case "MER-009": return "Captain’s Footlocker";
                        case "MER-014": return "Scavenger Hunt";
                        case "MER-020": case "MER-021": case "MER-022": return "Cosmic pets";
                    } break;
                case "Imperium":
                    switch (id) {
                        case "IMP-001": case "IMP-002": return "Preorder";
                        case "IMP-003": case "IMP-004": return "Paradox account";
                        case "IMP-005": case "IMP-006": return "Anniversary";
                    } break;
                case "Tsunami":
                    switch (id) {
                        case "TSU-002": case "TSU-003": case "TSU-004": return "Backer outfits";
                    } break;
            }
            return null;
        }
        static string AddVerb(string id)
        {
            switch (id) {
                case "AET-006": case "AET-008": case "MER-006": case "MER-007":
                case "MER-020": case "MER-021": case "MER-022": return "Add Pet";
                case "MER-009": return "Add Ship Flag";
                case "TSU-002": case "TSU-003": case "TSU-004": return "Add Outfit";
            }
            return "Add to Inventory";
        }
        static bool addEnabled,addView,addBusy,addExtra,hideOwned,hideUnavailable;
        static int addGeneration;
        static string restorePrompt;
        static string addMessage="",addCategory="",addSearch="";
        static readonly Dictionary<string,AddState> addChecks=new Dictionary<string,AddState>();
        static void EnableAdditions(bool enable)
        {
            if (enable==addEnabled) return;
            addEnabled=enable;
            addExtra=hideOwned=hideUnavailable=false;
            ResetAdditions(false);
        }
        static void ResetAdditions(bool unload)
        {
            restorePrompt=null;
            addView=false; addCategory=addSearch=""; addChecks.Clear();
            if (!unload) return;
            ++addGeneration;
            addMessage="";
            addEnabled=addBusy=addExtra=hideOwned=hideUnavailable=false;
        }
        static bool Available()
        {
            return Project!=null && PanelActive && page=="Digital Rewards" && optedIn && addEnabled &&
                rewardRows!=null && CheckAddition!=null && AddRewards!=null && !addBusy;
        }
        static AddState ReadAdd(string id)
        {
            if (CheckAddition!=null && AddGroup(id)!=null)
                try
                {
                    var check=CheckAddition(id);
                    if (check!=null) return new AddState { Count=check.Count, Block=check.Block, Extra=check.Extra, Context=check.Context };
                }
                catch (Exception) { }
            return new AddState { Block="Inspection unavailable. Wait for a stable game." };
        }
        static bool Eligible(AddState s, bool extra)
        {
            return s!=null && !String.IsNullOrEmpty(s.Context) && String.IsNullOrEmpty(s.Block) &&
                (!extra && s.Count==0);
        }
        static void RefreshAdditions()
        {
            addChecks.Clear();
            if (!Available() || !addView) return;
            foreach (var r in rewardRows) if (AddGroup(r.Id)!=null) addChecks.Add(r.Id,ReadAdd(r.Id));
        }
        static void OpenAdditions(RewardRow row)
        {
            if (!Available() || (row!=null && AddGroup(row.Id)==null)) return;
            ResetRewardDetails(); inspection=null; rewardNotice="";
            addView=true; addCategory=row==null?"":AddGroup(row.Id); addSearch="";
            scroll=Vector2.zero;
            RefreshAdditions();
        }
        static void CheckCard(RewardRow row)
        {
            if (row!=null && AddGroup(row.Id)!=null && Available() && !addView)
                addChecks[row.Id]=ReadAdd(row.Id);
        }
        static void AdditionEntry(RewardRow row)
        {
            if (row!=null && AddGroup(row.Id)==null) return;
            if (CheckAddition==null || AddRewards==null) return;
            if (addBusy) { Info("An inventory operation is in progress."); return; }
            if (!addEnabled) { Info("Enable one-click additions in Overview to create local items."); return; }
            AddState state;
            if (row!=null && addChecks.TryGetValue(row.Id,out state))
            {
                if (Eligible(state,false))
                {
                    if (Click(AddVerb(row.Id)+"   /   "+row.Id))
                    { StartChange(new[]{row.Id},false,false);return; }
                }
                else Info(state.Count>0?"Already owned":state.Block??"Inventory unavailable");
            }
            if (Click(row==null?"One-click additions":"One-click additions   /   "+AddGroup(row.Id))) OpenAdditions(row);
            if (addMessage.Length!=0) Info(addMessage);
        }
        static void StartChange(string[] ids,bool extra,bool undo)
        {
            if (restorePrompt!=null) return;
            bool fromCard=!addView;
            if (!Available() || (fromCard && (undo || extra || reward==null || ids==null || ids.Length!=1 || ids[0]!=reward.Id))) return;
            if (undo)
            {
                if (UndoAddition==null || UndoLabel==null) return;
                try { if (String.IsNullOrEmpty(UndoLabel())) return; }
                catch (Exception) { addMessage="Undo unavailable. Check your earlier save."; return; }
            }
            else
            {
                if (ids==null || ids.Length==0 || ids.Length>10 || (extra && (ids.Length!=1 || !addExtra))) return;
                var seen=new HashSet<string>(StringComparer.Ordinal);
                foreach (string id in ids)
                {
                    AddState old;
                    if (String.IsNullOrEmpty(id) || !seen.Add(id) || AddGroup(id)==null ||
                        !addChecks.TryGetValue(id,out old) || !Eligible(old,extra)) return;
                    var check=ReadAdd(id);
                    if (!Eligible(check,extra) || check.Count!=old.Count || check.Extra!=old.Extra || old.Context!=check.Context ||
                        check.Context!=addChecks[ids[0]].Context)
                    {
                        addMessage="Inventory or availability changed. Refresh and review your selection.";
                        addChecks.Clear();
                        return;
                    }
                }
                if (!Available() || fromCard==addView || (fromCard && (reward==null || ids[0]!=reward.Id))) return;
            }
            addChecks.Clear(); inspection=null; ResetRewardDetails();
            addBusy=true; addMessage=""; scroll=Vector2.zero;
            int generation=++addGeneration;
            Action<bool,string> finish=delegate(bool ok,string result) {
                if (generation!=addGeneration || !addBusy) return;
                addBusy=false;
                addMessage=(ok?"Verified. ":"Stopped. ")+(String.IsNullOrEmpty(result)?"Check inventory before continuing.":result);
                if (ok && Available())
                {
                    if (addView) RefreshAdditions();
                    else CheckCard(reward);
                }
            };
            try
            {
                if (undo) UndoAddition(finish);
                else AddRewards((string[])ids.Clone(),extra,finish);
            }
            catch (Exception) { finish(false,"The change may be partial. Check your inventory and pre-edit save."); }
        }
        static string CheckpointName()
        {
            if (RestoreLabel==null || RestoreAddition==null) return null;
            try { return RestoreLabel(); }
            catch (Exception) { return null; }
        }
        static void ConfirmRestore()
        {
            string choice=restorePrompt;
            restorePrompt=null;
            if (!Available() || !addView || String.IsNullOrEmpty(choice) || CheckpointName()!=choice)
            { addMessage="The checkpoint changed or is unavailable. No load requested.";return; }
            addBusy=true; addMessage=""; addChecks.Clear(); inspection=null;
            int generation=++addGeneration;
            Action<bool,string> complete=delegate(bool accepted,string detail) {
                if (generation!=addGeneration || !addBusy) return;
                addBusy=false;
                addMessage=(accepted?"Load requested. Verify the restored inventory in the game. ":"Load not confirmed. ")+(detail??"");
                if (accepted)
                {
                    // May be called in Update. Avoid GUI calls outside OnGUI.
                    EnableAdditions(false);
                    ResetRewards(false);
                    LeaveFeature();
                    Visible=false; page="Overview"; filter=""; offset=0;
                }
            };
            try { RestoreAddition(choice,complete); }
            catch (Exception) { complete(false,"Check the checkpoint in the game’s Load menu."); }
        }
        static void AdditionList()
        {
            if (Click(reward==null?"Back to Digital Rewards":"Back to item details"))
            {
                ResetAdditions(false); scroll=Vector2.zero; return;
            }
            GUILayout.Label("One-click additions",heading);
            if (addBusy) { Info("Checking the checkpoint and inventory. Wait before saving, loading or changing equipment."); return; }
            if (!Available()) { Info("The active host cannot add items right now."); return; }
            if (addMessage.Length!=0) Info(addMessage);
            if (restorePrompt!=null)
            {
                Info("Load "+restorePrompt+"? This discards all unsaved progress since the checkpoint, including unrelated changes.");
                if (Click(W("Cancel and keep playing"))) { restorePrompt=null;return; }
                if (Click(W("Discard later progress and load checkpoint"))) ConfirmRestore();
                return;
            }
            string checkpoint=CheckpointName();
            if (!String.IsNullOrEmpty(checkpoint) && Click("Restore pre-operation checkpoint   /   "+checkpoint))
            { restorePrompt=checkpoint;scroll=Vector2.zero;return; }
            if (UndoLabel!=null && UndoAddition!=null)
            {
                string undo=null;
                try { undo=UndoLabel(); } catch (Exception) {}
                if (!String.IsNullOrEmpty(undo) && Click(undo)) { StartChange(null,false,true); return; }
            }
            Info("No receipt required. Changes apply immediately. Held counts cover checked party inventories and shared storage where available. Vendors and world containers are excluded. Refresh after loading or moving items.");
            if (Click(W("Refresh inventory"))) { RefreshAdditions(); return; }
            if (addChecks.Count==0) return;
            hideOwned=Option(hideOwned,W("Hide owned items"));
            hideUnavailable=!Option(!hideUnavailable,W("Show unavailable items"));
            addExtra=false;
            var groups=new List<string> { "" };
            foreach (var row in rewardRows)
            {
                string g=AddGroup(row.Id);
                if (g!=null && !groups.Contains(g)) groups.Add(g);
            }
            string scope=addCategory.Length==0?"All categories":addCategory;
            GUILayout.BeginHorizontal();
            bool back=Click(W("Previous category"));
            bool next=Click(W("Next category"));
            GUILayout.EndHorizontal();
            if (back || next)
            {
                addCategory=groups[(groups.IndexOf(addCategory)+(back?-1:1)+groups.Count)%groups.Count];
                addSearch="";return;
            }
            GUILayout.Label(scope,heading);
            Info("Search by item, category or ID");
            GUI.SetNextControlName("InfinitySearch");
            addSearch=GUILayout.TextField(addSearch,100);
            var display=new List<RewardRow>();
            var missing=new List<string>();
            foreach (var r in rewardRows)
            {
                string group=AddGroup(r.Id);
                if (group==null || (addCategory.Length!=0 && group!=addCategory)) continue;
                if (addSearch.Trim().Length!=0 && !AddMatches(r.Name+" "+r.Id+" "+group,addSearch.Trim())) continue;
                var check=addChecks[r.Id];
                if ((hideOwned && check.Count>0) || (hideUnavailable && (check.Count<0 || !String.IsNullOrEmpty(check.Block)))) continue;
                display.Add(r);
                if (Eligible(check,false)) missing.Add(r.Id);
            }
            Info(display.Count+" shown   /   "+missing.Count+" available and missing. Batches skip held and unavailable items.");
            if (missing.Count>0 && Click("Add all missing   /   "+(addSearch.Trim().Length==0?scope:"search results")+"   ("+missing.Count+")"))
            { StartChange(missing.ToArray(),false,false);return; }
            foreach (var r in display)
            {
                var s=addChecks[r.Id];
                GUILayout.Label(r.Name,heading);
                Info(r.Id+"   /   "+AddGroup(r.Id)+"   /   "+(s.Count<0?"Count unknown":"Held "+s.Count));
                if (!String.IsNullOrEmpty(s.Block)) Info(s.Block);
                else if (Eligible(s,addExtra))
                {
                    if (Click((s.Count==0?AddVerb(r.Id):"Add another copy")+"   /   "+r.Id))
                    { StartChange(new[]{r.Id},s.Count>0,false);return; }
                }
                else Info(s.Count>0?"Already owned":"Unavailable");
                if (Click("Inspect   /   "+r.Id)) { ChooseReward(r); InspectSelected(); return; }
            }
        }
        static bool AddMatches(string value,string term)
        {
            return System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(
                value.Replace('’','\''),term.Replace('’','\''),System.Globalization.CompareOptions.IgnoreCase |
                System.Globalization.CompareOptions.IgnoreNonSpace)>=0;
        }
    }
}
