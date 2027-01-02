#if BEPINEX
using System;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal sealed class WatcherKillReceipt
    {
        private bool used;
        internal bool Claim(int before,int after,int scene,int activeScene,bool live)
        {
            if (used || !live || scene!=activeScene || before<=0 || before>=Int32.MaxValue || after!=before+1) return false;
            used=true; return true;
        }
    }
    public static partial class DebugTools
    {
        // Console commands run before the native input owner relinquishes the
        // keyboard. Defer opening the same Tools page until Options owns input.
        private sealed class ToolRequest
        {
            internal bool Model, AskedOptions;
            private readonly object player=GameState.s_playerCharacter;
            private readonly int scene=GameState.NumSceneLoads;
            private readonly float deadline=Time.realtimeSinceStartup+12f;
            internal bool Valid()
            {
                return enabled && ModMain.Active && GameState.IsInGameSession && !GameState.IsLoading &&
                    GameState.s_playerCharacter && ReferenceEquals(player,GameState.s_playerCharacter) &&
                    scene==GameState.NumSceneLoads && Time.realtimeSinceStartup<deadline &&
                    !Cutscene.CutsceneActive && !GameState.IsCutsceneOrConversationRunning() &&
                    (!Model || !GameState.InCombat) && !Toolkit.Reviewing && !UIFeatures.LayoutEditorOpen &&
                    !InfinityToolkit.Hub.Visible && !InfinityToolkit.Hub.FeatureActive;
            }
        }
        private static ToolRequest launch;
        private static string initialFocus;
        internal static void RequestTool(bool model)
        {
            if (!Ready()) return;
            var request=new ToolRequest {Model=model};
            if (launch!=null || !request.Valid()) { status="Tools unavailable. Finish the current action first."; return; }
            launch=request;
            status="Close the console to open Tools in the Watcher's Toolkit.";
        }
        internal static void UpdateToolLaunch(BepInExOptions menu)
        {
            var request=launch;
            if (request==null) return;
            if (!request.Valid() || !Application.isFocused || UIWindowManager.IsMessageBoxShowing())
            {
                launch=null; status="Tools request cancelled. Open Tools again."; return;
            }
            if (CheatFeatures.ConsoleOpen || UIOnScreenKeyboardWindow.IsOpenThisFrame) return;
            if (!TitleControllerInput.InGameOptionsVisible)
            {
                if (request.AskedOptions) return;
                var windows=UIWindowManager.Instance;
                var options=UIOptionsManager.Instance;
                if (!windows || !options || windows.TopActiveWindow || !windows.WindowCanShow(options)) return;
                request.AskedOptions=true;
                windows.ShowWindow(typeof(UIOptionsManager));
                return;
            }
            if (menu.LaunchTool(()=>{
                if (!request.Valid() || !TitleControllerInput.InGameOptionsVisible || CheatFeatures.ConsoleOpen) return false;
                if (!(request.Model ? ToggleModelViewer() : ToggleBrowser())) return false;
                embedded=browserOpen || session!=null;
                initialFocus=request.Model ? (session!=null?"Filter appearance controls":"Open model viewer")
                    : (browserOpen?"Filter scene objects":"Open object browser");
                return true;
            })) launch=null;
        }
        private static bool advancedTools,embedded;
        private static Transform[] sceneRoots;
        private static Transform rememberedObject;
        private static Component rememberedComponent;
        private static int rememberedScene;
        private static void RememberObject()
        {
            rememberedObject=inspected;
            rememberedComponent=selectedComponent;
            rememberedScene=GameState.NumSceneLoads;
        }
        private static bool ResumeObject()
        {
            if (!rememberedObject || rememberedScene!=GameState.NumSceneLoads ||
                !rememberedObject.gameObject.scene.IsValid()) return false;
            if (!OpenBrowser(rememberedObject)) return false;
            if (rememberedComponent && rememberedComponent.transform==inspected) SelectComponent(rememberedComponent);
            return true;
        }
        private static string objectSearch="",modelSearch="";
        private static DebugAppearanceEdit originalAppearance;
        private static bool SafeObject(Transform target)
        {
            if (!browserOpen || !advancedTools || !CharacterFeatures.SafeImport() || !target || inspected!=target ||
                !target.parent || target.gameObject.scene!=GameState.s_playerCharacter.gameObject.scene ||
                !target.gameObject.scene.IsValid() || target.childCount>0 || target.hideFlags!=HideFlags.None ||
                target.gameObject.hideFlags!=HideFlags.None || target.GetComponentInParent<CharacterStats>() ||
                target.GetComponentInParent<UIRoot>() || target.GetComponentInParent<Camera>() ||
                (host && target.IsChildOf(host.transform)) || GameState.s_playerCharacter.transform.IsChildOf(target) ||
                (UIFeatures.HudCamera && UIFeatures.HudCamera.transform.IsChildOf(target))) return false;
            var components=target.GetComponents<Component>();
            return components.All(c=>c && (c is Transform || c is MeshFilter || c is MeshRenderer || c is Light)) &&
                   components.Any(c=>c is MeshRenderer || c is Light);
        }
        private static void ReviewObject(Transform target)
        {
            if (!SafeObject(target)) { status="Only a visual leaf with no scripts, gameplay or child objects can be toggled."; return; }
            int id=target.GetInstanceID(), scene=target.gameObject.scene.handle;
            var parent=target.parent;
            bool active=target.gameObject.activeSelf;
            string path=PathOf(target);
            bool Valid()
            {
                return SafeObject(target) && target.GetInstanceID()==id && target.parent==parent &&
                    target.gameObject.scene.handle==scene && PathOf(target)==path && target.gameObject.activeSelf==active;
            }
            Toolkit.Review("Change scene object visibility",path+" #"+id,active.ToString(),(!active).ToString(),
                "Changes this loaded scene only. Reload to restore native object state. Active hierarchy and lighting can change.",
                Valid,()=>{
                    if (!Valid()) return "Selection changed. Inspect the object again.";
                    target.gameObject.SetActive(!active);
                    return target && target.gameObject.activeSelf!=active?"Object state verified.":"Object state could not be verified.";
                });
        }
        private static void ToolButton(string label,Action apply,string focus=null)
        {
            if (OptionsGui.Button(label)) BepInExOptions.QueueToolAction(focus??label,apply);
        }
        private static void DrawEmbedded()
        {
            if (initialFocus!=null)
            {
                BepInExOptions.FocusTool(initialFocus);
                initialFocus=null;
            }
            if (!browserOpen && session==null) return;
            embedded=true;
            if (browserOpen) ScenePanel();
            if (session!=null && pending!=null) ModelPanel();
        }
        private static void ScenePanel()
        {
            GUILayout.Label("Inspection • select an object, then a component. Reading properties may run game code.");
            ToolButton("Scene roots",()=>InspectObject(null));
            if (!inspected)
            {
                ToolButton("Refresh scene roots",()=>sceneRoots=null);
                if (sceneRoots==null) sceneRoots=Resources.FindObjectsOfTypeAll<Transform>()
                    .Where(t=>t && !t.parent && t.gameObject.scene.IsValid() && t.hideFlags==HideFlags.None)
                    .OrderBy(t=>t.name).ToArray();
            }
            ToolButton("Inspect parent",()=>InspectObject(inspected?inspected.parent:null));
            ToolButton("Inspect player",()=>InspectObject(GameState.s_playerCharacter.transform));
            ToolButton("Inspect HUD",()=>InspectObject(UIFeatures.HudCamera?UIFeatures.HudCamera.transform:null));
            if (inspected)
            {
                GUILayout.Label("Scene "+inspected.gameObject.scene.name+" • #"+inspected.GetInstanceID()+" • "+
                    PathOf(inspected)+" • "+(inspected.gameObject.activeSelf?"active":"inactive"));
                advancedTools=OptionsGui.Toggle(advancedTools,"Advanced scene changes");
                if (advancedTools)
                {
                    if (SafeObject(inspected))
                    {
                        var target=inspected;
                        ToolButton("Review active state change",()=>ReviewObject(target));
                    }
                    else GUILayout.Label("Protected selection. Only standalone visual leaves outside combat in a regular save qualify.");
                }
            }
            objectSearch=OptionsGui.PathField("Filter scene objects",objectSearch)??"";
            var objects=inspected?Enumerable.Range(0,inspected.childCount).Select(inspected.GetChild).OrderBy(t=>t.name).AsEnumerable():
                sceneRoots.Where(t=>t && !t.parent && t.gameObject.scene.IsValid());
            foreach(var child in objects.Where(t=>t.name.IndexOf(objectSearch,StringComparison.OrdinalIgnoreCase)>=0)
                .Take(MaximumRows).ToArray())
                ToolButton(child.name+" #"+child.GetInstanceID()+" • "+child.childCount+" children",()=>{
                    if (child) { InspectObject(child); objectSearch=""; }
                },"Inspect parent");
            if (inspected)
                foreach(var part in inspected.GetComponents<Component>().Where(c=>c).Take(MaximumRows))
                    ToolButton(part.GetType().Name+" #"+part.GetInstanceID(),()=>SelectComponent(part));
            if (selectedComponent)
            {
                ToolButton("Read component properties",()=>ReadMembers(true));
                foreach(string line in memberLines) GUILayout.Label(line);
            }
            ToolButton("Return from object browser",()=>ToggleBrowser(),"Open object browser");
        }
        private static string Description(DebugAppearanceEdit edit)
        {
            if (edit==null) return "Unavailable";
            return "Race "+edit.Race+" • body "+edit.Body+" • subrace "+edit.Subrace+" • gender "+edit.Gender+
                "\nHead "+edit.Head+" "+edit.HeadModel+"/"+edit.HeadMaterial+" • hair "+edit.Hair+" "+edit.HairModel+"/"+edit.HairMaterial+
                " • facial hair "+edit.FacialHair+" "+edit.FacialHairModel+"/"+edit.FacialHairMaterial+
                "\nArmor "+edit.Armor.ArmorType+" • armor / helm / gloves / boots • "+
                String.Join(" • ",new[]{edit.Armor,edit.Helm,edit.Gloves,edit.Boots}.Select(p=>p.Present+" "+p.Model+"/"+p.Material));
        }
        private static bool Filter(string label) { return label.IndexOf(modelSearch,StringComparison.OrdinalIgnoreCase)>=0; }
        private static int Variant(string label,int value,int low=1,int high=100)
        {
            if (!Filter(label)) return value;
            GUILayout.Label(label+" • "+value);
            return Mathf.RoundToInt(OptionsGui.SteppedSlider(label,value,low,high,1));
        }
        private static void ModelPanel()
        {
            GUILayout.Label("Original\n"+Description(originalAppearance));
            GUILayout.Label("Proposed\n"+Description(pending));
            GUILayout.Label("Preview changes only this session. Keep can persist base appearance and existing equipment variants in a save. Hiding gear remains temporary.");
            modelSearch=OptionsGui.PathField("Filter appearance controls",modelSearch)??"";
            if (Filter("Race")) ModMain.DrawChoice("Race",pending.Race,new[]{"Human","Elf","Dwarf","Aumaua","Orlan","Godlike"},i=>pending.Race=i,39620);
            if (pending.Race==5)
            {
                pending.Body=Variant("Godlike body",pending.Body,0,4);
                pending.Subrace=Variant("Godlike type",Mathf.Clamp(pending.Subrace,8,11),8,11);
            }
            else { pending.Body=pending.Race; pending.Subrace=NormalizeSubrace(pending.Race,pending.Subrace); }
            if (Filter("Gender")) ModMain.DrawChoice("Gender",pending.Gender,new[]{"Male","Female"},i=>pending.Gender=i,39621);
            if (Filter("Head")) pending.Head=OptionsGui.Toggle(pending.Head,"Visible head");
            pending.HeadModel=Variant("Head model",pending.HeadModel); pending.HeadMaterial=Variant("Head material",pending.HeadMaterial);
            if (Filter("Hair")) pending.Hair=OptionsGui.Toggle(pending.Hair,"Visible hair");
            pending.HairModel=Variant("Hair model",pending.HairModel); pending.HairMaterial=Variant("Hair material",pending.HairMaterial);
            if (Filter("Facial hair")) pending.FacialHair=OptionsGui.Toggle(pending.FacialHair,"Visible facial hair");
            pending.FacialHairModel=Variant("Facial hair model",pending.FacialHairModel);
            pending.FacialHairMaterial=Variant("Facial hair material",pending.FacialHairMaterial);
            int index=0;
            foreach(var piece in new[]{pending.Armor,pending.Helm,pending.Gloves,pending.Boots})
            {
                string name=new[]{"Armor","Helm","Gloves","Boots"}[index++];
                if (Filter(name)) piece.Present=OptionsGui.Toggle(piece.Present,"Preview "+name);
                if (index==1) piece.ArmorType=Variant("Armor type",piece.ArmorType,1,9);
                piece.Model=Variant(name+" model",piece.Model,1,index==1?9:100);
                piece.Material=Variant(name+" material",piece.Material,1,index==1?9:100);
            }
            ToolButton("Preview model",()=>PreviewAppearance(pending));
            ToolButton("Keep previewed model",()=>{
                if (!PreviewActive || session==null || Description(session.Edit)!=Description(pending))
                { status="Preview the current draft before keeping it."; return; }
                KeepAppearance();
            },"Open model viewer");
            ToolButton("Cancel model changes",CancelAppearance,"Open model viewer");
        }
    }
}
#endif
