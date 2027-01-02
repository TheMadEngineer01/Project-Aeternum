#if !INFINITY_UMM
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using Slot = Equippable.EquipmentSlot;
using Mode = GenericAbility.CooldownMode;

namespace NewIEMod
{
    [Serializable]
    public sealed class EquipmentChoice
    {
        public string Key;
        public bool Encounter;
    }

    [Serializable]
    public sealed class EquipmentPreferences
    {
        public bool Enabled;
        public bool AllEquipped = true;
        public EquipmentChoice[] Overrides = new EquipmentChoice[0];
        internal const int Maximum = 512;

        // Invalid exceptions must never silently turn into bulk conversion.
        internal EquipmentPreferences Validated()
        {
            if (Overrides == null || Overrides.Length > Maximum) return new EquipmentPreferences();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var copy = new EquipmentChoice[Overrides.Length];
            for (int i = 0; i < copy.Length; ++i)
            {
                var row = Overrides[i];
                Guid session, id;
                if (row == null || row.Key == null || row.Key.Length != 65 || row.Key[32] != '/' ||
                    !Guid.TryParseExact(row.Key.Substring(0,32),"N",out session) || session == Guid.Empty ||
                    !Guid.TryParseExact(row.Key.Substring(33),"N",out id) || id == Guid.Empty ||
                    row.Key != session.ToString("N") + "/" + id.ToString("N") || !seen.Add(row.Key))
                    return new EquipmentPreferences();
                copy[i] = new EquipmentChoice { Key=row.Key, Encounter=row.Encounter };
            }
            return new EquipmentPreferences { Enabled=Enabled, AllEquipped=AllEquipped, Overrides=copy };
        }

        internal int Choice(string key)
        {
            foreach (var row in Overrides) if (row.Key == key) return row.Encounter ? 2 : 1;
            return 0;
        }

        internal bool Converts(string key)
        {
            int choice = Choice(key);
            return Enabled && (choice == 0 ? AllEquipped : choice == 2);
        }

        internal bool Set(string key, int choice)
        {
            var next = new List<EquipmentChoice>(Overrides);
            next.RemoveAll(r => r.Key == key);
            if (choice != 0)
            {
                if (next.Count >= Maximum) return false;
                next.Add(new EquipmentChoice { Key=key, Encounter=choice == 2 });
            }
            Overrides = next.ToArray();
            return true;
        }
    }

    internal static class WatcherEquipment
    {
        sealed class Grant
        {
            internal Player Player;
            internal Guid Session, Identity;
            internal int Area;
            internal PartyMemberAI Actor;
            internal CharacterStats Stats;
            internal Equipment Gear;
            internal Equippable Item;
            internal Slot Slot;
            internal ItemModComponent Source;
            internal ItemMod Definition;
            internal GenericAbility Ability;
            internal string Key;
            internal bool Detached;

            // Removing and re-equipping the same copy can occur between two frame checks.
            internal void Changed(Slot slot, Equippable before, Equippable after, bool summoned, bool penalty)
            {
                if (ReferenceEquals(before,Item)) Detached = true;
            }
        }

        static readonly FieldInfo Timer = typeof(GenericAbility).GetField("m_perEncounterResetTimer",
            BindingFlags.NonPublic | BindingFlags.Instance);
        static readonly List<Grant> pending = new List<Grant>();
        static readonly string[] choices = { "Use default", "Per rest", "Per encounter" };
        static EquipmentPreferences rules = new EquipmentPreferences();
        static EquipmentPreferences sourceRules;
        static bool active;
        static string notice;

        static void Retire(int index)
        {
            var grant = pending[index];
            pending.RemoveAt(index);
            grant.Gear.OnEquipmentChanged -= grant.Changed;
        }

        static void ClearPending()
        {
            for (int i = pending.Count-1; i >= 0; --i) Retire(i);
        }

