using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        static int sourceChoice, categoryChoice, evidenceChoice, awardChoice, awardSort;
        static bool technical, revealLocked;
        static string rememberedQuery="", bookmarked, awardStamp, activeAward;
        static int rememberedOffset;
        static readonly string[] sourceOptions=IndexChoices(0), categoryOptions=IndexChoices(1), evidenceOptions=IndexChoices(2);
        static string[] IndexChoices(int i)
        {
            return new[]{"All"}.Concat(WatcherIndex.Rows.Values.Select(v=>v[i]).Distinct().OrderBy(v=>v,StringComparer.Ordinal)).ToArray();
        }
        static bool CycleFilter(string title,string[] list,ref int choice)
        {
            if (!Click(title+"   /   "+W(list[choice]))) return false;
            choice=(choice+1)%list.Length; offset=0; return true;
        }
        static void Results(int count,int size)
        {
            offset=Math.Max(0,Math.Min(offset,(Math.Max(0,count-1)/size)*size));
            Info(count==0?"No matches":(offset+1)+"–"+Math.Min(count,offset+size)+" of "+count+"   •   Page "+(1+offset/size)+" of "+((count+size-1)/size));
            if (count<=size) return;
            GUILayout.BeginHorizontal();
            if (Click(W("First"))) offset=0;
            if (Click(W("Previous"))) offset=Math.Max(0,offset-size);
            if (Click(W("Next"))) offset=Math.Min((count-1)/size*size,offset+size);
            if (Click(W("Last"))) offset=(count-1)/size*size;
            GUILayout.EndHorizontal();
        }
        internal static void RecallReference()
        {
            ShowFeature("Catalog");
            if (browseCatalog) { filter=rememberedQuery; offset=rememberedOffset; }
        }
        static void RememberReference(string key)
        {
            bookmarked=key; rememberedQuery=filter; rememberedOffset=offset;
        }
        static string Alias(string key)
        {
#if !INFINITY_UMM
            return NewIEMod.PartyEditor.ItemAlias(key);
#else
            return "";
#endif
        }
        static void Browse()
        {
            Info("Reference catalog   •   "+catalog.Length+" records. Items manages inventory. Digital Rewards checks local evidence. No entry proves ownership or availability.");
            CycleFilter(W("Origin or expansion"),sourceOptions,ref sourceChoice);
            CycleFilter(W("Category"),categoryOptions,ref categoryChoice);
            CycleFilter(W("Evidence"),evidenceOptions,ref evidenceChoice);
            technical=Option(technical,W("Show technical identifiers"));
            if (Click(W("Reset filters"))) { filter=""; offset=sourceChoice=categoryChoice=evidenceChoice=0; }
            Search();
            var found=new List<string[]>();
            foreach (var row in catalog)
            {
                string[] d;
                if (!WatcherIndex.Rows.TryGetValue(row[1],out d) || d[4]!=row[2]) continue;
                if (sourceChoice>0 && d[0]!=sourceOptions[sourceChoice] || categoryChoice>0 && d[1]!=categoryOptions[categoryChoice] ||
                    evidenceChoice>0 && d[2]!=evidenceOptions[evidenceChoice]) continue;
                if (filter.Length>0 && !Match(row[2]+" "+d[0]+" "+d[1]+" "+d[2]+" "+Alias(d[3])+(technical?" "+row[1]+" "+d[3]:"")+
                    (showStory?" "+row[3]:""))) continue;
                found.Add(row);
            }
            Results(found.Count,10);
            if (rewardRows==null && !rewardFailure) rewardFailure=!LoadRewards();
            foreach(var row in found.Skip(offset).Take(10))
            {
                var d=WatcherIndex.Rows[row[1]];
                string alias=Alias(d[3]);
                string label=row[2]+(alias.Length>0 && alias!=row[2]?"   /   "+alias:"");
                string description=label+"\n"+d[0]+"   •   "+d[1]+"   •   "+d[2]+
                    (technical?"\n"+row[1]+"   /   "+d[3]:"")+(showStory?"\n"+row[3]:"");
                if (Click((bookmarked==row[1]?"✓  ":"")+description))
                { RememberReference(row[1]); Narration.Play(Root,"",description); }
                if (bookmarked!=row[1]) continue;
                Info("Historical record. An installed definition still requires a live save check.");
                var candidate=rewardRows==null ? null : rewardRows.SingleOrDefault(x=>x.Id==row[1] && x.Name==row[2]);
                if (candidate!=null && optedIn && Click(W("Inspect reference in Digital Rewards")))
                {
                    RememberReference(row[1]); Select("Digital Rewards"); ChooseReward(candidate); return;
                }
#if !INFINITY_UMM
                if (d[5]=="item" && FeatureActive && Click(W("Inspect exact definition in Items")))
                {
                    RememberReference(row[1]);
                    string id=d[3],guid=d[6];
                    NewIEMod.BepInExOptions.RequestCategory("Items",()=>NewIEMod.PartyEditor.CatalogTarget(id,guid)); return;
                }
#endif
            }
        }
        static string pendingAward;
        static bool SameAccount()
        {
            try { return AccountCurrent != null ? AccountCurrent() : Platform.Current(); }
            catch (Exception) { return false; }
        }
        static void DropAwards()
        {
            awards.Clear();
            Platform.Clear();
            AchievementSummary=activeAward=pendingAward=awardStamp=null;
            revealLocked=false;
            if (page=="Achievements")
            {
                filter=""; offset=0;
                ClearAccessFocus();
                Narration.Stop();
                Narration.WatcherLast=Narration.WatcherSpeaker=null;
            }
        }
        internal static bool RevealSecrets { get { return Store=="Steam" && showStory && revealLocked; } }
        static void AccountRows()
        {
            Info((Platform.Partial?"Partial results":"Complete provider response")+"   •   Latest successful read   "+awardStamp+". Refresh after changing accounts.");
            Info("Read-only platform history. Changing local eligibility cannot grant earlier platform credit.");
#if !INFINITY_UMM
            if (GameState.IsInGameSession && !GameState.IsLoading && AchievementTracker.Instance)
                Info(NewIEMod.AchievementSession.Eligibility());
            if (FeatureActive && Click(W("Review eligibility in Console")))
                NewIEMod.BepInExOptions.RequestCategory("Console");
#endif
            CycleFilter(W("Show"),new[]{"All","Earned","Locked","Hidden while locked"},ref awardChoice);
            CycleFilter(W("Sort"),new[]{"Provider order","Name","Newest unlock","Oldest unlock"},ref awardSort);
            bool reveal=showStory && Option(revealLocked,W("Reveal available locked achievement details"));
            if (reveal!=revealLocked)
            {
                revealLocked=reveal;
                if (Store=="Steam") { Refresh(); return; }
            }
            Search();
            var rows=awards.Where(a=>(awardChoice==0 || awardChoice==1 && a.Earned || awardChoice==2 && !a.Earned ||
                awardChoice==3 && a.Hidden) && Match(AwardLabel(a))).ToList();
            if (awardSort==1) rows=rows.OrderBy(a=>AwardLabel(a),StringComparer.CurrentCultureIgnoreCase).ToList();
            if (awardSort==2) rows=rows.OrderByDescending(a=>a.Date,StringComparer.Ordinal).ToList();
            if (awardSort==3) rows=rows.OrderBy(a=>String.IsNullOrEmpty(a.Date)).ThenBy(a=>a.Date,StringComparer.Ordinal).ToList();
            if (pendingAward!=null)
            {
                int found=rows.FindIndex(r=>r.Key==pendingAward);
                if (found>=0) offset=found/10*10;
                else pendingAward=null;
            }
            Results(rows.Count,10);
            foreach(var a in rows.Skip(offset).Take(10))
            {
                if (a.Icon!=null && (!a.Hidden || RevealSecrets) && (a.Earned || revealLocked) && showStory) GUILayout.Label(a.Icon,GUILayout.Width(48),GUILayout.Height(48));
                if (pendingAward!=null && a.Key==pendingAward)
                { cursor=rowIndex; alignRow=true; pendingAward=null; }
                if (cursor==rowIndex) activeAward=a.Key;
                string label=W(a.Earned?"Earned":"Locked")+"   "+AwardLabel(a)+
                    (a.Earned?"   /   "+(String.IsNullOrEmpty(a.Date)?"Date unavailable":a.Date):"");
                if (Click(label)) { activeAward=a.Key; Narration.Play(Root,"",label); }
            }
        }
        static string AwardLabel(Award a)
        {
            if (a.Hidden && !RevealSecrets) return "Secret achievement";
            return a.Name+(showStory && (a.Earned || revealLocked) ? "\n"+a.Description : "");
        }
        static string captured, captureFile, oldSnapshot;
        static Guid captureId;
        static int captureLoads, historyOffset;
        static int fileChoice;
        static volatile bool legacyLoadPending;
        // The same campaign and slot can reload without changing the scene.
        // Defer UI work to the next Layout, but reject stale exports immediately.
        static void MarkLegacyLoaded() { legacyLoadPending=true; }
        static void CheckLegacyLoad()
        {
            if (!legacyLoadPending && (report==null || SnapshotSame())) return;
            legacyLoadPending=false;
            if (report==null) return;
            oldSnapshot="Previous snapshot expired   •   "+captured+". Inspect the current save to compare.";
            ClearSelection();
            if (page=="Legacy History") ClearAccessFocus();
        }
        static bool rawVariables, exactKey;
        static bool SnapshotSame()
        {
            return !legacyLoadPending && GameState.Instance && GameState.IsInGameSession && !GameState.IsLoading && GameState.s_playerCharacter &&
                captureId==GameState.s_playerCharacter.SessionID && captureLoads==GameState.NumSceneLoads && captureFile==GameState.LoadedFileName;
        }
        static void MarkSnapshot()
        {
            captured=DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'");
            captureId=GameState.s_playerCharacter.SessionID; captureLoads=GameState.NumSceneLoads;
            captureFile=GameState.LoadedFileName; oldSnapshot=null; historyOffset=0;
        }
        static void VerifySnapshot()
        {
            CheckLegacyLoad();
            if (oldSnapshot!=null) Info(oldSnapshot);
        }
        static void Variables()
        {
            rawVariables=Option(rawVariables,W("Show technical keys"));
            exactKey=Option(exactKey,W("Match exact key"));
            Info("Search observed variables. Only verified decisions have descriptive names.");
            string term=GUILayout.TextField(query,100);
            if (term!=query) { historyOffset=0; query=term; }
            var results=values.Where(pair=>query.Length==0 || (exactKey ?
                pair.Key.Equals(query,StringComparison.OrdinalIgnoreCase) :
                pair.Key.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0 ||
                pair.Key==LegacyReport.Decision && "Abydon ending".IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0)).ToArray();
            int old=offset; offset=historyOffset; Results(results.Length,20); historyOffset=offset; offset=old;
            foreach(var pair in results.Skip(historyOffset).Take(20))
            {
                string name=pair.Key==LegacyReport.Decision ? "Abydon ending" : pair.Key;
                string text=name+(rawVariables && name!=pair.Key?"  /  "+pair.Key:"")+"   "+pair.Value;
                if (Click(text)) Narration.Play(Root,"",text);
            }
        }
        static string ReportSlot()
        {
            fileChoice=Math.Min(4,Math.Max(0,fileChoice));
            if (CycleFilter(W("Local comparison file"),new[]{"Watcher 1","Watcher 2","Watcher 3","Watcher 4","Watcher 5"},ref fileChoice))
                exchange=compare="";
            return "Watcher-"+(fileChoice+1)+".json";
        }
        static void ReportFile()
        {
#if !INFINITY_UMM
            string name=ReportSlot();
            var folder=Path.Combine(Application.persistentDataPath,"InfinityToolkit","Aeternum","Legacy");
            bool save=Click(W("Save a new local report")), load=Click(W("Compare local report"));
            if (!save && !load) return;
            try
            {
                if (!SnapshotSame() || report.Error()!=null) throw new InvalidDataException();
                if (save)
                {
                    Directory.CreateDirectory(folder);
                    byte[] data=System.Text.Encoding.UTF8.GetBytes(report.Export());
                    NewIEMod.Core.ConfinedFile.CreateNew(folder,name,s=>s.Write(data,0,data.Length));
                    compare="Saved "+name+" in the local Legacy folder.";
                }
                else using (var input=NewIEMod.Core.ConfinedFile.OpenRead(folder,name))
                {
                    if (input.Length>2048) throw new InvalidDataException();
                    using (var reader=new StreamReader(input,new System.Text.UTF8Encoding(false,true)))
                    { exchange=reader.ReadToEnd(); compare=name+"   /   "+report.Compare(LegacyReport.Import(exchange,Version)); }
                }
            }
            catch (Exception) { compare="File unavailable or already present. Choose another slot or use text exchange."; }
#endif
        }
    }
}
