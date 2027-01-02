#if BEPINEX
using System;
using System.Linq;
using UnityEngine;
using InfinityToolkit;

namespace NewIEMod
{
    public static partial class UIFeatures
    {
        private static int defenseTier;
        private static readonly string[] tiers={"Game default","Discovered","Expanded","Full"};
        private static readonly string[] anchors={"Pointer","Top left","Top right","Bottom left","Bottom right"};
        private static readonly string[] scenes={"Exploration","Combat","Conversation","Inventory","Injured party","Visible enemy tooltip"};
        private static readonly WatcherInspectionClock clock=new WatcherInspectionClock();
        private static readonly UIOwnership artworkOwners=new UIOwnership();
        private static bool conceal=true;
        private static string pinned="", inspected="", lastVisible="";
        private static float nextSample;
        private static GameObject inspectionPlayer;
        private static int inspectionScene;

        private static void ClearInspection()
        {
            pinned=inspected=lastVisible="";
            nextSample=0;
            clock.Clear();
            inspectionPlayer=null;
            visibleObjects.Clear(); scannedObjects=false;
        }
        private static void ConcealArtwork(GameObject obj)
        {
            if (conceal && obj && obj.activeSelf)
                artworkOwners.Set(obj,"active",()=>obj.activeSelf,v=>obj.SetActive(v),false);
        }
        private static void ApplyArtwork()
        {
            var trim=Find(paths[3]);
            if (trim && current.HideHudTexture) ConcealArtwork(trim.gameObject);
            if (current.HideButtonBackgrounds)
                for (int i=5;i<=6;i++)
                {
                    var group=Find(paths[i]);
                    if (!group) continue;
                    for (int n=0;n<group.childCount;n++)
                    {
                        var bg=group.GetChild(n).Find("Background");
                        if (bg) ConcealArtwork(bg.gameObject);
                    }
                }
            if (!current.DisablePortraitHighlights) return;
            foreach (var target in portraitTransforms)
            {
                var h=target ? target.Find("StupidPanelBack") : null;
                if (h) ConcealArtwork(h.gameObject);
            }
        }
        private static bool HasVisibleEnemy()
        {
            foreach (var tip in tipValues.Keys)
            {
                if (!tip || !tip.isActiveAndEnabled || !tip.SelectedCharacter) continue;
                var faction=tip.SelectedCharacter.GetComponent<Faction>();
                if (faction && faction.IsHostile(GameState.s_playerCharacter.gameObject) &&
                    VisibleReader.WatcherTooltip(tip.gameObject).Length>0) return true;
            }
            return false;
        }
        private static int CurrentSceneFlags(int requested)
        {
            if (GameState.IsCutsceneOrConversationRunning()) return 4;
            if (UIInventoryManager.Instance && UIInventoryManager.Instance.IsVisible) return 8;
            int result=GameState.InCombat ? 2 : 1;
            if ((requested&16)!=0)
                foreach (var member in PartyMemberAI.PartyMembers)
                {
                    var hp=member ? member.GetComponent<Health>() : null;
                    if (hp && hp.CurrentHealth<hp.MaxHealth) { result|=16; break; }
                }
            if ((requested&32)!=0 && HasVisibleEnemy()) result|=32;
            return result;
        }
        private static bool InWorld()
        {
            return enabled && GameState.IsInGameSession && GameState.s_playerCharacter && !GameState.IsLoading &&
                !Cutscene.CutsceneActive && GameState.ApplicationIsFocused;
        }
        private static void UpdateInspection()
        {
            var t=current.Inspection;
            bool live=InWorld();
            bool focused=t.Context && (BepInExOptions.Open || editorOpen || UICamera.hoveredObject ||
                (GameInput.UsingGamepad && UICamera.selectedObject) || (InGameHUD.Instance && InGameHUD.Instance.HighlightActive));
            bool hide=!t.Context || live && !focused && t.Hide(CurrentSceneFlags(t.Scenes),false,false);
            if (hide!=conceal)
            {
                conceal=hide;
                if (hide && uiRoot && (current.EnableCustomUI || current.ArtworkOnly)) ApplyArtwork();
                if (!hide) artworkOwners.Restore();
            }
            artworkOwners.Prune();
            if (!live || GameState.IsCutsceneOrConversationRunning())
            {
                ClearInspection();
                return;
            }
            var player=GameState.s_playerCharacter.gameObject;
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if (inspectionPlayer!=player || inspectionScene!=scene)
            {
                ClearInspection(); inspectionPlayer=player; inspectionScene=scene;
            }
            if (!t.Card || pinned.Length>0 || !InGameHUD.Instance || !InGameHUD.Instance.ShowHUD ||
                BepInExOptions.Open || editorOpen || Hub.Visible || VisibleReader.Typing()) return;
            float now=Time.realtimeSinceStartup;
            if (now>=nextSample)
            {
                nextSample=now+.1f;
                lastVisible=VisibleReader.Current("Aeternum",false);
                if (String.IsNullOrEmpty(lastVisible)) lastVisible=ReadCurrentTip();
            }
            if (clock.Sample(lastVisible ?? "",now,t) && t.Read)
                Narration.Play(Hub.Root,"",clock.Text);
        }
        private static string ReadCurrentTip()
        {
            foreach (var tip in tipValues.Keys)
            {
                if (!tip || !tip.isActiveAndEnabled || !tip.SelectedCharacter || !tip.SelectedCharacter.gameObject.activeInHierarchy) continue;
                if (!IsParty(tip) && current.Inspection.Level(current.AlwaysRevealEnemyDefenses)==0) continue;
                string text=VisibleReader.WatcherTooltip(tip.gameObject);
                if (text.Length!=0) return text;
            }
            return "";
        }
        private static void DrawInspectionCard()
        {
            var t=current.Inspection;
            string text=pinned.Length==0 ? clock.Text : pinned;
            if (!t.Card || String.IsNullOrEmpty(text) || !InWorld() || GameState.IsCutsceneOrConversationRunning() ||
                editorOpen || BepInExOptions.Open || Hub.Visible || !InGameHUD.Instance || !InGameHUD.Instance.ShowHUD ||
                VisibleReader.Typing() || Event.current.type!=EventType.Repaint) return;
            // Draw without registering controls or covering native input targets.
            var style=new GUIStyle(GUI.skin.label) {wordWrap=true,richText=false,fontSize=t.Font,clipping=TextClipping.Clip};
            style.normal.textColor=Color.white;
            float w=Mathf.Min(Screen.width,t.Width);
            if (w<70 || Screen.height<70) return;
            float h=Mathf.Min(Screen.height*.45f,style.CalcHeight(new GUIContent(text),w-24)+22);
            var pointer=Event.current.mousePosition;
            var p=t.Origin(Screen.width,Screen.height,w,h,pointer.x,pointer.y);
            var before=GUI.color;
            try
            {
                GUI.color=new Color(.03f,.06f,.08f,t.Opacity*.01f);
                GUI.DrawTexture(new Rect(p.x,p.y,w,h),Texture2D.whiteTexture);
                GUI.color=Color.white;
                GUI.Label(new Rect(p.x+12,p.y+10,w-24,h-20),text,style);
            }
            finally { GUI.color=before; }
        }
        private static string PartyInspection(CharacterStats target)
        {
            if (!target || !target.IsPartyMember || !target.gameObject.activeInHierarchy) return "";
            var hp=target.GetComponent<Health>();
            string summary=target.Name();
            if (hp) summary+="   •   Health "+Math.Round(hp.CurrentHealth)+" / "+Math.Round(hp.MaxHealth)+
                "   •   Endurance "+Math.Round(hp.CurrentStamina)+" / "+Math.Round(hp.MaxStamina);
            foreach (var tip in tipValues.Keys)
                if (tip && tip.isActiveAndEnabled && tip.SelectedCharacter==target)
                    summary+="   "+VisibleReader.WatcherTooltip(tip.gameObject);
            return summary;
        }
        private static void CaptureInspection(string text)
        {
            inspected=text ?? "";
            if (inspected.Length>0 && current.Inspection.Read) Narration.Play(Hub.Root,"",inspected);
        }
        private static int CardSlider(string name,int value,int min,int max,int step)
        {
            GUILayout.Label(name+"   "+value);
            return (int)OptionsGui.SteppedSlider(name,value,min,max,step);
        }
        private static void DrawInspectionOptions(UISettings s)
        {
            var t=s.Inspection;
            if (WatcherSections.Begin("Tooltips and enemy information"))
            {
                s.OneTooltip=OptionsGui.Toggle(s.OneTooltip,"One hovered character tooltip when highlighting");
                s.InstantHighlightTooltips=OptionsGui.Toggle(s.InstantHighlightTooltips,"Show hovered interface tooltips immediately while highlighting");
                s.WorldPartyTooltips=OptionsGui.Toggle(s.WorldPartyTooltips,"Place party tooltips over world models when hovering their models");
                GUILayout.Label("Discovered repeats visible enemy tooltips on the inspection card. Expanded reveals exact defenses. Full also reveals damage reduction. Extra data can spoil discovery.");
                int requested=s.AlwaysRevealEnemyDefenses ? t.Level(true) : t.Information;
                int chosen=OptionsGui.SelectionGrid("Enemy information",requested,tiers,2);
                if (chosen!=requested) { t.Information=chosen; s.AlwaysRevealEnemyDefenses=false; GUI.changed=true; }
                bool before=GUI.enabled;
                try
                {
                    GUI.enabled=before && chosen>=2;
                    s.AlwaysRevealEnemyDefenses=OptionsGui.Toggle(s.AlwaysRevealEnemyDefenses,"Allow extra enemy information before discovery");
                }
                finally { GUI.enabled=before; }
                if (chosen>=2 && !s.AlwaysRevealEnemyDefenses) t.Information=chosen;
                GUILayout.Label("Active enemy information   •   "+tiers[t.Level(s.AlwaysRevealEnemyDefenses)]+"   •   Combat and bestiary progress stay unchanged.");
            }
            if (WatcherSections.Begin("Inspection card"))
            {
                GUILayout.Label("Configure an extra reading card for visible labels. The game keeps its own tooltip timing and size.");
                t.Card=OptionsGui.Toggle(t.Card,"Show inspection card in game");
                t.Read=OptionsGui.Toggle(t.Read,"Read inspected text aloud");
                t.ShowMs=CardSlider("Delay before showing (ms)",t.ShowMs,0,2000,50);
                t.HideMs=CardSlider("Delay before hiding (ms)",t.HideMs,0,2000,50);
                t.Width=CardSlider("Card width",t.Width,240,720,10);
                t.Font=CardSlider("Card text size",t.Font,12,32,1);
                t.Opacity=CardSlider("Card background opacity (%)",t.Opacity,30,100,5);
                t.Anchor=OptionsGui.SelectionGrid("Position inspection card",t.Anchor,anchors,2);
                t.X=CardSlider("Card horizontal offset",t.X,-800,800,5);
                t.Y=CardSlider("Card vertical offset",t.Y,-800,800,5);
                if (OptionsGui.Button("Restore inspection card defaults"))
                {
                    var reset=WatcherInspectionOptions.Defaults;
                    reset.Information=t.Information; reset.Context=t.Context; reset.Scenes=t.Scenes;
                    t=reset; GUI.changed=true;
                }
                if (InWorld() && !GameState.IsCutsceneOrConversationRunning())
                {
                    GUILayout.Label("Select a party member or inspect text already shown by the game. Unseen objects and inactive labels are unavailable.");
                    foreach (var member in PartyMemberAI.PartyMembers)
                    {
                        var actor=member ? member.GetComponent<CharacterStats>() : null;
                        if (actor && actor.IsPartyMember && actor.gameObject.activeInHierarchy &&
                            OptionsGui.Button("Inspect "+actor.Name())) CaptureInspection(PartyInspection(actor));
                    }
                    if (OptionsGui.Button("Inspect last visible label")) CaptureInspection(lastVisible);
                    if (OptionsGui.Button("Inspect visible character tooltip")) CaptureInspection(ReadCurrentTip());
                    DrawObjectInspection();
                    GUILayout.Label(inspected.Length==0 ? "No readable selection." : inspected);
                    if (OptionsGui.Button("Read inspection aloud") && inspected.Length>0) Narration.Play(Hub.Root,"",inspected);
                    if (OptionsGui.Button("Pin snapshot to card") && inspected.Length>0)
                    {
                        var snapshot=inspected;
                        if (!t.Card) { t.Card=true; GUI.changed=true; }
                        BepInExOptions.QueueControlsAction("Pin snapshot to card",()=> {
                            if (current.Inspection.Card && InWorld()) { inspected=pinned=snapshot;
                                inspectionPlayer=GameState.s_playerCharacter.gameObject;
                                inspectionScene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle; }
                        });
                    }
                    if (OptionsGui.Button("Unpin snapshot")) { pinned=""; clock.Clear(); nextSample=0; }
                    GUILayout.Label(pinned.Length==0 ? "No pinned snapshot." : "Pinned until scene change or a settings edit.");
                }
                else GUILayout.Label("Enable the Toolkit and load a game outside dialogue to inspect characters.");
            }
            if (WatcherSections.Begin("HUD visibility"))
            {
                t.Context=OptionsGui.Toggle(t.Context,"Hide chosen artwork only in selected situations");
                GUILayout.Label("Select artwork below. Hover, controller focus and highlight restore it. Controls and actions stay available.");
                for (int i=0;i<scenes.Length;i++)
                {
                    int mask=1<<i;
                    if (OptionsGui.Toggle((t.Scenes&mask)!=0,"Hide artwork during "+scenes[i])) t.Scenes|=mask;
                    else t.Scenes&=~mask;
                }
            }
            s.Inspection=t;
        }
    }
}
#endif
