#if BEPINEX
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NewIEMod.Core;
using UnityEngine;
using Rules = NewIEMod.WatcherCharacterPolicy;

namespace NewIEMod
{
    public static partial class CharacterFeatures
    {
        private static readonly Dictionary<CharacterStats,CharacterStatEntry> bonuses=new Dictionary<CharacterStats,CharacterStatEntry>();
        private static readonly HashSet<CharacterStats> requestedActors=new HashSet<CharacterStats>();
        private static bool suspended, refreshActors, importAll;
        private static Guid owner;
        private static int loads,queuedFrame;
        private static float nextCheck;
        private static string save;

        private static void ClearRequests()
        {
            bonuses.Clear(); requestedActors.Clear();
            refreshActors=importAll=false;
            owner=Guid.Empty; save=null; nextCheck=0;
        }
        private static void Suspend(string why)
        {
            ClearRequests(); suspended=true;
            notice="Character rules paused. "+why+" Review the selected rules again.";
            Toolkit.Status(notice);
        }
        private static bool Loaded
        {
            get { return ModMain.Active && GameState.IsInGameSession && GameState.Instance &&
                GameState.Instance.CurrentMap!=null && GameState.s_playerCharacter &&
                GameState.s_playerCharacter.SessionID!=Guid.Empty && !GameState.IsLoading &&
                !GameState.CurrentSceneIsTransitionScene(); }
        }
        private static bool Campaign(CharacterSettings s)
        {
            return Loaded && (String.IsNullOrEmpty(s.Campaign) || s.Campaign==GameState.s_playerCharacter.SessionID.ToString("D"));
        }
        internal static bool SafeImport()
        {
            return Loaded && !GameState.Instance.TrialOfIron && !(GameState.Option!=null && GameState.Option.TrialOfIron) &&
                !GameState.InCombat && !GameState.CannotSaveBecauseInCombat && !GameState.IsCutsceneOrConversationRunning() &&
                !Cutscene.CutsceneActive && !GameState.IsInCharacterCreation && PartyEditor.PartyReady();
        }
        private static bool SameWorld()
        {
            return Loaded && owner==GameState.s_playerCharacter.SessionID && loads==GameState.NumSceneLoads && save==GameState.LoadedFileName;
        }
        private static void QueueImport(CharacterStats actor,string trigger)
        {
            // Native lifecycle callbacks invalidate the cache immediately. Writes
            // run later, after the companion ledger and native roster have settled.
            if (!Active || suspended) return;
            bonuses.Clear(); refreshActors=true; queuedFrame=Time.frameCount;
            if (!GameState.s_playerCharacter) return;
            var session=GameState.s_playerCharacter.SessionID;
            if (owner!=session || loads!=GameState.NumSceneLoads || save!=GameState.LoadedFileName)
            {
                requestedActors.Clear(); importAll=false;
                owner=session; loads=GameState.NumSceneLoads; save=GameState.LoadedFileName;
            }
            if (!Rules.Triggers(current,trigger)) return;
            if (trigger=="load") importAll=true;
            else if (actor) requestedActors.Add(actor);
        }
        public static void RefreshLoadedWorld() { QueueImport(null,"load"); }
        private static void CharacterStarted(CharacterStats __instance) { QueueImport(__instance,"start"); }
        private static void CharacterRestored(CharacterStats __instance) { QueueImport(__instance,"restore"); }
        private static void PartyAdded(PartyMemberAI __result)
        { if (__result) QueueImport(__result.GetComponent<CharacterStats>(),"join"); }
        private static void SummonAdded(GameObject __0)
        { if (__0) QueueImport(__0.GetComponent<CharacterStats>(),"summon"); }

