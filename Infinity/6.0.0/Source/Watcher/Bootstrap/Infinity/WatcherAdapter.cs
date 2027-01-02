using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using OEIFormats.FlowCharts.Conversations;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        internal static void RegisterWatcherAccess()
        {
            GameResources.OnLoadedSave -= MarkLegacyLoaded;
            GameResources.OnLoadedSave += MarkLegacyLoaded;
            GameResources.OnLoadedSave -= MarkLoadedHistory;
            GameResources.OnLoadedSave += MarkLoadedHistory;
            MenuReady = MenuVisible;
            InputBlocked = WatcherBlocked;
            GameFocused = () => Application.isFocused;
#if !INFINITY_UMM
            NativeFeaturePad = () => NewIEMod.BepInExOptions.ControllerActive &&
                                     NewIEMod.TitleControllerInput.ControllerReady;
#endif
        }
#if !INFINITY_UMM
        internal static void WatcherFeatureInput(NewIEMod.TitleMenuCommand command)
        {
            if (!FeatureActive || !IsFocused()) return;
            // This host acts on release. Processing XInput edges as well would
            // let a B press close both the feature and the host behind it.
            switch (command)
            {
                case NewIEMod.TitleMenuCommand.Up: Step(-1); break;
                case NewIEMod.TitleMenuCommand.Down: Step(1); break;
                case NewIEMod.TitleMenuCommand.PreviousTab: MovePage(-1); break;
                case NewIEMod.TitleMenuCommand.NextTab: MovePage(1); break;
                case NewIEMod.TitleMenuCommand.Right: if (cursor<0) Step(1); break;
                case NewIEMod.TitleMenuCommand.Accept: Activate(); break;
                case NewIEMod.TitleMenuCommand.Left:
                case NewIEMod.TitleMenuCommand.Back: LeaveFeature(); break;
            }
        }
#endif

        static bool WatcherBlocked()
        {
            if (!Application.isFocused || GameState.IsLoading || Cutscene.CutsceneActive ||
                GameInput.DisableInput || GameInput.BlockAllKeys || UICamera.inputHasFocus ||
                (UIInput.current && UIInput.current.selected) || UIOnScreenKeyboardWindow.IsOpenThisFrame)
                return true;
#if !INFINITY_UMM
            if (NewIEMod.BepInExOptions.Open || NewIEMod.UIFeatures.LayoutEditorOpen)
                return true;
#endif
            var windows = UIWindowManager.Instance;
            return windows && (UIWindowManager.IsMessageBoxShowing() ||
                (windows.TopActiveWindow && (!(windows.TopActiveWindow is UIOptionsManager) || !MenuVisible())));
        }

        const string FinalQuest = "assets/data/quests/px2_critical_path/px2_cp_main_umbrella.quest";
        static readonly FieldInfo activeChart = typeof(UIConversationManager).GetField("m_ActiveFlowChart",
            BindingFlags.Instance | BindingFlags.NonPublic);

        static bool MenuVisible()
        {
#if INFINITY_UMM
            return UnityEngine.SceneManagement.SceneManager.GetActiveScene().name == "MainMenu" ||
                (UIOptionsManager.Instance != null && UIOptionsManager.Instance.IsVisible);
#else
            return NewIEMod.BepInExOptions.CanShow;
#endif
        }
        static void ChooseSource()
        {
            if (!GameState.Instance || !GameState.IsInGameSession || GameState.IsLoading ||
                !GameState.s_playerCharacter || !GlobalVariables.Instance)
            {
                Info(W("Load a Watcher save and wait for the area to finish loading."));
                if (report != null) ClearSelection();
                return;
            }
            if (!Click(report==null ? W("Inspect loaded Watcher and quest journal") : "Refresh Watcher and journal")) return;
            var globals = GlobalVariables.Instance;
            var snapshot = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var key in globals.GetAllVariableNames())
                if (globals.IsValid(key)) snapshot.Add(key, globals.GetVariable(key));
            int journal = QuestManager.Instance ? QuestManager.Instance.GetEndStateID(FinalQuest) : -1;
            ReadRecord("Watcher", snapshot, journal < 0 ? (int?)null : journal,
                "Live state. Refresh after a change. The report excludes names, slot paths and unrelated variables.");
        }
        static void ObserveDialogue()
        {
            var ui = UIConversationManager.Instance;
            if (!ui || !ui.ConversationWindow || !ui.ConversationWindow.activeInHierarchy ||
                GameState.IsLoading || activeChart == null) { reportingConversation=null; EndDialogue(); return; }
            var flow = activeChart.GetValue(ui) as FlowChartPlayer;
            var chart = flow == null ? null : flow.CurrentFlowChart as Conversation;
            var node = chart == null ? null : flow.GetCurrentNode() as TalkNode;
            if (node == null) { EndDialogue(); return; }
            Observe(chart, flow.CurrentNodeID, node, !String.IsNullOrEmpty(node.VOFilename) || chart.IsVOPlaying(flow),
                () => chart.GetActiveNodeText(flow), () => {
                    string name;
                    return CharacterStats.TryGetName(node.SpeakerGuid, out name) ? name : "";
                });
        }
    }
}
