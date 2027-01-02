using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using UnityEngine;
using EventType = StrongholdEvent.Type;
using Upgrade = StrongholdUpgrade.Type;

namespace NewIEMod
{
    internal static partial class StrongholdPanel
    {
        private static readonly string[] Pages = { "Adventures", "Visitors", "Personnel", "Defense", "Construction", "Treasury", "Prisoners", "Pending events" };
        private static readonly string[] Tiers = { "Game default", "Minor", "Average", "Major", "Grand", "Legendary" };
        private static readonly MethodInfo ProcessTurn = typeof(Stronghold).GetMethod("ProcessTurnAdvancement", BindingFlags.NonPublic | BindingFlags.Instance);
        private static Stronghold owner;
        private static int page = OverviewPage, tier, revision;
        private static int? requestedPage;
        private static bool repeat, unsaved;
        private static string capacity = "";
        private static string visitorFilter = "";
        private static bool scoreDetails;
        internal static StrongholdSettings Current { get; private set; }

        internal static void Apply(StrongholdSettings settings, bool active)
        {
            if (!active) { Disable(); return; }
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            settings.Validate();
            try { StrongholdHooks.Configure(settings); }
            catch
            {
                StrongholdHooks.Configure(Current);
                throw;
            }
            Current = settings;
            Reset();
        }

        internal static void Disable()
        {
            Current = null;
            Reset();
            StrongholdHooks.Configure(null);
        }

        internal static void Reset()
        {
            revision++;
            owner = null;
            capacity = "";
            visitorFilter = "";
            scoreDetails = false;
            page = OverviewPage;
            requestedPage = null;
            tier = 0;
            repeat = false;
        }

        internal static bool Ready(Stronghold h)
        {
            return Current != null && ModMain.Active && h && GameState.Instance && GameState.Stronghold == h
                && GameState.s_playerCharacter && GameState.IsInGameSession && !GameState.IsLoading
                && !GameState.Instance.TrialOfIron && h.Activated && !h.Disabled;
        }

        internal static void SaveRuleChange()
        {
            revision++;
            try { ModMain.SaveSettings(); unsaved = false; }
            catch (Exception) { unsaved = true; }
        }

        private static string Number(int value) { return value.ToString(CultureInfo.InvariantCulture); }
        private static string Result(bool success, string detail)
        {
            return (success ? Loc.Text("Verified") : Loc.Text("Readback failed. Reload your separate save before continuing.")) + " • " + detail;
        }

        private static string RuleState(bool enabled) { return enabled ? Loc.Text("Enabled") : Loc.Text("Game default"); }

        private static void Review(Stronghold h, string action, string target, string current, string proposed,
            string effect, Func<bool> valid, Func<string> execute)
        {
            int turn = h.CurrentTurn;
            int serial = revision;
            Toolkit.Review(Loc.Text(action), target, current, proposed, Loc.Text(effect),
                () => Ready(h) && owner == h && !GameState.InCombat && serial == revision && turn == h.CurrentTurn && valid(), execute);
        }

        private static void Preference(Stronghold h, string label, string before, string after, string effect,
            Action<StrongholdSettings> change, Func<bool> valid = null)
        {
            var next = Current.Copy();
            change(next);
            next.Validate();
            Review(h, "Change stronghold preferences", label, before, after, effect,
                valid ?? (() => true), () =>
                {
                    try { StrongholdHooks.Configure(next); }
                    catch
                    {
                        StrongholdHooks.Configure(Current);
                        throw;
                    }
                    Current.Replace(next);
                    SaveRuleChange();
                    return unsaved ? Loc.Text("Active for this session. The preferences file could not be updated.") : label + " • " + after;
                });
        }

        private static void Switch(Stronghold h, string label, bool before, string effect, Action<StrongholdSettings, bool> change)
        {
            bool next = OptionsGui.Toggle(before, label);
            if (next != before) Preference(h, Loc.Text(label), RuleState(before), RuleState(next), effect, draft => change(draft, next));
        }

