using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        static bool voiceBrowser, speakerBrowser, aliasBrowser, replies, tips, journalRead, inspectRead;
        static string voiceSearch="",speakerSearch="",aliasSearch="",lastVisible="";
        static float lastVisibleAt;
        static int voicePage,speakerPage,aliasPage;
        static void ReaderFeedback(string message)
        {
            feedback=message;
            if (focusSpeech && !Narration.Native && !Narration.Paused)
            {
                var last=Narration.WatcherLast;
                var who=Narration.WatcherSpeaker;
                Narration.Play(Root,"",W(message));
                Narration.WatcherLast=last;
                Narration.WatcherSpeaker=who;
            }
        }
        static void ResetSpeechOptions()
        {
            voiceBrowser=speakerBrowser=aliasBrowser=replies=tips=journalRead=inspectRead=false;
            voiceSearch=speakerSearch=aliasSearch="";
            voicePage=speakerPage=aliasPage=0;
            retention=128; reverse=true; seenLoads=-1;
            previousLoad=false; ownerHistory=Guid.Empty;
            Narration.GameVoice(false);
            ResetMemory();
        }
        static void ChooseSpeaker(string key)
        {
            speaker=key;
            edited=Narration.For(key).Copy();
            ReaderFeedback(SpeakerName(key)+". Editing a draft. Apply it before saving.");
        }
        static string SpeakerName(string key)
        {
            var line=lines.LastOrDefault(x=>x.Id==key && x.Name.Length!=0);
            return key.Length==0 ? W("Default voice") : line!=null ? line.Name :
                W("Speaker")+" "+key.Substring(0,Math.Min(8,key.Length));
        }
        static bool ContainsSearch(string source,string query)
        { return source.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0; }
        static int Browse(string title,ref int page,int count)
        {
            page=Math.Min(page,Math.Max(0,count-1)/6);
            if (page>0 && Click(W("Previous")+"   /   "+W(title))) page--;
            if ((page+1)*6<count && Click(W("More")+"   /   "+W(title))) page++;
            return page*6;
        }
        static void PlaybackControls()
        {
            if (Click(W(Narration.Paused ? "Resume current line" : "Pause speech"))) Narration.PauseOrResume();
            if (Click(W("Repeat spoken line"))) Narration.Repeat(Root);
            if (Click(W("Skip spoken line"))) Narration.Advance();
            if (Click(W("Stop playback"))) Interrupt();
            Info(W(Narration.Status));
        }
        static void SpeechOptions()
        {
            replies=Option(replies,W("Read visible conversation and reply text"));
            tips=Option(tips,W("Read visible tooltips"));
            journalRead=Option(journalRead,W("Read visible journal descriptions"));
            inspectRead=Option(inspectRead,W("Read visible item descriptions"));
            Info("These switches apply to visible text in this session. The reader never chooses a reply.");
            PlaybackControls();
            if (linkedLine!=null && lines.Contains(linkedLine) && Click(W("Return to selected History line")))
            {
                if (!Matching().Contains(linkedLine)) { searchActor=searchText=""; voiceFilter=0; starsOnly=false; }
                historyStart=Math.Max(0,Matching().IndexOf(linkedLine))/6*6;
                Select("History"); return;
            }
            if (!Narration.Listed) Narration.ListVoices(Root);
            if (Click(W("Refresh installed voices"))) Narration.ListVoices(Root);
            Info(Narration.VoiceNotice);
            voiceBrowser=Option(voiceBrowser,W("Browse installed voices and languages"));
            if (voiceBrowser)
            {
                voiceSearch=GUILayout.TextField(voiceSearch,64);
                var voices=Narration.Installed.Where(x=>ContainsSearch(x.Name+" "+x.Locale,voiceSearch)).ToArray();
                foreach (var item in voices.Skip(Browse("Voices",ref voicePage,voices.Length)).Take(6))
                    if (Click(item.Name+"   /   "+item.Locale))
                    { edited.Name=item.Name; edited.Locale=item.Locale; ReaderFeedback(item.Name+" "+item.Locale+". Selected for preview."); }
            }
            speakerBrowser=Option(speakerBrowser,W("Browse speakers and overrides"));
            if (speakerBrowser)
            {
                speakerSearch=GUILayout.TextField(speakerSearch,64);
                var speakers=lines.Select(x=>x.Id).Concat(Narration.Voices.Keys).Where(x=>x.Length!=0).Distinct()
                    .Where(x=>ContainsSearch(SpeakerName(x),speakerSearch)).OrderBy(SpeakerName).ToArray();
                foreach (string key in speakers.Skip(Browse("Speakers",ref speakerPage,speakers.Length)).Take(6))
                    if (Click(SpeakerName(key)+"   /   "+W(Narration.Voices.ContainsKey(key) ? "Custom voice" : "Inherited")))
                        ChooseSpeaker(key);
            }
            Info(SpeakerName(speaker)+"   /   "+W(speaker.Length==0 ? "Default" :
                Narration.Voices.ContainsKey(speaker) ? "Custom voice" : "Inherited default"));
            Info("Leave the voice name blank to use an available system voice for the language. A missing named voice stops playback.");
            if (Click(W("Reset current voice for this session"))) { Narration.Voices.Remove(speaker); ChooseSpeaker(speaker); feedback="Voice reset for this session."; }
            aliasBrowser=Option(aliasBrowser,W("Find a pronunciation"));
            if (aliasBrowser)
            {
                aliasSearch=GUILayout.TextField(aliasSearch,64);
                var keys=Narration.Aliases.Keys.Where(x=>ContainsSearch(x,aliasSearch)).OrderBy(x=>x).ToArray();
                foreach (var key in keys.Skip(Browse("Pronunciations",ref aliasPage,keys.Length)).Take(6))
                    if (Click(key)) { term=key; pronunciation=Narration.Aliases[key]; }
            }
            if (term.Length!=0 && Narration.Aliases.ContainsKey(term) && Click(W("Reset this pronunciation")))
            { Narration.Aliases.Remove(term); pronunciation=""; feedback="Pronunciation removed for this session."; }
            Info("Apply changes in memory. Save writes applied voices and pronunciations to voices.tsv. Reading choices stay in memory.");
        }
        static bool ValidTerm()
        { return term.Length==0 || Regex.IsMatch(term,@"\A[\p{L}\p{M}\p{Nd}’'-]+\z") && pronunciation.IndexOfAny(new[]{'\t','\r','\n','\0'})<0; }
        static void SampleDraft()
        {
            if (!Narration.Valid(edited) || !ValidTerm() || edited.Volume==0)
            { ReaderFeedback("Check the draft voice, language, pronunciation and volume."); return; }
            string previous=null;
            bool restore=term.Length>0 && Narration.Aliases.TryGetValue(term,out previous);
            try
            {
                if (term.Length>0)
                {
                    if (pronunciation.Length==0) Narration.Aliases.Remove(term);
                    else Narration.Aliases[term]=pronunciation;
                }
                Narration.Sequence(Root,new[]{new Narration.Phrase(speaker,test,edited)});
            }
            finally
            {
                if (restore) Narration.Aliases[term]=previous;
                else if (term.Length>0) Narration.Aliases.Remove(term);
            }
        }
        static void AutoVisible()
        {
            if (!(tips || replies || journalRead || inspectRead) || Narration.Native || PanelActive || OriginalOpen() ||
                Time.realtimeSinceStartup<lastVisibleAt || VisibleReader.Typing()) return;
            lastVisibleAt=Time.realtimeSinceStartup+.45f;
            string visible="";
            if (replies && previousConversation==null) visible=VisibleReader.Current(Project,true);
            if (tips && visible.Length==0) visible=VisibleReader.WatcherText("tooltip");
            if (journalRead && visible.Length==0) visible=VisibleReader.WatcherText("journal");
            if (inspectRead && visible.Length==0) visible=VisibleReader.WatcherText("item");
            if (visible.Length!=0 && visible!=lastVisible && !Narration.Paused) Narration.Play(Root,"",visible);
            lastVisible=visible;
        }
    }

    internal static partial class VisibleReader
    {
        internal static string WatcherText(string source)
        {
            try
            {
                if (camera==null || Typing()) return "";
                if (source=="tooltip")
                {
                    foreach (var id in new[]{"UIBaseTooltip","UITooltip"})
                    {
                        var type=GameType(id);
                        if (type==null) continue;
                        foreach (var candidate in UnityEngine.Object.FindObjectsOfType(type))
                        {
                            var tip=candidate as Behaviour;
                            if (!tip || !tip.enabled) continue;
                            string text=Group(tip.gameObject);
                            if (text.Length!=0) return text;
                        }
                    }
                    return "";
                }
                var manager=GameType(source=="journal" ? "UIJournalManager" : "UIItemInspectManager");
                object instance=Get(manager,null,"Instance");
                if (instance==null) return "";
                string[] names=source=="journal" ?
                    new[]{"ContentQuestDescLabel","ContentGlossaryBodyLabel","ContentJournalText","ContentNoteLabel","BestiaryDescription"} :
                    new[]{"FlavorTextLabel","EffectTextLabel"};
                foreach (string name in names)
                {
                    object obj=Get(manager,instance,name);
                    var component=obj as Component;
                    string text=Group(component ? component.gameObject : obj as GameObject);
                    if (text.Length!=0) return text;
                }
            }
            catch (Exception) { }
            return "";
        }
    }
}