        private static Rules.Identity Identify(CharacterStats actor)
        {
            var guid=PartyEditor.PersistentId(actor);
            bool player=actor.GetComponent<Player>();
            return new Rules.Identity {
                Native=SafeName(actor), Internal=actor.name, Player=player,
                Persistent=guid==Guid.Empty?"scene "+actor.GetInstanceID():guid.ToString("D"),
                Override=actor.OverrideName, Display=actor.DisplayName==null?null:actor.DisplayName.ToString(),
                Hireling=!player && !actor.GetComponent<CompanionInstanceID>() && !GameUtilities.FindMaster(actor.gameObject)
            };
        }
        private static CharacterStats[] Candidates(CharacterSettings s)
        {
            if (!Campaign(s)) return new CharacterStats[0];
            return UnityEngine.Object.FindObjectsOfType<CharacterStats>().Where(actor=>EligibleFor(actor,s.Scope))
                .Distinct().OrderBy(actor=>actor.GetInstanceID()).ToArray();
        }
        private static string MatchReport(CharacterSettings s,CharacterStatEntry[] rows,bool requireUnique)
        {
            if (!Loaded) return "Recipients will be checked when a save is loaded. Ambiguous rules are blocked.";
            if (!Campaign(s)) return "The selected campaign is not loaded.";
            var plan=Rules.Resolve(s,rows,Candidates(s).Select(Identify).ToArray());
            var report=(plan.Ambiguous?"Ambiguous recipients. Narrow the names or select exact matching.\n":"")+
                String.Join("\n",plan.Details.Select(DisplayValue));
            if (requireUnique && plan.Ambiguous) throw new InvalidDataException(report);
            return report;
        }
        private sealed class Batch
        {
            internal CharacterSettings Policy;
            internal CharacterStatEntry[] Ruleset;
            internal CharacterStats[] Actors;
            internal CharacterStatEntry[] Matched;
            internal int[][] Before,After;
            internal string[] Report;
            internal HashSet<CharacterStats> Filter;
            internal Guid Session;
            internal int Scene;
            internal string File;
            internal bool Same(Batch other)
            {
                return Policy==other.Policy && Ruleset==other.Ruleset && Session==other.Session && Scene==other.Scene &&
                    File==other.File && Actors.SequenceEqual(other.Actors) && Matched.SequenceEqual(other.Matched) &&
                    Report.SequenceEqual(other.Report) && Before.Select((a,i)=>a.SequenceEqual(other.Before[i])).All(x=>x);
            }
        }
        private static Batch Prepare(HashSet<CharacterStats> filter)
        {
            if (!Active || suspended || !Campaign(current)) throw new InvalidOperationException("Select active rules for this campaign.");
            var fresh=Rules.Snapshot(modRoot,current,false);
            if (entries.Length!=fresh.Length || !entries.Zip(fresh,SameEntry).All(x=>x)) throw new InvalidDataException("Rules changed.");
            var candidates=Candidates(current);
            var plan=Rules.Resolve(current,entries,candidates.Select(Identify).ToArray());
            if (plan.Ambiguous) throw new InvalidDataException("Multiple matches. Inspect recipients and choose unique names.");
            var indexes=Enumerable.Range(0,entries.Length).Where(i=>plan.Actor[i]>=0 &&
                (filter==null || filter.Contains(candidates[plan.Actor[i]]))).ToArray();
            var actors=indexes.Select(i=>candidates[plan.Actor[i]]).ToArray();
            var rows=indexes.Select(i=>entries[i]).ToArray();
            var before=actors.Select(ReadAttributes).ToArray();
            return new Batch { Policy=current, Ruleset=entries, Actors=actors, Matched=rows, Before=before,
                After=before.Select((b,i)=>Rules.Project(b,rows[i])).ToArray(), Report=plan.Details, Filter=filter,
                Session=GameState.s_playerCharacter.SessionID, Scene=GameState.NumSceneLoads,File=GameState.LoadedFileName };
        }
        private static void CacheSkills(Batch batch)
        {
            bonuses.Clear();
            if (!current.LiveSkills || current.Format!=CharacterStatFileFormat.RewriteJson) return;
            for (int i=0;i<batch.Actors.Length;i++) bonuses.Add(batch.Actors[i],batch.Matched[i]);
        }
        private static int[] Changes(Batch batch)
        {
            return Enumerable.Range(0,batch.Actors.Length).Where(i=>!batch.Before[i].SequenceEqual(batch.After[i])).ToArray();
        }
        private static int CommitBatch(Batch batch)
        {
            if (!SafeImport() || !batch.Same(Prepare(batch.Filter))) throw new InvalidOperationException("Import context changed.");
            int[] changes=Changes(batch);
            var written=new Stack<int>();
            try
            {
                foreach (var i in changes)
                {
                    var actor=batch.Actors[i];
                    if (!actor || !Eligible(actor) || !ReadAttributes(actor).SequenceEqual(batch.Before[i]))
                        throw new InvalidOperationException("The recipient changed.");
                    written.Push(i);
                    WriteAttributes(actor,batch.After[i]);
                    if (!ReadAttributes(actor).SequenceEqual(batch.After[i])) throw new InvalidOperationException("Readback failed.");
                }
            }
            catch
            {
                bool recovered=true;
                while (written.Count>0)
                {
                    int i=written.Pop();
                    try
                    {
                        if (!batch.Actors[i]) { recovered=false; continue; }
                        WriteAttributes(batch.Actors[i],batch.Before[i]);
                        recovered&=ReadAttributes(batch.Actors[i]).SequenceEqual(batch.Before[i]);
                    }
                    catch { recovered=false; }
                }
                Suspend(recovered?"Write failed. Original values restored.":"Partial write. Reload your checkpoint before retrying.");
                throw;
            }
            foreach (int i in changes) WatcherCompanionEdits.Imported(batch.Actors[i],batch.Matched[i]);
            notice="Verified "+changes.Length+" changed character(s) of "+batch.Actors.Length+" matched. Save to retain base changes.";
            return changes.Length;
        }
        private static int AutomaticBatch(Batch batch)
        {
            if (Toolkit.Reviewing || !SafeImport()) throw new InvalidOperationException("Wait for safe exploration.");
            if (Changes(batch).Length==0) return 0;
            if (!WatcherSaves.BeforeEdit()) throw new InvalidOperationException("Backup unavailable. No import applied.");
            return CommitBatch(batch);
        }
        public static int ApplyNow()
        {
            // External callers cannot bypass the manual review path.
            if (!SafeImport() || Toolkit.Reviewing || !Rules.Triggers(current,"load") || !importAll || !SameWorld())
                throw new InvalidOperationException("Review file and attribute changes on Characters.");
            importAll=false; requestedActors.Clear();
            return AutomaticBatch(Prepare(null));
        }
        internal static void TickRules()
        {
            if (!Active || suspended) return;
            try
            {
                if (!Loaded) { bonuses.Clear(); if (!GameState.IsLoading) ClearRequests(); return; }
                if (!SameWorld()) { ClearRequests(); QueueImport(null,"refresh"); }
                if (!Campaign(current) || GameState.Instance.TrialOfIron || (GameState.Option!=null && GameState.Option.TrialOfIron))
                {
                    ClearRequests();
                    notice="Rules paused for Trial of Iron or a different campaign.";
                    return;
                }
                if (Toolkit.Reviewing || queuedFrame==Time.frameCount) return;
                if (!refreshActors && Time.realtimeSinceStartup<nextCheck) return;
                nextCheck=Time.realtimeSinceStartup+1f;
                refreshActors=false;
                var batch=Prepare(null);
                CacheSkills(batch);
                if ((!importAll && requestedActors.Count==0) || !SafeImport()) return;
                var filter=importAll?null:new HashSet<CharacterStats>(requestedActors);
                importAll=false; requestedActors.Clear();
                AutomaticBatch(filter==null?batch:Prepare(filter));
            }
            catch (Exception ex) { if (!suspended) Suspend(ex.Message); }
        }
        internal static string Conflicts(CharacterStats target)
        {
            CharacterStatEntry rule;
            if (!target || suspended || !Active || !Campaign(current)) return "No active reusable rule for this character.";
            var identity=Identify(target);
            rule=entries.FirstOrDefault(row=>identity.Reason(row,current,current.ExactNames)!=null);
            if (rule==null) return "No active reusable rule for this character.";
            var fields=rule.Attributes.Select((v,i)=>v.HasValue?WatcherCharacterFile.Fields[i]:null).Where(n=>n!=null);
            return "Matches "+DisplayValue(rule.Name)+". Renaming can change matching. "+
                (fields.Any()?(Rules.Automatic(current)?"Automatic imports may replace ":"Future manual imports may replace ")+
                    String.Join(", ",fields)+".":"Skills only. Local base edits stay in place.");
        }
        private static void ReviewImport()
        {
            if (Toolkit.Reviewing || !SafeImport()) { Toolkit.Status("Load a regular save and return to safe exploration."); return; }
            var batch=Prepare(null);
            var changes=Changes(batch);
            if (changes.Length==0) { Toolkit.Status("No matching base values would change. Live skills use their own switch."); return; }
            string[] labels=batch.Actors.Select(a=>DisplayValue(SafeName(a))+" ["+Identify(a).Persistent+"]").ToArray();
            var lines=new List<string>();
            foreach (int i in changes)
            {
                lines.Add(labels[i]);
                for (int field=0;field<6;field++)
                {
                    int oldValue=batch.Before[i][field], proposed=batch.After[i][field];
                    if (oldValue==proposed) continue;
                    var score=(CharacterStats.AttributeScoreType)Enum.Parse(typeof(CharacterStats.AttributeScoreType),WatcherCharacterFile.Fields[field]);
                    lines.Add(WatcherCharacterFile.Fields[field]+" "+oldValue+" → "+proposed+" ("+(proposed-oldValue).ToString("+0;-0;0")+
                        ") • effective now "+batch.Actors[i].GetAttributeScore(score));
                }
            }
            Toolkit.Review("Review file and attribute changes",DisplayValue(current.StatFilePath)+" • "+changes.Length+" changed",
                DescribeImport(labels,batch.Before,new CharacterStatEntry[0]),String.Join("\n",lines),
                "Only listed base scores change. Matching local records yield for those fields. Live skill bonuses remain separate. "+
                "Disabling rules cannot reverse saved changes. Use a separate save to recover.",
                ()=>SafeImport() && batch.Same(Prepare(null)),()=>{ CommitBatch(batch); return notice; });
        }
    }
}
#endif