        internal static void Draw()
        {
            var h = GameState.Stronghold;
            if (!Ready(h) || GameState.InCombat || !GameState.PlayerInventory || !GlobalVariables.Instance)
            {
                DrawUnavailable();
                return;
            }
            if (owner != h)
            {
                Reset();
                owner = h;
                tier = Current.AdventureTier;
                repeat = Current.RepeatTier;
                capacity = Number(StrongholdHooks.Capacity(h));
            }
            // Apply navigation once per IMGUI layout pass, including clicks from a controller.
            if (Event.current.type == UnityEngine.EventType.Layout && requestedPage.HasValue)
            {
                page = requestedPage.Value;
                requestedPage = null;
            }
            if (unsaved) GUILayout.Label(Loc.Text("Preference changes are in memory only. Check your XML before restarting."));
            if (page < 0)
            {
                DrawOverview(h, page == MorePage);
                return;
            }
            if (OptionsGui.ChoiceButton("Overview", "Overview", "Caed Nua")) Navigate(OverviewPage);
            GUILayout.Label(Loc.Text("Caed Nua") + "  •  " + Loc.Text("Turn") + " " + Number(h.CurrentTurn)
                + "  •  " + Loc.Text("Prestige") + " " + Number(h.GetPrestige())
                + "  •  " + Loc.Text("Security") + " " + Number(h.GetSecurity())
                + "  •  " + Number(h.AvailableCP) + " CP");
            GUILayout.Label(Loc.Text("Preferences apply across saves. Save separately before changes to the stronghold."));
            int columns = WatcherTheme.ContentWidth >= 590f * WatcherTheme.TextScale ? 3 : 2;
            int next = OptionsGui.SelectionGrid("Caed Nua", page, Pages, columns);
            if (next != page) Navigate(next);
            switch (page)
            {
                case 0: Adventures(h); break;
                case 1: Visitors(h); break;
                case 2: Personnel(h); break;
                case 3: Defense(h); break;
                case 4: Construction(h); break;
                case 5: Treasury(h); break;
                case 6: Prisoners(h); break;
                case 7: Events(h); break;
            }
        }

        private static string TierName(int value, bool keep)
        {
            return Loc.Text(Tiers[value]) + (value == 0 ? "" : " • " + (keep ? Loc.Text("Persistent") : Loc.Text("Next offer only")));
        }

        private static void Adventures(Stronghold h)
        {
            GUILayout.Label(Loc.Text("Adventure tier") + " • " + TierName(Current.AdventureTier, Current.RepeatTier));
            tier = OptionsGui.SelectionGrid("Adventure tier", tier, Tiers, 3);
            if (tier != 0) repeat = OptionsGui.Toggle(repeat, "Repeat this tier until disabled");
            if ((tier != Current.AdventureTier || (tier != 0 && repeat != Current.RepeatTier)) && OptionsGui.Button("Review adventure tier"))
                Preference(h, Loc.Text("Adventure tier"), TierName(Current.AdventureTier, Current.RepeatTier), TierName(tier, repeat),
                    "The next successful native offer uses this tier. Offer limits and rewards still apply.",
                    draft => { draft.AdventureTier = tier; draft.RepeatTier = repeat; });
            if (!h.HasUpgrade(Upgrade.MainKeep)) GUILayout.Label(Loc.Text("Adventure offers require the main keep."));
            GUILayout.Label(Loc.Text("Available adventures") + " • " + h.GetAdventuresAvailable.Count + "/" + h.MaxAdventures);
            foreach (var offer in h.GetAdventuresAvailable)
                if (offer != null) GUILayout.Label(offer.GetTitle(h) + " • " + Loc.Text(offer.AdventureType.ToString()));
            GUILayout.Label(Loc.Text("Active adventures") + " • " + h.GetAdventuresEngaged.Count);
            foreach (var pair in h.GetAdventuresEngaged)
            {
                var adventure = pair.Value;
                if (adventure == null) continue;
                string title = adventure.GetTitle(h);
                int end = pair.Key;
                GUILayout.Label(title + " • " + Loc.Text("Turn") + " " + Number(end));
                if (!CanFinish(h, adventure, end))
                {
                    GUILayout.Label(Loc.Text("This adventure cannot be completed early."));
                    continue;
                }
                if (!OptionsGui.ChoiceButton("Complete adventure now", "Complete adventure now " + end)) continue;
                var actor = adventure.Adventurer;
                int count = h.GetCompleteAdventures.Count;
                Review(h, "Complete adventure now", title, Loc.Text("Turn") + " " + Number(end), Loc.Text("Completed"),
                    "The native settlement grants adventure rewards and returns the companion. No extra turn is awarded.",
                    () => adventure.Adventurer == actor && h.GetCompleteAdventures.Count == count && CanFinish(h, adventure, end),
                    () => Settle(h, adventure, end));
            }
        }

