using System;
using System.Collections.Generic;
using System.Linq;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static partial class SpellFeatures
    {
        internal static IEnumerable<CharacterStats> PartyCasters()
        {
            if (GameState.IsLoading || !GameState.IsInGameSession) yield break;
            foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
            {
                if (!member || !member.IsActiveInParty || !member.gameObject.activeInHierarchy) continue;
                var stats = member.GetComponent<CharacterStats>();
                if (stats) yield return stats;
            }
        }

        internal static string Casts(CharacterStats actor, int tier, bool detail)
        {
            if (!actor || !initialized || !SpellMax.Instance || !Tier(tier)) return "Casts unavailable";
            var spent = actor.SpellCastCount;
            if (spent == null || spent.Length != SpellPolicy.SpellTierCount || spent[tier-1] < 0) return "Casts unavailable";
            int max = ReadCapacity(SpellMax.Instance, actor.gameObject, tier);
            if (max <= 0) return "Tier locked";
            if (max == int.MaxValue) return "Unlimited casts";
            string value = "Casts " + WatcherMagicRules.Balance(max - spent[tier-1], max);
            if (!detail) return value;
            value += "   /   Spent " + spent[tier-1] + "   /   " +
                WatcherMagicRules.Recovery(current.ResourceMode, current.EncounterSchedule, tier, actor.Level);
            if (current.IntellectSlots != IntellectSpellSlotMode.GameDefault)
            {
                int table = (int)Invoke(nativeTableCapacity,SpellMax.Instance,actor.CharacterClass,actor.ScaledLevel,tier);
                value += "   /   " + WatcherMagicRules.Intellect(current.IntellectSlots,tier,actor.Intellect,actor.BaseIntellect,table,max);
            }
            return value;
        }

        private static void DrawCasterResources(SpellSettings draft)
        {
            if (draft.ResourceMode == SpellResourceMode.GameDefault)
                GUILayout.Label("Schedules are off. Individual spell mastery follows the game, starting at level 9.");
            else if (draft.ResourceMode == SpellResourceMode.RewriteRefundAndRecovery)
                GUILayout.Label("No schedule. Combat ends restore every tier. Outside combat only a newly spent cast is refunded.");
            else
            {
                bool mastery = draft.ResourceMode == SpellResourceMode.OriginalMasterySchedule;
                int first = SpellPolicy.EncounterLevels(draft.EncounterSchedule)[0];
                GUILayout.Label((mastery ? "Choose individual mastery within native slots." : "Recover shared tier uses after combat.") +
                    (first == SpellPolicy.LegacyNeverBeforeLevel ? " No tiers unlock on this schedule." :
                    " First eligible level " + Math.Max(mastery ? 9 : 1,first) + " for an unlocked tier."));
            }
            if (draft.FocusMode == CipherFocusMode.GameDefault) GUILayout.Label("Choose Original or Rewrite to change starting focus.");
            if (OptionsGui.Button("Review wizard preparations")) BepInExOptions.RequestCategory("Wizard");
            if (!ModMain.Active) { GUILayout.Label("Enable the Toolkit to preview your rules."); return; }
            GUILayout.Label("Live party resources. Changing a setting does not refill spent casts or reset current focus.");
            bool found = false;
            foreach (var actor in PartyCasters())
            {
                if (actor.CharacterClass == CharacterStats.Class.Cipher)
                {
                    var focusTrait = actor.FindFocusTrait();
                    if (!focusTrait) continue;
                    found = true;
                    GUILayout.Label(actor.Name() + "   /   Level " + actor.Level + "   /   Focus at start " +
                        ReadStarting(focusTrait).ToString("0.#") + "   /   Now " + actor.Focus.ToString("0.#") +
                        "   /   Maximum " + ReadMaximum(focusTrait).ToString("0.#"));
                }
                if (!LegacyCaster(actor.CharacterClass)) continue;
                found = true;
                GUILayout.Label(actor.Name() + "   /   " + actor.CharacterClass + "   /   Level " + actor.Level +
                    "   /   INT " + actor.Intellect + " (base " + actor.BaseIntellect + ")   /   Mastery " +
                    actor.GetNumMasteredAbilities() + "/" + actor.MaxMasteredAbilitiesAllowed());
                for (int tier=1; tier<=SpellPolicy.SpellTierCount; ++tier)
                {
                    string result = Casts(actor,tier,true);
                    if (result != "Tier locked") GUILayout.Label("Tier " + tier + "   /   " + result);
                }
            }
            if (!found) GUILayout.Label("Load a party with a wizard, priest, druid or cipher to inspect live resources.");
        }
    }

    public static partial class WizardFeatures
    {
        private sealed class BookReview
        {
            internal int Count, Unreadable, Overflow, Highest;
            internal readonly List<string> Rows = new List<string>();
            internal readonly List<ExtraPreparation> Extras = new List<ExtraPreparation>();
            internal readonly string Context = CurrentContext();
            internal bool Eligible
            {
                get { return Context==CurrentContext() && WatcherMagicRules.CanReduce(Count,Overflow,Unreadable,BepInExOptions.TitleScreen,
                    GameState.IsLoading,GameState.IsInGameSession,GameState.IsInGameSession && GameState.InCombat)
                    && (!GameState.IsInGameSession || !GameState.IsCutsceneOrConversationRunning()); }
            }
            internal string Fingerprint
            {
                get { return Context + "|" + Count + "|" + Overflow + "|" + Unreadable + "|" + String.Join("\n",Rows.ToArray()); }
            }
        }
        private static int reviewLimit = -1;
        private static bool reviewingDisable;
        private static BookReview inspected;
        private static string reviewMessage;
        private static int CurrentLimit { get { return WizardPreparationPolicy.Capacity(ModMain.Preferences.Wizard.BonusPreparationSlots); } }
        private static string CurrentContext()
        {
            Guid owner=GameState.IsInGameSession && GameState.s_playerCharacter ? GameState.s_playerCharacter.SessionID : Guid.Empty;
            return WatcherMagicRules.ReviewContext(owner,GameState.NumSceneLoads,BepInExOptions.TitleScreen,ModMain.Active,CurrentLimit);
        }

        internal static void BeginBookReview(int limit, bool disable)
        {
            selectedExtra = null; pendingBookEdit = null;
            reviewLimit = limit; reviewingDisable = disable; reviewMessage = null;
            inspected = InspectBooks(limit);
        }

        private static BookReview InspectBooks(int limit)
        {
            var result = new BookReview();
            if (GameState.IsLoading) { result.Unreadable++; return result; }
            try
            {
                var owners = SpellFeatures.PartyCasters().Where(x=>x.CharacterClass == CharacterStats.Class.Wizard).ToArray();
                foreach (var book in LiveBooks().OrderBy(x=>x.GetInstanceID()))
                {
                    result.Count++;
                    var equipped = owners.FirstOrDefault(x=>Grimoire.Find(x.gameObject) == book);
                    result.Rows.Add(book.name + " #" + book.GetInstanceID() + (equipped ? "   /   " + equipped.Name() : "   /   Unequipped or owner unknown"));
                    for (int tier=1; tier<=SpellPolicy.SpellTierCount; ++tier)
                    {
                        var chapter = book.Spells != null && book.Spells.Length >= tier ? book.Spells[tier-1] : null;
                        var spells = chapter == null ? null : chapter.SpellData;
                        if (spells == null) { ++result.Unreadable; result.Rows.Add("Chapter " + tier + " unavailable."); continue; }
                        var excess = WatcherMagicRules.Excess(spells,limit,x=>x);
                        int occupied = spells.Count(x=>x);
                        int free = Math.Max(0,limit - (occupied-excess.Count));
                        result.Overflow += excess.Count;
                        for (int index=0; index<spells.Length; ++index) if (spells[index]) result.Highest = Math.Max(index+1,result.Highest);
                        result.Rows.Add("Chapter " + tier + "   /   Prepared " + occupied + "   /   Free within limit " + free +
                            (equipped ? "   /   " + SpellFeatures.Casts(equipped,tier,false) : ""));
                        foreach (int index in excess)
                        {
                            result.Rows.Add("Move or remove slot " + (index+1) + "   /   " + spells[index].Name());
                            if (equipped && limit < CurrentLimit)
                                result.Extras.Add(new ExtraPreparation(book,equipped,tier,index,spells));
                        }
                    }
                }
            }
            catch (Exception) { result.Unreadable++; result.Rows.Add("Book inspection did not finish. Retry after returning to safe exploration."); }
            return result;
        }

        private static void DrawBookReview()
        {
            if (OptionsGui.Button("Compare preparation and casts")) BeginBookReview(CurrentLimit,false);
            if (OptionsGui.Button("View spell resources")) BepInExOptions.RequestCategory("Spells");
            if (CurrentLimit > 4)
                GUILayout.Label("Keep capacity at " + CurrentLimit + " while switching loaders. Loading without the Toolkit can discard slots after four.");
            if (reviewLimit < 0 || inspected == null) return;
            if (GameState.IsLoading) { CancelReview(); return; }
            if (inspected.Context!=CurrentContext())
            {
                GUILayout.Label("The Watcher, area or preparation settings changed. Review the current books again.");
                if (OptionsGui.Button("Refresh book review")) BeginBookReview(reviewLimit,reviewingDisable);
                if (OptionsGui.Button("Cancel book review")) CancelReview();
                return;
            }
            GUILayout.Label((reviewingDisable ? "Before disabling" : "Preparation review") + "   /   Limit " + reviewLimit +
                "   /   Loaded books " + inspected.Count + "   /   Extra spells " + inspected.Overflow +
                "   /   Unreadable entries " + inspected.Unreadable);
            GUILayout.Label("This snapshot excludes unloaded books and other saves. Inspect them separately before reducing the limit.");
            GUILayout.Label("The loaded books need " + Math.Max(4,inspected.Highest) +
                " slots. In the game's grimoire, remove or rearrange extra preparations yourself, then refresh.");
            if (OptionsGui.Button("Create recovery checkpoint"))
                reviewMessage = WatcherSaves.Command("Checkpoint") ? "Checkpoint requested. Verify it in Save Management before proceeding." :
                    "Checkpoint unavailable. Return to safe exploration in a regular game.";
            if (OptionsGui.Button("Open Save Management")) BepInExOptions.RequestCategory("Save Management");
            if (OptionsGui.Button("Refresh book review")) BeginBookReview(reviewLimit,reviewingDisable);
            if (OptionsGui.Button("Cancel book review")) { CancelReview(); return; }
            if (!String.IsNullOrEmpty(reviewMessage)) GUILayout.Label(reviewMessage);
            if (inspected.Extras.Count > 0 && inspected.Unreadable == 0)
                DrawPreparationChanges();
            foreach (var row in inspected.Rows) GUILayout.Label(row);
            if (!reviewingDisable && reviewLimit >= CurrentLimit) return;
            if (!inspected.Eligible)
            {
                GUILayout.Label("Resolve the warnings and refresh in safe exploration. If no books are loaded, review saves and confirm from the title screen.");
                return;
            }
            if (!OptionsGui.Button(reviewingDisable ? "I reviewed affected saves. Disable Toolkit" : "I reviewed affected saves. Reduce capacity")) return;
            var latest = InspectBooks(reviewLimit);
            if (!latest.Eligible || latest.Fingerprint != inspected.Fingerprint)
            { inspected = latest; reviewMessage = "State changed. Review the new list first."; return; }
            if (reviewingDisable)
            {
                if (!ModMain.Active || ModMain.SetEnabled(false)) CancelReview();
                else reviewMessage = "Toolkit could not be disabled. Check party size and the log.";
            }
            else
            {
                var next = ModMain.Preferences.Wizard.Clone();
                next.BonusPreparationSlots = reviewLimit - 4;
                if (ModMain.ConfigureWizard(next)) CancelReview();
                else reviewMessage = "The change could not be applied.";
            }
        }
        private static void CancelReview()
        {
            inspected = null; reviewLimit = -1; reviewingDisable = false; reviewMessage = null;
            selectedExtra = null; pendingBookEdit = null;
        }
    }
}
