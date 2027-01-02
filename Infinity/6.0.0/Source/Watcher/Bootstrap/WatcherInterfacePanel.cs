#if BEPINEX
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    public static partial class ModMain
    {
        private static string hudMessage="", hudProfileName="";
        private static int hudProfileIndex, cleanIndex;
        private static bool confirmProfileDelete;
        private static WatcherInterfaceProfile previewBefore;
        private static int previewUndo;
        private static int watchedWidth,watchedHeight;
        private static bool watchedController,awaitingDisplay;
        private static float stableAfter;
        private static UISettings lastAuto;
        private static int lastPanels,lastDialogue,lastIcons;

        private static void CheckHudDisplay()
        {
            if (!Active || settings==null || !settings.SwitchHudProfiles)
            {
                watchedWidth=0; awaitingDisplay=false; lastAuto=null;
                return;
            }
            if (watchedWidth!=Screen.width || watchedHeight!=Screen.height || watchedController!=BepInExOptions.ControllerActive)
            {
                watchedWidth=Screen.width; watchedHeight=Screen.height; watchedController=BepInExOptions.ControllerActive;
                awaitingDisplay=true; stableAfter=Time.realtimeSinceStartup+1f;
            }
            if (!awaitingDisplay || Time.realtimeSinceStartup<stableAfter || !Application.isFocused || !GameState.IsInGameSession ||
                GameState.IsLoading || GameState.InCombat || GameState.IsCutsceneOrConversationRunning() || Cutscene.CutsceneActive ||
                UIFeatures.LayoutEditorOpen || Toolkit.Reviewing || BepInExOptions.Open || previewBefore!=null) return;
            awaitingDisplay=false;
            try
            {
                var selected=WatcherInterfaceProfile.Match(settings.InterfaceProfiles,watchedWidth,watchedHeight,watchedController);
                if (selected==null) return;
                if (settings.InterfaceChanged && !(lastAuto!=null && WatcherInterfacePolicy.SameUI(lastAuto,settings.UI) &&
                    lastPanels==settings.HudSizing && lastDialogue==settings.TalkSizing && lastIcons==settings.BagIconSizing))
                { hudMessage="Automatic switching skipped to protect pending HUD edits."; return; }
                hudMessage="";
                UseProfile(selected);
                if (hudMessage.Length!=0) return;
                lastAuto=settings.UI.Clone(); lastPanels=settings.HudSizing; lastDialogue=settings.TalkSizing; lastIcons=settings.BagIconSizing;
                hudMessage="Applied HUD profile "+selected.Name+" for this display and input.";
            }
            catch (Exception error) { hudMessage="HUD profile unchanged. "+error.Message; }
        }

        private static void HudButton(string label, Action callback)
        {
            if (!OptionsGui.Button(label)) return;
            BepInExOptions.QueueControlsAction(label, () =>
            {
                try { hudMessage=""; callback(); }
                catch (Exception ex) { hudMessage="Could not apply this change. "+ex.Message; }
            });
        }
        internal static bool OpenInterfaceEditor()
        {
            if (UIFeatures.LayoutEditorOpen) return true;
            if (!Active || !GameState.IsInGameSession || GameState.IsLoading ||
                GameState.InCombat || GameState.IsCutsceneOrConversationRunning() || Toolkit.Reviewing)
            { hudMessage="Enable the Toolkit and load a game outside combat or dialogue first."; return false; }
            if (UIFeatures.OpenLayoutEditor())
            { hudMessage="Return to the game to drag HUD elements. Cancel restores the previous layout."; return true; }
            hudMessage="The game HUD is not ready. Try again after loading.";
            return false;
        }

        private static bool SetInterface(UISettings value)
        {
            if (UIFeatures.LayoutEditorOpen)
            { hudMessage="Finish or cancel Customize HUD before editing this page."; return false; }
            if (!ConfigureUI(value)) { hudMessage="The interface change was refused. Check the status above."; return false; }
            settings.InterfaceProfile="Custom";
            guiUiDraft=guiUiSource=null;
            return true;
        }

        internal static bool ToggleInterfaceClean()
        {
            if (settings==null || settings.UI==null || UIFeatures.LayoutEditorOpen || Toolkit.Reviewing) return false;
            bool restore=settings.HudBeforeClean>=0 && settings.HudBeforeClean<=31;
            int old=WatcherInterfacePolicy.Flags(settings.UI);
            var next=restore ? WatcherInterfacePolicy.RestoreAppearance(settings.UI,settings.HudBeforeClean)
                             : WatcherInterfacePolicy.Appearance(settings.UI,2);
            if (!SetInterface(next)) return false;
            settings.HudBeforeClean=restore ? -1 : old;
            return true;
        }

        private static WatcherInterfaceProfile CaptureProfile(string name)
        {
            return new WatcherInterfaceProfile {
                Name=name, Layout=WatcherInterfacePolicy.CopyLayout(new UISettings(),settings.UI),
                Panels=settings.HudSizing, Dialogue=settings.TalkSizing, Icons=settings.BagIconSizing,
                Width=Screen.width, Height=Screen.height, Controller=BepInExOptions.ControllerActive
            };
        }
        private static void UseProfile(WatcherInterfaceProfile profile)
        {
            profile.Validate();
            if (!SetInterface(WatcherInterfacePolicy.CopyLayout(settings.UI,profile.Layout))) return;
            settings.HudSizing=profile.Panels;
            settings.TalkSizing=profile.Dialogue;
            settings.BagIconSizing=profile.Icons;
            settings.InterfaceProfile=profile.Name;
            settings.HudBeforeClean=-1;
            WatcherViewport.Disable();
        }
        private static void PreviewProfile(WatcherInterfaceProfile profile)
        {
            if (previewBefore==null)
            {
                previewBefore=CaptureProfile(settings.InterfaceProfile ?? "Custom");
                previewUndo=settings.HudBeforeClean;
            }
            UseProfile(profile);
        }
        private static void StoreProfile(WatcherInterfaceProfile newProfile, int replace=-1)
        {
            var list=new List<WatcherInterfaceProfile>(settings.InterfaceProfiles);
            newProfile.Validate();
            if (WatcherInterfacePolicy.Profiles.Any(n=>String.Equals(newProfile.Name,n,StringComparison.OrdinalIgnoreCase)) ||
                list.Where((p,i)=>i!=replace).Any(p=>String.Equals(p.Name,newProfile.Name,StringComparison.OrdinalIgnoreCase)))
                throw new ArgumentException("Choose a unique profile name.");
            if (replace>=0) list[replace]=newProfile;
            else if (list.Count<32) list.Add(newProfile);
            else throw new ArgumentException("Remove a custom profile first. The limit is 32.");
            settings.InterfaceProfiles=list.ToArray();
            hudProfileIndex=WatcherInterfacePolicy.Profiles.Length+list.IndexOf(newProfile);
            hudMessage="Profile updated. Save preferences keeps this collection.";
        }
        private static void ProfilePanel()
        {
            if (settings.InterfaceProfiles==null) settings.InterfaceProfiles=new WatcherInterfaceProfile[0];
            if (settings.InterfaceProfiles.Any(p=>p==null || p.Layout==null || String.IsNullOrEmpty(p.Name)))
            {
                GUILayout.Label("A saved HUD profile is incomplete. Restore the preferences file to manage this collection.");
                return;
            }
            var names=WatcherInterfacePolicy.Profiles.Concat(settings.InterfaceProfiles.Select(p=>p.Name)).ToArray();
            settings.SwitchHudProfiles=OptionsGui.Toggle(settings.SwitchHudProfiles,"Switch HUD profile on display or input change");
            GUILayout.Label("While exploring, resolution matches take priority over aspect matches. Pending layout changes and tied matches stop switching.");
            if (hudProfileIndex<0 || hudProfileIndex>=names.Length) hudProfileIndex=0;
            DrawChoice("HUD profile",hudProfileIndex,names,i=>{ hudProfileIndex=i; confirmProfileDelete=false; },39101);
            int custom=hudProfileIndex-WatcherInterfacePolicy.Profiles.Length;
            var selected=custom>=0 ? settings.InterfaceProfiles[custom] :
                names[hudProfileIndex]=="Custom" ? CaptureProfile("Custom") : WatcherInterfaceProfile.Preset(hudProfileIndex);
            string detail=selected.Width>0 ? selected.Width+" × "+selected.Height+"  "+
                WatcherInterfacePolicy.Aspect(selected.Width,selected.Height)+(selected.Controller?"  Controller":"  Keyboard") : "Built-in preset";
            GUILayout.Label(detail+"   •   "+(WatcherInterfacePolicy.SameLayout(settings.UI,selected.Layout) ?
                "Same layout" : "Different layout")+"   •   "+WatcherViewport.SizingSummary(selected));
            HudButton("Preview selected profile",()=>PreviewProfile(selected));
            if (previewBefore!=null)
            {
                HudButton("Keep preview",()=>{ previewBefore=null; hudMessage="Preview kept. Save preferences to keep it for future sessions."; });
                HudButton("Restore before preview",()=>{
                    UseProfile(previewBefore);
                    if (hudMessage.Length==0) { settings.HudBeforeClean=previewUndo; previewBefore=null; }
                });
            }
            GUILayout.Label("Profile name   •   Use a unique name up to 48 characters.");
            hudProfileName=OptionsGui.PathField("HUD profile name",hudProfileName) ?? "";
            HudButton("Create from current layout",()=>StoreProfile(CaptureProfile(hudProfileName.Trim())));
            HudButton("Copy selected profile",()=>{
                var copy=selected.Copy(hudProfileName.Trim());
                copy.Association=0; StoreProfile(copy);
            });
            if (custom>=0)
            {
                HudButton("Rename selected profile",()=>{
                    var renamed=selected.Copy(hudProfileName.Trim()); StoreProfile(renamed,custom);
                    if (settings.InterfaceProfile==selected.Name) settings.InterfaceProfile=renamed.Name;
                });
                HudButton("Update profile from current display",()=>{
                    var updated=CaptureProfile(selected.Name);
                    updated.Association=selected.Association; StoreProfile(updated,custom);
                });
                GUILayout.Label("Match this profile to the current display and input");
                int match=OptionsGui.SelectionGrid("Profile association",selected.Association,
                    new[]{"Off","Resolution","Aspect ratio"},3);
                if (match!=selected.Association)
                {
                    selected.Association=match;
                    selected.Width=Screen.width; selected.Height=Screen.height;
                    selected.Controller=BepInExOptions.ControllerActive;
                    watchedWidth=0;
                }
                if (!confirmProfileDelete) HudButton("Delete selected profile",()=>confirmProfileDelete=true);
                else
                {
                    HudButton("Cancel deletion",()=>confirmProfileDelete=false);
                    HudButton("Confirm deletion of "+selected.Name,()=>{
                        settings.InterfaceProfiles=settings.InterfaceProfiles.Where((p,i)=>i!=custom).ToArray();
                        if (settings.InterfaceProfile==selected.Name) settings.InterfaceProfile="Custom";
                        hudProfileIndex=0; confirmProfileDelete=false;
                    });
                }
            }
            GUILayout.Label("Exchange WatcherHUD.xml in the Toolkit directory. Custom PNG files stay separate.");
            HudButton("Export selected profile",()=>{
                Settings.ExchangeProfile(installationPath,selected.Copy(selected.Name));
                hudMessage="Exported WatcherHUD.xml.";
            });
            HudButton("Import as new profile",()=>{
                var profile=Settings.ExchangeProfile(installationPath,null);
                StoreProfile(profile.Copy(String.IsNullOrWhiteSpace(hudProfileName) ? profile.Name : hudProfileName.Trim()));
            });
        }

        private static void SaveInterfaceLayout(UISettings layout)
        {
            var before=settings.UI;
            if (!WatcherInterfacePolicy.SameUI(before,layout) && !ConfigureUI(layout))
                throw new InvalidOperationException("HUD layout was refused.");
            try { settings.WriteHud(installationPath,settings.UI); }
            catch
            {
                if (!ReferenceEquals(before,settings.UI) && !ConfigureUI(before))
                    throw new InvalidOperationException("Layout write and recovery failed. Check the active HUD before continuing.");
                throw;
            }
        }

        private static void RestoreInterface(bool defaults)
        {
            if (!SetInterface(defaults ? new UISettings() : settings.SavedInterface.Clone())) return;
            settings.HudSizing=defaults ? 0 : settings.SavedPanels;
            settings.TalkSizing=defaults ? 0 : settings.SavedDialogue;
            settings.BagIconSizing=defaults ? 0 : settings.SavedIcons;
            settings.HudBeforeClean=defaults ? -1 : settings.SavedUndo;
            settings.InterfaceProfile=defaults ? "Original" : settings.SavedProfile;
            previewBefore=null;
            WatcherViewport.Disable();
        }

        private static void DrawInterfacePage()
        {
            if (settings.SavedInterface==null) settings.CaptureInterfaceDefaults();
            GUILayout.Label("HUD profile   "+settings.InterfaceProfile+"   •   "+Screen.width+" × "+Screen.height+
                "   •   "+WatcherInterfacePolicy.Aspect(Screen.width,Screen.height));
            GUILayout.Label(settings.InterfaceChanged ? "HUD or presentation changes pending." : "HUD and presentation match saved or initial values.");
            GUILayout.Label(hudMessage);
            HudButton("Customize HUD",()=>OpenInterfaceEditor());
            if (OptionsGui.ChoiceButton("Window settings","window.interface.settings","Window settings")) BepInExOptions.ShowWindowSettings();
            if (UIFeatures.LayoutEditorOpen)
            {
                GUILayout.Label("Return to the game to finish editing, or cancel here.");
                UIFeatures.DrawEditorActions();
                HudButton("Cancel HUD edit",()=>UIFeatures.CloseLayoutEditor(false));
                return;
            }
            if (WatcherSections.Begin("Game sizing")) WatcherViewport.Draw(settings);
            if (WatcherSections.Begin("HUD appearance"))
            {
                GUILayout.Label("Clean UI hides artwork. It leaves sizing, positions and custom PNG activation unchanged.");
                HudButton(settings.HudBeforeClean>=0 ? "Restore previous HUD" : "Apply Clean UI",()=>ToggleInterfaceClean());
                DrawChoice("Artwork preset",cleanIndex,WatcherInterfacePolicy.Presets,i=>cleanIndex=i,39102);
                int proposal=cleanIndex;
                string comparison="Current • "+WatcherInterfacePolicy.AppearanceSummary(settings.UI,7)+
                    "\n"+WatcherInterfacePolicy.Presets[proposal]+" • "+WatcherInterfacePolicy.AppearanceSummary(settings.UI,proposal);
                GUILayout.Label(comparison);
                if (OptionsGui.Button("Read artwork comparison aloud"))
                    InfinityToolkit.Narration.Play(InfinityToolkit.Hub.Root,"",comparison);
                HudButton("Apply artwork preset",()=>{
                    if (WatcherInterfacePolicy.Flags(settings.UI)==WatcherInterfacePolicy.AppearanceFlags(settings.UI,proposal))
                    { hudMessage="This appearance is already active. Previous HUD restoration remains available if recorded."; return; }
                    var before=WatcherInterfacePolicy.Flags(settings.UI);
                    if (SetInterface(WatcherInterfacePolicy.Appearance(settings.UI,proposal))) settings.HudBeforeClean=before;
                });
            }
            if (WatcherSections.Begin("HUD profiles")) ProfilePanel();
            if (guiUiDraft==null || !ReferenceEquals(guiUiSource,settings.UI))
            { guiUiSource=settings.UI; guiUiDraft=settings.UI.Clone(); }
            if (UIFeatures.DrawSettings(guiUiDraft) && !WatcherInterfacePolicy.SameUI(guiUiDraft,settings.UI))
            {
                bool changedLayout=!WatcherInterfacePolicy.SameLayout(guiUiDraft,settings.UI);
                if (ConfigureUI(guiUiDraft))
                {
                    guiUiSource=settings.UI;
                    if (changedLayout) { settings.HudBeforeClean=-1; settings.InterfaceProfile="Custom"; }
                }
                else guiUiDraft=null;
            }
            GUILayout.Label("Save layout writes positions, HUD options and artwork only. Save preferences writes every page and the profile collection.");
            HudButton("Save layout",()=>{ SaveInterfaceLayout(settings.UI); hudMessage="HUD layout saved."; });
            HudButton("Restore interface defaults",()=>RestoreInterface(true));
            HudButton("Revert interface changes",()=>RestoreInterface(false));
        }
    }
}
#endif