        private static bool CanFinish(Stronghold h, StrongholdAdventure a, int end)
        {
            if (ProcessTurn == null || !a.Adventurer || !a.Adventurer.GetComponent<StoredCharacterInfo>()
                // Native settlement pays only positive bonuses. Avoid paying one twice in the same turn.
                || a.RewardList == null || h.BonusTurnMoney > 0 || end <= h.CurrentTurn
                || h.GetAdventuresEngaged.Count == 0 || h.GetAdventuresEngaged.Keys[0] <= h.CurrentTurn
                || !h.GetAdventuresEngaged.TryGetValue(end, out var active) || active != a
                || h.GetEvents.Any(e => e == null || (StrongholdEvent.UsesTurns(e.EventType) && !(e.Time > h.CurrentTurn)))) return false;
            int index = a.PremadeAdventureIndex;
            return index == -1 || (index >= 0 && h.PremadeAdventures != null && h.PremadeAdventures.Adventures != null
                && index < h.PremadeAdventures.Adventures.Length && !h.IsPremadeAdventureComplete(index)
                && (h.PremadeAdventuresCompleted == null || index < h.PremadeAdventuresCompleted.Length));
        }

        private static string Settle(Stronghold h, StrongholdAdventure a, int end)
        {
            // The native processor settles the earliest due assignment, queues its
            // rewards, and signals listeners. Also refuses all unrelated due work.
            if (!CanFinish(h, a, end)) throw new InvalidOperationException();
            int turn = h.CurrentTurn, count = h.GetCompleteAdventures.Count, pending = h.GetAdventuresEngaged.Count;
            int available = h.AvailableTurns;
            var assignments = h.GetAdventuresEngaged;
            assignments.Remove(end);
            try
            {
                assignments.Add(turn, a);
                ProcessTurn.Invoke(h, null);
            }
            finally
            {
                // Restore only an assignment that the processor never consumed.
                // Never requeue a potentially granted reward after a native failure.
                if (assignments.TryGetValue(turn, out var value) && value == a)
                {
                    assignments.Remove(turn);
                    assignments.Add(end, a);
                }
            }
            return Result(h.CurrentTurn == turn && available == h.AvailableTurns && assignments.Count == pending - 1
                && !assignments.ContainsValue(a) && h.GetCompleteAdventures.Count == count + 1,
                Loc.Text("Completed") + " " + Number(h.GetCompleteAdventures.Count));
        }

        private static void Visitors(Stronghold h)
        {
            Priorities(h);
            GUILayout.Label(Loc.Text("Queue one arrival per eligible random event, after existing visitors leave. Enabled rules rotate after success."));
            if (!h.HasUpgrade(Upgrade.MainKeep)) GUILayout.Label(Loc.Text("Visitors require the main keep."));
            foreach (var v in h.GetVisitors) if (v != null) GUILayout.Label(Loc.Text("Visiting") + " • " + v.Name);
            if (h.GuestHirelingAvailable != null) GUILayout.Label(Loc.Text("Visiting") + " • " + h.GuestHirelingAvailable.Name);
            Switch(h, "Allow Azzuro below the normal Prestige threshold", Current.AllowAzzuroPrestigeOverride,
                "The merchant event may occur below its usual roll threshold. Story requirements and permanent departures still apply.",
                (draft, enabled) => draft.AllowAzzuroPrestigeOverride = enabled);
            GUILayout.Label(Loc.Text("Filter visitor priorities by name or ID"));
            visitorFilter = OptionsGui.PathField("Filter visitor priorities by name or ID", visitorFilter, GUILayout.MaxWidth(360f));
            if (visitorFilter.Length > 96) visitorFilter = visitorFilter.Substring(0, 96);
            QueueChoice(h, StrongholdHooks.Initial, Loc.Text("Azzuro • initial request"));
            QueueChoice(h, StrongholdHooks.Return, Loc.Text("Azzuro • return visits"));
            foreach (var visitor in h.Visitors ?? Array.Empty<StrongholdVisitor>())
                if (visitor != null && visitor.VisitorPrefab && !visitor.AppearOnlyByScript
                    && !String.IsNullOrWhiteSpace(visitor.Tag)
                    && (visitor.VisitorType != StrongholdVisitor.Type.RareItemMerchant || StrongholdHooks.IsReturningMerchant(visitor))
                    && !StrongholdHooks.IsInitialMerchant(visitor))
                    QueueChoice(h, StrongholdHooks.VisitorId(visitor), visitor.Name + " • " + visitor.Tag);
            GUILayout.Label(Loc.Text("Guest hirelings"));
            foreach (var guest in h.GuestHirelings ?? Array.Empty<StrongholdGuestHireling>())
                if (guest != null && guest.HirelingPrefab && !String.IsNullOrWhiteSpace(guest.HiredGlobalVariableName))
                    QueueChoice(h, StrongholdHooks.GuestId(guest), guest.Name + " • " + Loc.Text("Prestige") + " " + guest.MinimumPrestige);
            ClearPriorities(h);
        }

