using System;
using System.Linq;
using System.IO;
using UnityEngine;
using OEIFormats.FlowCharts.Quests;

namespace NewIEMod
{
    internal static partial class WorldEditor
    {
        static bool advanced, globalSpoilers;
        static string objectiveSearch = "";
        static GlobalVariables globalSource;
        static int globalRead;

        // Keep a draft only while the selected variable and its observed value
        // belong to the same game state. Discard stale input after loading.
        static void BindGlobal(GlobalVariables globals, string name, int current)
        {
            if (globalSource == globals && globalName == name && globalRead == current) return;
            globalSource = globals;
            globalName = name;
            globalRead = current;
            globalText = Number(current);
        }

        static int Ceiling(string name, int value)
        {
            return WatcherJournalRanges.Limit(Path.Combine(Application.dataPath,"data/design/global/game.globalvariables"),name,value);
        }

        static string QuestSnapshot(QuestManager manager)
        {
            return String.Join("\n",manager.GetActiveQuestList().Where(q => q && q.QuestData != null)
                .Select(q => q.Filename + "|" + QuestState(manager,q)).OrderBy(s => s,StringComparer.Ordinal).ToArray());
        }

        static void JournalNavigation()
        {
            if (OptionsGui.Button("Legacy History   /   Read-only comparison")) BepInExOptions.RequestLegacyHistory();
            advanced = OptionsGui.Toggle(advanced, "Advanced journal edits and native reevaluation");
            if (!advanced) { journalTab = 0; globalSpoilers = false; globalName = null; globalSource = null; }
            else GUILayout.Label("Use Save Management for a recovery point before persistent changes. Reviews recheck the current quest state.");
        }

        static void ObjectiveSearch()
        {
            GUILayout.Label("Search visible objectives by title, description or number");
            objectiveSearch = OptionsGui.PathField("Search visible objectives",objectiveSearch) ?? "";
            if (objectiveSearch.Length > 128) objectiveSearch = objectiveSearch.Substring(0,128);
        }
        static bool MatchObjective(Quest quest, ObjectiveNode node)
        {
            string term = objectiveSearch.Trim();
            if (term.Length == 0) return true;
            string text = "#" + node.NodeID + " " + quest.GetObjectiveTitle(node) + " " + quest.GetObjectiveDescription(node);
            return text.IndexOf(term,StringComparison.OrdinalIgnoreCase) >= 0;
        }
        static string AdvanceResult(QuestManager manager, Quest quest, string before)
        {
            if (!manager || manager != QuestManager.Instance || !QuestManager.IsInitialized || !quest ||
                QuestManager.StartingQuest || quest.QuestData == null ||
                (!quest.IsComplete() && !ActiveQuest(manager,quest)))
                return "Quest reevaluation could not be verified. Stop here and review the journal or reload your checkpoint.";
            string after = QuestState(manager,quest);
            return before == after ? Loc.Text("No change to active objectives.") : before + " → " + after;
        }
    }
}
