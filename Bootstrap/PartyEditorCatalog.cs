using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Threading;
using System.IO;
using System.Linq;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private sealed class CatalogEntry
        {
            internal string Id, Words, Category, MainAsset, Display;
            internal bool Equipment;

            internal bool Matches(string query, bool equipmentOnly)
            {
                return (!equipmentOnly || Equipment) && (Contains(Id, query) || Contains(Category, query) ||
                    Contains(Display, query) || Contains(Words, query));
            }
        }

        private const int MaxSidecars = 8192;
        private static string BundleDirectory { get { return Path.Combine(Application.dataPath, GameResources.ObjectBundlePath); } }
        private static readonly Dictionary<string, CatalogEntry> ById = new Dictionary<string, CatalogEntry>(StringComparer.OrdinalIgnoreCase);
        private static readonly List<CatalogEntry> Catalog = new List<CatalogEntry>();
        private static readonly List<CatalogEntry> Results = new List<CatalogEntry>();
        private static MetadataScan scan;
        private static int names, missingNames, lastFrame = -1;
        private static string locale, itemSearch = "", quantity = "1";
        private static int itemPage;
        private static bool indexNames = true, equipmentOnly, showSources, refresh;
        private static CatalogEntry selected;
        private static Item selectedPrefab;
        private static string[] sceneSources;

        private static void ResetItems()
        {
            selected = null;
            selectedPrefab = null;
            sceneSources = null;
            itemSearch = "";
            quantity = "1";
            itemPage = 0;
            showSources = equipmentOnly = false;
            refresh = true;
            // No Unity objects cross threads. Cancel unfinished work and disconnect its queue.
            if (scan != null && (!scan.Complete || !scan.Rows.IsEmpty))
            {
                scan.Cancelled = true;
                scan = null;
            }
        }

        private static bool ValidId(string value)
        {
            return !string.IsNullOrWhiteSpace(value) && value.Length <= 150 && value.Trim() == value &&
                value.All(c => c == '_' || c == '-' || c == ' ' || (c >= 'a' && c <= 'z') ||
                    (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'));
        }

        private static bool IsEquipment(string category)
        {
            switch (category.ToLowerInvariant())
            {
                case "armor": case "weapons_shields": case "cape": case "feet": case "hand":
                case "head": case "neck": case "rings": case "waist": case "grimoires":
                    return true;
                default: return false;
            }
        }

        private static CatalogEntry ReadEntry(string directory, string key)
        {
            if (!ValidId(key)) return null;
            string asset;
            using (var stream = ConfinedFile.OpenRead(directory, key + ".mainasset"))
            {
                if (stream.Length < 1 || stream.Length > 1024) return null;
                using (var reader = new StreamReader(stream)) asset = reader.ReadLine();
            }
            if (string.IsNullOrEmpty(asset)) return null;
            const string prefix = "Assets/Data/Prefabs/Items/";
            var path = asset.Replace('\\', '/');
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ||
                !path.EndsWith(".prefab", StringComparison.OrdinalIgnoreCase)) return null;
            string[] parts = path.Substring(prefix.Length).Split('/');
            if (parts.Length < 2 || parts.Length > 10 || parts[0].StartsWith("_", StringComparison.Ordinal) ||
                parts.Take(parts.Length - 1).Any(part => !ValidId(part))) return null;
            string id = Path.GetFileNameWithoutExtension(path);
            if (!string.Equals(id, key, StringComparison.OrdinalIgnoreCase)) return null;
            return new CatalogEntry { Id = id, Words = id.Replace('_', ' '), MainAsset = asset, Category = string.Join("/", parts.Take(parts.Length - 1)),
                Equipment = IsEquipment(parts[0]) };
        }

        private static bool BundleReadable(CatalogEntry entry)
        {
            using (var stream = ConfinedFile.OpenRead(BundleDirectory, entry.Id))
                return stream.Length > 0 && stream.Length <= 32 * 1024 * 1024;
        }

        private static bool ContentAvailable(CatalogEntry entry)
        {
            var active = ProductConfiguration.ActivePackage;
            string value = entry.Category + "/" + entry.Id;
            return (!Contains(value, "PX1") || (active & ProductConfiguration.Package.Expansion1) != 0) &&
                (!Contains(value, "PX2") || (active & ProductConfiguration.Package.Expansion2) != 0) &&
                (!Contains(value, "PX4") || (active & ProductConfiguration.Package.Expansion4) != 0);
        }

        // Unsupported creature-only assets sometimes have no display string. Keep their
        // diagnostic ID searchable without presenting the game's missing-string marker.
        private static string NativeText(string text)
        {
            return string.IsNullOrWhiteSpace(text) || text.StartsWith("*Missing ", StringComparison.Ordinal) ? null : text;
        }

        private static string NativeLabel(DatabaseString label)
        {
            return label != null && label.IsValidString ? NativeText(label.GetText()) : null;
        }

        private static string ItemTitle(Item item)
        {
            return item && item.DisplayName != null && item.DisplayName.IsValidString ? NativeText(item.Name) : null;
        }

        // Resolve one display name from a read-only prefab. Never instantiate the item or
        // unload a resource owned by the game. The index retains no asset references.
        private static string ReadName(CatalogEntry entry)
        {
            if (!ContentAvailable(entry) || !BundleReadable(entry)) return null;
            AssetBundle owned = null;
            try
            {
                Item item;
                if (GameResources.IsPrefabLoaded(entry.Id)) item = GameResources.LoadPrefab<Item>(entry.Id, false);
                else
                {
                    owned = AssetBundle.LoadFromFile(Path.Combine(BundleDirectory, entry.Id));
                    if (!owned) return null;
                    var prefab = owned.LoadAsset<GameObject>(entry.MainAsset.ToLowerInvariant());
                    item = prefab ? prefab.GetComponent<Item>() : null;
                }
                return ItemTitle(item);
            }
            finally { if (owned) owned.Unload(true); }
        }

        private static Item FindPrefab(string id, out CatalogEntry entry)
        {
            entry = null;
            if (!ValidId(id)) return null;
            try
            {
                entry = ReadEntry(BundleDirectory, id);
                if (entry == null || !ContentAvailable(entry) || !BundleReadable(entry)) return null;
                var prefab = GameResources.LoadPrefab<Item>(entry.Id, false);
                return prefab && prefab.DisplayName != null && prefab.DescriptionText != null &&
                    string.Equals(prefab.name, entry.Id, StringComparison.OrdinalIgnoreCase) ? prefab : null;
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException ||
                error is UnauthorizedAccessException || error is ArgumentException) { return null; }
        }

        private sealed class MetadataScan
        {
            internal readonly ConcurrentQueue<CatalogEntry> Rows = new ConcurrentQueue<CatalogEntry>();
            internal volatile int Total, Done, Skipped;
            internal volatile bool Complete, Cancelled;

            // A worker owns only this scan's bounded, read-only directory walk. The main
            // thread consumes rows from the current queue, even after cancellation or reload.
            internal void Read(object state)
            {
                try
                {
                    if (Cancelled) return;
                    string directory = (string)state;
                    string[] files = Directory.EnumerateFiles(directory, "*.mainasset", SearchOption.TopDirectoryOnly)
                        .Take(MaxSidecars + 1).Select(Path.GetFileNameWithoutExtension).ToArray();
                    if (files.Length > MaxSidecars) { ++Skipped; return; }
                    Array.Sort(files, StringComparer.OrdinalIgnoreCase);
                    Total = files.Length;
                    foreach (var file in files)
                    {
                        if (Cancelled) return;
                        try
                        {
                            var row = ReadEntry(directory, file);
                            if (row != null && !Cancelled) Rows.Enqueue(row);
                        }
                        catch (Exception error) when (error is IOException || error is InvalidDataException ||
                            error is UnauthorizedAccessException || error is ArgumentException) { ++Skipped; }
                        ++Done;
                    }
                }
                catch (Exception) { ++Skipped; } // Do not let a background failure terminate the game.
                finally { Complete = true; }
            }
        }

        private static void StartCatalog()
        {
            ResetItems();
            Catalog.Clear();
            ById.Clear();
            Results.Clear();
            missingNames = names = 0;
            locale = ModLanguagePresentation.NativeLocale;
            scan = new MetadataScan();
            if (!ThreadPool.QueueUserWorkItem(scan.Read, BundleDirectory))
            {
                scan.Skipped = 1;
                scan.Complete = true;
            }
        }

        // Keep all Unity calls on the main thread. Bound the number of results processed
        // and resolve at most one previously unseen display name per visible layout tick.
        private static void AdvanceCatalog()
        {
            if (Event.current.type != EventType.Layout || Time.frameCount == lastFrame) return;
            lastFrame = Time.frameCount;
            if (scan == null || locale != ModLanguagePresentation.NativeLocale) StartCatalog();
            CatalogEntry row;
            for (int n = 0; n < 96 && scan.Rows.TryDequeue(out row); ++n)
            {
                if (!ContentAvailable(row) || ById.ContainsKey(row.Id)) continue;
                ById.Add(row.Id, row);
                Catalog.Add(row);
                refresh = true;
            }
            if (!indexNames || names >= Catalog.Count) return;
            var entry = Catalog[names++];
            try { entry.Display = ReadName(entry); }
            catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException ||
                error is ArgumentException || error is UnityException) { entry.Display = null; }
            if (string.IsNullOrEmpty(entry.Display)) ++missingNames;
            else if (itemSearch.Length != 0 && Contains(entry.Display, itemSearch.Trim())) refresh = true;
        }

        internal static void DrawItems()
        {
            if (!ReadyToDraw()) return;
            AdvanceCatalog();
            if (scan == null) return;
            GUILayout.Label(Loc.Text("Search by item name, native ID or category"));
            string next = LimitedField("items.search", itemSearch, 100);
            bool only = OptionsGui.Toggle(equipmentOnly, "Equipment only");
            if (next != itemSearch || only != equipmentOnly)
            {
                equipmentOnly = only;
                itemSearch = next;
                itemPage = 0;
                selected = null;
                selectedPrefab = null;
                sceneSources = null;
                refresh = true;
            }
            if (ValidId(itemSearch) && OptionsGui.Button("Open exact item ID"))
            {
                if (!SelectById(itemSearch)) Toolkit.Status(Loc.Text("The native item is unavailable."));
            }
            if (!scan.Complete || !scan.Rows.IsEmpty)
                GUILayout.Label(string.Format(Loc.Text("Reading installed item IDs · {0} / {1}"), scan.Done, scan.Total));
            if (names < Catalog.Count)
            {
                indexNames = OptionsGui.Toggle(indexNames, "Index display names while this panel is open");
                GUILayout.Label(string.Format(Loc.Text("Display name search is partial · {0} / {1} checked"), names, Catalog.Count));
            }
            int gaps = scan.Skipped + missingNames;
            if (gaps != 0) GUILayout.Label(string.Format(Loc.Text("Skipped or unnamed records · {0}"), gaps));
            if (refresh)
            {
                string term = itemSearch.Trim();
                Results.Clear();
                foreach (var row in Catalog) if (row.Matches(term, equipmentOnly)) Results.Add(row);
                refresh = false;
            }
            itemPage = Page(Results.Count, itemPage);
            foreach (var row in Results.Skip(itemPage * PageSize).Take(PageSize))
            {
                string label = string.IsNullOrEmpty(row.Display) ? row.Id : row.Display + " · " + row.Id;
                if (OptionsGui.ChoiceButton(label, "items.row." + row.Id) && !SelectById(row.Id))
                    Toolkit.Status(Loc.Text("The native item is unavailable."));
            }
            if (selected == null || !selectedPrefab) return;
            if (selected.Equipment) DrawQualityOptions();
            if (!selectedPrefab) return;
            string title = ItemTitle(selectedPrefab);
            GUILayout.Label((title == null ? "" : title + " · ") + selected.Id + " · " + selected.Category, GUI.skin.box);
            string details = NativeLabel(selectedPrefab.DescriptionText);
            if (details != null) GUILayout.Label(details);
            var gear = selectedPrefab as Equippable;
            if (gear && gear.ItemMods != null)
                foreach (var mod in gear.ItemMods)
                {
                    string name = mod ? NativeLabel(mod.DisplayName) : null;
                    if (name != null) GUILayout.Label(name);
                }
            DrawItemActions();
            DrawSources();
        }

        internal static bool SelectById(string id)
        {
            quantity = "1";
            sceneSources = null;
            selected = null;
            selectedPrefab = null;
            if (!Ready() || Toolkit.Reviewing || !ValidId(id)) return false;
            CatalogEntry row;
            var prefab = FindPrefab(id, out row);
            if (!prefab || (equipmentOnly && !row.Equipment)) return false;
            selected = row;
            selectedPrefab = prefab;
            CatalogEntry indexed;
            if (ById.TryGetValue(row.Id, out indexed)) indexed.Display = ItemTitle(prefab);
            return true;
        }

        private static string Family(string id)
        {
            foreach (string suffix in new[] { "_Fine", "_Exceptional", "_Superb", "_Legendary" })
                if (id.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) return id.Substring(0, id.Length - suffix.Length);
            return id;
        }

        private static void DrawQualityOptions()
        {
            // Show only verified sibling IDs from the same installed category. No fabricated enchantments.
            string family = Family(selected.Id);
            foreach (var suffix in new[] { "", "_Fine", "_Exceptional", "_Superb", "_Legendary" })
            {
                CatalogEntry row;
                if (!ById.TryGetValue(family + suffix, out row) || row.Id == selected.Id || row.Category != selected.Category) continue;
                if (OptionsGui.ChoiceButton(string.Format(Loc.Text("Switch variant · {0}"), row.Id), "items.quality." + row.Id))
                {
                    if (!SelectById(row.Id)) Toolkit.Status(Loc.Text("The native item is unavailable."));
                    return;
                }
            }
        }
    }
}