        private static void QueueChoice(Stronghold h, string id, string label)
        {
            string filter = visitorFilter.Trim();
            if (filter.Length > 0 && label.IndexOf(filter, StringComparison.CurrentCultureIgnoreCase) < 0 &&
                id.IndexOf(filter, StringComparison.OrdinalIgnoreCase) < 0) return;
            Guid campaign = Campaign;
            if (campaign == Guid.Empty) return;
            int position = Array.IndexOf(ActiveQueue, id);
            bool current = position >= 0;
            bool next = OptionsGui.Toggle(current, (current ? "#" + (position + 1) + "  " : "") + label);
            if (current == next || id.Length > 160 || (next && ActiveQueue.Length >= 256)) return;
            Preference(h, label, RuleState(current), RuleState(next),
                "A selected visitor gets priority at the next eligible opportunity. This can displace another random event.",
                draft => draft.SetQueue(campaign, next ? draft.Queue(campaign).Concat(new[] { id }).ToArray()
                    : draft.Queue(campaign).Where(value => value != id).ToArray()), () => Campaign == campaign);
        }


        private static void Personnel(Stronghold h)
        {
            int count = h.HirelingsHired, max = StrongholdHooks.Capacity(h), limit = StrongholdHooks.Limit(h);
            Staffing(h);
            GUILayout.Label(Loc.Text("Hired personnel") + " • " + count + "/" + max);
            GUILayout.Label(Loc.Text("Set a limit between the native maximum and the distinct recruit list. Reduce the roster before lowering the limit."));
            GUILayout.Label(Loc.Text("Personnel limit") + " • " + h.MaxHirelings + "–" + limit);
            capacity = OptionsGui.PathField("Personnel limit", capacity, GUILayout.MaxWidth(148f));
            if (OptionsGui.Button("Review personnel limit"))
            {
                if (!Int32.TryParse(capacity, NumberStyles.None, CultureInfo.InvariantCulture, out int next)
                    || next < count || next < h.MaxHirelings || next > limit)
                    Toolkit.Status(Loc.Text("Choose a valid limit that keeps all current recruits."));
                else if (next != max)
                    Preference(h, Loc.Text("Personnel limit"), Number(max), Number(next),
                        "Only hiring capacity changes. Native requirements, costs, placement and services still apply.",
                        draft => draft.Capacity = next == h.MaxHirelings ? 0 : next,
                        () => count == h.HirelingsHired && max == StrongholdHooks.Capacity(h) && limit == StrongholdHooks.Limit(h));
            }
            if (!h.HasUpgrade(Upgrade.Barracks)) { GUILayout.Label(Loc.Text("Build the barracks to hire personnel.")); return; }
            foreach (var person in StrongholdHooks.Roster(h))
            {
                if (!h.HasHireling(person)) continue;
                GUILayout.Label(person.Name + " • " + Number(person.CostPerDay) + " CP " + Loc.Text("per day"));
            }
            foreach (var person in StrongholdHooks.Roster(h))
            {
                if (h.HasHireling(person) || !h.CanSeeHireling(person) || !Present(h, person)) continue;
                int cost = h.CostToHire(person), cp = h.AvailableCP;
                GUILayout.Label(person.Name + " • " + Number(cost) + " CP • " + Number(person.CostPerDay) + " CP " + Loc.Text("per day"));
                if (cost >= 0) GUILayout.Label("Funds after hire   ·   " + (cp - (long)cost) +
                    " CP   ·   Prestige adjustment " + person.PrestigeAdjustment + "   ·   Security adjustment " + person.SecurityAdjustment);
                if (cost < 0 || count >= max || !h.CanHireHireling(person)) continue;
                if (OptionsGui.ChoiceButton("Hire", "Hire " + person.HiredGlobalVariableName))
                    Review(h, "Hire", person.Name, Number(cp) + " CP", Number(cp - cost) + " CP",
                        "A native hire changes payroll, Prestige and Security. Use the native roster to manage service.",
                        () => cp == h.AvailableCP && count == h.HirelingsHired && max == StrongholdHooks.Capacity(h)
                            && StrongholdHooks.Roster(h).Contains(person) && Present(h, person) && cost == h.CostToHire(person)
                            && h.CanHireHireling(person) && !h.HasHireling(person) && h.CanSeeHireling(person),
                        () =>
                        {
                            h.HireHireling(person);
                            return Result(h.HasHireling(person) && h.HirelingsHired == count + 1 && h.AvailableCP == cp - cost,
                                person.Name + " • " + Number(h.HirelingsHired) + "/" + max + " • " + Number(h.AvailableCP) + " CP");
                        });
            }
        }

