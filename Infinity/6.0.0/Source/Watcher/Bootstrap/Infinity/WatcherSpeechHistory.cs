using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        static Guid ownerHistory;
        static int seenLoads=-1, groupNumber, historyStart, voiceFilter, pendingLimit;
        static bool previousLoad, reverse=true, starsOnly, browseSnapshots, freshHistoryPending;
        // A second load of the same Watcher can occur while LoadedGame is
        // already true. The retail event is raised by GameResources.LoadGame.
        static void MarkLoadedHistory() { freshHistoryPending=true; }
        static string searchText="", searchActor="";
        static Entry linkedLine;
        static object reportingConversation;
        static readonly int[] capacities={32,64,128,256,512};
        static void ResetMemory()
        {
            Narration.Forget();
            lines.Clear(); linkedLine=null; reportingConversation=null; groupNumber=historyStart=0;
            searchActor=searchText=snapshotName=historyNotice=""; voiceFilter=0; starsOnly=confirmHistory=false;
            pendingAction=pendingFile=pendingDigest="";
            voiceSearch=speakerSearch=aliasSearch=term=pronunciation="";
            test="Welcome to the Toolkit.";
            speaker=""; edited=Narration.For("").Copy();
            lastVisible=""; lastVisibleAt=0; browseSnapshots=false;
        }
        static void WatcherTimeline()
        {
            bool loaded=GameState.LoadedGame;
            int scenes=GameState.NumSceneLoads;
            Guid owner=GameState.IsInGameSession && GameState.s_playerCharacter ? GameState.s_playerCharacter.SessionID : Guid.Empty;
            if (GameState.IsLoading && !loaded) owner=ownerHistory;
            if (!PanelActive || page!="History" || GameState.IsLoading || !Application.isFocused) confirmHistory=false;
            if (freshHistoryPending || (seenLoads>=0 && SessionChanged(ownerHistory,owner,loaded,previousLoad,scenes,seenLoads)))
            {
                ResetMemory();
                freshHistoryPending=false;
                previousConversation=null; reported=voiced=false;
                historyNotice="The Watcher or save changed. Started a fresh session history.";
            }
            previousLoad=loaded; ownerHistory=owner; seenLoads=scenes;
            bool native=false;
            try
            {
                var ui=UIConversationManager.Instance;
                if (ui && activeChart!=null && ui.ConversationWindow && ui.ConversationWindow.activeInHierarchy)
                {
                    var flow=activeChart.GetValue(ui) as FlowChartPlayer;
                    var chart=flow==null ? null : flow.CurrentFlowChart as Conversation;
                    native=chart!=null && chart.IsVOPlaying(flow);
                }
            }
            catch (Exception) { native=true; }
            Narration.GameVoice(native);
            if (GameState.IsLoading || !Application.isFocused)
            {
                if (Narration.Active) Interrupt();
                return;
            }
            Narration.Poll();
            AutoVisible();
        }
        static void RequestHistory(string action,int limit=0)
        {
            confirmHistory=false;
            pendingAction=action; pendingLimit=limit;
            if (action=="clear" || action=="shrink")
            {
                pendingFile=pendingDigest=""; confirmHistory=true;
                return;
            }
            pendingFile=SnapshotPath(snapshotName); pendingDigest=SnapshotDigest(pendingFile);
            if (action!="save" && pendingDigest.Length==0) { historyNotice="No snapshot under this name."; return; }
            if ((action=="save" && pendingDigest.Length==0) || (action=="load" && lines.Count==0))
                ApplyHistory();
            else confirmHistory=true;
        }
        static void ApplyHistory()
        {
            confirmHistory=false;
            if (pendingAction=="clear")
            { ResetMemory(); historyNotice="Cleared memory. Saved snapshots are unchanged."; return; }
            if (pendingAction=="shrink")
            { TrimHistory(pendingLimit); retention=pendingLimit; historyNotice="Kept the most recent "+retention+" lines."; return; }
            string path=SnapshotPath(snapshotName);
            if (path!=pendingFile || SnapshotDigest(path)!=pendingDigest)
            { historyNotice="Snapshot changed. Review the file again."; return; }
            if (pendingAction=="load")
            {
                var snapshot=ReadEntries(path);
                if (snapshot.Count==0 || Digest(path)!=pendingDigest) throw new InvalidDataException();
                int group=snapshot.Max(x=>x.Group);
                Narration.Forget(); linkedLine=null; reportingConversation=null; lines.Clear(); lines.AddRange(snapshot);
                groupNumber=group;
                if (lines.Count>retention) retention=capacities.First(n=>n>=lines.Count);
                historyStart=0; searchActor=searchText=""; voiceFilter=0; starsOnly=false;
                historyNotice="Loaded "+lines.Count+" lines. Memory limit "+retention+".";
            }
            else if (pendingAction=="save")
            {
                SaveEntries(path,pendingDigest);
                historyNotice="Saved "+lines.Count+" lines locally.";
            }
            else if (pendingAction=="delete")
            {
                File.Delete(path);
                historyNotice="Removed the selected file. Session history is unchanged.";
            }
        }
        static void SnapshotControls()
        {
            Info("Optional local snapshot. Dialogue, speaker names and bookmarks can reveal spoilers. Anyone with installation access can read it.");
            Info("Snapshot name   /   Letters, digits, hyphen or underscore. Leave blank for the original shared file.");
            string next=GUILayout.TextField(snapshotName,48);
            if (next!=snapshotName) { snapshotName=next; confirmHistory=false; historyNotice=""; }
            try
            {
                string path=SnapshotPath(snapshotName);
                Info(path);
                browseSnapshots=Option(browseSnapshots,W("Browse local snapshots"));
                if (browseSnapshots)
                {
                    string prefix=Project+".", suffix=".dialogue.tsv";
                    int count=0;
                    foreach (var name in Directory.EnumerateFiles(Path.GetDirectoryName(path),Project+".*.dialogue.tsv")
                        .Select(x=>Path.GetFileName(x)).OrderBy(x=>x,StringComparer.OrdinalIgnoreCase))
                    {
                        if (name.Length<=prefix.Length+suffix.Length || !name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase) ||
                            !name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase)) continue;
                        string key=name.Substring(prefix.Length,name.Length-prefix.Length-suffix.Length);
                        if (!System.Text.RegularExpressions.Regex.IsMatch(key,@"\A[a-zA-Z0-9_-]{1,48}\z")) continue;
                        if (++count>32) { Info("Showing 32 names. Enter another name manually."); break; }
                        if (Click(W("Choose snapshot")+"   /   "+key))
                        { snapshotName=key; confirmHistory=false; browseSnapshots=false; return; }
                    }
                }
                if (Click(W("Load snapshot"))) RequestHistory("load");
                if (remember && lines.Count>0 && Click(W("Save current lines"))) RequestHistory("save");
                if (Click(W("Delete selected snapshot"))) RequestHistory("delete");
                if (lines.Count>0 && Click(W("Clear session history"))) RequestHistory("clear");
                if (confirmHistory)
                {
                    string label=pendingAction=="save" ? "Overwrite this saved snapshot" : pendingAction=="load" ?
                        "Replace the current session history" : pendingAction=="clear" ? "Clear the current session" :
                        pendingAction=="shrink" ? "Keep only the most recent "+pendingLimit+" lines" : "Delete this file";
                    if (Click(W("Confirm")+"   /   "+W(label))) ApplyHistory();
                    if (Click(W("Cancel"))) confirmHistory=false;
                }
            }
            catch (Exception) { confirmHistory=false; historyNotice="Check the name, file format or folder permissions. Existing dialogue was preserved."; }
            if (historyNotice.Length!=0) Info(historyNotice);
        }
        static List<Entry> Matching()
        {
            var matches=lines.Where(x=>Includes(x,searchText,searchActor,voiceFilter,starsOnly)).ToList();
            if (reverse) matches.Reverse();
            return matches;
        }
        static void Replay()
        {
            bool capture=Option(remember,W("Keep newly reported dialogue in memory"));
            if (remember!=capture) { remember=capture; confirmHistory=false; }
            Info("Session only   /   "+lines.Count+" of "+retention+" lines. Changing Watcher or loading a save starts a new list.");
            foreach (int size in capacities)
                if (size!=retention && Click(W("Keep up to")+" "+size))
                {
                    confirmHistory=false;
                    if (size<lines.Count) RequestHistory("shrink",size); else retention=size;
                }
            SnapshotControls();
            if (lines.Count==0) return;
            PlaybackControls();
            Info("Dialogue search");
            string query=GUILayout.TextField(searchText,128);
            Info("Speaker search");
            string who=GUILayout.TextField(searchActor,128);
            if (searchActor!=who || searchText!=query) { searchActor=who; searchText=query; historyStart=0; }
            if (Click(W("Voice filter")+"   /   "+W(new[]{"All","Game voice","Unvoiced"}[voiceFilter])))
            { voiceFilter=(voiceFilter+1)%3; historyStart=0; }
            bool marked=Option(starsOnly,W("Bookmarks only"));
            bool recent=Option(reverse,W("Newest first"));
            if (recent!=reverse || marked!=starsOnly) { reverse=recent; starsOnly=marked; historyStart=0; }
            if (Click(W("Jump to most recent line")))
            { searchActor=searchText=""; starsOnly=false; voiceFilter=0; reverse=true; historyStart=0; linkedLine=lines[lines.Count-1]; }
            var rows=Matching();
            Info(rows.Count+" matching lines. Playback uses synthesized speech.");
            historyStart=Math.Min(historyStart,Math.Max(0,rows.Count-1)/6*6);
            if (historyStart>=6 && Click(W("Previous six lines"))) historyStart-=6;
            if (historyStart+6<rows.Count && Click(W("Next six lines"))) historyStart+=6;
            int group=-1;
            foreach (var row in rows.Skip(historyStart).Take(6))
            {
                if (group!=row.Group)
                { group=row.Group; Info(group==0 ? "Conversation unknown" : "Conversation "+group); }
                string title=(row==linkedLine ? "Selected   /   " : "")+(row.Star ? "Bookmark   /   " : "")+
                    (row.Name.Length==0 ? W("Unknown speaker") : row.Name)+(row.Native ? "   /   Game voice" : "   /   Unvoiced");
                Info(title+"\n"+row.Text);
                if (Click(W("Read this line"))) { linkedLine=row; Say(row); }
                if (group>0 && Click(W("Read conversation from here")))
                {
                    linkedLine=row;
                    Narration.Sequence(Root,lines.Skip(lines.IndexOf(row)).TakeWhile(x=>x.Group==row.Group)
                        .Select(x=>new Narration.Phrase(x.Id,Spoken(x))));
                }
                if (Click(W(row.Star ? "Remove bookmark" : "Bookmark this line")))
                { row.Star=!row.Star; confirmHistory=false; }
                if (row.Id.Length!=0 && Click(W("Set speaker voice")))
                { linkedLine=row; ChooseSpeaker(row.Id); Select("Narration"); return; }
            }
        }
        static string Spoken(Entry e)
        { return readName && e.Name.Length>0 ? e.Name+". "+e.Text : e.Text; }
    }
}
