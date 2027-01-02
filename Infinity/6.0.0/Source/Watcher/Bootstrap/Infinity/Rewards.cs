using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        sealed class RewardRow
        {
            public readonly string Id, Name, Source, Origin, Kind, Route, Detail, Gog, Steam, GogFile, SteamFile, Identity, SearchText;
            public RewardRow(string[] f)
            {
                Id=f[0]; Name=f[2]; Source=f[3]; Origin=f[4]; Kind=f[5]; Route=f[6]; Detail=f[7];
                Gog=f[8]; Steam=f[9]; GogFile=f[10]; SteamFile=f[11]; Identity=f[12];
                SearchText=String.Join(" ",f).Replace('’','\'');
            }
            public bool Tracked { get { return Kind=="Tracked" || Kind=="Extra gift"; } }
        }
        static List<RewardRow> rewardRows;
        static List<string> rewardSources;
        static RewardRow reward;
        static RewardStatus inspection;
        static string rewardNotice="";
        static int sourceIndex;
        static bool rewardTechnical;
        static partial void RewardDetails(string auditId);
        static partial void ResetRewardDetails();
        public static void LeaveRewards() { if (page=="Digital Rewards") Close(); }
        static void ResetRewards(bool unload)
        {
            ResetAdditions(unload);
            ResetRewardDetails();
            reward=null; inspection=null; rewardTechnical=false; rewardNotice=""; sourceIndex=0;
            if (unload) { rewardRows=null; rewardSources=null; }
        }
        static bool LoadRewards()
        {
            try
            {
                string pin=RewardPins.For(Project);
                if (pin==null) return false;
                string file=Path.Combine(Path.Combine(Root,"InfinityToolkit"),Project+".rewards.tsv");
                var staged=new List<RewardRow>();
                var categories=new List<string> { "Rewards and gifts", "All in-game records" };
                byte[] bytes;
                using (var stream=File.OpenRead(file))
                {
                    if (stream.Length<=0 || stream.Length>1048576) return false;
                    using (var reader=new BinaryReader(stream)) bytes=reader.ReadBytes((int)stream.Length);
                }
                using (var hasher=SHA256.Create())
                    if (BitConverter.ToString(hasher.ComputeHash(bytes)).Replace("-","").ToLowerInvariant()!=pin) return false;
                var ids=new HashSet<string>(StringComparer.Ordinal);
                using (var input=new StringReader(new UTF8Encoding(false,true).GetString(bytes)))
                {
                    string line;
                    while ((line=input.ReadLine())!=null)
                    {
                        var fields=line.Split('\t');
                        if (fields.Length!=13 || fields[1]!=Project || !ids.Add(fields[0]) ||
                            !fields[0].StartsWith(Project.Substring(0,3).ToUpperInvariant()+"-",StringComparison.Ordinal)) return false;
                        var row=new RewardRow(fields);
                        if (!categories.Contains(row.Source)) categories.Add(row.Source);
                        staged.Add(row);
                    }
                }
                if (staged.Count==0) return false;
                rewardRows=staged; rewardSources=categories;
                return true;
            }
            catch (Exception) { return false; }
        }
        static void ChooseReward(RewardRow row)
        {
            ResetAdditions(false);
            ResetRewardDetails();
            reward=row; inspection=null; rewardTechnical=false; rewardNotice="";
            CheckCard(row);
            scroll=Vector2.zero; GUI.FocusControl(null);
        }
        static RewardStatus ReadReward(RewardRow row)
        {
            if (InspectReward==null) return null;
            RewardStatus current=InspectReward(row.Id);
            if (current==null) return null;
            // Keep the display snapshot detached from adapter-owned objects and stale action references.
            return new RewardStatus { Definition=current.Definition, Inventory=current.Inventory, History=current.History,
                Note=current.Note, Action=row.Tracked && row.Id!="MER-014" && RewardAction!=null ? current.Action : null };
        }
        static void InspectSelected()
        {
            ResetRewardDetails();
            inspection=null;
            try
            {
                inspection=ReadReward(reward);
                CheckCard(reward);
                rewardNotice=inspection==null ? "Live inspection unavailable for this record or host. No recovery action." : "";
            }
            catch (Exception) { rewardNotice="Could not read the current state. Wait for a stable game and inspect again."; }
        }
        static void ReviewSelected()
        {
            if (addBusy) return;
            RewardRow row=reward;
            RewardStatus shown=inspection;
            inspection=null;
            if (row==null || shown==null || String.IsNullOrEmpty(shown.Action) || !optedIn || !PanelActive ||
                page!="Digital Rewards" || RewardAction==null) return;
            try
            {
                var latest=ReadReward(row);
                if (latest==null || reward!=row || latest.Action!=shown.Action || latest.Inventory!=shown.Inventory ||
                    latest.Definition!=shown.Definition || latest.History!=shown.History || latest.Note!=shown.Note)
                {
                    rewardNotice="The inspection changed. Inspect this reward again before review.";
                    return;
                }
                rewardNotice="Review requested. Inspect again for a fresh result.";
                RewardAction(row.Id);
            }
            catch (Exception) { rewardNotice="Review unavailable. Check the active save and inspect again."; }
        }
        static string Known(string value) { return String.IsNullOrEmpty(value) ? "Unknown" : value; }
        static void DigitalRewards()
        {
            if (!optedIn) { WatcherLink("Overview", "Enable reward inspection"); return; }
            rewardFailure=rewardRows==null && !LoadRewards();
            if (rewardFailure)
            {
                Info("The matching Digital Rewards index is missing or damaged. Verify the selected stage and restore the matching files.");
                return;
            }
            if (addView) { AdditionList(); return; }
            if (reward!=null) { RewardCard(); return; }
            Info(Store+"   /   "+Project+"   /   December 2026 observations");
            Info("Inspect the four tracked definitions first. Change source to browse supporting entries. Only Gaun’s Pledge has a receipt-based recovery route.");
            GUILayout.Label("Optional local additions",heading);
            AdditionEntry(null);
            if (addView) return;
            Info("Inspect the active game separately. Prior receipts, transfers and merchant offers cannot establish account ownership.");
            GUILayout.BeginHorizontal();
            bool back=Click(W("Previous source"));
            bool forward=Click(W("Next source"));
            GUILayout.EndHorizontal();
            if (back || forward)
            {
                sourceIndex=(sourceIndex+rewardSources.Count+(back ? -1 : 1))%rewardSources.Count;
                offset=0; filter="";
            }
            Info(rewardSources[sourceIndex]+"   /   "+(sourceIndex+1)+" of "+rewardSources.Count);
            Info(W("Search all sources by name, program or ID"));
            Search();
            if (filter.Length>0) Info("Searching all in-game records");
            int found=0;
            foreach (RewardRow row in rewardRows)
            {
                if (filter.Length>0)
                {
                    if (!Match(row.SearchText) && !Match(row.SearchText.Replace('\'','’'))) continue;
                }
                else if ((sourceIndex==0 && !row.Tracked) || (sourceIndex>1 && row.Source!=rewardSources[sourceIndex])) continue;
                if (++found<=offset || found>offset+8) continue;
                string status=row.Tracked ? (Store=="GOG" ? row.Gog : Store=="Steam" ? row.Steam : "No store observation") : row.Kind;
                if (Click(row.Name+"   /   "+row.Id+"\n"+row.Origin+"   ·   "+status)) ChooseReward(row);
            }
            Info(found+" "+W("matches"));
            GUILayout.BeginHorizontal();
            if (offset>0 && Click(W("Previous results"))) offset-=8;
            if (offset+8<found && Click(W("More results"))) offset+=8;
            if (Click(W("Reset filters"))) { filter=""; offset=sourceIndex=0; }
            GUILayout.EndHorizontal();
        }
        static void RewardCard()
        {
            if (browseCatalog && bookmarked==reward.Id && Click(W("Return to Catalog"))) { RecallReference(); return; }
            RewardRow row=reward;
            if (Click(W("Back to Digital Rewards"))) { ChooseReward(null); return; }
            GUILayout.Label(row.Name,heading);
            Info(row.Id+"   /   "+row.Origin+"   /   "+row.Kind);
            Info("Current game   ·   "+Store+" "+Version);
            GUILayout.Label("Optional local addition",heading);
            AdditionEntry(row);
            if (addView) return;
            GUILayout.Label("Inspect installed content",heading);
            if (Click(W(inspection==null ? "Inspect current game" : "Refresh inspection"))) InspectSelected();
            if (inspection!=null)
            {
                Info("Last inspection   /   Refresh after loading or changing inventory.");
                Info("Installed definition   ·   "+Known(inspection.Definition));
                Info("Inventory   ·   "+Known(inspection.Inventory));
                Info("Acquisition history   ·   "+Known(inspection.History));
                if (!String.IsNullOrEmpty(inspection.Note)) Info(inspection.Note);
                GUILayout.Label("Conditional recovery",heading);
                if (!String.IsNullOrEmpty(inspection.Action))
                {
                    Info("Experimental recovery. Keep an independent pre-edit save. Review the exact item before confirming.");
                    if (Click(inspection.Action)) { ReviewSelected(); return; }
                }
                else Info("No recovery action available for this inspection.");
            }
            if (rewardNotice.Length!=0) Info(rewardNotice);
            RewardDetails(row.Id);
            if (showStory)
            {
                GUILayout.Label("Original acquisition",heading);
            Info(row.Route); if (row.Detail.Length>0 && row.Detail!="High") Info(row.Detail);
            if (Click(W("Read description aloud"))) Narration.Play(Root,"",row.Name+". "+row.Route+". "+row.Detail);
            }
            GUILayout.Label("Retail comparison   /   December 2026",heading);
            if (row.Tracked) Info("Receipt   ·   GOG   "+row.Gog+"   /   Steam   "+row.Steam);
            else Info("Outside the tracked receipt comparison. No grant inferred.");
            Info("GOG files   ·   "+row.GogFile);
            Info("Steam files   ·   "+row.SteamFile);
            Info("Account rights are unknown. The original game and storefront decide eligibility.");
            if (Click(rewardTechnical ? "Hide resource identity" : "Show resource identity")) rewardTechnical=!rewardTechnical;
            if (rewardTechnical) Info(row.Identity);
        }
    }
}