        private static bool Present(Stronghold h, StrongholdHireling person)
        {
            return !(person is StrongholdGuestHireling) || (person == h.GuestHirelingAvailable && h.GuestHirelingTimeLeft > 0);
        }

        private static void Defense(Stronghold h)
        {
            Switch(h, "No losses on automatic defense while away", Current.AwayVictory,
                "Use the native no-damage outcome for auto-resolved attacks outside Caed Nua. Manual encounters stay unchanged.",
                (draft, enabled) => draft.AwayVictory = enabled);
            Switch(h, "Protect structures during automatic defense", Current.ProtectBuildings,
                "Remove destructible upgrades from automatic losses. Remaining damage may become debt.",
                (draft, enabled) => draft.ProtectBuildings = enabled);
            Switch(h, "Protect hirelings during automatic defense", Current.ProtectHirelings,
                "Remove hirelings from automatic losses. Remaining damage may become debt.",
                (draft, enabled) => draft.ProtectHirelings = enabled);
            var attack = h.PendingAttack();
            if (attack == null) { GUILayout.Label(Loc.Text("No pending attack.")); return; }
            GUILayout.Label(Loc.Text("Pending attack") + " • " + attack.Name.GetText());
            if (GameState.Instance.CurrentMap == null || GameState.Instance.CurrentMapIsStronghold
                || h.GetEvents.Count(e => e.EventType == EventType.Attack) != 1) return;
            if (!OptionsGui.Button("Resolve attack now")) return;
            int debt = h.Debt, count = h.HirelingsHired, security = h.GetSecurity();
            Review(h, "Resolve attack now", attack.Name.GetText(), Loc.Text("Pending attack"), Loc.Text("Automatic defense"),
                "The game resolves the attack immediately. Unprotected personnel or structures can be lost and debt may rise.",
                () => h.PendingAttack() == attack && count == h.HirelingsHired && debt == h.Debt && security == h.GetSecurity()
                    && GameState.Instance.CurrentMap != null && !GameState.Instance.CurrentMapIsStronghold
                    && h.GetEvents.Count(e => e.EventType == EventType.Attack) == 1,
                () =>
                {
                    h.AutoResolveAttack();
                    return Result(!h.HasEvent(EventType.Attack), Loc.Text("Debt") + " " + Number(h.Debt) + " CP • "
                        + Loc.Text("Hired personnel") + " " + Number(h.HirelingsHired));
                });
        }