        internal static void Configure(bool enabled)
        {
            ClearPending();
            active = enabled && Timer != null && Timer.FieldType == typeof(float);
            sourceRules = ModMain.Preferences == null ? null : ModMain.Preferences.EquipmentRules;
            rules = sourceRules == null ? new EquipmentPreferences() : sourceRules.Validated();
            notice = null;
        }

        static bool Live()
        {
            return !GameState.IsLoading && GameState.IsInGameSession && GameState.Instance &&
                GameState.s_playerCharacter && GameState.s_playerCharacter.SessionID != Guid.Empty &&
                !GameState.CurrentSceneIsTransitionScene();
        }

        static bool Available()
        {
            return active && ModMain.Active && WatcherRecharge.Ready && Live() && !GameState.Instance.TrialOfIron &&
                ModMain.Preferences != null && ReferenceEquals(sourceRules,ModMain.Preferences.EquipmentRules) &&
                ModMain.Preferences.Abilities != null &&
                !ModMain.Preferences.Abilities.EnableAbilityMods;
        }

        // Neither InstanceID.Guid nor Equippable.AbilityModGuids is a read-only accessor.
        static Guid Identity(GenericAbility ability)
        {
            var value = ability.GetComponent<InstanceID>();
            if (!value) return Guid.Empty;
            Guid id = value.m_Guid;
            if (!String.IsNullOrEmpty(value.UniqueID))
            {
                Guid serialized;
                if (!Guid.TryParse(value.UniqueID,out serialized) || (id != Guid.Empty && id != serialized))
                    return Guid.Empty;
                id = serialized;
            }
            return id != Guid.Empty && InstanceID.GetObjectByID(id) == ability.gameObject ? id : Guid.Empty;
        }

        static bool Member(PartyMemberAI actor)
        {
            if (!actor || actor.Secondary || actor.Summoner || !actor.IsActiveInParty || !actor.gameObject.activeInHierarchy)
                return false;
            var party = PartyMemberAI.PartyMembers;
            int index = actor.Slot;
            return party != null && index >= 0 && index < party.Length && party[index] == actor;
        }

        static bool Eligible(GenericAbility a)
        {
            return a && a.AppliedViaMod && GenericAbility.AbilityTypeIsAnyEquipment(a.EffectType) &&
                a.CooldownType == Mode.PerRest && a.Cooldown >= 1 && a.Cooldown <= 100 &&
                !a.IsWatcherAbility && !a.Passive && !a.Modal && !a.TriggerOnHit && !a.HideFromUi &&
                a.gameObject.scene.IsValid() && !a.GetComponentInParent<Consumable>();
        }

        static bool Matches(Grant grant)
        {
            var actor = grant.Actor;
            var item = grant.Item;
            var source = grant.Source;
            var definition = grant.Definition;
            var a = grant.Ability;
            if (GameState.s_playerCharacter != grant.Player || GameState.NumSceneLoads != grant.Area ||
                grant.Player.SessionID != grant.Session || !Member(actor) || !grant.Stats || !grant.Stats.IsPartyMember ||
                !grant.Gear || grant.Gear.m_currentItems == null || !item || !source || !definition || !Eligible(a) ||
                grant.Gear.gameObject != actor.gameObject || grant.Stats.gameObject != actor.gameObject ||
                grant.Gear.m_currentItems.GetItemInSlot(grant.Slot) != item || item.EquippedSlot != grant.Slot ||
                item.EquippedOwner != actor.gameObject || item.m_ownerEquipment != grant.Gear ||
                item.IsPrefab || item.IsSummoned || !item.gameObject.scene.IsValid() || item.GetComponent<Consumable>() ||
                item.GetComponent<Grimoire>() || source.gameObject != item.gameObject ||
                source.Mod != definition || source.Ability != a || !definition.AbilityPrefab ||
                definition.AbilityPrefab == a || definition.AbilityPrefab.CooldownType != Mode.PerRest ||
                definition.AbilityTriggeredOn != ItemMod.TriggerMode.OnUI || source.Charged || definition.Charged ||
                a.Owner != actor.gameObject || a.EffectType != Equippable.EquipmentSlotToAbilityType(grant.Slot) ||
                Identity(a) != grant.Identity) return false;

            var mods = item.AttachedItemMods;
            if (mods == null || grant.Stats.ActiveAbilities == null) return false;
            int sources = 0, entries = 0;
            foreach (var part in mods)
            {
                if (!part || part.Charged) return false;
                if (part.Ability == a && (part != source || ++sources > 1)) return false;
            }
            foreach (var value in grant.Stats.ActiveAbilities) if (value == a) ++entries;
            return sources == 1 && entries == 1;
        }

