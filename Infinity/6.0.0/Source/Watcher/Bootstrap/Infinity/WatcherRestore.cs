#if !INFINITY_UMM
using System;
using System.IO;
using System.Linq;
using NewIEMod;

namespace InfinityToolkit
{
    internal static partial class PillarsReward
    {
        // Display titles never become load paths. Keep just the latest native checkpoint in memory.
        sealed class RestorePoint
        {
            internal string Title,Leaf,RootPath,Stamp,Map;
            internal Player Owner;
            internal Guid Session;
            internal int Loads;
            internal bool Current()
            {
                return Owner && Ready() && Owner==GameState.s_playerCharacter && Owner.SessionID==Session &&
                    Loads==GameState.NumSceneLoads && GameState.LoadedFileName==Leaf &&
                    GameState.ApplicationLoadedLevelName==Map && !GameState.Instance.TrialOfIron &&
                    !GameState.CannotSaveBecauseInCombat && PartyEditor.ReadyToRestore();
            }
            internal bool Matches()
            {
                return Current() && GameResources.SaveGamePath==RootPath && Path.GetFileName(Leaf)==Leaf &&
                    SaveGameInfo.CachedSaveGameInfo.Count(s=>s!=null && s.FileName==Leaf && !s.TrialOfIron &&
                        s.UserSaveName==Title && s.SessionID==Session && s.MapName==Map &&
                        s.TacticalMode==GameState.Instance.TacticalMode)==1 &&
                    WatcherCompanionRecord.Key(RootPath,Leaf)==Stamp;
            }
        }
        static RestorePoint restorePoint;
        static void ResetRestore()
        {
            restorePoint=null;
            Hub.RestoreLabel=()=>restorePoint!=null && restorePoint.Current()?restorePoint.Title:null;
            Hub.RestoreAddition=RequestRestore;
        }
        internal static void TrackCheckpoint(string title,string leaf)
        {
            restorePoint=null;
            var owner=GameState.s_playerCharacter;
            var root=GameResources.SaveGamePath;
            if (!owner || leaf!=owner.SessionID.ToString("D")+" "+title+".savegame" || leaf!=Path.GetFileName(leaf))
                throw new InvalidDataException("Unverified local checkpoint.");
            restorePoint=new RestorePoint { Title=title, Leaf=leaf,RootPath=root,Stamp=WatcherCompanionRecord.Key(root,leaf),
                Owner=owner,Session=owner.SessionID,Loads=GameState.NumSceneLoads,Map=GameState.ApplicationLoadedLevelName };
        }
        static void RequestRestore(string choice,Action<bool,string> done)
        {
            var target=restorePoint;
            if (target==null || target.Title!=choice || queuedAdd!=null || !target.Current() || working || pending!=null)
            { done(false,"The original checkpoint or party is unavailable.");return; }
            queuedAdd=()=>{
                bool accepted=false;
                try
                {
                    SaveGameInfo.WaitUntilSafeToSaveLoad();
                    if ((Hub.Visible || Hub.FeatureName=="Digital Rewards") && !working && pending==null && target==restorePoint && target.Matches())
                    {
                        restorePoint=null;
                        PartyEditor.ClearAddition();
                        accepted=GameResources.LoadGame(target.Leaf);
                    }
                }
                catch (Exception) { accepted=false; }
                done(accepted,accepted?"The game accepted "+choice+".":"The file or party could not be confirmed. Check the Load menu.");
            };
        }
    }
}
namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        internal static bool ReadyToRestore()
        {
            return ModMain.Active && !Toolkit.Reviewing && Ready() &&
                !GameState.IsClosingPartyManager && !Open(UIPartyManager.Instance);
        }
    }
}
#endif
