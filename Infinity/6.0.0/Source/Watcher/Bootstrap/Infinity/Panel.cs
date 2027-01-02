using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        static readonly List<Award> awards = new List<Award>();
        static string error, filter = "", page = "Overview", feedback = "", test = "Welcome to the Toolkit.";
        static string term = "", pronunciation = "", speaker = "";
        static string[][] catalog;
        static bool automatic, remember, readName = true, optedIn, initialized, damaged;
        static Voice edited = new Voice();
        static Rect frame = new Rect(45,45,770,505);
        static bool resetWindow;
        static float requestedWidth, requestedHeight;
        static Vector2 scroll, navigationScroll;
        static int font = 15, offset;
        static KeyCode shortcut = KeyCode.F7;
        static GUIStyle label, button, heading;
        static string Profile { get { return Path.Combine(Path.Combine(Application.persistentDataPath,"InfinityToolkit"),Project); } }
        static string VoiceFile { get { return Path.Combine(Profile,"voices.tsv"); } }
        static void Init()
        {
            if (initialized) return;
            initialized = true;
            try
            {
                Narration.Read(VoiceFile);
                edited = Narration.For("").Copy();
            }
            catch (Exception) { damaged=true; feedback="Invalid voices.tsv. Preserving it and using local defaults."; }
        }
        static partial void SpeakLine(string id, string name, string text, bool nativeVoiced)
        {
            if (nativeVoiced || automatic || remember) Narration.Stop();
            if (!automatic && !remember) return;
            Init();
            Entry e = new Entry { Id = id ?? "", Name = name ?? "", Text = text.Length > 4096 ? text.Substring(0,4096) : text, Native=nativeVoiced, Group=groupNumber };
            if (remember)
            {
                confirmHistory=false;
                lines.Add(e);
                TrimHistory(retention);
            }
            if (automatic && !nativeVoiced) Say(e);
        }
        static void Say(Entry e)
        {
            Narration.Play(Root, e.Id, readName && e.Name.Length > 0 ? e.Name + ". " + e.Text : e.Text);
        }
        static partial void Halt() { Narration.Stop(); }
        static partial void InspectionHeader(ref bool drawn);
        static partial void InspectionArt(float width);
        static partial void Shutdown()
        {
#if INFINITY_UMM
            ResetInspectionLanguage();
#endif
            error=null;
            AchievementSummary=null;
            CampaignProgress=null;
            Narration.Stop();
            Platform.Clear();
            awards.Clear(); lines.Clear(); Narration.Voices.Clear(); Narration.Aliases.Clear();
            automatic = remember = optedIn = initialized = damaged = false;
            browseCatalog = showLegacy = showStory = catalogFailure = rewardFailure = false;
            readName = true;
            catalog = null;
            ResetRewards(true);
            feedback = filter = speaker = term = pronunciation = "";
            page = "Overview"; edited = new Voice(); shortcut = KeyCode.F7; font = 15;
            ResetSpeechOptions();
            EndAccess();
            FeatureActive=featureLayout=featureCollapsed=featureFocus=revealFeature=false;
            lastRailSelection=-1; lastRailHeight=lastRailWidth=0;
            featureScroll=Vector2.zero;
            ReleasePresentation();
            test = "Welcome to the Toolkit.";
        }
        static void Close()
        {
            bool embedded=FeatureActive;
            FeatureActive=featureLayout=false;
            if (embedded) ResetPad();
            nextWatcherFeature=null;
            lastPage=page;
            ClearAccessFocus();
            if (focusSpeech) Interrupt();
            ResetRewards(false);
            Visible = false;
            AchievementSummary=null;
            Platform.Clear();
            awards.Clear();
            page = "Overview";
            filter = ""; offset=0;
            if (!embedded) GUI.FocusControl(null);
        }
        static void Refresh()
        {
            if (awards.Count!=0 && !SameAccount()) DropAwards();
            awards.Clear();
            AchievementSummary=null;
            if (Project=="Tsunami" && Store!="Steam")
            {
                Platform.Clear();
                error="No platform provider for this build.";
                return;
            }
            try
            {
                error = Store=="Local" ? "No platform provider for this build. Local tools remain available." :
                    Provider != null ? Provider(awards) : Platform.Read(awards);
                if (error == null && awards.Count == 0) error = "No reliable platform response.";
            }
            catch (Exception) { error = "Platform progress is unavailable. Check the active client and account."; }
            if (error != null) DropAwards();
            else { awardStamp=DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss 'UTC'"); pendingAward=activeAward; }
        }
        static bool HasAwards()
        {
            if (Project=="Tsunami") return Store=="Steam" && Provider!=null;
            return Project!="Imperium" || Provider!=null;
        }
        static partial void ShowAwards()
        {
            if (!HasAwards() || (!FeatureActive && OriginalOpen())) return;
            ClearAccessFocus();
            handoff=null;
            requestedUntil=0;
            ResetRewards(false);
            Init();
            revealLocked=false; activeAward=pendingAward=awardStamp=null;
            Visible = !FeatureActive; page = "Achievements"; filter = ""; scroll = Vector2.zero;
            Refresh();
        }
        static void Select(string next)
        {
            if (next=="Achievements" && !HasAwards()) return;
            ClearAccessFocus();
            if (FeatureActive) { featureFocus=revealFeature=true; featureLayout=false; }
            else GUI.FocusControl(null);
            ResetRewards(false);
            scroll = Vector2.zero;
            filter = ""; offset=0;
            if (next == "Achievements") { OpenAwards(); return; }
            Platform.Clear(); awards.Clear(); AchievementSummary=null;
            page = next;
        }
        static void Reset()
        {
            ClearAccessFocus();
            frame = new Rect(45,45,770,505);
            font = 15;
#if INFINITY_UMM
            shortcut = KeyCode.F7;
#endif
            navigationScroll=Vector2.zero;
        }
        static void ValidateAccount()
        {
            if (page!="Achievements" || awards.Count==0 || Event.current.type!=EventType.Layout) return;
            if (!SameAccount()) { DropAwards(); error="The account changed or disconnected. Refresh to continue."; }
        }
        static partial void Render()
        {
            Event e = Event.current;
            if (e == null) return;
            AccessInput(e);
            if (!Visible) return;
            Init();
            ApplyWatcherLink();
            if (page=="Achievements" && !HasAwards()) Select("Overview");
            ValidateAccount();
            frame.width = Mathf.Clamp(frame.width,Math.Min(540,Screen.width),Screen.width);
            frame.height = Mathf.Clamp(frame.height,Math.Min(355,Screen.height),Screen.height);
            frame.x = Mathf.Clamp(frame.x,0,Screen.width-frame.width);
            frame.y = Mathf.Clamp(frame.y,0,Screen.height-frame.height);
            var background = GUI.backgroundColor;
            int depth = GUI.depth;
            try
            {
                GUI.depth = -10030;
                GUI.backgroundColor=Color.white;
                PreparePresentation();
                // GUILayout returns the dragged rectangle after calling Window.
                // Apply control requests afterward so its return cannot overwrite them.
                resetWindow = false;
                requestedWidth = frame.width;
                requestedHeight = frame.height;
                BeginAccessFrame();
                frame = GUILayout.Window(600017,frame,Window,"",windowStyle);
                EndAccessFrame();
                if (resetWindow) Reset();
                else { frame.width = requestedWidth; frame.height = requestedHeight; }
            }
            finally { GUI.backgroundColor = background; GUI.depth = depth; }
        }
        static string[] Tabs()
        {
            List<string> menu = new List<string> { "Overview", "Narration", "History", "Catalog" };
            if (HasAwards()) menu.Add("Achievements");
            if (History != null) menu.Add("Legacy History");
            menu.Add("Digital Rewards");
            if (GameOptions!=null) menu.Add("Game options");
            return menu.ToArray();
        }
        static bool Click(string text)
        {
            return StyledClick(text,button);
        }
        static bool StyledClick(string text,GUIStyle style)
        {
            const string session = "Change session shortcut   /   ";
            if (text.StartsWith(session,StringComparison.Ordinal))
                text = W("Change session shortcut")+"   /   "+text.Substring(session.Length);
            bool clicked=GUILayout.Button(Prefix(text),style);
            return Track(text,true) || clicked;
        }
        static void Info(string text) { GUILayout.Label(Prefix(text),label); Track(text,false); }
        static void Window(int id)
        {
            bool decorated=false;
            InspectionHeader(ref decorated);
            if (!decorated)
                GUI.Label(new Rect(6,3,Math.Max(1,frame.width-12),27),edition.Name+"    /    Infinity features",titleStyle);
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(Math.Min(frame.width*.32f,210)));
            navigationScroll=GUILayout.BeginScrollView(navigationScroll);
            inSidebar=true;
            GUILayout.Label("INFINITY   /   6.0.0",captionStyle);
            int index = 0;
            foreach (string tab in Tabs())
            {
                ++index;
                if (StyledClick((page == tab ? "> " : "")+index+"   "+W(tab),page==tab ? selectedStyle : tabStyle)) Select(tab);
            }
            if (decorated) InspectionArt(Math.Min(frame.width*.32f,210));
            GUILayout.FlexibleSpace();
            if (CanUseTools() && StyledClick(W("Return to")+" "+edition.Name,returnStyle))
            { Close(); handoff=OpenTools; }
            if (Click(W("Reset window"))) resetWindow = true;
            if (Click(W("Close"))) Close();
            GUILayout.EndScrollView();
            GUILayout.EndVertical();
            GUILayout.BeginVertical();
            inSidebar=false;
            GUILayout.Label(Store+"    /    "+Version,captionStyle);
            GUILayout.Label(W(page),heading);
            try { PageContent(); }
            finally { GUILayout.EndVertical(); GUILayout.EndHorizontal(); }
            GUI.DragWindow(new Rect(0,0,frame.width,31));
        }
        static void PageContent()
        {
            scroll = GUILayout.BeginScrollView(scroll);
            try
            {
                if (page == "Overview") Overview();
                else if (page == "Narration") Narrator();
                else if (page == "History") Replay();
                else if (page == "Catalog") Catalog();
                else if (page == "Digital Rewards") DigitalRewards();
                else if (page == "Achievements") Awards();
                else if (page == "Legacy History" && History != null) History();
                else if (page=="Game options" && GameOptions!=null) GameOptions();
            }
            finally { GUILayout.EndScrollView(); }
        }
        static void Overview()
        {
            WatcherOverview();
#if INFINITY_UMM
            InspectionLanguageMenu();
#endif
            if (!FeatureActive)
            {
                Info("Window width and height");
                requestedWidth = GUILayout.HorizontalSlider(frame.width,Math.Min(540,Screen.width),Screen.width);
                requestedHeight = GUILayout.HorizontalSlider(frame.height,Math.Min(355,Screen.height),Screen.height);
            }
            if (Click("Change session shortcut   /   "+ShortcutText()))
                #if INFINITY_UMM
                shortcut = shortcut==KeyCode.F7 ? KeyCode.I : shortcut==KeyCode.I ? KeyCode.U : shortcut==KeyCode.U ? KeyCode.Y : KeyCode.F7;
#else
                feedback=NewIEMod.WatcherShortcuts.CycleInfinity();
#endif
        }
        static void Narrator()
        {
            automatic = Option(automatic,W("Read newly reported unvoiced lines"));
            readName = Option(readName,W("Read speaker names"));
            SpeechOptions();
            focusSpeech=Option(focusSpeech,W("Speak focused Toolkit rows"));
            Info("Ctrl + Shift + Space repeats the focused row. The page reader omits text fields.");
            Info(Project=="Tsunami" ? "Outside Infinity, Ctrl + Shift + R reads replies and Ctrl + Shift + L reads the selected menu control." :
                "Outside Infinity, Ctrl + Shift + Space reads a hovered or selected label. Ctrl + Shift + R reads the conversation or reply panel.");
            if (Click(W("Read this page"))) ReadPage();
            Info("Ctrl + Shift + Backspace stops speech. Native dialogue takes priority. Use History to select a speaker.");
            GUILayout.BeginHorizontal();
            if (Click(W("Default voice"))) { speaker=""; edited=Narration.For("").Copy(); }
            if (Click(W("Stop"))) Interrupt();
            GUILayout.EndHorizontal();
            Info(SpeakerName(speaker)+"   /   "+W("Enter an installed voice or leave blank"));
            edited.Name=GUILayout.TextField(edited.Name,128);
            Info(W("Language override, for example en-US"));
            edited.Locale=GUILayout.TextField(edited.Locale,32);
            Info(W("Rate")+"   "+edited.Rate); edited.Rate=(int)GUILayout.HorizontalSlider(edited.Rate,-10,10);
            Info(W("Pitch")+"   "+edited.Pitch+"%"); edited.Pitch=(int)GUILayout.HorizontalSlider(edited.Pitch,-40,40);
            Info(W("Volume")+"   "+edited.Volume); edited.Volume=(int)GUILayout.HorizontalSlider(edited.Volume,0,100);
            Info(W("Pronunciation   /   word and spoken form"));
            term=GUILayout.TextField(term,128); pronunciation=GUILayout.TextField(pronunciation,128);
            if (Click(W("Apply voice and pronunciation")))
            {
                if (Narration.Valid(edited) && ValidTerm())
                {
                    Narration.Voices[speaker]=edited.Copy();
                    if (term.Length != 0)
                    {
                        if (pronunciation.Length == 0) Narration.Aliases.Remove(term);
                        else Narration.Aliases[term]=pronunciation;
                    }
                    ReaderFeedback("Applied for this session.");
                }
                else ReaderFeedback("Check the voice, language and single-word pronunciation.");
            }
            if (!damaged && Click(W("Save voice settings locally")))
            {
                try { Narration.Save(VoiceFile); ReaderFeedback("Saved applied settings in the game profile."); }
                catch (Exception) { ReaderFeedback("Settings could not be saved. Existing file preserved."); }
            }
            Info(W(feedback));
            test=GUILayout.TextField(test,512);
            if (Click(W("Preview draft voice and pronunciation"))) SampleDraft();
            Info(W(Narration.Status));
        }
        static void Search()
        {
            GUI.SetNextControlName("InfinitySearch");
            string next=GUILayout.TextField(filter,128);
            if (next!=filter) { filter=next; offset=0; }
        }
        static bool Match(string text)
        {
            return CultureInfo.InvariantCulture.CompareInfo.IndexOf(text,filter,CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)>=0;
        }
        public static string AchievementSummary;
        public static Func<string> CampaignProgress;
        static void Awards()
        {
            if (CampaignProgress!=null)
            {
                try { Info(CampaignProgress()); }
                catch (Exception) { Info("Campaign tracking unavailable."); }
            }
            if (Store=="Local") { Info("No platform provider for this build. Local tools remain available."); return; }
            Info(Store+"   /   "+W("Platform achievements only"));
            if (Click(W("Refresh from current account"))) Refresh();
            if (error!=null) { Info("Unavailable or stale. No locked states inferred."); Info(error); return; }
            int earned=0;
            foreach (Award a in awards) if (a.Earned) earned++;
            Info(!String.IsNullOrEmpty(AchievementSummary) ? AchievementSummary :
                Platform.Partial ? "Galaxy returned "+awards.Count+" results for game IDs. Platform total unknown." :
                W("Earned")+" "+earned+" / "+awards.Count+"   /   "+W("Filter by name or description"));
            if (!String.IsNullOrEmpty(AchievementSummary)) Info(W("Filter by name or description"));
            AccountRows();
        }
        static void Catalog()
        {
            if (!browseCatalog) { WatcherLink("Overview", "Enable catalog browsing"); return; }
            if (catalogFailure) { Info(W("Catalog unavailable. Check the selected game package.")); if (Click(W("Retry catalog"))) catalogFailure=false; return; }
            if (catalog==null)
            {
                try
                {
                    string path = Path.Combine(Path.Combine(Root,"InfinityToolkit"),Project+".tsv");
                    if (new FileInfo(path).Length>4194304) throw new InvalidDataException();
                    var data = new List<string[]>();
                    foreach (string row in File.ReadAllLines(path,System.Text.Encoding.UTF8))
                    {
                        var fields=row.Split('\t');
                        if (fields.Length!=5 || fields[0]!=Project || data.Count>=4096) throw new InvalidDataException();
                        data.Add(fields);
                    }
                    var ids=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
                    if (data.Count!=WatcherIndex.Rows.Count || data.Exists(a=>!ids.Add(a[1]) || !WatcherIndex.Rows.ContainsKey(a[1]) ||
                        WatcherIndex.Rows[a[1]][4]!=a[2])) throw new InvalidDataException();
                    catalog=data.ToArray(); catalogFailure=false;
                }
                catch (Exception) { catalogFailure=true; Info(W("Catalog unavailable. Check the selected game package.")); if (Click(W("Retry catalog"))) catalogFailure=false; return; }
            }
            Browse();
        }
    }
}
