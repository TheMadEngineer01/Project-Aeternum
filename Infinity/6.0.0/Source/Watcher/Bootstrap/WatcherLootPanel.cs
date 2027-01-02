#if !INFINITY_UMM
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NewIEMod
{
    // Reuse the installed item index and ordinary inventory-order policy. Nothing
    // in a rule is a path, an item instance or an instruction to create an asset.
    internal static partial class PartyEditor
    {
        internal static Item LootDefinition(string id, out LootChoice choice, bool placementOnly = false)
        {
            choice = null;
            CatalogEntry row;
            var item = FindPrefab(id, out row);
            if (!item || (item.Unique && (!placementOnly || !(item is Equippable))) ||
                !OrderEligible(row, item, item.Unique, "") || !item.DisplayName.IsValidString) return null;
            choice = new LootChoice { Id = row.Id, Category = row.Category, Title = item.DisplayName.StringID,
                Description = item.DescriptionText.StringID, Quantity = 1, Unique = item.Unique };
            return item;
        }

        internal static void LootCatalog()
        {
            AdvanceCatalog();
            if (scan == null || !scan.Complete || !scan.Rows.IsEmpty)
                GUILayout.Label("Reading installed items. Search again as more definitions become available.");
        }
        internal static KeyValuePair<string,string>[] LootMatches(string text)
        {
            return Catalog.Where(x => !ProtectedDefinition(x) && x.Matches(text.Trim(), false))
                .OrderBy(x => x.Id, StringComparer.OrdinalIgnoreCase)
                .Select(x => new KeyValuePair<string,string>(x.Id,
                    String.IsNullOrEmpty(x.Display) ? x.Words : x.Display + "  /  " + x.Words)).ToArray();
        }
    }

    internal static partial class WatcherLoot
    {
        sealed class Location
        {
            internal Container Pile;
            internal Loot Source;
            internal LootRule Stamp;
            internal string Label;
            internal bool Future;
        }
        static bool expanded, review, reset;
        static int load, scene, actor, page, sitePage;
        static Guid session;
        static string save, query = "";
        static Location selected;
        static readonly List<Location> locations = new List<Location>();
        static readonly List<LootChoice> choices = new List<LootChoice>();
        static readonly List<string> labels = new List<string>();
        static KeyValuePair<string,string>[] matches;
        static bool replace;

        static void ClearEditor()
        {
            selected = null; edit=removal=null; imported=null; bulk=false;
            placement = queued = null;
            locations.Clear();
            choices.Clear();
            labels.Clear();
            matches = null;
            query = "";
            review = reset = replace = false;
            page = sitePage = 0;
        }
        static bool SameSession()
        {
            return Live() && scene == SceneManager.GetActiveScene().handle && load == GameState.NumSceneLoads &&
                GameState.LoadedFileName == save && GameState.s_playerCharacter.SessionID == session &&
                GameState.s_playerCharacter.GetInstanceID() == actor;
        }
        static void Scan()
        {
            ClearEditor();
            if (!Live()) return;
            var current = SceneManager.GetActiveScene();
            load = GameState.NumSceneLoads;
            session = GameState.s_playerCharacter.SessionID;
            actor = GameState.s_playerCharacter.GetInstanceID();
            scene = current.handle;
            save = GameState.LoadedFileName;
            var all = UnityEngine.Object.FindObjectsOfType<Container>();
            var distinct = new HashSet<Guid>(all.GroupBy(Identity).Where(g => g.Key != Guid.Empty &&
                g.Count() == 1).Select(g => g.Key));
            foreach (var pile in all)
            {
                if (!Candidate(pile)) continue;
                Guid key = Identity(pile);
                var source = pile.GetComponent<Loot>();
                var point = pile.transform.position;
                float distance = (point - GameState.s_playerCharacter.transform.position).magnitude;
                locations.Add(new Location { Pile = pile, Source = source,
                    Future = distinct.Contains(key) && Safe(pile, source, false),
                    Label = pile.name + "   " + distance.ToString("0.0") + " m   X " +
                        point.x.ToString("0.0") + "   Z " + point.z.ToString("0.0") + "   " +
                        (pile.HasInteracted ? "Visited" : "Unopened") + (pile.IsEmpty ? "   Empty" : "") +
                        "   #" + pile.GetInstanceID(),
                    Stamp = new LootRule { Map = current.name, ObjectName = pile.name,
                        ContainerId = key.ToString("D"), ListName = source && source.LootList ? source.LootList.name : "" } });
            }
            locations.Sort((a,b) => String.CompareOrdinal(a.Label,b.Label));
            status = locations.Count == 0 ? "No eligible visible or visited container on the current map." :
                "Choose a container. Scanning does not open it or roll loot.";
        }
        static bool Current(Location location)
        {
            return location != null && location.Future && SameSession() && Safe(location.Pile, location.Source, false) &&
                Matches(location.Stamp, location.Pile, location.Source);
        }

        internal static void Rollback(LootPreferences restore)
        {
            if (restore!=null && Preferences!=restore) Commit(restore);
        }
        static void Commit(LootPreferences next)
        {
            if (!WatcherLootPolicy.Valid(next) || !ModMain.Active) { status = "Rule limit or identity check failed."; return; }
            var old = Preferences;
            try
            {
                ApplyPreferences(next);
                if (next.Enabled && !active) { ApplyPreferences(old); return; }
                ModMain.Preferences.ContainerLoot = next;
                ClearEditor();
                status = "Updated. Use Save preferences to keep this change after restarting.";
            }
            catch
            {
                ApplyPreferences(old);
                throw;
            }
        }
        static bool CanReplace()
        {
            List<object> guaranteed;
            List<WatcherLootPolicy.Roll> pool;
            return DirectPool(selected.Source.LootList, out guaranteed, out pool);
        }
        static void Confirm(bool apply)
        {
            if (!Current(selected)) { ClearEditor(); status = "The selection changed. Scan again."; return; }
            var stamp = selected.Stamp;
            var rule = new LootRule { Map = stamp.Map, ContainerId = stamp.ContainerId, ListName = stamp.ListName,
                ObjectName = stamp.ObjectName, Replace = replace, Drops = choices.ToArray() };
            var next = WatcherLootPolicy.One(Preferences,rule,true);
            if (!WatcherLootPolicy.Valid(next) || Resolve(rule) == null || (replace && !CanReplace()) ||
                !RoomForMinimums(rule))
            {
                review = false;
                status = "Check the 32-rule limit, container capacity and selected items. Replacement needs a plain weighted pool. Try keeping native drops.";
                return;
            }
            if (apply && review) Commit(next);
            else { review = true; status = "Review the rule below. Nothing has been added."; }
        }

        static void DrawDraft()
        {
            if (!CurrentChest(selected)) { ClearEditor(); status = "The selection changed. Scan again."; return; }
            GUILayout.Label(selected.Label + "   /   " + (String.IsNullOrEmpty(selected.Stamp.ListName) ? "Static" : selected.Stamp.ListName));
            if (placement != null) { DrawPlacement(); return; }
            if (choices.Count>0) PreviewContents();
            if (review)
            {
                GUILayout.Label(replace ? "Replace one ordinary random result. Keep all guaranteed drops." :
                    "Keep all native drops. Add only what is missing.");
                GUILayout.Label("First opening only. These minimum totals include existing and retained copies.");
                for (int i = 0; i < choices.Count; ++i) GUILayout.Label(choices[i].Quantity + " × " + labels[i]);
                GUILayout.Label("Only this container rule changes. It applies on eligible unopened copies across matching saves. Keep a separate save before opening.");
                if (OptionsGui.Button("Confirm and enable this rule")) { Confirm(true); return; }
                if (OptionsGui.Button("Back to draft")) review = false;
                return;
            }
            GUILayout.Label("Choose up to four items. Adjust quantities from 1 to 10.");
            for (int i = 0; i < choices.Count; ++i)
            {
                var row = choices[i];
                GUILayout.Label(labels[i] + "   × " + row.Quantity);
                GUILayout.BeginHorizontal();
                bool remove;
                try
                {
                    if (OptionsGui.Button("Less " + (i + 1))) row.Quantity = Math.Max(1, row.Quantity - 1);
                    if (OptionsGui.Button("More " + (i + 1))) row.Quantity = Math.Min(WatcherLootPolicy.MaximumCopies, row.Quantity + 1);
                    remove = OptionsGui.Button("Remove " + (i + 1));
                }
                finally { GUILayout.EndHorizontal(); }
                if (remove) { choices.RemoveAt(i); labels.RemoveAt(i); return; }
            }
            if (choices.Count > 0)
            {
                GUILayout.Label("Place now adds the selected quantities once. Existing copies stay in the chest.");
                if (OptionsGui.Button("Preview placement now")) { ReviewPlacement(); return; }
                if (choices.Any(x => x.Unique))
                    GUILayout.Label("Unique gear is available for one-time placement only. Another copy may already exist.");
                else if (selected.Future)
                {
                    GUILayout.Label("First opening instead sets minimum totals on eligible matching saves.");
                    replace = OptionsGui.Toggle(replace, "Replace the ordinary random drop (simple tables only)");
                    if (OptionsGui.Button("Preview first-opening rule")) { Confirm(false); return; }
                }
            }
            if (choices.Count >= WatcherLootPolicy.MaximumDrops) return;
            PartyEditor.LootCatalog();
            GUILayout.Label("Search installed names, item types or prefab names. Special items are excluded on selection.");
            string value = OptionsGui.PathField("container.loot.query", query) ?? "";
            if (value.Length > 80) value = value.Substring(0,80);
            if (value != query) { query = value; matches = null; page = 0; }
            if (OptionsGui.Button("Search installed items")) { matches = PartyEditor.LootMatches(query); page = 0; }
            if (matches == null) return;
            GUILayout.Label(matches.Length + " matches. Search again as names finish indexing.");
            if (page > 0 && OptionsGui.Button("Previous items")) --page;
            if ((page + 1) * 6 < matches.Length && OptionsGui.Button("Next items")) ++page;
            foreach (var row in matches.Skip(page * 6).Take(6))
            {
                if (!OptionsGui.Button(row.Value)) continue;
                LootChoice item;
                var prefab = PartyEditor.LootDefinition(row.Key, out item, true);
                if (!prefab) status = "This item is protected or could not be verified. Choose another.";
                else if (choices.Any(x => x.Id == item.Id)) status = "Already selected. Adjust its amount above.";
                else { choices.Add(item); labels.Add((item.Unique ? "Unique   " : "") + prefab.Name + "  /  " + item.Id); status = "Added to draft."; }
                break;
            }
        }

        internal static void Draw()
        {
            try { DrawPanel(); }
            catch (ExitGUIException) { throw; }
            catch (Exception error)
            {
                ClearEditor();
                status = "Could not inspect that selection. Nothing was opened.";
                ModMain.FeatureError("container loot panel", error);
            }
        }

        static void DrawPanel()
        {
            if (OptionsGui.Button("Custom container loot")) { expanded = !expanded; ClearEditor(); }
            if (!expanded) return;
            if (!ModMain.Active) { GUILayout.Label("Enable IE Mod before setting up container rules."); return; }
            var prefs = Preferences;
            bool valid = WatcherLootPolicy.Valid(prefs);
            GUILayout.Label(!valid ? "Invalid rules are suspended. Reset to start over." :
                "Configured rules   " + prefs.Rules.Length + " / 32   " + (active ? "Enabled" : "Disabled"));
            if (!String.IsNullOrEmpty(status)) GUILayout.Label(status);
            if (reset)
            {
                GUILayout.Label("Clear all container rules? Already generated items remain in the game.");
                if (OptionsGui.Button("Confirm reset of all loot rules")) { Commit(new LootPreferences()); return; }
                if (OptionsGui.Button("Keep rules")) reset = false;
                return;
            }
            if (!valid || prefs.Rules.Length > 0)
            {
                if (OptionsGui.Button("Reset all container rules")) { ClearEditor(); reset = true; return; }
                if (!valid) return;
            }
            if (selected==null) Rules(prefs);
            if (!String.IsNullOrEmpty(recovery))
            { GUILayout.Label(recovery); return; }
            if (!Live())
            {
                if (selected != null || locations.Count > 0) ClearEditor();
                GUILayout.Label("Load a non-Trial of Iron game. Use Options while exploring outside combat.");
                return;
            }
            if (locations.Count != 0 && !SameSession()) ClearEditor();
            GUILayout.Label("Current map   " + SceneManager.GetActiveScene().name);
            if (OptionsGui.Button("Scan current map for containers")) { Scan(); return; }
            if (selected != null)
            {
                if (OptionsGui.Button("Cancel container draft")) { ClearEditor(); return; }
                DrawDraft();
                return;
            }
            if (sitePage > 0 && OptionsGui.Button("Previous containers")) --sitePage;
            if ((sitePage + 1) * 6 < locations.Count && OptionsGui.Button("Next containers")) ++sitePage;
            foreach (var place in locations.Skip(sitePage * 6).Take(6))
            {
                if (!OptionsGui.Button(place.Label)) continue;
                if (CurrentChest(place)) { selected = place; status = place.Future ?
                    "Place now or create a first-opening rule." : "One-time placement only. No saved rule or automatic refill."; }
                else { ClearEditor(); status = "Container changed. Scan again."; }
                if (selected!=null) CopyDraft(place);
                return;
            }
        }
    }
}
#endif
