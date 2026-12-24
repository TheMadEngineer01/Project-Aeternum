using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private sealed class SearchHit
        {
            internal string Label;
            internal Func<string> Inspect;
            internal Action OpenTarget;
        }

        private static readonly List<SearchHit> Found = new List<SearchHit>();
        private static bool unified, breakdown;
        private static int unifiedPage, lookupLoads;
        private static SearchHit result, focused;
        private static CharacterStats focusedActor;

        // A selection is read-only. Moving to the page never casts, trades, or edits.
        internal static void DrawFocusedResult(int tab)
        {
            if (focused == null) return;
            if (!LookupCurrent() || !Ready() || (focusedActor != null && focusedActor != actor) ||
                (tab != 15 && tab != 14) || (tab == 15) != !ReferenceEquals(focusedActor, null))
            {
                focused = null;
                focusedActor = null;
                return;
            }
            string details = focused.Inspect();
            GUILayout.Label(focused.Label, GUI.skin.box);
            GUILayout.Label(details ?? Loc.Text("Target unavailable. Refresh the search."));
            if (OptionsGui.Button("Close selected result"))
            {
                focused = null;
                focusedActor = null;
            }
        }

        private static void OpenResult(CharacterStats member, Guid id, StatusEffect effect = null)
        {
            var selected = result;
            OpenCategory("Party editor", () =>
            {
                if (selected == null || selected != result || !Eligible(member) ||
                    PersistentId(member) != id || selected.Inspect() == null) return false;
                actor = member;
                indexedClass = member.CharacterClass;
                ClearProgression();
                ResetDraft();
                focused = selected;
                focusedActor = member;
                if (effect != null)
                {
                    effectsVisible = true;
                    effectsPage = 0;
                    favoritesOnly = false;
                    effectSearch = "";
                    selectedEffect = effect;
                }
                else selectedEffect = null;
                return true;
            });
        }

        private static void OpenStock(Store shop, InventoryItem line, Item item)
        {
            var selected = result;
            OpenCategory("Items", () =>
            {
                if (!showSources || selected == null || selected != result || !shop ||
                    !shop.GetComponent<Vendor>() || MarketDescription(shop, line, item) == null) return false;
                focused = selected;
                focusedActor = null;
                return true;
            });
        }
        private static string findAll = "", inspected, lookupLanguage;
        private static Player lookupPlayer;

        private static bool LookupCurrent()
        {
            return lookupPlayer && lookupPlayer == GameState.s_playerCharacter &&
                lookupLoads == GameState.NumSceneLoads && lookupLanguage == Loc.Language &&
                locale == ModLanguagePresentation.NativeLocale;
        }

        private static void ResetLookup()
        {
            focused = null;
            focusedActor = null;
            selectedEffect = null;
            Found.Clear();
            result = null;
            inspected = null;
            unifiedPage = 0;
            lookupPlayer = null;
        }

        private static void Hit(string label, Func<string> inspect, Action open = null)
        {
            Found.Add(new SearchHit { Label = label, Inspect = inspect, OpenTarget = open });
        }

        private static string MarketDescription(Store store, InventoryItem line, Item item)
        {
            if (!store || line == null || store.ItemList == null || !store.ItemList.Contains(line) ||
                InventoryItem.IsNullOrEmpty(line) || !item || line.BaseItem != item) return null;
            return (line.Original ? Loc.Text("Original merchant stock") :
                Loc.Text("Non-original stock. A prior sale is possible but unconfirmed.")) +
                " · " + line.StackSize + "\n" + Loc.Text("Use the native store to confirm price, access and buyback eligibility.");
        }

        private static string SourceNote(string id)
        {
            string authored = AuthoredSource(id);
            if (authored != null) return authored;
            switch (id.ToLowerInvariant())
            {
                case "dagger_fine":
                    return Loc.Text("Conditional grant on dialogue exit") + " · 03_cv_odda [71, 72]";
                case "sword_sheathed_in_autumn":
                    return Loc.Text("Conditional grant on dialogue exit") + " · 11_cv_anamfath_leader [144]";
                case "sword_backer_cats_claw":
                    return Loc.Text("Conditional grant on dialogue exit") + " · 12_cv_desthwn [35]";
                case "px2_sword_steadfast":
                    return Loc.Text("Conditional grant on dialogue entry") + " · px2_05_cv_adaryc [125]";
                case "dagger_thaos":
                    return Loc.Text("Referenced in First Fires Palace data. A normal acquisition route is unverified.");
                case "grimoire_falanroed": case "scale_armor_autumn_fire": case "pollaxe_half-mast":
                    return Loc.Text("Falanroed · Black Meadow equipment reference. A reference alone does not establish loot eligibility.");
                case "quest_item_weald_sword":
                    return Loc.Text("Elms’ Reach quest directory. Treat as protected even when the runtime quest flag is clear.");
                default: return Loc.Text("No verified acquisition route recorded. Absence of a record does not establish cut content.");
            }
        }

        private static void Lookup(string term)
        {
            ResetLookup();
            lookupPlayer = GameState.s_playerCharacter;
            lookupLoads = GameState.NumSceneLoads;
            lookupLanguage = Loc.Language;
            foreach (var row in Catalog)
            {
                if (!row.Matches(term, false)) continue;
                string matched = describeItems && Contains(row.Description, term) ? "\n" + row.Description : "";
                Hit(Loc.Text("Items") + " · " + (row.Display ?? row.Id) + " · " + row.Id + " · " + row.Category,
                    () => !ById.TryGetValue(row.Id, out var current) || current != row || !ContentAvailable(row) ? null :
                        row.Category + " · " + row.Id + matched +
                        (showSources ? "\n" + SourceNote(row.Id) : ""),
                    () =>
                    {
                        if (!SelectCatalogItem(row.Id, false)) { inspected = null; return; }
                        unified = false;
                        itemSearch = row.Id;
                        equipmentOnly = false;
                        itemPage = 0;
                        refresh = true;
                    });
            }
            foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
            {
                var hero = member ? member.GetComponent<CharacterStats>() : null;
                if (!Eligible(hero)) continue;
                var guid = PersistentId(hero);
                if (guid == Guid.Empty) continue;
                string identity = hero.Name() + " · " + guid.ToString("N");
                if (Contains(identity, term) || Contains(hero.CharacterClass.ToString(), term))
                    Hit(Loc.Text("Party editor") + " · " + identity, () => !Eligible(hero) || PersistentId(hero) != guid ?
                        null : identity + " · " + hero.CharacterClass,
                        () => OpenCategory("Party editor", () =>
                        {
                            if (!Eligible(hero) || PersistentId(hero) != guid) return false;
                            actor = hero;
                            indexedClass = hero.CharacterClass;
                            ClearProgression();
                            ResetDraft();
                            return true;
                        }));
                foreach (var skill in new[] { CharacterStats.SkillType.Athletics, CharacterStats.SkillType.Lore,
                    CharacterStats.SkillType.Mechanics, CharacterStats.SkillType.Stealth, CharacterStats.SkillType.Survival })
                {
                    string key = skill.ToString();
                    string label = Loc.Text(key) + " · " + key + " · " + identity;
                    if (Contains(label, term))
                        Hit(label, () => !Eligible(hero) || PersistentId(hero) != guid ? null :
                            Loc.Text(key) + " · " + hero.CalculateSkillLevel(skill),
                            () => OpenResult(hero, guid));
                }
                foreach (var ability in hero.ActiveAbilities.Concat(hero.Abilities).Where(a => a && !a.HideFromUi).Distinct())
                {
                    string label = Loc.Text("Abilities") + " · " + (NativeLabel(ability.DisplayName) ?? ability.name) +
                        " · " + ability.name + " #" + ability.GetInstanceID() + " · " + identity;
                    if (Contains(label, term)) Hit(label, () => !Eligible(hero) || PersistentId(hero) != guid ||
                        !ability || ability.HideFromUi || (!hero.ActiveAbilities.Contains(ability) && !hero.Abilities.Contains(ability))
                        ? null : hero.CharacterClass + " · " + ability.name + " · " + ability.GetType().Name,
                        () => OpenResult(hero, guid));
                }
                if (hero.ActiveStatusEffects == null) continue;
                foreach (var effect in hero.ActiveStatusEffects)
                {
                    if (effect == null || effect.Params == null || effect.HideBecauseUntriggered) continue;
                    string label = EffectTitle(effect) + " · " + identity;
                    if (Contains(label, term)) Hit(label, () =>
                        !Eligible(hero) || PersistentId(hero) != guid || hero.ActiveStatusEffects == null ||
                        !hero.ActiveStatusEffects.Contains(effect) || effect.Params == null ||
                        effect.HideBecauseUntriggered ? null : EffectTitle(effect) + " · " + effect.CurrentAppliedValueForUi,
                        () => OpenResult(hero, guid, effect));
                }
            }
            if (showSources) LookupSpoilers(term);
            foreach (string section in ModMain.SettingsCategories)
                if (Contains(section, term) || Contains(Loc.Text(section), term))
                    Hit(Loc.Text(section) + " · " + section, () => Loc.Text(section), () => OpenCategory(section));
        }

        private static void OpenCategory(string key, Func<bool> target = null)
        {
#if BEPINEX
            if (!BepInExOptions.RequestCategory(key, () =>
            {
                if (!LookupCurrent() || !Ready() || Toolkit.Reviewing || (target != null && !target())) return false;
                if (key == "Items") unified = false;
                return true;
            })) inspected = null;
#endif
        }

        private static void LookupSpoilers(string term)
        {
            var quests = QuestManager.Instance;
            if (quests && QuestManager.IsInitialized)
                foreach (var quest in quests.GetActiveQuestList().Concat(quests.GetCompletedQuestList()).Distinct())
                {
                    if (!quest || quest.QuestData == null || string.IsNullOrEmpty(quest.Filename)) continue;
                    string label = Loc.Text("Quests") + " · " + quest.GetQuestTitle() + " · " + quest.Filename;
                    if (Contains(label, term)) Hit(label, () => !quest || !quests || quests != QuestManager.Instance ||
                        !QuestManager.IsInitialized || quest.QuestData == null ||
                        (!quests.GetActiveQuestList().Contains(quest) && !quests.GetCompletedQuestList().Contains(quest))
                            ? null : quest.GetQuestDescription() ?? quest.Filename,
                        () => OpenCategory("Journal", () => showSources && WorldEditor.OpenQuest(quest)));
                }
            var globals = GlobalVariables.Instance;
            if (globals)
                foreach (var key in globals.GetAllVariableNames().Where(k => !string.IsNullOrWhiteSpace(k)))
                    if (Contains(key, term)) Hit(Loc.Text("Global variables") + " · " + key,
                        () => !globals || globals != GlobalVariables.Instance || !globals.IsValid(key) ?
                            null : key + " · " + globals.GetVariable(key),
                        () => OpenCategory("Journal", () => showSources && globals && globals == GlobalVariables.Instance && WorldEditor.OpenGlobal(key)));
            var world = WorldMap.Instance;
            var manager = UIWorldMapManager.Instance;
            if (world && manager && world.LoadedMaps != null)
                foreach (var map in manager.GetAllIcons().Where(x => x && string.IsNullOrEmpty(x.VirtualForTag))
                    .Select(x => x.GetData()).Where(x => x != null && !x.IsBeta && x.IsVisibleToUser &&
                        !string.IsNullOrEmpty(x.SceneName)).Distinct())
                {
                    string label = Loc.Text("Destinations") + " · " + NativeLabel(map.DisplayName) + " · " + map.SceneName;
                    if (Contains(label, term))
                        Hit(label, () => !world || world != WorldMap.Instance || !manager || manager != UIWorldMapManager.Instance ||
                            world.LoadedMaps == null || !map.IsVisibleToUser ||
                            !world.LoadedMaps.Contains(map) ? null : map.SceneName + " · " +
                            (map.HasBeenVisited ? Loc.Text("Visited") : Loc.Text("Not yet visited")),
                            () => OpenCategory("World", () => showSources && WorldEditor.OpenMap(map)));
                }
            foreach (var vendor in UnityEngine.Object.FindObjectsOfType<Vendor>())
            {
                var shop = vendor ? vendor.GetComponent<Store>() : null;
                if (!shop || shop.ItemList == null) continue;
                string shopLabel = (NativeLabel(vendor.StoreName) ?? vendor.name) + " #" + shop.GetInstanceID() +
                    " · " + GameState.ApplicationLoadedLevelName;
                foreach (var line in shop.ItemList)
                {
                    if (line == null || InventoryItem.IsNullOrEmpty(line) || !line.BaseItem || !line.BaseItem.Prefab) continue;
                    var item = line.BaseItem;
                    string name = item.Prefab.name;
                    string label = shopLabel + " · " + (ItemTitle(item) ?? name) + " · " + name + " #" + item.GetInstanceID();
                    if (Contains(label, term)) Hit(label, () => MarketDescription(shop, line, item), () => OpenStock(shop, line, item));
                }
            }
        }

        private static bool DrawLookup()
        {
            unified = OptionsGui.Toggle(unified, "Search across the toolkit");
            if (!unified) return false;
            GUILayout.Label(Loc.Text("Search installed items, active party members, skills, effects and settings. Enable spoilers for quests, globals, visible maps and local merchant stock."));
            bool spoilers = OptionsGui.Toggle(showSources, "Reveal acquisition sources and story spoilers");
            bool detailsSearch = OptionsGui.Toggle(describeItems, "Also search installed descriptions");
            string query = LimitedField("inventory.unified", findAll, 100);
            if (query != findAll || spoilers != showSources || describeItems != detailsSearch || !LookupCurrent()) ResetLookup();
            if (describeItems != detailsSearch) { describeItems = detailsSearch; refresh = true; itemPage = 0; }
            findAll = query;
            showSources = spoilers;
            if (names < Catalog.Count || (describeItems && detailed < Catalog.Count))
                indexNames = OptionsGui.Toggle(indexNames, "Index display names while this panel is open");
            if (names < Catalog.Count || !scan.Complete || !scan.Rows.IsEmpty)
                GUILayout.Label(string.Format(Loc.Text("Display name search is partial · {0} / {1} checked"), names, Catalog.Count));
            if (describeItems && detailed < Catalog.Count)
                GUILayout.Label(string.Format(Loc.Text("Description search is partial · {0} / {1} checked"), detailed, Catalog.Count));
            if (findAll.Trim().Length == 0) return true;
            if (OptionsGui.Button("Find matching records")) Lookup(findAll.Trim());
            if (!LookupCurrent()) return true;
            if (Found.Count == 0) GUILayout.Label(Loc.Text("No matching entries."));
            unifiedPage = Page(Found.Count, unifiedPage);
            int start = unifiedPage * PageSize;
            for (int i = start; i < Math.Min(start + PageSize, Found.Count); ++i)
            {
                var hit = Found[i];
                if (OptionsGui.ChoiceButton(hit.Label, "lookup.hit." + i))
                {
                    result = hit;
                    inspected = hit.Inspect();
                }
            }
            if (result != null)
            {
                GUILayout.Label(result.Label, GUI.skin.box);
                GUILayout.Label(inspected ?? Loc.Text("Target unavailable. Refresh the search."));
                if (inspected != null && result.OpenTarget != null && OptionsGui.Button("Open selected page"))
                {
                    inspected = result.Inspect();
                    if (inspected != null) result.OpenTarget();
                }
            }
            GUILayout.Label(Loc.Text("Results are a snapshot. Refresh after trading, restocking, changing the party or finishing text indexing."));
            return true;
        }

        private static string EffectTitle(StatusEffect effect)
        {
            return (NativeText(effect.GetDisplayName()) ?? effect.Params.AffectsStat.ToString()) +
                " · " + effect.Params.AffectsStat + " #" + effect.m_id;
        }

        private static void DrawBreakdown()
        {
            breakdown = OptionsGui.Toggle(breakdown, "Explain the selected attribute");
            if (!breakdown) return;
            var score = Scores[attribute];
            int raw = actor.GetBaseAttribute(score);
            int native = actor.GetAttributeScore(score);
            int race = CharacterStats.RaceAbilityAdjustment[(int)actor.CharacterRace, (int)score];
            int culture = CharacterStats.CultureAbilityAdjustment[(int)actor.CharacterCulture, (int)score];
            int bonus = actor.GetAttributeBonus(score);
            long calculated = (long)raw + race + culture + bonus;
            long floor = Math.Max(1L, calculated);
            GUILayout.Label(string.Format(Loc.Text("Base {0} · race {1} · culture {2} · combined bonuses {3}"),
                raw, race, culture, bonus));
            GUILayout.Label(string.Format(Loc.Text("After minimum of one {0} · native total {1} · unexplained difference {2}"),
                floor, native, native - floor));
            GUILayout.Label(Loc.Text("Training and equipment may already be included in base or bonuses. Effects below are context only. Overrides can change the native result."));
            if (actor.ActiveStatusEffects == null) return;
            var modifier = StatusEffect.AttributeTypeToModifiedStat(score);
            foreach (var effect in actor.ActiveStatusEffects)
            {
                if (effect == null || effect.Params == null || effect.HideBecauseUntriggered ||
                    (effect.Params.AffectsStat != modifier && !(effect.Params.AffectsStat == StatusEffect.ModifiedStat.SetBaseAttribute &&
                        effect.Params.AttributeType == score))) continue;
                var source = effect.Source ? effect.Source.GetComponent<Item>() : null;
                GUILayout.Label(EffectTitle(effect) + " · " +
                    (effect.IsSuppressed ? Loc.Text("Suppressed") : effect.CurrentAppliedValueForUi.ToString()) +
                    (source ? " · " + ItemTitle(source) : ""));
            }
        }
    }
}