        private static void Construction(Stronghold h)
        {
            foreach (var upgrade in h.Upgrades ?? Array.Empty<StrongholdUpgrade>())
            {
                if (upgrade == null || upgrade.Name == null) continue;
                var kind = upgrade.UpgradeType;
                string name = upgrade.Name.GetText();
                if (h.HasUpgrade(kind)) { GUILayout.Label(name + " • " + Loc.Text("Completed")); continue; }
                if (h.IsBuildingUpgrade(kind))
                {
                    var pending = h.GetEvents.FirstOrDefault(e => e.EventType == EventType.BuildUpgrade);
                    if (pending == null || !(pending.EventData is Upgrade selected) || selected != kind) continue;
                    GUILayout.Label(name + " • " + Duration(pending));
                    if (OptionsGui.Button("Halve remaining build time")) Accelerate(h, pending, upgrade, false);
                    if (OptionsGui.Button("Complete construction now")) Accelerate(h, pending, upgrade, true);
                    continue;
                }
                int cost = upgrade.Cost, cp = h.AvailableCP;
                GUILayout.Label(name + " • " + Number(cost) + " CP • " + Loc.Text("Build time in days") + " " + Number(upgrade.TimeToBuild));
                var required = h.Upgrades.FirstOrDefault(u => u != null && u != upgrade && u.UpgradeType == upgrade.Prerequisite);
                if (required != null && required.Name != null)
                    GUILayout.Label(Loc.Text("Requires") + " " + required.Name.GetText() + " • " +
                        (h.HasUpgrade(required.UpgradeType) ? Loc.Text("Completed") : Loc.Text("Missing")));
                if (cost < 0 || !h.CanBuyUpgrade(kind) || !OptionsGui.ChoiceButton("Build upgrade", "Build upgrade " + kind)) continue;
                Review(h, "Build upgrade", name, Number(cp) + " CP", Number(cp - cost) + " CP",
                    "Pays the full price and starts native construction. Existing prerequisites apply.",
                    () => h.GetUpgradeInfo(kind) == upgrade && cost == upgrade.Cost && cp == h.AvailableCP && h.CanBuyUpgrade(kind),
                    () =>
                    {
                        h.BuyUpgrade(kind);
                        return Result(h.IsBuildingUpgrade(kind) && h.AvailableCP == cp - cost, name + " • " + Number(h.AvailableCP) + " CP");
                    });
            }
        }

        private static string Duration(StrongholdEvent item)
        {
            if (StrongholdEvent.UsesTurns(item.EventType)) return Loc.Text("Turn") + " " + item.Time.ToString("0");
            return item.Time.ToString("0.##") + " " + Loc.Text("game seconds");
        }

        private static void Accelerate(Stronghold h, StrongholdEvent item, StrongholdUpgrade upgrade, bool immediate)
        {
            var kind = upgrade.UpgradeType;
            float before = item.Time;
            if (!(before >= 1f) || Single.IsInfinity(before) || (!immediate && before < 2f)) return;
            bool Valid()
            {
                return h.GetEvents.Contains(item) && item.EventType == EventType.BuildUpgrade && item.Time == before
                    && item.EventData is Upgrade target && target == kind && h.GetUpgradeInfo(kind) == upgrade && !h.HasUpgrade(kind)
                    && h.GetEvents.Count(e => e.EventType == EventType.BuildUpgrade) == 1 && h.HasUpgrade(upgrade.Prerequisite);
            }
            if (!Valid()) return;
            string name = upgrade.Name.GetText();
            Review(h, immediate ? "Complete construction now" : "Halve remaining build time", name, Duration(item),
                immediate ? Loc.Text("Completed") : (before / 2f).ToString("0.##") + " " + Loc.Text("game seconds"),
                "Changes only this paid construction event. Completion applies its native effects and notifications.", Valid,
                () =>
                {
                    if (!immediate)
                    {
                        item.Time = before / 2f;
                        return Result(item.Time == before / 2f && h.IsBuildingUpgrade(kind), name + " • " + Duration(item));
                    }
                    // Match the native queue contract. The game removes the event
                    // before processing and must never replay an interrupted grant.
                    if (!h.GetEvents.Remove(item)) throw new InvalidOperationException();
                    item.ProcessEvent(GameState.s_playerCharacter, h);
                    return Result(h.HasUpgrade(kind) && !h.IsBuildingUpgrade(kind), name);
                });
        }