        // Enumerate actual active slots only. Equipment.CurrentItems can initialize an unready actor.
        static IEnumerable<Grant> Grants(PartyMemberAI actor, GenericAbility only)
        {
            if (!Member(actor)) yield break;
            var stats = actor.GetComponent<CharacterStats>();
            var gear = actor.GetComponent<Equipment>();
            if (!stats || !gear || gear.m_currentItems == null) yield break;
            var player = GameState.s_playerCharacter;
            for (int i = 0; i < (int)Slot.Count; ++i)
            {
                Slot slot = (Slot)i;
                if (slot == Slot.Pet || slot == Slot.Grimoire) continue;
                var item = gear.m_currentItems.GetItemInSlot(slot);
                if (!item || item.EquippedSlot != slot || item.AttachedItemMods == null) continue;
                foreach (var source in item.AttachedItemMods)
                {
                    if (!source) continue;
                    var a = source.Ability;
                    if ((only && a != only) || !Eligible(a)) continue;
                    Guid id = Identity(a);
                    if (id == Guid.Empty) continue;
                    var grant = new Grant {
                        Player=player, Session=player.SessionID, Area=GameState.NumSceneLoads,
                        Actor=actor, Gear=gear, Stats=stats, Item=item, Slot=slot, Source=source,
                        Definition=source.Mod, Ability=a, Identity=id, Key=player.SessionID.ToString("N") + "/" + id.ToString("N")
                    };
                    if (Matches(grant)) yield return grant;
                }
            }
        }

        static bool Current(Grant grant)
        {
            if (grant.Detached || !Available() || !rules.Converts(grant.Key) || !Matches(grant)) return false;
            float timer = (float)Timer.GetValue(grant.Ability);
            return timer > 0 && timer <= 1f;
        }

        internal static void Tick()
        {
            // An unequipped ability can stop receiving Update. Do not retain its ticket.
            for (int i = pending.Count-1; i >= 0; --i)
            {
                try { if (Current(pending[i])) continue; }
                catch (Exception) { notice = "Equipment changed. Pending recovery cancelled."; }
                Retire(i);
            }
        }

        // WatcherRecharge calls activating only after the native code debits a use.
        // Update must never adopt a timer restored from a previous save, owner or setting.
        internal static bool IsConverted(GenericAbility ability, bool activating, bool updating)
        {
            if (!active || !rules.Enabled || (updating && pending.Count == 0) || ReferenceEquals(ability,null)) return false;
            try
            {
                for (int i = pending.Count-1; i >= 0; --i)
                {
                    if (!ReferenceEquals(pending[i].Ability,ability)) continue;
                    if (updating && Current(pending[i])) return true;
                    if (activating || updating) Retire(i);
                }
                if (updating || !Eligible(ability) || !Available() || !ability.Owner) return false;
                Grant match = null;
                foreach (var row in Grants(ability.Owner.GetComponent<PartyMemberAI>(),ability))
                {
                    if (match != null) return false;
                    match = row;
                }
                if (match == null || !rules.Converts(match.Key)) return false;
                if (activating)
                {
                    pending.Add(match);
                    match.Gear.OnEquipmentChanged += match.Changed;
                }
                return true;
            }
            catch (Exception)
            {
                ClearPending();
                notice = "Equipment could not be verified. Native recovery retained.";
                return false;
            }
        }

