using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WorldEditor
    {
        private static readonly string[] WorldTabs = { "Reputation", "Team relationships", "Destinations" };
        private static readonly string[] JournalTabs = { "Quests", "Global variables" };
        private static readonly string[] Axes = { "Positive", "Negative" };
        private static readonly string[] Relationships = { "Neutral", "Hostile", "Friendly" };
        private static readonly Reputation.ChangeStrength[] Strengths = {
            Reputation.ChangeStrength.VeryMinor, Reputation.ChangeStrength.Minor, Reputation.ChangeStrength.Average,
            Reputation.ChangeStrength.Major, Reputation.ChangeStrength.VeryMajor
        };

        private static readonly Finder<Reputation> Factions = new Finder<Reputation>();
        private static readonly Finder<Team> Teams = new Finder<Team>();
        private static readonly Finder<MapData> Maps = new Finder<MapData>();
        private static readonly Finder<Quest> Quests = new Finder<Quest>();
        private static readonly Finder<string> Globals = new Finder<string>();
        private static int worldTab, journalTab, rankStep, axis, relation;

        internal static void Reset()
        {
            Factions.Clear();
            Teams.Clear();
            Maps.Clear();
            Quests.Clear();
            Globals.Clear();
            ResetTravel();
            globalText = String.Empty;
            globalName = null;
            showConditions = showCompleted = advanced = globalSpoilers = false;
            objectiveSearch = "";
            worldTab = journalTab = rankStep = axis = relation = 0;
        }

        // Queue the exact native object, not the first matching display label.
        internal static bool OpenQuest(Quest quest)
        {
            var manager = QuestManager.Instance;
            if (!manager || !QuestManager.IsInitialized || !quest || quest.QuestData == null) return false;
            bool completed = manager.GetCompletedQuestList().Contains(quest);
            if (!completed && !manager.GetActiveQuestList().Contains(quest)) return false;
            journalTab = 0;
            showCompleted = completed;
            showConditions = false;
            Quests.Focus(manager, quest);
            return true;
        }

        internal static bool OpenGlobal(string key)
        {
            var globals = GlobalVariables.Instance;
            if (!globals || !globals.IsValid(key) || !QuestManager.Instance || !QuestManager.IsInitialized) return false;
            advanced = true;
            journalTab = 1;
            globalName = null;
            globalText = String.Empty;
            Globals.Focus(globals, key);
            return true;
        }

        internal static bool OpenMap(MapData map)
        {
            var world = WorldMap.Instance;
            var icons = UIWorldMapManager.Instance;
            if (route != null || !world || !icons || !Visible(map) || world.LoadedMaps == null ||
                !world.LoadedMaps.Contains(map) || !GameState.Instance || GameState.Instance.CurrentMap == null ||
                !icons.GetAllIcons().Any(i => i && String.IsNullOrEmpty(i.VirtualForTag) &&
                    ReferenceEquals(i.GetData(), map))) return false;
            worldTab = 2;
            Maps.Focus(world, map);
            return true;
        }

        internal static void DrawWorld()
        {
            worldTab = OptionsGui.SelectionGrid("World", worldTab, WorldTabs, WorldTabs.Length);
            if (!Ready()) return;
            if (worldTab == 0) DrawReputation();
            else if (worldTab == 1) DrawRelationships();
            else DrawDestinations();
        }

        internal static void DrawJournal()
        {
            JournalNavigation();
            if (advanced) journalTab = OptionsGui.SelectionGrid("Journal", journalTab, JournalTabs, JournalTabs.Length);
            if (!Ready()) return;
            if (!QuestManager.Instance || !QuestManager.IsInitialized) { Unavailable(); return; }
            if (journalTab == 0) DrawQuests(QuestManager.Instance);
            else DrawGlobals(QuestManager.Instance);
        }

        private static bool Ready()
        {
            if (GameState.Instance && GameState.s_playerCharacter && !GameState.IsLoading && GameState.IsInGameSession)
                return true;
            GUILayout.Label(Loc.Get("ui.load-a-game-and-wait-for-loading-to-finish-before-using-th"));
            return false;
        }

        private static void Unavailable()
        {
            GUILayout.Label(Loc.Text("Native data unavailable. Refresh after loading or changing areas."));
        }

        private static string Mismatch()
        {
            return Loc.Text("Native readback differs from the review. Check the journal or reload your separate save.");
        }

        // Only cache search results. Values, permissions and selected identities are checked against
        // the live managers again at review and commit. A new owner always drops the old selection.
        private sealed class Finder<T> where T : class
        {
            private const int Size = 6;
            private object owner;
            private string locale, filter = String.Empty;
            private int page;
            private List<KeyValuePair<string, T>> rows, matches;
            internal T Selected { get; private set; }
            private T requested;

            internal void Focus(object source, T value)
            {
                Clear();
                owner = source;
                locale = Loc.Language;
                requested = value;
            }

            internal void Clear()
            {
                requested = null;
                owner = null;
                rows = matches = null;
                filter = String.Empty;
                page = 0;
                Selected = null;
            }

            internal T Draw(object source, Func<IEnumerable<T>> list, Func<T, string> label)
            {
                if (!ReferenceEquals(owner, source) || locale != Loc.Language)
                {
                    Clear();
                    owner = source;
                    locale = Loc.Language;
                }
                GUILayout.Label(Loc.Text("Search by name or native ID"));
                GUILayout.BeginHorizontal();
                string query = OptionsGui.PathField("Search by name or native ID", filter, GUILayout.MinWidth(120f)) ?? String.Empty;
                if (OptionsGui.Button("Refresh list", GUILayout.Width(140f))) rows = null;
                GUILayout.EndHorizontal();
                if (query.Length > 128) query = query.Substring(0, 128);
                if (rows == null || query != filter)
                {
                    Selected = null;
                    page = 0;
                    filter = query;
                    if (rows == null)
                        rows = list().Select(entry => new KeyValuePair<string, T>(label(entry), entry))
                            .OrderBy(entry => entry.Key, StringComparer.OrdinalIgnoreCase).ToList();
                    string term = filter.Trim();
                    matches = rows.Where(entry => entry.Key.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                }
                if (requested != null)
                {
                    int index = matches.FindIndex(row => EqualityComparer<T>.Default.Equals(row.Value, requested));
                    requested = null;
                    if (index < 0) Toolkit.Status(Loc.Text("Target unavailable. Refresh the search."));
                    else
                    {
                        Selected = matches[index].Value;
                        page = index / Size * Size;
                    }
                }
                if (matches.Count == 0)
                {
                    GUILayout.Label(Loc.Text("No matching entries."));
                    return null;
                }
                for (int i = page; i < Math.Min(page + Size, matches.Count); i++)
                {
                    var row = matches[i];
                    if (OptionsGui.Button((ReferenceEquals(row.Value, Selected) ? "✓ " : "") + row.Key))
                        Selected = row.Value;
                }
                if (matches.Count > Size)
                {
                    GUILayout.BeginHorizontal();
                    int next = page;
                    if (OptionsGui.Button("Previous page") && page > 0) next -= Size;
                    GUILayout.Label((page + 1) + "–" + Math.Min(page + Size, matches.Count) + " / " + matches.Count);
                    if (OptionsGui.Button("Next page") && page + Size < matches.Count) next += Size;
                    GUILayout.EndHorizontal();
                    if (next != page) { page = next; Selected = null; }
                }
                return Selected;
            }
        }

        private static void DrawReputation()
        {
            GUILayout.Label("Faction reputation and team relations are separate from personal disposition.");
            GUILayout.Label("Adding negative points increases bad reputation. Positive points do not erase them.");
            if (OptionsGui.Button("Watcher disposition")) BepInExOptions.RequestCategory("Disposition");
            var manager = ReputationManager.Instance;
            if (!manager || manager.Factions == null) { Unavailable(); return; }
            var faction = Factions.Draw(manager, () => manager.Factions.Where(f => f != null && f.FactionID != FactionName.None),
                f => manager.GetFactionName(f.FactionID) + "  ·  " + f.FactionID);
            if (faction == null) return;
            var id = faction.FactionID;
            if (!ReferenceEquals(manager.GetReputation(id), faction)) { Unavailable(); return; }
            int positive = faction.Positive, negative = faction.Negative;
            string name = manager.GetFactionName(id) + "  ·  " + id;
            GUILayout.Label(name + "  ·  " + ReputationText(positive, negative));
            axis = OptionsGui.SelectionGrid("Reputation", axis, Axes, 2);
            var selected = axis == 0 ? Reputation.Axis.Positive : Reputation.Axis.Negative;
            rankStep = OptionsGui.SelectionGrid("Reputation points", rankStep, new[] { "+1", "+2", "+4", "+6", "+8" }, 5);
            if (OptionsGui.Button("Review reputation change"))
                ReviewReputation(manager, faction, selected, Strengths[rankStep]);
        }

        private static void ReviewReputation(ReputationManager manager, Reputation faction,
            Reputation.Axis selected, Reputation.ChangeStrength strength)
        {
            if (!manager || faction == null || faction.FactionID == FactionName.None ||
                !ReferenceEquals(manager.GetReputation(faction.FactionID), faction) ||
                (selected != Reputation.Axis.Positive && selected != Reputation.Axis.Negative) ||
                Array.IndexOf(Strengths, strength) < 0) return;
            var id = faction.FactionID;
            string name = manager.GetFactionName(id) + "  ·  " + id;
            int positive = faction.Positive, negative = faction.Negative;
            int amount = (int)strength;
            if (positive < 0 || negative < 0 || positive > Int32.MaxValue - amount || negative > Int32.MaxValue - amount)
            {
                Toolkit.Status(Loc.Text("Reputation value is outside the supported range."));
                return;
            }
            int good = positive + (selected == Reputation.Axis.Positive ? amount : 0);
            int bad = negative + (selected == Reputation.Axis.Negative ? amount : 0);
            Toolkit.Review(Loc.Text("Reputation"), name, ReputationText(positive, negative), ReputationText(good, bad),
                Loc.Text("Changes one reputation track. Titles, dialogue and faction reactions may change."),
                () => manager && manager == ReputationManager.Instance && Factions.Selected == faction &&
                    faction.FactionID == id && ReferenceEquals(manager.GetReputation(id), faction) &&
                    faction.Positive == positive && faction.Negative == negative,
                () => {
                    bool added = manager.AddReputation(faction, selected, strength);
                    return (added && faction.Positive == good && faction.Negative == bad ? name : "Reputation change unverified for " + name + ". Read back") +
                        "  ·  " + ReputationText(faction.Positive, faction.Negative);
                });
        }

        private static string ReputationText(int good, int bad)
        {
            return Loc.Text("Positive") + " " + good + "  /  " + Loc.Text("Negative") + " " + bad;
        }

        private static bool Registered(Team team, string tag)
        {
            return team && !String.IsNullOrWhiteSpace(tag) && Team.LoadedTeams != null &&
                team.ScriptTag == tag && Team.GetTeamByTag(tag) == team;
        }

        private static string RelationshipText(Faction.Relationship value)
        {
            return (int)value < 0 || (int)value >= Relationships.Length ? "Unknown (" + (int)value + ")" : Loc.Text(Relationships[(int)value]);
        }

        private static string RelationshipSummary(Team team, Team player)
        {
            var label = Loc.Text("Player");
            return team.ScriptTag + " → " + label + "  " + RelationshipText(team.GetRelationship(player)) +
                "  /  " + label + " → " + team.ScriptTag + "  " + RelationshipText(player.GetRelationship(team));
        }

        private static void DrawRelationships()
        {
            var loaded = Team.LoadedTeams;
            var player = loaded == null ? null : Team.GetTeamByTag("player");
            if (!Registered(player, "player")) { Unavailable(); return; }
            GUILayout.Label(Loc.Text("Loaded teams set attitudes toward the party. Companion approval is separate."));
            var team = Teams.Draw(loaded, () => loaded.Values.Where(t => t && t != player && Registered(t, t.ScriptTag)),
                t => t.GameFaction == FactionName.None ? t.ScriptTag : t.ScriptTag + "  ·  " + t.GameFaction);
            if (!team) return;
            if (!Registered(team, team.ScriptTag) || team == player ||
                !Enum.IsDefined(typeof(Faction.Relationship), team.GetRelationship(player)) ||
                !Enum.IsDefined(typeof(Faction.Relationship), player.GetRelationship(team)))
            { Unavailable(); return; }
            GUILayout.Label(RelationshipSummary(team, player));
            relation = OptionsGui.SelectionGrid("Team relationships", relation, Relationships, 3);
            var proposed = (Faction.Relationship)relation;
            if (OptionsGui.Button("Review mutual relationship")) ReviewRelationship(player, team, proposed);
        }

        private static void ReviewRelationship(Team player, Team team, Faction.Relationship proposed)
        {
            if (!Registered(player, "player") || !team || team == player || !Registered(team, team.ScriptTag) ||
                Teams.Selected != team || !Enum.IsDefined(typeof(Faction.Relationship), proposed)) return;
            var tag = team.ScriptTag;
            var toPlayer = team.GetRelationship(player);
            var toTeam = player.GetRelationship(team);
            if (!Enum.IsDefined(typeof(Faction.Relationship), toPlayer) || !Enum.IsDefined(typeof(Faction.Relationship), toTeam)) return;
            string playerLabel = Loc.Text("Player");
            string before = RelationshipSummary(team, player);
            if (toPlayer == proposed && toTeam == proposed) { Toolkit.Status(Loc.Text("No change requested.")); return; }
            Toolkit.Review(Loc.Text("Team relationships"), tag, before, tag + " ↔ " + playerLabel + "  " + RelationshipText(proposed),
                Loc.Text("Both teams change. Hostility may start combat or block quests. Individual overrides can still apply."),
                () => Registered(player, "player") && Registered(team, tag) && Teams.Selected == team &&
                    player.GetRelationship(team) == toTeam && team.GetRelationship(player) == toPlayer,
                () => {
                    team.SetRelationship(player, proposed, true);
                    return team.GetRelationship(player) == proposed && player.GetRelationship(team) == proposed
                        ? tag + " ↔ " + playerLabel + "  " + RelationshipText(proposed) : "Team relationship change unverified. Read back   ·   " + RelationshipSummary(team,player);
                });
        }
    }
}