        private static void Treasury(Stronghold h)
        {
            Stat(h, true);
            Stat(h, false);
            scoreDetails = OptionsGui.Toggle(scoreDetails, "Show score details");
            if (scoreDetails) ScoreDetails(h);
            int cp = h.AvailableCP, debt = h.Debt;
            GUILayout.Label(Loc.Text("Party funds") + " • " + cp + " CP • " + Loc.Text("Debt") + " " + Number(debt) + " CP");
            GUILayout.Label(Loc.Text("Bonus income per turn") + " • " + Number(Math.Max(0, h.BonusTurnMoney)) + " CP");
            if (debt > 0 && cp > 0 && OptionsGui.Button("Pay down debt"))
            {
                int amount = Math.Min(debt, cp);
                Review(h, "Pay down debt", Loc.Text("Debt"), Number(debt) + " CP", Number(debt - amount) + " CP",
                    "Spend available party funds up to the outstanding debt. Tax timing stays unchanged.",
                    () => debt == h.Debt && cp == h.AvailableCP && h.CanAfford(amount),
                    () =>
                    {
                        h.PaydownDebt(amount);
                        return Result(h.Debt == debt - amount && h.AvailableCP == cp - amount,
                            Loc.Text("Debt") + " " + Number(h.Debt) + " CP • " + Loc.Text("Party funds") + " " + Number(h.AvailableCP) + " CP");
                    });
            }
            foreach (var ev in h.GetEvents.Where(e => e.EventType == EventType.CollectTaxes))
                GUILayout.Label(Loc.Text("Tax collection") + " • " + Duration(ev));
            GUILayout.Label(Loc.Text("The game collects taxes on the listed turns and pays positive bonuses each turn."));
        }

        private static void ScoreDetails(Stronghold h)
        {
            // Completed improvements and hirelings normally contribute to the stored
            // base. Report the remaining balance separately without assigning a cause.
            long p = h.Prestige, s = h.Security;
            void Row(string label, long prestige, long security)
            {
                GUILayout.Label(label + " • " + Loc.Text("Prestige") + " " + prestige.ToString("+0;-0;0") +
                    " • " + Loc.Text("Security") + " " + security.ToString("+0;-0;0"));
                p -= prestige;
                s -= security;
            }
            foreach (var upgrade in h.Upgrades ?? Array.Empty<StrongholdUpgrade>())
                if (upgrade != null && upgrade.Name != null && h.HasUpgrade(upgrade.UpgradeType))
                    Row(upgrade.Name.GetText(), upgrade.PrestigeAdjustment, upgrade.SecurityAdjustment);
            foreach (var person in StrongholdHooks.Roster(h))
                if (h.HasHireling(person)) Row(person.Name, person.PrestigeAdjustment, person.SecurityAdjustment);
            Row(Loc.Text("Other base adjustments"), p, s);
            p = (long)h.GetPrestige() - h.Prestige;
            s = (long)h.GetSecurity() - h.Security;
            foreach (var visitor in h.GetVisitors)
                if (visitor != null) Row(Loc.Text("Visiting") + " • " + visitor.Name,
                    visitor.GetPrestigeAdjustment(), visitor.GetSecurityAdjustment());
            if (p != 0 || s != 0) Row(Loc.Text("Unexplained"), p, s);
        }

        private static void Stat(Stronghold h, bool prestige)
        {
            int Base() { return prestige ? h.Prestige : h.Security; }
            int Total() { return prestige ? h.GetPrestige() : h.GetSecurity(); }
            int value = Base(), total = Total();
            string name = prestige ? Loc.Text("Prestige") : Loc.Text("Security");
            int ceiling = (h.Upgrades ?? Array.Empty<StrongholdUpgrade>()).Where(u => u != null)
                .Sum(u => Math.Max(0, prestige ? u.PrestigeAdjustment : u.SecurityAdjustment))
                + StrongholdHooks.Roster(h).Sum(x => Math.Max(0, prestige ? x.PrestigeAdjustment : x.SecurityAdjustment));
            GUILayout.Label(name + " • " + Loc.Text("Base") + " " + Number(value) + " • " + Loc.Text("Total") + " " + Number(total));
            GUILayout.BeginHorizontal();
            foreach (int delta in new[] { -1, 1 })
            {
                int next = value + delta;
                if (next < 0 || next > ceiling || !OptionsGui.ChoiceButton(delta < 0 ? "−1" : "+1", name + " " + delta)) continue;
                Review(h, "Adjust base value", name, Number(value), Number(next),
                    "Changes the saved base score. Visitor bonuses remain separate. Taxes and future events can change.",
                    () => Base() == value && Total() == total,
                    () =>
                    {
                        if (prestige) Scripts.AdjustPrestige(delta); else Scripts.AdjustSecurity(delta);
                        return Result(Base() == next && Total() == total + delta, name + " " + Number(Base()) + " • " + Loc.Text("Total") + " " + Number(Total()));
                    });
            }
            GUILayout.EndHorizontal();
        }

