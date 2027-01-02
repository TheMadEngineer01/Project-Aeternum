#if BEPINEX
using System;

namespace NewIEMod
{
    // A file or settings preview can outlive a scene. Loaded object snapshots
    // become invalid on transition, including a reload into the same area.
    internal sealed class WatcherAreaScan<T>
    {
        private static readonly T[] Empty=new T[0];
        private T[] rows=Empty;
        private object actor;
        private Guid campaign;
        private int scene;
        private string save;

        private static bool Loaded
        {
            get { return GameState.IsInGameSession && !GameState.IsLoading && GameState.s_playerCharacter &&
                GameState.s_playerCharacter.SessionID!=Guid.Empty && !GameState.CurrentSceneIsTransitionScene(); }
        }
        internal void Set(T[] values,bool fromGame=true)
        {
            rows=values;
            actor=null;
            if (!fromGame) return;
            if (!Loaded) { rows=Empty; return; }
            actor=GameState.s_playerCharacter;
            campaign=GameState.s_playerCharacter.SessionID;
            scene=GameState.NumSceneLoads;
            save=GameState.LoadedFileName;
        }
        internal T[] Rows
        {
            get
            {
                if (actor!=null && (!Loaded || !ReferenceEquals(actor,GameState.s_playerCharacter) ||
                    GameState.NumSceneLoads!=scene || campaign!=GameState.s_playerCharacter.SessionID ||
                    save!=GameState.LoadedFileName)) Set(Empty,false);
                return rows;
            }
        }
    }
}
#endif
