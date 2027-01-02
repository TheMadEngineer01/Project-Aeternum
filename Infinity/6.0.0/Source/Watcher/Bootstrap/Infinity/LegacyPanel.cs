using System;
using System.Collections.Generic;
using UnityEngine;
using OEIFormats.FlowCharts.Conversations;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        static LegacyReport report;
        static string exchange = "", compare = "", detail = "", query = "";
        static readonly SortedDictionary<string, int> values = new SortedDictionary<string, int>(StringComparer.Ordinal);
        static object previousConversation;
        static int previousNode;
        static int previousScene = -1;
        static float earliest;
        static bool reported, voiced;

        internal static void ResetPillars()
        {
            previousConversation = null;
            reported = voiced = false;
            GameResources.OnLoadedSave -= MarkLegacyLoaded;
            legacyLoadPending=false;
            oldSnapshot=null;
            GameResources.OnLoadedSave -= MarkLoadedHistory;
            freshHistoryPending=false;
            previousScene = -1;
            ClearSelection();
            Stop();
        }
        static void ClearSelection()
        {
            report = null;
            detail = query = compare = exchange = "";
            values.Clear();
        }
        static void ReadRecord(string source, IDictionary<string, int> input, int? journal, string note)
        {
            ClearSelection();
            if (input == null || input.Count > 8192) { detail = "Source unavailable."; return; }
            foreach (var p in input) values.Add(p.Key, p.Value);
            int n;
            report = new LegacyReport(source, Version, values.TryGetValue(LegacyReport.Decision, out n) ? n : (int?)null, journal);
            detail = note;
            MarkSnapshot();
        }
        internal static void LegacyHistory()
        {
            Info("Read-only comparison. The Toolkit never applies a history, changes a save or marks an import successful.");
            if (!showLegacy) { WatcherLink("Overview", "Enable legacy outcomes"); return; }
            VerifySnapshot();
            try { ChooseSource(); }
            catch (ExitGUIException) { throw; }
            catch (Exception) { ClearSelection(); detail = "This source is unavailable. Wait for the game to finish loading."; }
            if (!String.IsNullOrEmpty(detail)) Info(detail);
            if (report == null) return;
            if (Click(W("Clear selection"))) { ClearSelection(); return; }
            Info("Watcher snapshot   /   "+captured+"   /   "+report.Build);
            Info("Abydon ending   /   "+report.Summary());
            Info("Matching records do not establish that Deadfire imported this save.");
            string reason = report.Error();
            if (reason != null) Info(reason);
            else
            {
                if (Click(W("Export minimal JSON to the field below"))) { exchange = report.Export(); compare = ""; }
                Info("Paste a report here for comparison. Only this one decision is shared.");
                string editedText = GUILayout.TextArea(exchange, 512, GUILayout.MinHeight(54));
                if (exchange != editedText) { exchange = editedText; compare = ""; }
                if (Click(W("Validate and preview differences"))) compare = report.Compare(LegacyReport.Import(exchange, Version));
                ReportFile();
                if (compare.Length > 0) Info(compare);
            }
            Variables();
        }

        static void EndDialogue()
        {
            if (previousConversation != null && reported) Interrupt();
            previousConversation = null;
            reported = voiced = false;
        }
        static void Observe(object conversation, int node, TalkNode talk, bool native, Func<string> text, Func<string> speaker)
        {
            if (conversation == null || talk == null || talk.IsQuestionNode) { EndDialogue(); return; }
            if (!ReferenceEquals(previousConversation, conversation) || previousNode != node)
            {
                EndDialogue();
                previousConversation = conversation;
                previousNode = node;
                earliest = Time.realtimeSinceStartup + .35f;
            }
            if (native && !voiced) { if (reported) Interrupt(); voiced = true; }
            if (reported || Time.realtimeSinceStartup < earliest) return;
            string line = text();
            if (String.IsNullOrEmpty(line)) return;
            if (!ReferenceEquals(reportingConversation,conversation))
            {
                reportingConversation=conversation;
                ++groupNumber;
            }
            Line(talk.SpeakerGuid == Guid.Empty || talk.HideSpeaker ? "" : talk.SpeakerGuid.ToString("D"),
                talk.HideSpeaker ? "" : speaker(), line, voiced);
            reported = true;
        }
        internal static void DrawPillars()
        {
            if (InspectReward==null) InspectReward=PillarsReward.Inspect;
            if (RewardAction==null) RewardAction=PillarsReward.Review;
            if (Event.current != null && Event.current.type == EventType.Layout)
            {
                CheckLegacyLoad();
                WatcherTimeline();
                int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
                if (previousScene != scene)
                {
                    EndDialogue();
                    Narration.Forget();
                    reportingConversation=null;
                    ClearSelection();
                    PillarsReward.Reset();
                    previousScene = scene;
                }
                if (!automatic && !remember) EndDialogue();
                else try { ObserveDialogue(); }
                     catch (Exception) { EndDialogue(); }
            }
#if INFINITY_UMM
            InspectionDraw();
#else
            Draw();
#endif
        }
    }
}
