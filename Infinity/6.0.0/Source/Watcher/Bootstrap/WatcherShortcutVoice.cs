using System;
using UnityEngine;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        static string shortcutRequest;
        internal static bool ShortcutTyping;
        internal static KeyCode WatcherPrimary
        {
            get { return shortcut; }
            set { shortcut=value==KeyCode.None ? KeyCode.F7 : value; heldShortcut=KeyCode.None; }
        }

        // IMGUI controls and Select() require a GUI callback. Consume queued
        // actions once, on Layout, after rechecking all modal state.
        internal static bool Shortcut(string id)
        {
            if (shortcutRequest!=null || !IsFocused() || Project==null) return false;
            shortcutRequest=id;
            return true;
        }
        static void RunWatcherShortcut()
        {
            var id=shortcutRequest;
            shortcutRequest=null;
            if (id==null || ShortcutTyping || !IsFocused() || Project==null ||
                NewIEMod.Toolkit.Reviewing || (!OriginalOpen() && !Visible && Blocked() && !id.StartsWith("voice.",StringComparison.Ordinal))) return;
            Init();
            if (id=="primary")
            {
                if (OriginalOpen()) CloseTools?.Invoke();
                else if (Visible) Close();
                else Primary();
                return;
            }
            if (id=="voice.history") id="shared.History";
            if (id=="voice.settings") id="shared.Narration";
            if (id.StartsWith("shared.",StringComparison.Ordinal))
            {
                string destination=id.Substring(7);
                if (Array.IndexOf(Tabs(),destination)<0) return;
                if (OriginalOpen()) ShowFeature(destination);
                else if (Visible) Select(destination);
                else if (CanUseTools()) RequestFeature(destination);
                else { Launch(); if (Visible) Select(destination); }
                return;
            }
            switch (id)
            {
                case "voice.stop": Interrupt(); return;
                case "voice.toggle": automatic=!automatic; if (!automatic) Interrupt(); return;
                case "voice.page": if (PanelActive) ReadPage(); else ReaderFeedback("Open an Infinity page first."); return;
                case "voice.focus": if (PanelActive) { ReadFocus(); return; } goto case "voice.hover";
                case "voice.hover": case "voice.conversation":
                    string text=VisibleReader.Current(Project,id=="voice.conversation");
                    if (!String.IsNullOrEmpty(text)) Narration.Play(Root,"",text); else ReaderFeedback("No text is visible.");
                    return;
                case "voice.repeat": Narration.Repeat(Root); return;
                case "voice.pause": Narration.PauseOrResume(); return;
                case "voice.skip": Narration.Advance(); return;
                case "voice.sample": SampleDraft(); return;
                case "voice.journal": case "voice.item": case "voice.tooltip":
                    string content=VisibleReader.WatcherText(id.Substring(6));
                    Narration.Play(Root,"",String.IsNullOrEmpty(content) ? "No matching text is visible." : content);
                    return;
                case "voice.faster": case "voice.slower": case "voice.louder": case "voice.quieter":
                    var v=Narration.For(speaker).Copy();
                    if (id=="voice.faster" || id=="voice.slower")
                        edited.Rate=v.Rate=Math.Max(-10,Math.Min(10,v.Rate+(id=="voice.faster" ? 1 : -1)));
                    else edited.Volume=v.Volume=Math.Max(0,Math.Min(100,v.Volume+(id=="voice.louder" ? 5 : -5)));
                    Narration.Voices[speaker]=v; ReaderFeedback("Rate "+v.Rate+". Volume "+v.Volume+".");
                    return;
            }
        }
    }
}
