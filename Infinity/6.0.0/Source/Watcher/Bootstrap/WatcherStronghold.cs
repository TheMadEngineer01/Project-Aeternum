using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using EventType = StrongholdEvent.Type;

namespace NewIEMod
{
    internal static partial class StrongholdHooks
    {
        internal static string NextVisitor(Stronghold h)
        {
            if (!StrongholdPanel.Ready(h) || !GlobalVariables.Instance || activeArrival != null ||
                h.Visitors == null || h.GuestHirelings == null ||
                !(Delayed?.GetValue(h) is List<StrongholdVisitorArrival> pending)) return "Visitor information unavailable.";
            if (!h.HasUpgrade(StrongholdUpgrade.Type.MainKeep)) return "Build the main keep before visitors can arrive.";
            if (h.GetVisitors.Count != 0 || h.GuestHirelingAvailable != null || pending.Count != 0)
                return "Waiting for current or scheduled visitors.";
            var queue = StrongholdPanel.ActiveQueue;
            foreach (var id in queue)
            {
                var next = Candidate(h,id);
                if (next == null) continue;
                return "Next eligible priority   ·   " + (next.Guest != null ? next.Guest.Name :
                    next.Visitor != null ? next.Visitor.Name : "Azzuro") + "   ·   Subject to the next native event.";
            }
            return queue.Length == 0 ? "Visitors follow the game's normal selection." :
                "No eligible priority. Check story conditions, availability, prestige, security and prisoner requirements.";
        }
    }

    internal static partial class StrongholdPanel
    {
        internal static Guid Campaign
        {
            get { return GameState.s_playerCharacter && !GameState.IsLoading && GameState.IsInGameSession ?
                GameState.s_playerCharacter.SessionID : Guid.Empty; }
        }
        internal static string[] ActiveQueue
        {
            get
            {
                Guid id = Campaign;
                if (Current == null || (id == Guid.Empty && Current.CampaignVisitors.Length > 0)) return Array.Empty<string>();
                return Current.Queue(id);
            }
        }

        static void Upcoming(Stronghold h)
        {
            GUILayout.Label("Next events   ·   Stronghold turns and elapsed game time advance separately.");
            foreach (var kind in new[] { EventType.SpawnAdventure, EventType.RandomEvent, EventType.BuildUpgrade, EventType.Attack, EventType.PayHirelings })
            {
                var item = h.GetEvents.Where(e => e != null && e.EventType == kind).OrderBy(e => e.Time).FirstOrDefault();
                if (item != null) GUILayout.Label(EventName(kind) + "   ·   " + Duration(item));
            }
            var trip = h.GetAdventuresEngaged.Where(p => p.Value != null).OrderBy(p => p.Key).FirstOrDefault();
            if (trip.Value != null) GUILayout.Label("Adventure return   ·   " + trip.Value.GetTitle(h) + "   ·   Turn " + trip.Key);
            GUILayout.Label(StrongholdHooks.NextVisitor(h));
            GUILayout.Label("Adventure, merchant, defense and staffing preferences apply to other saves. Visitor priorities can be campaign-specific.");
        }
        static void Staffing(Stronghold h)
        {
            var hired = StrongholdHooks.Roster(h).Where(person => h.HasHireling(person)).ToArray();
            GUILayout.Label("Staff capacity is separate from traveling party members and hired adventurers.");
            GUILayout.Label("Available funds   ·   " + h.AvailableCP + " CP   ·   Debt " + h.Debt +
                " CP   ·   Prestige " + h.GetPrestige() + "   ·   Security " + h.GetSecurity());
            if (hired.Length != h.HirelingsHired || hired.Any(p => p.CostPerDay < 0) || h.PayHirelingsDayCount <= 0)
            { GUILayout.Label("Payroll estimate unavailable."); return; }
            long daily = hired.Where(p => !p.IsLeaving).Sum(p => (long)p.CostPerDay);
            if (daily > Int64.MaxValue / h.PayHirelingsDayCount) { GUILayout.Label("Payroll estimate unavailable."); return; }
            long wages = daily * h.PayHirelingsDayCount;
            GUILayout.Label("Estimated wages   ·   " + daily + " CP per day   ·   " + wages + " CP per cycle. " +
                (wages <= h.AvailableCP ? "Current funds cover the cycle." : "Current funds may fall short."));
        }
        static void ScopeReview(Stronghold h, Guid id, bool separate, bool copy)
        {
            string target = !separate ? "Use shared priorities and discard this campaign's queue" :
                copy ? "Copy shared priorities into this campaign" : "Start with an empty campaign queue";
            if (OptionsGui.Button(target))
                Preference(h,"Visitor queue",separate ? "Shared" : "Campaign only",target,
                    "Only this campaign's preference changes. Other saves retain their own or shared priorities.",
                    next => next.SetScope(id,separate,copy), () => id == Campaign);
        }
        static void ClearPriorities(Stronghold h)
        {
            Guid campaign = Campaign;
            var queue = ActiveQueue;
            if (campaign == Guid.Empty || queue.Length == 0 || !OptionsGui.Button("Clear visitor queue")) return;
            var before = (string[])queue.Clone();
            var local = Current.Override(campaign) != null;
            Preference(h, Loc.Text("Visitors"), Number(queue.Length), "0",
                "Existing visitors stay. Future random events use normal selection.",
                draft => draft.SetQueue(campaign, Array.Empty<string>()),
                () => campaign == Campaign && local == (Current.Override(campaign) != null) && before.SequenceEqual(ActiveQueue));
        }
        static void Priorities(Stronghold h)
        {
            Guid id = Campaign;
            if (id == Guid.Empty)
            { GUILayout.Label("A stable campaign ID is required to change visitor priorities."); return; }
            if (Current.Override(id) == null)
            {
                GUILayout.Label("Shared priorities affect every save without its own queue.");
                ScopeReview(h,id,true,false);
                ScopeReview(h,id,true,true);
            }
            else
            {
                GUILayout.Label("These priorities apply only to this campaign.");
                ScopeReview(h,id,false,false);
            }
            GUILayout.Label(StrongholdHooks.NextVisitor(h));
            var list = ActiveQueue;
            for (int index = 0; index < list.Length; index++)
            {
                string name = list[index];
                GUILayout.Label("#" + (index + 1) + "   ·   " + name);
                int delta = 0;
                if (index > 0 && OptionsGui.ChoiceButton("Move up","Move up " + name)) delta = -1;
                if (index + 1 < list.Length && OptionsGui.ChoiceButton("Move down","Move down " + name)) delta = 1;
                if (delta != 0)
                    Preference(h,name,"#" + (index+1),"#" + (index+1+delta),
                        "Reorders priorities only. Story conditions, availability and native arrival checks still apply.",
                        next => next.Move(id,name,delta), () => Campaign == id && list.SequenceEqual(ActiveQueue));
            }
        }
    }
}
