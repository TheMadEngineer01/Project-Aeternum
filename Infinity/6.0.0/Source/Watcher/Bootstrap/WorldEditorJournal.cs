using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using OEIFormats.FlowCharts;
using OEIFormats.FlowCharts.Quests;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WorldEditor
    {
        private static bool showCompleted, showConditions;
        private static string globalText = String.Empty, globalName;

        private static string QuestName(Quest quest) { return quest.GetQuestTitle() + "  ·  " + quest.Filename; }

        private static string QuestState(QuestManager manager, Quest quest)
        {
            if (quest.IsComplete())
                return (manager.IsQuestFailed(quest) ? Loc.Text("Failed") : Loc.Text("Completed")) + " #" + manager.GetEndStateID(quest);
            return Loc.Text("Active objectives") + "  " + String.Join(", ", quest.ActiveStates ?? new List<int>());
        }

        private static bool ActiveQuest(QuestManager manager, Quest quest)
        {
            return manager && manager == QuestManager.Instance && QuestManager.IsInitialized && !QuestManager.StartingQuest &&
                quest && quest.QuestData != null && !quest.IsComplete() && quest.IsActive() && !manager.IsQuestFailed(quest) &&
                manager.IsQuestActive(quest.Filename) && manager.GetActiveQuestList().Any(q => q == quest);
        }

        private static void DrawQuests(QuestManager manager)
        {
            bool completed = OptionsGui.Toggle(showCompleted, "Include completed quests");
            if (completed != showCompleted) { Quests.Clear(); showCompleted = completed; }
            var quest = Quests.Draw(manager, () => {
                var journal = manager.GetActiveQuestList().ToList();
                if (showCompleted) journal.AddRange(manager.GetCompletedQuestList());
                return journal.Where(q => q && q.QuestData != null && !String.IsNullOrEmpty(q.Filename)).Distinct();
            }, QuestName);
            if (!quest || quest.QuestData == null) return;
            bool active = ActiveQuest(manager, quest);
            GUILayout.Label(QuestName(quest));
            GUILayout.Label(QuestState(manager, quest));
            GUILayout.Label(quest.GetQuestDescription() ?? String.Empty);
            showConditions = OptionsGui.Toggle(showConditions, "Show authored conditions and journal notes (spoilers)");
            ObjectiveSearch();
            if (advanced && active && OptionsGui.Button("Review normal quest advancement")) ReviewAdvance(manager, quest);
            foreach (var node in quest.QuestData.Nodes.OfType<ObjectiveNode>())
            {
                if (node.NodeID < 0) continue;
                bool current = active && quest.IsQuestStateActive(node.NodeID);
                if (!current && !manager.IsStateVisited(quest, node.NodeID)) continue;
                if (!MatchObjective(quest,node)) continue;
                GUILayout.Label((current ? "▶ " : "• ") + "#" + node.NodeID + "  " + quest.GetObjectiveTitle(node));
                GUILayout.Label(quest.GetObjectiveDescription(node) ?? String.Empty);
                if (showConditions && current)
                {
                    DrawConditions(node);
                    foreach (var edge in node.Links)
                    {
                        var next = quest.GetNode(edge.ToNodeID);
                        if (next != null) DrawConditions(next);
                    }
                }
                if (node.AddendumIDs == null) continue;
                foreach (int id in node.AddendumIDs)
                {
                    if (id < 0 || id > quest.GetHighestAddendumID()) continue;
                    bool exists = manager.IsAddendumTriggered(quest, id);
                    if (!exists && !showConditions) continue;
                    string text = quest.GetAddendumDescription(node, id);
                    if (String.IsNullOrWhiteSpace(text)) continue;
                    GUILayout.Label((exists ? "✓ " : "○ ") + text);
                    if (advanced && current && showConditions && OptionsGui.Button((exists ? Loc.Text("Hide note") : Loc.Text("Show note")) + " #" + id))
                        ReviewNote(manager, quest, node, id, text, exists);
                }
            }
            if (showConditions && quest.QuestData.Events != null)
            {
                foreach (var ev in quest.QuestData.Events)
                {
                    if (ev == null || ev.EventID < 0) continue;
                    var global = ev as QuestEventGlobalVariable;
                    string linked = global == null ? String.Empty : "  ·  " + global.VariableName + " = " +
                        (String.IsNullOrEmpty(global.ExternalVariableValue) ? Number(global.VariableValue) : global.ExternalVariableValue);
                    GUILayout.Label((manager.IsEventTriggered(quest, ev.EventID) ? "✓ " : "○ ") +
                        "#" + ev.EventID + "  " + ev.DisplayName + linked);
                }
            }
        }

        private static void ReviewAdvance(QuestManager manager, Quest quest)
        {
            if (Quests.Selected != quest || !ActiveQuest(manager, quest)) return;
            string before = QuestState(manager, quest);
            Toolkit.Review(Loc.Text("Quests"), QuestName(quest), before, Loc.Text("Recheck native conditions"),
                Loc.Text("Only eligible transitions run. Outcomes can include failure, rewards and story changes."),
                () => Quests.Selected == quest && ActiveQuest(manager, quest) && QuestState(manager, quest) == before,
                () => {
                    // Explicitly use native condition checks. The legacy force command remains separate.
                    manager.AdvanceQuest(quest.Filename, false);
                    return AdvanceResult(manager, quest, before);
                });
        }

        private static void ReviewNote(QuestManager manager, Quest quest, ObjectiveNode node, int id, string text, bool exists)
        {
            int nodeId = node.NodeID;
            string state = QuestState(manager, quest);
            Toolkit.Review(Loc.Text("Journal note"), QuestName(quest) + "  ·  #" + id + "  " + text,
                exists ? Loc.Text("Visible") : Loc.Text("Hidden"), exists ? Loc.Text("Hidden") : Loc.Text("Visible"),
                Loc.Text("Changes the active objective's journal note. Revealing a note may trigger a notification or reveal story details."),
                () => Quests.Selected == quest && ActiveQuest(manager, quest) && QuestState(manager, quest) == state &&
                    quest.IsQuestStateActive(nodeId) && ReferenceEquals(quest.GetNode(nodeId), node) &&
                    node.AddendumIDs.Contains(id) && manager.IsAddendumTriggered(quest, id) == exists,
                () => {
                    if (exists) manager.UntriggerQuestAddendum(quest, id);
                    else manager.TriggerQuestAddendum(quest, id);
                    bool visible = manager.IsAddendumTriggered(quest, id);
                    return visible == exists ? Mismatch() : Loc.Text("Journal note") + " #" + id + "  ·  " +
                        (visible ? Loc.Text("Visible") : Loc.Text("Hidden"));
                });
        }

        // Display authored predicates without executing conditionals or on-enter scripts.
        private static void DrawConditions(FlowChartNode node)
        {
            var expr = node.Conditionals;
            if (expr == null || expr.Components == null || expr.Components.Count == 0) return;
            var text = new StringBuilder();
            AppendConditions(text, expr, 0);
            GUILayout.Label("#" + node.NodeID + "  ·  " + text);
        }

        private static void AppendConditions(StringBuilder text, ConditionalExpression expr, int depth)
        {
            if (depth > 8 || expr.Components == null) { text.Append("…"); return; }
            text.Append('(');
            for (int i = 0; i < expr.Components.Count; i++)
            {
                if (text.Length > 2048) { text.Append("…"); break; }
                var component = expr.Components[i];
                var call = component as ConditionalCall;
                var group = component as ConditionalExpression;
                if (group != null) AppendConditions(text, group, depth + 1);
                else if (call != null && call.Data != null)
                {
                    if (call.Not) text.Append('!');
                    text.Append(call.Data.FullName);
                    if (call.Data.Parameters != null) text.Append(" [").Append(String.Join(", ", call.Data.Parameters)).Append(']');
                }
                else text.Append('?');
                if (i + 1 < expr.Components.Count)
                {
                    var op = group != null ? group.Operator : call?.Operator;
                    text.Append(op == LogicalOperator.And ? " ∧ " : op == LogicalOperator.Or ? " ∨ " : " ? ");
                }
            }
            text.Append(')');
        }

        private static string Number(int n) { return n.ToString(CultureInfo.InvariantCulture); }

        // Require an existing key, a documented range and a current value inside it.
        internal static bool ValidGlobal(string key, string input, out int value)
        {
            value = 0;
            return !String.IsNullOrWhiteSpace(key) && !String.IsNullOrEmpty(input) && input.Length <= 11 &&
                input.IndexOf('\0') < 0 && Int32.TryParse(input, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value)
                && GlobalVariables.Instance && GlobalVariables.Instance.IsValid(key) && value >= 0 &&
                value <= Ceiling(key, GlobalVariables.Instance.GetVariable(key));
        }

        private static string LinkedEvents(QuestManager manager, GlobalVariables globals, string name, int proposed)
        {
            var names = new List<string>();
            foreach (var quest in manager.GetActiveQuestList())
            {
                if (!quest || quest.QuestData?.Events == null) continue;
                foreach (var item in quest.QuestData.Events.OfType<QuestEventGlobalVariable>())
                {
                    if (item.EventID < 0 || !String.Equals(item.VariableName, name, StringComparison.OrdinalIgnoreCase)) continue;
                    if (!String.IsNullOrEmpty(item.ExternalVariableValue) && !globals.IsValid(item.ExternalVariableValue)) continue;
                    int desired = String.IsNullOrEmpty(item.ExternalVariableValue)
                        ? item.VariableValue : globals.GetVariable(item.ExternalVariableValue);
                    if (desired == proposed)
                        names.Add(quest.Filename + " #" + item.EventID + "  " + item.DisplayName +
                            (manager.IsEventTriggered(quest, item.EventID) ? " ✓" : " ○"));
                }
            }
            return String.Join("\n", names.OrderBy(n => n, StringComparer.Ordinal));
        }

        private static void DrawGlobals(QuestManager manager)
        {
            var globals = GlobalVariables.Instance;
            if (!globals) { Unavailable(); return; }
            globalSpoilers = OptionsGui.Toggle(globalSpoilers, "Show story variables and active quest events (spoilers)");
            if (!globalSpoilers) { globalName = null; globalSource = null; return; }
            GUILayout.Label(Loc.Text("Global variables contain story spoilers. Only existing game keys can be edited."));
            string name = Globals.Draw(globals, () => globals.GetAllVariableNames().Where(k => !String.IsNullOrWhiteSpace(k)), k => k);
            if (name == null || !globals.IsValid(name)) { globalName = null; return; }
            int current = globals.GetVariable(name);
            BindGlobal(globals,name,current);
            GUILayout.Label(name + "  ·  Int32  ·  " + Number(current));
            int limit = Ceiling(name,current);
            if (limit < 0) { GUILayout.Label("Read only. No reliable range for this variable and current value."); return; }
            GUILayout.Label("Documented values   ·   0–" + Number(limit) + ". A name starting with b_ can have more than two states.");
            GUILayout.Label(Loc.Text("New integer value"));
            globalText = OptionsGui.PathField("New integer value", globalText);
            if (OptionsGui.Button("Reset entry")) globalText = Number(current);
            if (OptionsGui.Button("Review global change")) ReviewGlobal(manager, globals, name, globalText);
        }

        private static void ReviewGlobal(QuestManager manager, GlobalVariables globals, string name, string input)
        {
            if (!manager || !globals || String.IsNullOrWhiteSpace(name) || !globals.IsValid(name)) return;
            int current = globals.GetVariable(name);
            int proposed;
            if (!advanced || !globalSpoilers || !ValidGlobal(name, input, out proposed))
            { Toolkit.Status(Loc.Text("Invalid value for this variable.")); return; }
            if (proposed == current) { Toolkit.Status(Loc.Text("No change requested.")); return; }
            string state = QuestSnapshot(manager);
            string previous = LinkedEvents(manager,globals,name,current);
            string linked = LinkedEvents(manager, globals, name, proposed);
            string effects = Loc.Text("May start or end quests, block progression or change dialogue. Game-specific ranges and all side effects cannot be verified.");
            effects += "\nMatching active events only. This list is incomplete and does not predict script results."
                + "\nBefore   ·   " + (previous.Length > 0 ? previous : "No match")
                + "\nAfter   ·   " + (linked.Length > 0 ? linked : "No match");
            Toolkit.Review(Loc.Text("Global variables"), name, Number(current), Number(proposed), effects,
                () => manager && manager == QuestManager.Instance && QuestManager.IsInitialized && !QuestManager.StartingQuest &&
                    globals && GlobalVariables.Instance == globals && Globals.Selected == name && globals.IsValid(name) &&
                    advanced && globalSpoilers && globals.GetVariable(name) == current && proposed <= Ceiling(name,current) &&
                    QuestSnapshot(manager) == state && LinkedEvents(manager,globals,name,current) == previous &&
                    LinkedEvents(manager, globals, name, proposed) == linked,
                () => {
                    globals.SetVariable(name, proposed);
                    if (!globals || globals != GlobalVariables.Instance || !globals.IsValid(name))
                        return "Variable readback unavailable. Stop and check the checkpoint.";
                    int observed = globals.GetVariable(name);
                    return (observed == proposed ? "Variable read back   ·   " : "Variable change unverified. Stop here. Read back   ·   ") +
                        name + "  =  " + Number(observed);
                });
        }
    }
}
