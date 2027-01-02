using System;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    public static partial class WizardFeatures
    {
        private sealed class ExtraPreparation
        {
            internal readonly Grimoire Book;
            internal readonly CharacterStats Owner;
            internal readonly int Tier, Slot;
            internal readonly GenericSpell[] Snapshot;
            internal readonly string Label;
            internal ExtraPreparation(Grimoire book, CharacterStats owner, int tier, int slot, GenericSpell[] spells)
            {
                Book = book; Owner = owner; Tier = tier; Slot = slot;
                Snapshot = (GenericSpell[])spells.Clone();
                Label = owner.Name() + "   /   " + book.name + " #" + book.GetInstanceID() + "   /   Chapter " +
                    tier + "   /   Slot " + (slot + 1) + "   /   " + spells[slot].Name();
            }

            internal bool Current()
            {
                var manager = UIGrimoireManager.Instance;
                if (Live(manager) && manager.gameObject.activeInHierarchy && manager.LoadedGrimoire == Book &&
                    (!manager.CanEditGrimoire || manager.SelectedCharacter != Owner)) return false;
                return ModMain.Active && BepInExOptions.Open && ModMain.SettingsTab == 9 && !BepInExOptions.TitleScreen &&
                    inspected != null && inspected.Context == CurrentContext() && inspected.Extras.Contains(this) &&
                    !GameState.IsLoading && GameState.IsInGameSession && !GameState.InCombat && !Cutscene.CutsceneActive &&
                    !GameState.IsCutsceneOrConversationRunning() && !GameState.CurrentSceneIsTransitionScene() &&
                    Live(Book) && Owner && Owner.CharacterClass == CharacterStats.Class.Wizard &&
                    SpellFeatures.PartyCasters().Any(x => x == Owner) && Grimoire.Find(Owner.gameObject) == Book &&
                    Book.Spells != null && Book.Spells.Length >= Tier && Book.Spells[Tier-1] != null &&
                    WatcherMagicRules.SameChapter(Book.Spells[Tier-1].SpellData,Snapshot) &&
                    Snapshot.All(x => ReferenceEquals(x,null) || (x && x.SpellLevel == Tier)) &&
                    Snapshot[Slot] && reviewLimit >= 4 && reviewLimit < CurrentLimit;
            }
        }

        private static ExtraPreparation selectedExtra;
        private static Action pendingBookEdit;
        private static int destination;

        private static void DrawPreparationChanges()
        {
            GUILayout.Label("Choose one extra spell from an equipped book. Each change creates a verified checkpoint first.");
            if (pendingBookEdit != null) return;
            if (selectedExtra == null)
            {
                foreach (var extra in inspected.Extras)
                    if (OptionsGui.Button("Review " + extra.Label))
                    { selectedExtra = extra; destination = -2; return; }
                return;
            }
            var edit = selectedExtra;
            if (!edit.Current()) { GUILayout.Label("The book changed or is unavailable. Refresh the review."); return; }
            GUILayout.Label(edit.Label);
            if (OptionsGui.Button("Cancel")) { selectedExtra = null; return; }
            if (destination == -2)
            {
                if (OptionsGui.Button("Unprepare " + edit.Snapshot[edit.Slot].Name())) destination = -1;
                for (int i=0; i<reviewLimit; ++i)
                {
                    var prior = edit.Snapshot[i];
                    if (OptionsGui.Button(prior ? "Replace " + prior.Name() + " in slot " + (i+1) : "Move to empty slot " + (i+1)))
                        destination = i;
                }
                return;
            }
            int to = destination;
            string action = to < 0 ? "Unprepare " + edit.Snapshot[edit.Slot].Name() :
                "Move " + edit.Snapshot[edit.Slot].Name() + " to slot " + (to+1) +
                (edit.Snapshot[to] ? " and unprepare " + edit.Snapshot[to].Name() : "");
            var removed = edit.Snapshot[to < 0 ? edit.Slot : to];
            if (removed && (edit.Owner.ActiveAbilities == null ||
                !edit.Owner.ActiveAbilities.Contains(removed,GenericAbility.NameComparer.Instance)))
                GUILayout.Label("Warning. This wizard has not learned " + removed.Name() +
                    ". Removing it from this book could lose access to it.");
            GUILayout.Label(action + ". The wizard's grimoire cooldown will start. Save your game after the change.");
            if (OptionsGui.Button("Checkpoint and confirm   /   " + action))
                pendingBookEdit = () => ChangePreparation(edit,to);
        }

        // Execute outside OnGUI so repeated layout and repaint events cannot create a second save.
        internal static void TickBookEdit()
        {
            var task = pendingBookEdit;
            pendingBookEdit = null;
            if (task == null) return;
            try { task(); }
            catch (Exception e)
            {
                reviewMessage = "The book change failed. Check the prepared spells and the newest Grimoire checkpoint.";
                ModMain.FeatureError("Grimoire preparation",e);
            }
        }

        private static void ChangePreparation(ExtraPreparation edit, int to)
        {
            selectedExtra = null;
            if (!edit.Current()) { reviewMessage = "The book changed. Refresh the review."; return; }
            string checkpoint;
            if (!WatcherSaves.BookCheckpoint(out checkpoint))
            { reviewMessage = "No verified checkpoint. Use safe exploration in a regular game. Nothing changed."; return; }
            if (!edit.Current())
            { reviewMessage = "The book changed during the checkpoint. Refresh before trying again."; return; }
            var chapter = edit.Book.Spells[edit.Tier-1];
            var original = chapter.SpellData;
            var next = WatcherMagicRules.PrepareChange(edit.Snapshot,reviewLimit,edit.Slot,to);
            var expected = (GenericSpell[])next.Clone();
            float cooldown = edit.Owner.CurrentGrimoireCooldown;
            float applied = cooldown;
            try
            {
                chapter.SpellData = next;
                edit.Owner.CoolDownGrimoire();
                applied = edit.Owner.CurrentGrimoireCooldown;
                var manager = UIGrimoireManager.Instance;
                if (Live(manager) && manager.LoadedGrimoire == edit.Book && manager.SelectedCharacter == edit.Owner)
                    manager.Reload();
                if (!ReferenceEquals(edit.Book.Spells[edit.Tier-1],chapter) ||
                    !WatcherMagicRules.SameChapter(chapter.SpellData,expected))
                    throw new InvalidOperationException("The game did not retain the reviewed chapter.");
            }
            catch
            {
                if (ReferenceEquals(chapter.SpellData,next) && WatcherMagicRules.SameChapter(next,expected))
                    chapter.SpellData = original;
                if (edit.Owner && edit.Owner.CurrentGrimoireCooldown == applied)
                    edit.Owner.CurrentGrimoireCooldown = cooldown;
                throw;
            }
            BeginBookReview(reviewLimit,reviewingDisable);
            reviewMessage = "Preparation changed. Recover the previous book in Save Management using " + checkpoint +
                ". Keep " + CurrentLimit + " slots enabled when restoring it.";
        }
    }
}
