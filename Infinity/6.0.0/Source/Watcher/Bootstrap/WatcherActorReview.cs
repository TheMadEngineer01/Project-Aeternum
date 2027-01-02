#if BEPINEX
using System;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using Culture = CharacterStats.Culture;
using Background = CharacterStats.Background;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private static string nameDraft = "";
        private static Culture? cultureDraft;
        private static bool editIdentity;
        private static NativeRequest queued;

        private static void ResetActorReview()
        {
            queued = null;
            reviewedGrant = null;
            grantKnown = false;
            nameDraft = "";
            cultureDraft = null;
            editIdentity = false;
        }

        private static bool ExactActor(CharacterStats target, Guid id)
        {
            return ModMain.Active && GameState.Instance && GameState.IsInGameSession &&
                !GameState.Instance.TrialOfIron && !Cutscene.CutsceneActive && PartyReady() &&
                target && actor == target && Eligible(target) && id != Guid.Empty &&
                PersistentId(target) == id && InstanceID.GetObjectByID(id) == target.gameObject;
        }

        // Match the native customization launcher's story-companion exclusion.
        private static bool CanCustomize(CharacterStats target)
        {
            return target && !target.GetComponent<CompanionInstanceID>();
        }

        private static bool ValidName(string value)
        {
            return !String.IsNullOrWhiteSpace(value) && value.Length <= 24 && value.Trim() == value &&
                value.Any(Char.IsLetterOrDigit) && value.All(c => Char.IsLetterOrDigit(c) || c == ' ' ||
                c == '-' || c == '\'' || c == '’' || Char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark);
        }

        private static bool AvailableName(CharacterStats target, string value)
        {
            return ValidName(value) && value != target.Name() && !PartyMemberAI.OnlyPrimaryPartyMembers
                .Where(m => m && m.gameObject != target.gameObject).Select(m => m.GetComponent<CharacterStats>())
                .Any(other => other && String.Equals(other.Name(), value, StringComparison.OrdinalIgnoreCase));
        }

        private static bool CultureFits(Culture culture, Background background)
        {
            int index = (int)culture;
            var backgrounds = UICharacterCreationEnumSetter.ValidBackgrounds;
            return index > 0 && backgrounds != null && index < backgrounds.Length && backgrounds[index] != null &&
                UICharacterCreationEnumSetter.ValidCultures != null && UICharacterCreationEnumSetter.ValidCultures.Contains(culture) &&
                backgrounds[index].Contains(background) && index < CharacterStats.CultureAbilityAdjustment.GetLength(0);
        }

        // The game applies the culture modifier to each effective score before clamping it to one.
        // A clamped value cannot reliably be inverted. Never make a projection in that state.
        private static int[] CultureScores(Culture current, Culture next, int[] effective)
        {
            var adjustments = CharacterStats.CultureAbilityAdjustment;
            if (effective == null || effective.Length != Scores.Length || effective.Any(n => n <= 1 || n > 10000) ||
                (int)current < 1 || (int)next < 1 || (int)current >= adjustments.GetLength(0) ||
                (int)next >= adjustments.GetLength(0)) return null;
            return Scores.Select((score, i) => Math.Max(1, effective[i] - adjustments[(int)current,(int)score] +
                adjustments[(int)next,(int)score])).ToArray();
        }

        private static string DescribeScores(int[] scores)
        {
            return String.Join("  ·  ", scores.Select((score, i) => AttributeLabel(i) + " " + score));
        }

        private static void DrawIdentity(CharacterStats target, Guid id)
        {
            if (!CanCustomize(target))
            {
                GUILayout.Label(Loc.Text("Story companions keep their identity and portrait."));
                return;
            }
            editIdentity = OptionsGui.Toggle(editIdentity, "Edit name, portrait or culture");
            if (!editIdentity) return;
            GUILayout.Label(Loc.Text("Name"));
            nameDraft = LimitedField("party.identity.name", nameDraft, 24);
            if (OptionsGui.Button("Review name change"))
            {
                var proposed = nameDraft;
                if (!AvailableName(target, proposed))
                    Toolkit.Status(Loc.Text("Enter a different, unique name of up to 24 characters."));
                else
                {
                    string old = target.OverrideName, before = target.Name();
                    Toolkit.Review("Review name change", id.ToString("D"), before, proposed,
                        "Changing this name can affect matching by name in scripts and custom stat files.",
                        () => ExactActor(target, id) && CanCustomize(target) && old == target.OverrideName &&
                            before == target.Name() && AvailableName(target, proposed),
                        () => {
                            try
                            {
                                target.OverrideName = proposed;
                                if (target.Name() != proposed) throw new InvalidOperationException();
                            }
                            catch { target.OverrideName = old; throw; }
                            nameDraft = "";
                            return Loc.Text("Name updated.");
                        });
                }
            }
            if (target.GetComponent<Portrait>() && OptionsGui.Button("Open portrait and voice selection"))
                RequestWindow(target, id, NativePage.Portrait, null);
            var current = target.CharacterCulture;
            var background = target.CharacterBackground;
            if (!CultureFits(current, background)) return;
            var choices = UICharacterCreationEnumSetter.ValidCultures.Where(c => CultureFits(c, background)).ToArray();
            var selected = cultureDraft ?? current;
            if (!choices.Contains(selected)) selected = current;
            ModMain.DrawChoice("Culture", Array.IndexOf(choices, selected), choices.Select(c => c.ToString()).ToArray(),
                i => { if (actor == target && i >= 0 && i < choices.Length) cultureDraft = choices[i]; }, 7912);
            if (selected == current) return;
            var previous = Scores.Select(target.GetAttributeScore).ToArray();
            var after = CultureScores(current, selected, previous);
            if (after == null) { GUILayout.Label(Loc.Text("A current score prevents a reliable preview.")); return; }
            GUILayout.Label(DescribeScores(after));
            if (!OptionsGui.Button("Review culture change")) return;
            var original = BuildDraft.Capture(target);
            Toolkit.Review("Review culture change", target.Name() + "  " + id,
                current + "\n" + DescribeScores(previous), selected + "\n" + DescribeScores(after),
                "Culture can change dialogue choices and bonuses. Background, class, subrace, deity and order stay unchanged.",
                () => ExactActor(target, id) && CanCustomize(target) && original.Matches(BuildDraft.Capture(target)) &&
                    target.CharacterCulture == current && target.CharacterBackground == background &&
                    CultureFits(selected, background) && Scores.Select(target.GetAttributeScore).SequenceEqual(previous) &&
                    after.SequenceEqual(CultureScores(current, selected, previous)),
                () => {
                    try
                    {
                        target.CharacterCulture = selected;
                        if (target.CharacterCulture != selected || !Scores.Select(target.GetAttributeScore).SequenceEqual(after))
                            throw new InvalidOperationException();
                    }
                    catch { target.CharacterCulture = current; throw; }
                    cultureDraft = null;
                    ClearProgression();
                    return Loc.Text("Culture and attributes verified.");
                });
        }

        // Leave all purchases, spending and final confirmation to the native screens.
        private enum NativePage { Portrait, Book, Level }
        private sealed class NativeRequest
        {
            internal CharacterStats Target;
            internal Guid Id, Session;
            internal Player Player;
            internal int Scene, Loads, Level, Experience;
            internal string Save, Name;
            internal NativePage Page;
            internal Grimoire Book;
            internal BuildDraft Review;
            internal UIOptionsManager Options;
            internal float Expires;
            internal bool Returned;
            internal bool Valid()
            {
                if (!Application.isFocused || !GameState.s_playerCharacter || GameState.s_playerCharacter != Player ||
                    Session != Player.SessionID || SceneManager.GetActiveScene().handle != Scene ||
                    GameState.LoadedFileName != Save || GameState.NumSceneLoads != Loads || !ExactActor(Target, Id) ||
                    Level != Target.Level || Experience != Target.Experience || Name != Target.Name()) return false;
                switch (Page)
                {
                    case NativePage.Portrait:
                        return CanCustomize(Target) && Target.GetComponent<Portrait>();
                    case NativePage.Level:
                        return Target.LevelUpAvailable() && Level < Target.GetMaxLevelCanLevelUpTo();
                    case NativePage.Book:
                        var eq = Target.GetComponent<Equipment>();
                        var item = eq && eq.m_currentItems != null ? eq.m_currentItems.Grimoire : null;
                        return Book && item && item.GetComponent<Grimoire>() == Book && Target.CharacterClass == CharacterStats.Class.Wizard;
                    default: return false;
                }
            }
        }

        private static void RequestWindow(CharacterStats target, Guid id, NativePage page, Grimoire book)
        {
            if (!ExactActor(target, id) || !TitleControllerInput.InGameOptionsVisible || !UIWindowManager.Instance) return;
            var request = new NativeRequest {
                Target = target, Id = id, Player = GameState.s_playerCharacter, Session = GameState.s_playerCharacter.SessionID,
                Scene = SceneManager.GetActiveScene().handle, Save = GameState.LoadedFileName, Loads = GameState.NumSceneLoads,
                Level = target.Level, Experience = target.Experience, Name = target.Name(), Page = page, Book = book,
                Options = UIWindowManager.Instance.TopActiveWindow as UIOptionsManager,
                Review = BuildDraft.Capture(target), Expires = Time.realtimeSinceStartup + 15f
            };
            if (request.Options && request.Valid()) queued = request;
        }

        // Hand control back first. Never dismiss the player's Options menu or cover another dialog.
        internal static void UpdateNativeRequest(Action closeToolkit)
        {
            var request = queued;
            if (request == null) return;
            queued = null;
            try
            {
                var windows = UIWindowManager.Instance;
                if (!windows || !request.Options || Time.realtimeSinceStartup > request.Expires || !request.Valid() ||
                    UIOnScreenKeyboardWindow.IsOpenThisFrame || UIWindowManager.IsMessageBoxShowing() || Toolkit.Reviewing) return;
                if (!request.Returned)
                {
                    if (!BepInExOptions.Open || ModMain.SettingsTab != 15 || windows.TopActiveWindow != request.Options) return;
                    closeToolkit();
                    request.Returned = true;
                    queued = request;
                    return;
                }
                if (BepInExOptions.Open) return;
                if (windows.TopActiveWindow && windows.TopActiveWindow != request.Options) return;
                if (request.Options.IsVisible || windows.TopActiveWindow || !UIWindowManager.KeyInputAvailable ||
                    Input.anyKey || Input.GetMouseButtonUp(0))
                {
                    queued = request;
                    return;
                }
                if (GameState.IsInCharacterCreation || !request.Review.Matches(BuildDraft.Capture(request.Target))) return;
                OpenNative(request, windows);
            }
            catch (Exception error) { ModMain.FeatureError("character screen", error); }
        }

        private static void OpenNative(NativeRequest request, UIWindowManager windows)
        {
            var target = request.Target;
            switch (request.Page)
            {
                case NativePage.Portrait:
                    var customize = UICharacterCustomizeManager.Instance;
                    if (!customize || !UIInventoryManager.Instance || !UICharacterSheetManager.Instance ||
                        !windows.WindowCanShow(customize) || customize.IsVisible) return;
                    if (UICharacterCustomizeManager.NeedsPortraitCaching)
                        UICharacterCustomizeManager.LoadPortraitCache();
                    if (UICharacterCustomizeManager.NeedsPortraitCaching) return;
                    customize.LoadCharacter(target);
                    customize.ShowWindow();
                    break;
                case NativePage.Book:
                    var editor = UIGrimoireManager.Instance;
                    if (!editor || !UIGlobalInventory.Instance || editor.IsVisible || editor.LoadedGrimoire ||
                        !windows.WindowCanShow(editor)) return;
                    var prior = editor.SelectedCharacter;
                    try
                    {
                        editor.SelectCharacter(target.GetComponent<PartyMemberAI>());
                        editor.LoadGrimoire(request.Book, true);
                        if (editor.SelectedCharacter != target || editor.LoadedGrimoire != request.Book || !editor.ShowWindow())
                            throw new InvalidOperationException();
                    }
                    finally
                    {
                        if (!editor.IsVisible && (!editor.LoadedGrimoire || editor.LoadedGrimoire == request.Book))
                        {
                            editor.LoadedGrimoire = null;
                            if (editor.SelectedCharacter != prior)
                                editor.SelectCharacter(prior ? prior.GetComponent<PartyMemberAI>() : null);
                        }
                    }
                    break;
                case NativePage.Level:
                    var creation = UICharacterCreationManager.Instance;
                    if (!creation || creation.IsVisible || !UIConversationManager.Instance || !windows.WindowCanShow(creation)) return;
                    creation.OpenCharacterCreation(UICharacterCreationManager.CharacterCreationType.LevelUp,
                        target.gameObject, 0, target.Level + 1, target.Experience);
                    break;
            }
        }

        private static void DrawGrantReview(GameObject entry)
        {
            if (!entry || !actor || !PartyReady() || !Eligible(actor)) return;
            if (Event.current.type == EventType.Layout || reviewedGrant != entry)
            {
                reviewedGrant = entry;
                grantKnown = actor.GetCopyOfCoreData().GetKnownSkill(entry);
            }
            if (grantKnown)
            {
                GUILayout.Label(Loc.Text("Learned. Use native retraining to replace eligible selections."));
                if (OptionsGui.Button("Check removal"))
                    Toolkit.Status(Loc.Text("Direct removal refused. Story grants, dependent abilities and spent points must remain intact."));
            }
            else if (actor.LevelUpAvailable() && !GameState.Instance.TrialOfIron)
            {
                GUILayout.Label(Loc.Text("Close game Options within 15 seconds to open the selected screen. The game checks prerequisites and confirms changes."));
                if (OptionsGui.Button("Open native level-up")) RequestWindow(actor, PersistentId(actor), NativePage.Level, null);
            }
        }

        private static GameObject reviewedGrant;
        private static bool grantKnown;
    }
}
#endif
