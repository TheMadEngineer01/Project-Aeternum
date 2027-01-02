using System;
using UnityEngine;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        // The shared strings are display values only. Routing, user text, game
        // records and controller keys always retain their original identities.
        static string W(string text)
        {
#if INFINITY_UMM
            return InspectionText(text);
#else
            return NewIEMod.Loc.Text(text);
#endif
        }

        static bool browseCatalog, showStory, showLegacy, catalogFailure, rewardFailure;
        static string nextWatcherFeature;
        static void ApplyWatcherLink()
        {
            if (Event.current.type != EventType.Layout || nextWatcherFeature == null) return;
            var key = nextWatcherFeature;
            nextWatcherFeature = null;
            if (Array.IndexOf(Tabs(), key) >= 0) Select(key);
        }

        static void WatcherLink(string key, string notice = null)
        {
            if (Click((notice == null ? "" : W(notice) + "   /   ") + W(key)))
                nextWatcherFeature = key;
        }

        static int WatcherTextPercent()
        {
#if !INFINITY_UMM
            if (FeatureActive) return NewIEMod.ModMain.Preferences?.Toolkit?.Active?.TextPercent ?? 100;
#endif
            return 100;
        }

        static void WatcherOverview()
        {
            bool loaded = GameState.Instance && GameState.IsInGameSession && !GameState.IsLoading && GameState.s_playerCharacter;
            bool enabled = false;
            string host;
#if INFINITY_UMM
            host = "Unity Mod Manager";
#else
            host = "BepInEx";
            enabled = NewIEMod.ModMain.Active;
#endif
            Info("Pillars of Eternity   /   " + Store + "   /   " + Version);
            Info("Infinity Toolkit 6.0.0   /   " + host + "   /   " +
                W(loaded ? "Save loaded" : GameState.IsLoading ? "Loading" : "No save loaded"));
            bool canAdd = loaded && enabled && !GameState.Instance.TrialOfIron &&
                CheckAddition != null && AddRewards != null;
            Info(W(!enabled ? (OpenTools == null ? "Inspection host only" : "Toolkit disabled. Inspection only.")
                : !loaded ? "Load a save to use game tools."
                : GameState.Instance.TrialOfIron ? "Trial of Iron. Item additions disabled."
                : canAdd ? "Game tools available. Item additions require consent." : "Game tools available. Item additions unavailable."));

#if !INFINITY_UMM
            if (FeatureActive)
            {
                if (Click(W("Return to") + "   /   " + NewIEMod.BepInExOptions.PageTitle(NewIEMod.ModMain.SettingsTab)))
                    NewIEMod.BepInExOptions.RequestCategory(NewIEMod.ModMain.SettingsCategories[NewIEMod.ModMain.SettingsTab]);
                if (NewIEMod.BepInExOptions.CategoryIndex("Save Management") >= 0 && Click(W("Save Management")))
                    NewIEMod.BepInExOptions.RequestCategory("Save Management");
            }
#endif
            string speech = Narration.Status;
            bool voiceFailure = damaged || (speech != null && speech.IndexOf("unavailable", StringComparison.OrdinalIgnoreCase) >= 0);
            foreach (string key in Tabs())
            {
                if (key == "Overview") continue;
                string issue = key == "Narration" && voiceFailure ? "Check voice settings" :
                    key == "Achievements" && (Store == "Local" || !String.IsNullOrEmpty(error)) ? "Check provider" :
                    (key == "Catalog" && catalogFailure) || (key == "Digital Rewards" && rewardFailure) ? "Data unavailable" : null;
                WatcherLink(key, issue);
            }

            browseCatalog = Option(browseCatalog, W("Browse catalog"));
            showStory = Option(showStory, W("Show story details"));
            bool legacy = Option(showLegacy, W("Show legacy outcomes"));
            if (showLegacy && !legacy) ClearSelection();
            showLegacy = legacy;
            optedIn = Option(optedIn, W("Inspect Digital Rewards"));
            if (optedIn && canAdd)
            {
                Info(W("Adding items changes local inventory and can create a checkpoint. Keep a separate manual save."));
                EnableAdditions(Option(addEnabled, W("I have a backup. Enable one-click additions for this session")));
            }
            else EnableAdditions(false);

            focusSpeech = Option(focusSpeech, W("Speak focused Toolkit rows"));
            if (Click(W("Read this page"))) ReadPage();
            Info(W("Toolkit shortcut") + "   /   " + PrimaryShortcut);
            Info(W(FeatureActive ? "Ctrl + Shift + Home resets Infinity text and shortcut only."
                : "Ctrl + Shift + Home resets this window, text and shortcut."));
            Info(W("Infinity text") + "   /   " + font + "   /   " + W("Window text") + "   " + WatcherTextPercent() + "%");
            if (FeatureActive)
            {
                if (Click(W("Handheld text for Infinity only"))) font = 19;
#if !INFINITY_UMM
                if (Click(W("Window settings"))) NewIEMod.BepInExOptions.RequestWatcherWindow();
                if (Click(W("Shortcuts"))) NewIEMod.BepInExOptions.RequestCategory("Shortcuts");
                if (Click(W("Interface"))) NewIEMod.BepInExOptions.RequestCategory("Interface");
                if (Click(W("Toolkit language") + "   /   " + NewIEMod.Loc.LanguageName(NewIEMod.Loc.Language)))
                    NewIEMod.BepInExOptions.RequestCategory("Controls", NewIEMod.WatcherSections.ShowLanguage);
#endif
            }
            else if (Click(W("Handheld layout"))) { requestedWidth=Screen.width; requestedHeight=Screen.height; frame.x=frame.y=0; font=19; }
            if (Click(W("Larger text"))) font=Math.Min(30,font+1);
            if (Click(W("Smaller text"))) font=Math.Max(12,font-1);
            font = (int)GUILayout.HorizontalSlider(font,12,30);
        }
    }
}
