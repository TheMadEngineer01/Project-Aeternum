#if BEPINEX
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static class WatcherAssetBrowser
    {
        internal static string Message="";
        internal static void Button(string label,Action run)
        {
            if (OptionsGui.Button(label)) BepInExOptions.QueueControlsAction(label,()=>{
                Message="";
                try { run(); }
                catch (Exception ex) { Message="Unable to preview. "+ex.Message; }
            });
        }
        internal static int Position(string label,int index,int length)
        {
            if (OptionsGui.Button("Previous "+label)) --index;
            if (OptionsGui.Button("Next "+label)) ++index;
            index=Math.Max(0,Math.Min(length-1,index));
            GUILayout.Label(length==0 ? "No "+label+" entries." : (index+1)+" of "+length);
            return index;
        }
        internal static string Excerpt(string text)
        {
            if (text==null) return "";
            return (text.Length>2000 ? text.Substring(0,1999)+"…" : text).Replace('<','‹').Replace('>','›');
        }
    }

    public static partial class UIFeatures
    {
        private static string[] pngFiles=new string[0],xmlFiles=new string[0];
        private static MemorialFileEntry[] memorialPreview=new MemorialFileEntry[0];
        private static MemorialFileEntry[] memorialHits=new MemorialFileEntry[0];
        private static int pngIndex,xmlIndex,memorialIndex;
        private static string memorialSource="",memorialSearch="";
        private static void DrawPngBrowser(UISettings s)
        {
            WatcherAssetBrowser.Button("Browse PNG files in Custom",()=>{
                pngFiles=WatcherAppearanceFiles.Browse(Path.Combine(modPath,"Custom"),true);
                pngIndex=0;
            });
            pngIndex=WatcherAssetBrowser.Position("PNG file",pngIndex,pngFiles.Length);
            if (pngFiles.Length>0)
            {
                string file=pngFiles[pngIndex];
                GUILayout.Label(WatcherAssetBrowser.Excerpt(file));
                if (OptionsGui.Button("Select as button sheet")) pendingPaths["buttons"]=file;
                if (OptionsGui.Button("Select as frame")) pendingPaths["frame"]=file;
                GUILayout.Label("Selection fills the path field. Apply the path to use it.");
            }
            GUILayout.Label(WatcherAssetBrowser.Message);
        }
        private static void DrawMemorialBrowser(UISettings s)
        {
            WatcherAssetBrowser.Button("Browse XML files in Custom",()=>{
                xmlFiles=WatcherAppearanceFiles.Browse(Path.Combine(modPath,"Custom"),false);
                xmlIndex=0;
            });
            xmlIndex=WatcherAssetBrowser.Position("XML file",xmlIndex,xmlFiles.Length);
            if (xmlFiles.Length>0)
            {
                string file=xmlFiles[xmlIndex];
                GUILayout.Label(WatcherAssetBrowser.Excerpt(file));
                if (OptionsGui.Button("Select memorial XML")) pendingPaths["memorial"]=file;
            }
            WatcherAssetBrowser.Button("Validate and preview memorial path",()=>{
                memorialPreview=new MemorialFileEntry[0];
                memorialSource=pendingPaths["memorial"].Trim();
                memorialPreview=WatcherAppearanceFiles.Memorials(Path.Combine(modPath,"Custom"),memorialSource);
                memorialHits=memorialPreview;
                memorialIndex=0; memorialSearch="";
                int examined=0, missing=0;
                if (GameState.IsInGameSession && !GameState.IsLoading)
                    foreach (var tombstone in UnityEngine.Object.FindObjectsOfType<MemorialContainer>())
                        if (tombstone)
                        {
                            ++examined;
                            if (!WatcherAppearanceFiles.CoversMemorials(memorialPreview.Length,tombstone.StartingIndex,tombstone.NumMemorials))
                                ++missing;
                        }
                WatcherAssetBrowser.Message=examined==0 ? "File parsed. No loaded tombstones to check." :
                    "Tombstone ranges covered at preview • "+(examined-missing)+" of "+examined+". Other areas may require additional entries.";
            });
            GUILayout.Label("Preview does not replace entries. Apply the path to use it. Each tombstone needs a complete entry range.");
            if (memorialPreview.Length!=0)
            {
                GUILayout.Label("Preview of "+WatcherAssetBrowser.Excerpt(memorialSource));
                string search=OptionsGui.PathField("Find memorial",memorialSearch) ?? "";
                if (search!=memorialSearch)
                {
                    memorialIndex=0; memorialSearch=search;
                    memorialHits=memorialPreview.Where(m=>m.Name.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0 ||
                        m.Text.IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
                }
                memorialIndex=WatcherAssetBrowser.Position("memorial",memorialIndex,memorialHits.Length);
                GUILayout.Label(memorialHits.Length>0 ? WatcherAssetBrowser.Excerpt(memorialHits[memorialIndex].Name)+"   "+
                    WatcherAssetBrowser.Excerpt(memorialHits[memorialIndex].Text) : "");
                if (OptionsGui.Button("Read memorial preview aloud") && memorialHits.Length>0)
                    InfinityToolkit.Narration.Play(InfinityToolkit.Hub.Root,"",WatcherAssetBrowser.Excerpt(memorialHits[memorialIndex].Name)+
                        ". "+WatcherAssetBrowser.Excerpt(memorialHits[memorialIndex].Text));
            }
            if (OptionsGui.Button("Restore game memorials"))
            {
                pendingPaths["memorial"]=s.MemorialEntriesPath="";
                s.MinimizeTombstones=false;
                GUI.changed=true;
            }
            GUILayout.Label(WatcherAssetBrowser.Message);
        }
    }

    public static partial class PresentationFeatures
    {
        private static CharacterStats readingBacker;
        private static string scannedOriginal;
        private static readonly WatcherAreaScan<WatcherBacker> backerRows=new WatcherAreaScan<WatcherBacker>();
        private static int backerIndex;
        private static string backerFilter="",backerDraft="",backerSource="";
        private static WatcherBacker editingBacker;
        private static bool loadedImport;
        private static void BackerResults(string title,WatcherBacker[] entries,bool imported=false,bool loaded=false)
        {
            backerSource=title; backerFilter=""; backerIndex=0;
            editingBacker=default(WatcherBacker); loadedImport=imported;
            backerRows.Set(entries,loaded);
        }
        private static void ScanBackers()
        {
            if (!enabled || !GameState.IsInGameSession || GameState.IsLoading)
                throw new InvalidOperationException("Enable the Toolkit and load a game first.");
            var results=new List<WatcherBacker>();
            try
            {
                foreach (var actor in UnityEngine.Object.FindObjectsOfType<CharacterStats>())
                {
                    if (!actor || !actor.gameObject.activeInHierarchy || !IsBacker(actor.gameObject)) continue;
                    readingBacker=actor; scannedOriginal=null;
                    string display=actor.Name();
                    var entry=new WatcherBacker { Actor=actor.gameObject.name,Original=scannedOriginal ?? display,Replacement=display };
                    if (!results.Any(entry.SameTarget)) results.Add(entry);
                }
            }
            finally { readingBacker=null; scannedOriginal=null; }
            BackerResults("Loaded backers",results.OrderBy(r=>r.Original,StringComparer.OrdinalIgnoreCase).ToArray(),loaded:true);
        }
        internal static void DrawBackerBrowser(UISettings s)
        {
            GUILayout.Label("Backer display names match the actor key and the original name. A match applies in every save using this Toolkit.");
            WatcherAssetBrowser.Button("List backers in the loaded area",ScanBackers);
            WatcherAssetBrowser.Button("List individual names",()=>BackerResults("Individual names",(WatcherBacker[])s.IndividualBackers.Clone()));
            GUILayout.Label("Custom/BackerNames.tsv uses three UTF-8 fields per line separated by tabs. Enter actor key, original name and replacement. A blank replacement keeps the original.");
            WatcherAssetBrowser.Button("Preview BackerNames.tsv",()=>{
                BackerResults("",new WatcherBacker[0]);
                BackerResults("File preview",WatcherAppearanceFiles.Read(Path.Combine(modPath,"Custom")),true);
            });
            var candidates=backerRows.Rows;
            if (candidates.Length==0 && editingBacker.Actor!=null)
                BackerResults("",candidates);
            GUILayout.Label(backerSource+"   "+WatcherAssetBrowser.Message);
            if (candidates.Length==0) return;
            string search=OptionsGui.PathField("Find backer",backerFilter) ?? "";
            if (search!=backerFilter) { backerFilter=search; backerIndex=0; }
            var hits=WatcherAppearanceFiles.Filter(candidates,search);
            backerIndex=WatcherAssetBrowser.Position("backer",backerIndex,hits.Length);
            if (hits.Length==0) return;
            var row=hits[backerIndex];
            if (!editingBacker.SameTarget(row)) { editingBacker=row; backerDraft=row.Replacement ?? ""; }
            GUILayout.Label(WatcherAssetBrowser.Excerpt(row.Actor+"   •   Original "+row.Original+"   •   Preview "+row.Display));
            var prior=s.IndividualBackers.FirstOrDefault(row.SameTarget);
            GUILayout.Label(prior.Actor==null ? "Uses the global policy." : "Individual override   "+WatcherAssetBrowser.Excerpt(prior.Display));
            backerDraft=OptionsGui.PathField("Replacement name",backerDraft) ?? "";
            try
            {
                bool apply=OptionsGui.Button("Apply individual name");
                bool original=OptionsGui.Button("Restore this original name");
                bool remove=OptionsGui.Button("Use global policy for this name");
                if (apply || original || remove)
                {
                    row.Replacement=original ? "" : backerDraft.Trim();
                    s.IndividualBackers=WatcherAppearanceFiles.Put(s.IndividualBackers,row,remove);
                    WatcherAssetBrowser.Message="Individual preference updated. Save preferences to keep it.";
                    GUI.changed=true;
                }
                if (loadedImport && OptionsGui.Button(String.Format(Loc.Text("Merge {0} matching names from preview"),hits.Length)))
                {
                    s.IndividualBackers=WatcherAppearanceFiles.Merge(s.IndividualBackers,hits);
                    WatcherAssetBrowser.Message="Merged "+hits.Length+" matching names. Save preferences to keep them.";
                    GUI.changed=true;
                }
            }
            catch (ArgumentException ex) { WatcherAssetBrowser.Message=ex.Message; }
        }
    }
}
#endif