        static void Edit(Action<EquipmentPreferences> edit, Grant grant = null)
        {
            if (GameState.IsLoading || (GameState.IsInGameSession && (!Live() || GameState.InCombat ||
                GameState.Instance.TrialOfIron || GameState.IsCutsceneOrConversationRunning())))
            {
                notice = "Change equipment rules at the title screen or in a regular save outside combat and dialogue.";
                return;
            }
            if (grant != null && (!Live() || !Matches(grant)))
            {
                notice = "That item changed. Review the current wearer before editing.";
                return;
            }
            var next = rules.Validated();
            edit(next);
            sourceRules = ModMain.Preferences.EquipmentRules = next.Validated();
            rules = sourceRules.Validated();
            Tick();
            notice = "Updated. Use Save preferences to keep these settings after quitting.";
        }

        internal static void Draw()
        {
            if (ModMain.Preferences == null) return;
            // The options panel is also accessible before the first IE Mod activation.
            if (!ReferenceEquals(sourceRules,ModMain.Preferences.EquipmentRules)) Configure(active);
            GUILayout.Label("Equipped abilities   /   Recovery");
            bool enabled = OptionsGui.Toggle(rules.Enabled,"Enable equipment recovery rules");
            if (enabled != rules.Enabled) Edit(p => p.Enabled = enabled);
            bool all = OptionsGui.Toggle(rules.AllEquipped,"Default to per encounter for all eligible equipment");
            if (all != rules.AllEquipped) Edit(p => p.AllEquipped = all);
            GUILayout.Label("Individual choices follow the granted ability in this campaign. Turn off the default for individual rules only.");
            GUILayout.Label("Individual choices across campaigns   " + rules.Overrides.Length + " / " + EquipmentPreferences.Maximum);
            GUILayout.Label("Counts stay native. Swapping gear, disabling or loading cancels pending recovery. Rest if all uses are spent.");
            if (OptionsGui.Button("Disable and clear all equipment rules"))
                Edit(p => { p.Enabled = false; p.AllEquipped = true; p.Overrides = new EquipmentChoice[0]; });
            if (!active || !WatcherRecharge.Ready || !ModMain.Active)
                GUILayout.Label("Equipment conversion is inactive. The recovery hooks must be available.");
            else if (!Live()) GUILayout.Label("Load a regular save to review equipped abilities.");
            else
            {
                bool available = Available();
                if (!available) GUILayout.Label("Native recovery applies during Trial of Iron or while file-based ability mods are enabled.");
                int count = 0;
                try
                {
                    foreach (var actor in PartyMemberAI.OnlyPrimaryPartyMembers)
                    foreach (var grant in Grants(actor,null))
                    {
                        var a = grant.Ability;
                        var title = grant.Stats.Name() + "   /   " + grant.Slot + "   /   " + grant.Item.Name + "   /   " + a.Name();
                        bool converted = available && rules.Converts(grant.Key);
                        GUILayout.Label(title + "   " + WatcherMagicRules.Balance(a.UsesLeft(),(int)a.MaxCooldown) +
                            (converted ? " per encounter" : " per rest"));
                        int choice = rules.Choice(grant.Key);
                        int selected = OptionsGui.SelectionGrid(title,choice,choices,3);
                        if (selected != choice)
                        {
                            if (choice == 0 && rules.Overrides.Length >= EquipmentPreferences.Maximum)
                                notice = "Equipment overrides are full. Clear an existing choice first.";
                            else Edit(p => p.Set(grant.Key,selected),grant);
                        }
                        ++count;
                    }
                    if (count == 0) GUILayout.Label("No verified per-rest equipment abilities in the active party.");
                }
                catch (Exception) { GUILayout.Label("The party is changing. Check equipment again once it settles."); }
            }
            if (!String.IsNullOrEmpty(notice)) GUILayout.Label(notice);
        }
    }
}
#endif