        private static void Prisoners(Stronghold h)
        {
            if (!h.CanAddPrisoner()) { GUILayout.Label(Loc.Text("Build the dungeons to manage prisoners.")); return; }
            var list = h.GetPrisoners();
            GUILayout.Label(Loc.Text("Prisoners") + " • " + list.Count);
            GUILayout.Label(Loc.Text("Capture remains an authored story choice. Prisoner requests must be resolved first."));
            for (int index = 0; index < list.Count; index++)
            {
                var prisoner = list[index];
                if (prisoner == null || prisoner.PrisonerName == null) continue;
                string label = h.PrisonerName(index);
                GUILayout.Label(label);
                bool Valid()
                {
                    return h.CanAddPrisoner() && h.GetPrisoners().Contains(prisoner)
                        && !String.IsNullOrWhiteSpace(label) && h.GetPrisoners().All(p => p != null && p.PrisonerName != null)
                        && h.GetPrisoners().Count(p => p.PrisonerName.GetHashCode() == label.GetHashCode()) == 1
                        && h.HasPrisoner(prisoner.PrisonerName) && !String.IsNullOrWhiteSpace(prisoner.GlobalVariableName)
                        && GlobalVariables.Instance.GetVariable(prisoner.GlobalVariableName) == 1
                        && h.GetPrisoners().Count(p => p.GlobalVariableName == prisoner.GlobalVariableName) == 1
                        && !h.GetVisitors.Any(v => v.VisitorType == StrongholdVisitor.Type.PrisonerRequest);
                }
                if (!Valid() || !OptionsGui.ChoiceButton("Release prisoner", "Release prisoner " + index)) continue;
                int count = list.Count;
                Review(h, "Release prisoner", label, Loc.Text("Imprisoned"), Loc.Text("Released"),
                    "Removes the prisoner and clears their imprisonment flag. Related story choices may change.",
                    () => count == h.PrisonerCount() && Valid(),
                    () =>
                    {
                        h.RemovePrisoner(prisoner.PrisonerName);
                        return Result(h.PrisonerCount() == count - 1 && !h.HasPrisoner(prisoner.PrisonerName)
                            && GlobalVariables.Instance.GetVariable(prisoner.GlobalVariableName) == 0, label);
                    });
            }
        }

        private static string EventName(EventType type)
        {
            switch (type)
            {
                case EventType.CollectTaxes: return Loc.Text("Tax collection");
                case EventType.SpawnAdventure: return Loc.Text("Adventure offer");
                case EventType.BuildUpgrade: return Loc.Text("Construction");
                case EventType.SpawnIngredients: return Loc.Text("Ingredients");
                case EventType.PayHirelings: return Loc.Text("Payroll");
                case EventType.RandomEvent: return Loc.Text("Random event");
                case EventType.Kidnapped: return Loc.Text("Kidnapping");
                case EventType.Escorting: return Loc.Text("Escort");
                case EventType.SupplicantEffectsWearOff: return Loc.Text("Supplicant effects expire");
                case EventType.Attack: return Loc.Text("Pending attack");
                case EventType.VisitorKilled: return Loc.Text("Visitor death");
                default: return type.ToString();
            }
        }

        private static void Events(Stronghold h)
        {
            GUILayout.Label(Loc.Text("The game processes earned stronghold turns automatically, even while paused."));
            GUILayout.Label(Loc.Text("Queued turns") + " • " + Number(h.AvailableTurns));
            GUILayout.Label(Loc.Text("Turn numbers show when events are due. Timers show the remaining game seconds."));
            var pendingTurns = h.GetEvents.Where(e => e != null && StrongholdEvent.UsesTurns(e.EventType)).OrderBy(e => e.Time).ToArray();
            if (pendingTurns.Length != 0)
            {
                float next = pendingTurns[0].Time;
                int due = pendingTurns.Count(e => e.Time <= h.CurrentTurn + h.AvailableTurns);
                GUILayout.Label("Current turn   " + h.CurrentTurn + "    •    Due by the end of queued turns   " + due);
                GUILayout.Label("Next due   " + Duration(pendingTurns[0]) + "    •    " +
                    pendingTurns.Count(e => e.Time == next) + " scheduled. Native priorities remain in effect.");
            }
            foreach (var item in h.GetEvents) if (item != null) GUILayout.Label(EventName(item.EventType) + " • " + Duration(item));
            GUILayout.Label(Loc.Text("While away from Caed Nua, resolve attacks under Defense. Manage paid projects under Construction."));
        }
    }
}
