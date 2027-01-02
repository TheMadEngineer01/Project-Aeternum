using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public sealed class DebugPieceEdit
    {
        public bool Present;
        public int ArmorType, Model = 1, Material = 1;
        public DebugPieceEdit Clone() { return (DebugPieceEdit)MemberwiseClone(); }
    }

    public sealed class DebugAppearanceEdit
    {
        public int Race, Body, Subrace, Gender;
        public bool Head = true, Hair, FacialHair;
        public int HeadModel = 1, HeadMaterial = 1, HairModel = 1, HairMaterial = 1, FacialHairModel = 1, FacialHairMaterial = 1;
        public DebugPieceEdit Armor = new DebugPieceEdit(), Helm = new DebugPieceEdit(), Gloves = new DebugPieceEdit(), Boots = new DebugPieceEdit();
        public DebugAppearanceEdit Clone()
        { var copy = (DebugAppearanceEdit)MemberwiseClone(); copy.Armor = Armor.Clone(); copy.Helm = Helm.Clone(); copy.Gloves = Gloves.Clone(); copy.Boots = Boots.Clone(); return copy; }
    }

    public static partial class DebugTools
    {
        public const string Owner = "NewIEMod.DebugTools.AppearancePreview";
        private const int BrowserId = 19374041, ModelId = 19374042, MaximumRows = 256;
        private static OwnedPatchSet previewPatches;
        private static MethodInfo collect;
        private static FieldInfo combinedMesh;
        private static FieldInfo nativeCape;
        private static readonly Guid ClothMvid = new Guid("b91858dc-2f9e-4314-aa90-aa8d6670ec72");
        private static bool initialized, enabled, browserOpen, propertiesRead;
        private static GameObject host;
        private static Transform inspected, sceneAnchor;
        private static Component selectedComponent;
        private static string[] memberLines = new string[0];
        private static Vector2 hierarchyScroll, componentScroll, reflectionScroll, modelScroll;
        private static Rect browserRect = new Rect(35, 70, 1120, 650), modelRect = new Rect(40, 65, 640, 740);
        private static AppearanceSession session;
        private static DebugAppearanceEdit pending;
        private static string status = "Debug tools are closed.";
        private static int generationCount;
        private static GUIStyle wrappedLabel;
        private static GUIStyle opaqueWindow;
        private static GUISkin overlaySkin;
        private static Texture2D opaqueWindowBackground;
        public static bool BrowserOpen { get { return browserOpen; } }
        public static bool ModelViewerOpen { get { return session != null; } }
        public static bool PreviewActive { get { return session != null && previewPatches != null && previewPatches.Active; } }
        public static bool Active { get { return enabled; } }
        public static int HostCount { get { return host ? 1 : 0; } }
        public static string Status { get { return status; } }
        public static int GeneratedAppearanceCount { get { return generationCount; } }
        public static int OverlayRepaintCount { get; private set; }
        public static Rect BrowserRect { get { return browserRect; } }
        public static Rect ModelRect { get { return modelRect; } }
        public static Vector2 ModelScroll { get { return modelScroll; } set { modelScroll = value; } }
        public static Transform InspectedObject { get { return inspected; } }
        public static Component InspectedComponent { get { return selectedComponent; } }
        public static string[] ReflectionLines { get { return (string[])memberLines.Clone(); } }
        public static DebugAppearanceEdit CurrentEdit { get { return session == null ? null : session.Edit.Clone(); } }
        public static string OriginalRenderedDigest { get { return session == null ? String.Empty : session.OriginalDigest; } }
        public static string CurrentRenderedDigest { get { return session == null || !session.Target ? String.Empty : RenderedDigest(session.Target.gameObject); } }
        public static string OriginalGeneratedMeshDigest { get { return session == null ? String.Empty : session.OriginalCombinedDigest; } }
        public static string CurrentGeneratedMeshDigest { get { return session == null || !session.Target ? String.Empty : GeneratedMeshDigest(session.Target); } }
        public static bool EquipmentIdentityIntact { get { return session == null || session.EquipmentIntact(); } }
        public static string LastRestoredDigest { get; private set; }
        public static bool LastRestorationIntact { get; private set; }
        public static bool LastEquipmentRestorationIntact { get; private set; }
        public static string LastRestorationDiagnostics { get; private set; }

        private static MethodInfo Native(int token, string type, string name, string hash)
        {
            var module = typeof(NPCAppearance).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (!Compatibility.IsSupportedModule(module) || method == null || method.DeclaringType.FullName != type || method.Name != name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported debug tool native contract: " + type + "." + name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "")
                    != Compatibility.RuntimeHash(method, hash))
                    throw new InvalidOperationException("Unsupported debug tool native IL: " + type + "." + name);
            return method;
        }

        public static void Initialize()
        {
            if (initialized || host || session != null) throw new InvalidOperationException("Debug tools are already initialized.");
            collect = Native(100665085, "NPCAppearance", "CollectAllAppearancePieces", "382528EC7BFB366443143D01133334E08337EC389228B081A37E23523DC119B3");
            Native(100665102, "NPCAppearance", "Generate", "2F6C82B91DA488ADAB15C46A7659526ED16A216DFB2163B20525FB60D8A08E95");
            Native(100666368, "InGameHUD", "BlockClicksInRect", "43FBA2E17B6633015AFBA39EE0F9D4B583801BFC62F2ED2050D117494363D3CE");
            Native(100679131, "GameResources", "LoadBundle", "1A35A7887DC36A59223AD9D7AA12C6502108C3EF6CED27272F6647EFEF66C6A8");
            Native(100665093, "NPCAppearance", "AttachCape", "8E11705FB04A3398D34897E751A22FC247143515988599621B84E44E40F23C49");
            combinedMesh = typeof(NPCAppearance).GetField("m_mesh", BindingFlags.Instance | BindingFlags.NonPublic);
            if (combinedMesh == null || combinedMesh.MetadataToken != Compatibility.RuntimeToken(combinedMesh.Module, 67109891)
                || combinedMesh.FieldType != typeof(Mesh) || combinedMesh.IsStatic)
                throw new InvalidOperationException("Unsupported native appearance-owned combined mesh field.");
            nativeCape = typeof(NPCAppearance).GetField("m_capeMeshObject", BindingFlags.Instance | BindingFlags.NonPublic);
            if (nativeCape == null || nativeCape.MetadataToken != Compatibility.RuntimeToken(nativeCape.Module, 67109892)
                || nativeCape.FieldType != typeof(GameObject) || nativeCape.IsStatic)
                throw new InvalidOperationException("Unsupported native appearance-owned cape field.");
            previewPatches = new OwnedPatchSet(Owner, new PatchBinding(collect,
                postfix: typeof(DebugTools).GetMethod("CollectPieces", BindingFlags.NonPublic | BindingFlags.Static)));
            initialized = true; enabled = false; browserOpen = false; sceneAnchor = null; pending = null;
            generationCount = 0; OverlayRepaintCount = 0; status = "Debug tools are closed.";
        }

        public static void Apply(bool active)
        {
            if (!initialized) throw new InvalidOperationException("Debug tools have not been initialized.");
            if (!active) CloseAll("Debug tools closed because the mod was disabled.");
            enabled = active;
        }

        public static void Tick()
        {
            if (!initialized || (!browserOpen && session == null)) return;
            if (!enabled || GameState.IsLoading || !GameState.s_playerCharacter || sceneAnchor != GameState.s_playerCharacter.transform)
            { CloseAll("Debug tools closed for a scene or loading transition."); return; }
            if (embedded && (!BepInExOptions.Open || ModMain.SettingsTab!=12 || InfinityToolkit.Hub.FeatureActive))
            { CloseAll("Tools closed. Pending previews cancelled."); return; }
            if (session != null && (!session.Target || !session.EquipmentIntact() || GameState.InCombat ||
                GameState.IsCutsceneOrConversationRunning())) CancelAppearance();
            if (browserOpen && !inspected) { inspected = null; selectedComponent = null; memberLines = new string[0]; }
        }

        public static void Shutdown()
        {
            CloseAll("Debug tools shut down.");
            if (previewPatches != null) previewPatches.Disable();
            previewPatches = null; collect = null; combinedMesh = nativeCape = null; initialized = enabled = false;
            if (host) UnityEngine.Object.Destroy(host); host = null;
            if (opaqueWindowBackground) UnityEngine.Object.Destroy(opaqueWindowBackground);
            opaqueWindowBackground = null; opaqueWindow = null; wrappedLabel = null; overlaySkin = null;
        }

        private static bool Ready()
        {
            if (!initialized || !enabled || !GameState.Instance || GameState.IsLoading || !GameState.s_playerCharacter)
            { status = "Load a game with the mod enabled before opening debug tools."; return false; }
            return true;
        }
        private static void EnsureHost()
        {
            if (host) { host.SetActive(true); return; }
            host = new GameObject("NewIEMod.DebugTools.Host"); host.hideFlags = HideFlags.HideAndDontSave;
            UnityEngine.Object.DontDestroyOnLoad(host); host.AddComponent<NewIEModDebugHost>();
        }
        private static void ReleaseHostIfClosed()
        {
            if (browserOpen || session != null) return;
            // Keep the one owned host dormant between sessions. Reusing it prevents
            // duplicate OnGUI callbacks during close / reopen in the same frame.
            embedded=advancedTools=false;
            if (host) host.SetActive(false); sceneAnchor = null;
        }
        public static void CloseAll(string reason)
        {
            browserOpen = false; inspected = null; selectedComponent = null; memberLines = new string[0];
            sceneRoots=null; rememberedObject=null; rememberedComponent=null;
            launch=null; initialFocus=null;
            embedded=advancedTools=false;
            CancelAppearance(); ReleaseHostIfClosed(); status = reason;
        }
        public static void ReleaseClosedHost()
        {
            if (browserOpen || session != null) throw new InvalidOperationException("Close debug windows before releasing their host.");
            if (host) UnityEngine.Object.Destroy(host); host = null;
        }

        public static bool ToggleBrowser()
        {
            if (browserOpen) { RememberObject(); sceneRoots=null; browserOpen = false; inspected = null; selectedComponent = null; memberLines = new string[0]; ReleaseHostIfClosed(); status = "Object browser closed."; return true; }
            var camera = UIFeatures.HudCamera;
            if (ResumeObject()) return true;
            return OpenBrowser(camera ? camera.transform : GameState.s_playerCharacter ? GameState.s_playerCharacter.transform : null);
        }
        public static bool OpenBrowser(Transform target)
        {
            if (!Ready()) return false;
            EnsureHost(); sceneAnchor = GameState.s_playerCharacter.transform; browserOpen = true;
            InspectObject(target); status = "Object browser opened. Inspect a hierarchy object, then a component and its members."; return true;
        }
        public static void InspectObject(Transform target)
        { sceneRoots=null; advancedTools=false; inspected = target; selectedComponent = null; memberLines = new string[0]; propertiesRead = false; hierarchyScroll = componentScroll = reflectionScroll = Vector2.zero; }
        public static bool SelectComponent(Component target)
        {
            if (!browserOpen || !target || !inspected || target.transform != inspected) return false;
            selectedComponent = target; propertiesRead = false; ReadMembers(false); return true;
        }
        public static bool SetObjectActive(Transform target, bool active)
        {
            if (!SafeObject(target) || target.gameObject.activeSelf==active) return false;
            ReviewObject(target);
            return false; // The review owns the later write.
        }
        public static void ReadMembers(bool readProperties)
        {
            if (!selectedComponent) { memberLines = new string[0]; return; }
            var lines = new List<string>(); Type type = selectedComponent.GetType();
            lines.Add(type.FullName + " (instance " + selectedComponent.GetInstanceID() + ")");
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public).OrderBy(value => value.Name).Take(MaximumRows))
                lines.Add("Field " + field.Name + " = " + Read(() => field.GetValue(selectedComponent)));
            foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public).OrderBy(value => value.Name).Take(MaximumRows))
            {
                string value;
                if (!property.CanRead || property.GetIndexParameters().Length != 0) value = "[not a readable non-indexer]";
                else if (CreatesUnityResource(property)) value = "[resource-creating getter omitted]";
                else value = readProperties ? Read(() => property.GetValue(selectedComponent, null)) : "[press Read properties]";
                lines.Add("Property " + property.Name + " = " + value);
            }
            propertiesRead = readProperties; memberLines = lines.ToArray();
        }
        private static bool CreatesUnityResource(PropertyInfo value)
        { return (typeof(Renderer).IsAssignableFrom(value.DeclaringType) && (value.Name == "material" || value.Name == "materials"))
            || (typeof(MeshFilter).IsAssignableFrom(value.DeclaringType) && value.Name == "mesh"); }
        private static string Read(Func<object> action)
        {
            try { var value = action(); if (value == null) return "null";
                var unity = value as UnityEngine.Object; if (!ReferenceEquals(unity, null)) return unity ? unity.name + " [" + unity.GetType().Name + ", " + unity.GetInstanceID() + "]" : "[destroyed Unity object]";
                var type = value.GetType();
                if (!type.IsPrimitive && !type.IsEnum && !(value is string) && !(value is decimal) && !(value is Vector2) && !(value is Vector3) && !(value is Vector4)
                    && !(value is Quaternion) && !(value is Color) && !(value is Rect) && !(value is Bounds)) return "[" + type.FullName + "]";
                string text = Convert.ToString(value, CultureInfo.InvariantCulture); return text == null ? "null" : text.Length > 600 ? text.Substring(0, 600) + "…" : text;
            } catch (Exception error) { return "[getter failed: " + (error.InnerException ?? error).Message + "]"; }
        }

        public static bool ToggleModelViewer()
        {
            if (session != null) { CancelAppearance(); return true; }
            var player = GameState.s_playerCharacter;
            return OpenModelViewer(player ? player.GetComponent<NPCAppearance>() : null);
        }
        public static bool OpenModelViewer(NPCAppearance target)
        {
            if (!Ready() || GameState.InCombat) { status = "The model viewer requires exploration outside combat."; return false; }
            if (!target || target.IsCreatingAppearance || !target.GetComponent<Equipment>()) { status = "A native appearance and equipment component are required."; return false; }
            if (session != null) { if (session.Target == target) return true; CancelAppearance(); }
            var next = new AppearanceSession(target);
            if (!next.Renderers.Any(value => value.Renderer && value.Mesh && value.Mesh.vertexCount > 0))
            { status = "Generate a native rendered appearance before opening the model viewer."; return false; }
            originalAppearance=next.Edit.Clone();
            session = next; pending = next.Edit.Clone(); modelScroll = Vector2.zero; LastRestorationIntact = false; LastRestorationDiagnostics = "New appearance session; restoration not yet requested.";
            EnsureHost(); sceneAnchor = GameState.s_playerCharacter.transform;
            status = "Model viewer opened. Preview changes, then Keep or Cancel. Equipment objects remain intact."; return true;
        }

        public static bool CanPreviewAppearance(DebugAppearanceEdit value, out string reason)
        {
            if (session == null || !session.Target) { reason = "The model viewer is closed."; return false; }
            try { var normalized = NormalizeEdit(value); Validate(normalized); return Preflight(session.Target, normalized, out reason); }
            catch (Exception error) { reason = error.Message; return false; }
        }
        public static bool PreviewAppearance(DebugAppearanceEdit value)
        {
            if (!Ready() || GameState.InCombat || session == null || !session.Target) return false;
            string reason;
            DebugAppearanceEdit normalized;
            try { normalized = NormalizeEdit(value); } catch (Exception error) { status = Loc.Format("ui.preview-refused-before-changing-the-model-0", (object)(error.Message)); return false; }
            if (!session.EquipmentIntact()) { status = "Equipment changed during editing; cancel this session before trying again."; return false; }
            if (!CanPreviewAppearance(normalized, out reason)) { status = Loc.Format("ui.preview-refused-before-changing-the-model-0", (object)(reason)); return false; }
            var previous = session.Edit.Clone();
            try
            {
                session.Edit = normalized; session.ApplyBase(session.Edit); previewPatches.Enable();
                Generate(session.Target); pending = session.Edit.Clone();
                if (!session.EquipmentIntact()) throw new InvalidOperationException("Equipment ownership changed during native generation.");
                status = "Preview generated. Keep retains base appearance and existing equipment variants; missing-equipment previews are temporary.";
                return true;
            }
            catch (Exception error)
            {
                try { session.Edit = previous; session.ApplyBase(previous); Generate(session.Target); }
                catch (Exception rollback) { throw new AggregateException("Appearance preview and rollback failed.", error, rollback); }
                status = Loc.Format("ui.preview-failed-and-the-previous-appearance-was-restored-0", (object)(error.Message)); return false;
            }
        }

        public static bool KeepAppearance()
        {
            if (!PreviewActive || !CharacterFeatures.SafeImport() || session==null || !session.Target ||
                Description(pending)!=Description(session.Edit)) { status="Preview the latest model in a regular save first."; return false; }
            if (session == null || !Ready() || GameState.InCombat || !session.EquipmentIntact()) { status = "Keep requires unchanged equipment and exploration outside combat."; return false; }
            var currentSession = session;
            try
            {
                // Only an already-owned equipped piece can be committed. Hiding it is a
                // preview; Keep preserves its original gameplay identity and presence.
                currentSession.ApplyBase(currentSession.Edit);
                currentSession.CommitEquipmentVariants();
                if (previewPatches != null) previewPatches.Disable();
                Generate(currentSession.Target);
                if (!currentSession.EquipmentIntact()) throw new InvalidOperationException("Equipment identity changed while keeping an appearance.");
                session = null; pending = null; ReleaseHostIfClosed();
                status = "Base appearance and existing equipment variants kept. Equipment presence previews ended; no equipment was added or removed."; return true;
            }
            catch (Exception error)
            {
                try { CancelAppearance(); } catch (Exception rollback) { throw new AggregateException("Keep and appearance restoration failed.", error, rollback); }
                status = Loc.Format("ui.keep-failed-the-original-appearance-was-restored-0", (object)(error.Message)); return false;
            }
        }
        public static void CancelAppearance()
        {
            var old = session;
            if (old == null) { if (previewPatches != null) previewPatches.Disable(); pending = null; return; }
            // Remove the scoped override before generating the original pieces.
            if (previewPatches != null) previewPatches.Disable();
            if (old.Target)
            {
                old.RestoreBase(); old.RestoreEquipmentVariants();
                // Restoration must still succeed if the original race's asset has
                // become unavailable. The original immutable renderer snapshot is
                // authoritative, even when native regeneration reports an error.
                try { Generate(old.Target); }
                finally { old.RestoreRenderer(); }
                LastRestoredDigest = RenderedDigest(old.Target.gameObject);
                LastEquipmentRestorationIntact = old.EquipmentIntact();
                bool digestIntact = LastRestoredDigest == old.OriginalDigest;
                bool generatedMeshIntact = GeneratedMeshDigest(old.Target) == old.OriginalCombinedDigest;
                bool rendererIntact = old.RendererIdentitiesIntact();
                LastRestorationDiagnostics = "equipment=" + LastEquipmentRestorationIntact + "; whole rendered content=" + digestIntact
                    + "; native combined geometry / materials=" + generatedMeshIntact + "; exact renderer / mesh / material / transform identities and bounds ownership=" + rendererIntact
                    + "; bounds contract=" + old.BoundsContract() + "; original=" + old.OriginalDigest + "; restored=" + LastRestoredDigest + "; changed renderer states=" + old.RendererDiagnostics();
                LastRestorationIntact = LastEquipmentRestorationIntact && digestIntact && generatedMeshIntact && rendererIntact;
                if (!LastRestorationIntact) throw new InvalidOperationException("The original appearance renderer or equipment identity was not restored. " + LastRestorationDiagnostics);
            }
            else { LastEquipmentRestorationIntact = LastRestorationIntact = false; LastRestoredDigest = String.Empty; }
            session = null; pending = null; ReleaseHostIfClosed(); status = "Model viewer closed; the original appearance and equipment identities were restored.";
        }

        private static void Generate(NPCAppearance target)
        {
            target.Generate(); generationCount++;
            if (target.IsCreatingAppearance || !target.GetComponentsInChildren<SkinnedMeshRenderer>(true).Any(value => value.sharedMesh && value.sharedMesh.vertexCount > 0))
                throw new InvalidOperationException("Native generation did not produce a complete rendered mesh.");
        }
        private static void Validate(DebugAppearanceEdit value)
        {
            if (value == null || value.Armor == null || value.Helm == null || value.Gloves == null || value.Boots == null) throw new ArgumentException("A complete appearance edit is required.");
            if (value.Race < 0 || value.Race > 5 || value.Body < 0 || value.Body > 4 || value.Gender < 0 || value.Gender > 1
                || (value.Race == 5 && (value.Subrace < 8 || value.Subrace > 11))) throw new ArgumentException("Choose a playable race, body, gender and Godlike subrace.");
            foreach (int variant in new[] { value.HeadModel, value.HeadMaterial, value.HairModel, value.HairMaterial, value.FacialHairModel, value.FacialHairMaterial })
                if (variant < 1 || variant > 100) throw new ArgumentException("Appearance variants must be between 1 and 100.");
            foreach (var piece in new[] { value.Armor, value.Helm, value.Gloves, value.Boots })
                if (piece.Model < 1 || piece.Model > 100 || piece.Material < 1 || piece.Material > 100 || piece.ArmorType < 0 || piece.ArmorType > 9)
                    throw new ArgumentException("Equipment appearance variants are out of range.");
            if (value.Armor.Present && (value.Armor.ArmorType < 1 || value.Armor.Model > 9 || value.Armor.Material > 9))
                throw new ArgumentException("Armor uses type, model and material variants 1 through 9.");
        }
        public static int NormalizeSubrace(int race, int subrace)
        {
            switch (race)
            {
                case 0: return subrace >= 1 && subrace <= 3 ? subrace : 1;
                case 1: return subrace == 4 || subrace == 5 ? subrace : 4;
                case 2: return subrace == 6 || subrace == 7 ? subrace : 6;
                case 3: return subrace == 14 || subrace == 15 ? subrace : 14;
                case 4: return subrace == 12 || subrace == 13 ? subrace : 12;
                case 5: return subrace;
                default: throw new ArgumentOutOfRangeException("race", "Choose a playable appearance race.");
            }
        }
        private static DebugAppearanceEdit NormalizeEdit(DebugAppearanceEdit value)
        {
            if (value == null) throw new ArgumentNullException("value");
            var normalized = value.Clone(); normalized.Subrace = NormalizeSubrace(normalized.Race, normalized.Subrace);
            if (normalized.Race != 5) normalized.Body = normalized.Race;
            return normalized;
        }
        private static bool Preflight(NPCAppearance target, DebugAppearanceEdit value, out string reason)
        {
            // Use an inactive owned component for path calculation. It cannot receive
            // Start, render, equip, or write the live actor before all assets exist.
            var scratch = new GameObject("NewIEMod.DebugTools.AssetPreflight"); scratch.SetActive(false); scratch.hideFlags = HideFlags.HideAndDontSave;
            try
            {
                var appearance = scratch.AddComponent<NPCAppearance>();
                CopyBase(target, appearance); ApplyBase(appearance, value);
                if (!Resources.Load<GameObject>(appearance.GetSkeletonFullPath())) { reason = "Skeleton asset is unavailable for this race / body / gender."; return false; }
                var pieces = OverridePieces(NativePieces(target), value);
                foreach (var piece in pieces.Where(piece => piece != null && piece.bodyPiece != AppearancePiece.BodyPiece.None))
                {
                    string model = piece.GetModelFullPath(appearance, false), material = piece.GetMaterialFullPath(appearance, false);
                    var prefab = Resources.Load<GameObject>(model);
                    if (!prefab) { reason = "Model asset is unavailable: " + model; return false; }
                    var sourceRenderers = prefab.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                    if (!sourceRenderers.Any(renderer => renderer.sharedMesh && renderer.sharedMesh.vertexCount > 0))
                    { reason = "Model asset contains no native skinned mesh: " + model; return false; }
                    // Variant one uses the materials embedded in the model prefab;
                    // native Generate only loads the separate material for variants >1.
                    if (piece.materialVariation > 1)
                    { if (!Resources.Load<Material>(material)) { reason = "Material asset is unavailable: " + material; return false; } }
                    else if (sourceRenderers.Any(renderer => renderer.sharedMaterials.Any(borrowedMaterial => !borrowedMaterial)))
                    { reason = "Model asset contains an unavailable embedded material: " + model; return false; }
                }
                reason = String.Empty; return true;
            }
            finally { UnityEngine.Object.Destroy(scratch); }
        }
        private static List<AppearancePiece> NativePieces(NPCAppearance target)
        { return ((List<AppearancePiece>)collect.Invoke(target, null)).Select(ClonePiece).ToList(); }
        private static void CollectPieces(NPCAppearance __instance, ref List<AppearancePiece> __result)
        {
            if (!enabled || session == null || !session.Target || __instance != session.Target) return;
            __result = OverridePieces(__result, session.Edit);
        }
        private static List<AppearancePiece> OverridePieces(IEnumerable<AppearancePiece> source, DebugAppearanceEdit edit)
        {
            var result = source.Where(value => value != null).Select(ClonePiece).ToList();
            ReplacePiece(result, AppearancePiece.BodyPiece.Body, edit.Armor);
            ReplacePiece(result, AppearancePiece.BodyPiece.Helm, edit.Helm);
            ReplacePiece(result, AppearancePiece.BodyPiece.Gloves, edit.Gloves);
            ReplacePiece(result, AppearancePiece.BodyPiece.Boots, edit.Boots);
            ReplaceBasePiece(result, AppearancePiece.BodyPiece.Head, edit.Head, edit.HeadModel, edit.HeadMaterial);
            ReplaceBasePiece(result, AppearancePiece.BodyPiece.Hair, edit.Hair, edit.HairModel, edit.HairMaterial);
            ReplaceBasePiece(result, AppearancePiece.BodyPiece.Facialhair, edit.FacialHair, edit.FacialHairModel, edit.FacialHairMaterial);
            return result;
        }
        private static void ReplacePiece(List<AppearancePiece> pieces, AppearancePiece.BodyPiece type, DebugPieceEdit edit)
        {
            var old = pieces.FirstOrDefault(value => value.bodyPiece == type); pieces.RemoveAll(value => value.bodyPiece == type);
            if (!edit.Present)
            {
                if (type == AppearancePiece.BodyPiece.Body) pieces.Add(new AppearancePiece { bodyPiece = type, armorType = AppearancePiece.ArmorType.None, modelVariation = 1, materialVariation = 1,
                    specialOverride = old != null && old.armorType == AppearancePiece.ArmorType.None ? old.specialOverride : null });
                return;
            }
            var piece = old == null ? new AppearancePiece { bodyPiece = type } : ClonePiece(old);
            piece.armorType = (AppearancePiece.ArmorType)edit.ArmorType; piece.modelVariation = edit.Model; piece.materialVariation = edit.Material; piece.specialOverride = null;
            pieces.Add(piece);
        }
        private static void ReplaceBasePiece(List<AppearancePiece> pieces, AppearancePiece.BodyPiece type, bool present, int model, int material)
        {
            var original = pieces.FirstOrDefault(value => value.bodyPiece == type); pieces.RemoveAll(value => value.bodyPiece == type);
            if (!present) return;
            var piece = original == null ? new AppearancePiece { bodyPiece = type } : ClonePiece(original);
            piece.modelVariation = model; piece.materialVariation = material; pieces.Add(piece);
        }
        private static AppearancePiece ClonePiece(AppearancePiece source)
        {
            if (source == null) return null;
            return new AppearancePiece { bodyPiece = source.bodyPiece, armorType = source.armorType, modelVariation = source.modelVariation, materialVariation = source.materialVariation,
                specialOverride = source.specialOverride, hideBoots = source.hideBoots, hideGloves = source.hideGloves, hideHead = source.hideHead, hideHair = source.hideHair,
                partialHair = source.partialHair, hideFacialHair = source.hideFacialHair, partialFacialHair = source.partialFacialHair };
        }
        private static void CopyPiece(AppearancePiece source, AppearancePiece destination)
        {
            foreach (var field in typeof(AppearancePiece).GetFields(BindingFlags.Public | BindingFlags.Instance)) field.SetValue(destination, field.GetValue(source));
        }
        private static void CopyBase(NPCAppearance from, NPCAppearance to)
        {
            to.race = from.race; to.racialBodyType = from.racialBodyType; to.subrace = from.subrace; to.gender = from.gender;
            to.hasHead = from.hasHead; to.hasHair = from.hasHair; to.hasFacialHair = from.hasFacialHair;
            to.headAppearance = ClonePiece(from.headAppearance); to.hairAppearance = ClonePiece(from.hairAppearance); to.facialHairAppearance = ClonePiece(from.facialHairAppearance);
            to.nudeModelOverride = from.nudeModelOverride; to.skinOverride = from.skinOverride;
            to.primaryColor = from.primaryColor; to.secondaryColor = from.secondaryColor; to.skinColor = from.skinColor; to.hairColor = from.hairColor;
        }
        private static void ApplyBase(NPCAppearance target, DebugAppearanceEdit edit)
        {
            target.race = (NPCAppearance.Race)edit.Race; target.racialBodyType = edit.Race == 5 ? (NPCAppearance.Race)edit.Body : target.race;
            target.subrace = (NPCAppearance.Subrace)edit.Subrace; target.gender = (NPCAppearance.Sex)edit.Gender;
            target.hasHead = edit.Head; target.hasHair = edit.Hair; target.hasFacialHair = edit.FacialHair;
            target.headAppearance = ClonePiece(target.headAppearance) ?? new AppearancePiece { bodyPiece = AppearancePiece.BodyPiece.Head };
            target.hairAppearance = ClonePiece(target.hairAppearance) ?? new AppearancePiece { bodyPiece = AppearancePiece.BodyPiece.Hair };
            target.facialHairAppearance = ClonePiece(target.facialHairAppearance) ?? new AppearancePiece { bodyPiece = AppearancePiece.BodyPiece.Facialhair };
            target.headAppearance.modelVariation = edit.HeadModel; target.headAppearance.materialVariation = edit.HeadMaterial;
            target.hairAppearance.modelVariation = edit.HairModel; target.hairAppearance.materialVariation = edit.HairMaterial;
            target.facialHairAppearance.modelVariation = edit.FacialHairModel; target.facialHairAppearance.materialVariation = edit.FacialHairMaterial;
            target.avatar = null; var animator = target.GetComponent<Animator>(); if (animator) animator.avatar = null;
        }

        private sealed class AppearanceSession
        {
            internal readonly NPCAppearance Target;
            internal readonly Equipment Equipment;
            internal readonly EquipmentSet Items;
            internal readonly KeyValuePair<Equippable.EquipmentSlot, Equippable>[] Identities;
            internal readonly Dictionary<Equippable, KeyValuePair<AppearancePiece, AppearancePiece>> EquipmentPieces = new Dictionary<Equippable, KeyValuePair<AppearancePiece, AppearancePiece>>();
            internal readonly RendererSnapshot[] Renderers;
            internal readonly string OriginalDigest;
            internal readonly Mesh NativeCombinedMesh;
            internal readonly string OriginalCombinedDigest;
            internal DebugAppearanceEdit Edit;
            private readonly NPCAppearance.Race race, body;
            private readonly NPCAppearance.Subrace subrace;
            private readonly NPCAppearance.Sex gender;
            private readonly bool head, hair, beard;
            private readonly AppearancePiece headReference, hairReference, beardReference, headValue, hairValue, beardValue;
            private readonly Avatar avatar, animatorAvatar;
            private readonly RuntimeAnimatorController animatorController;
            internal AppearanceSession(NPCAppearance target)
            {
                Target = target; Equipment = target.GetComponent<Equipment>(); Items = Equipment.CurrentItems;
                if (Items == null) throw new InvalidOperationException("Native equipment has not finished initializing.");
                Identities = Enum.GetValues(typeof(Equippable.EquipmentSlot)).Cast<Equippable.EquipmentSlot>()
                    .Select(slot => new KeyValuePair<Equippable.EquipmentSlot, Equippable>(slot, Items.GetItemInSlot(slot))).ToArray();
                foreach (var item in Identities.Select(value => value.Value).Where(value => value).Distinct())
                    EquipmentPieces[item] = new KeyValuePair<AppearancePiece, AppearancePiece>(item.Appearance, ClonePiece(item.Appearance));
                race = target.race; body = target.racialBodyType; subrace = target.subrace; gender = target.gender;
                head = target.hasHead; hair = target.hasHair; beard = target.hasFacialHair;
                headReference = target.headAppearance; hairReference = target.hairAppearance; beardReference = target.facialHairAppearance;
                headValue = ClonePiece(headReference); hairValue = ClonePiece(hairReference); beardValue = ClonePiece(beardReference); avatar = target.avatar;
                var animator = target.GetComponent<Animator>(); animatorAvatar = animator ? animator.avatar : null; animatorController = animator ? animator.runtimeAnimatorController : null;
                Edit = new DebugAppearanceEdit { Race = (int)race, Body = race == NPCAppearance.Race.GOD ? (int)body : Math.Min(4, (int)race), Subrace = (int)subrace, Gender = (int)gender,
                    Head = head, Hair = hair, FacialHair = beard, HeadModel = Variant(headValue, true), HeadMaterial = Variant(headValue, false),
                    HairModel = Variant(hairValue, true), HairMaterial = Variant(hairValue, false), FacialHairModel = Variant(beardValue, true), FacialHairMaterial = Variant(beardValue, false) };
                var pieces = NativePieces(target); Edit.Armor = EditFor(pieces, AppearancePiece.BodyPiece.Body); Edit.Helm = EditFor(pieces, AppearancePiece.BodyPiece.Helm);
                Edit.Gloves = EditFor(pieces, AppearancePiece.BodyPiece.Gloves); Edit.Boots = EditFor(pieces, AppearancePiece.BodyPiece.Boots);
                NativeCombinedMesh = (Mesh)combinedMesh.GetValue(target);
                if (!NativeCombinedMesh || !NativeCombinedMesh.isReadable || NativeCombinedMesh.vertexCount == 0)
                    throw new InvalidOperationException("The appearance-owned generated combined mesh must be readable and contain actual geometry before editing.");
                Renderers = target.GetComponentsInChildren<SkinnedMeshRenderer>(true).Select(value => new RendererSnapshot(target, value, value.sharedMesh == NativeCombinedMesh)).ToArray();
                if (!Renderers.Any(value => value.RebuildOwnedMesh)) throw new InvalidOperationException("The actual appearance-owned mesh has no native renderer.");
                OriginalDigest = RenderedDigest(target.gameObject);
                OriginalCombinedDigest = GeneratedMeshDigest(target);
            }
            private static int Variant(AppearancePiece piece, bool model) { return Math.Max(1, piece == null ? 1 : model ? piece.modelVariation : piece.materialVariation); }
            private static DebugPieceEdit EditFor(List<AppearancePiece> pieces, AppearancePiece.BodyPiece type)
            {
                var piece = pieces.FirstOrDefault(value => value.bodyPiece == type);
                return new DebugPieceEdit { Present = piece != null && (type != AppearancePiece.BodyPiece.Body || piece.armorType != AppearancePiece.ArmorType.None),
                    ArmorType = piece == null ? type == AppearancePiece.BodyPiece.Body ? 1 : 0 : (int)piece.armorType, Model = Variant(piece, true), Material = Variant(piece, false) };
            }
            internal void ApplyBase(DebugAppearanceEdit edit) { DebugTools.ApplyBase(Target, edit); }
            internal bool EquipmentIntact()
            { return Equipment && ReferenceEquals(Equipment.CurrentItems, Items) && Identities.All(value => ReferenceEquals(Items.GetItemInSlot(value.Key), value.Value))
                && EquipmentPieces.All(value => value.Key && ReferenceEquals(value.Key.Appearance, value.Value.Key)); }
            internal void RestoreBase()
            {
                Target.race = race; Target.racialBodyType = body; Target.subrace = subrace; Target.gender = gender; Target.hasHead = head; Target.hasHair = hair; Target.hasFacialHair = beard;
                Target.headAppearance = headReference; Target.hairAppearance = hairReference; Target.facialHairAppearance = beardReference;
                if (headReference != null) CopyPiece(headValue, headReference); if (hairReference != null) CopyPiece(hairValue, hairReference); if (beardReference != null) CopyPiece(beardValue, beardReference);
                Target.avatar = avatar; var animator = Target.GetComponent<Animator>(); if (animator) { animator.avatar = animatorAvatar; animator.runtimeAnimatorController = animatorController; }
            }
            internal void RestoreEquipmentVariants()
            {
                foreach (var pair in EquipmentPieces)
                    if (pair.Key && ReferenceEquals(pair.Key.Appearance, pair.Value.Key) && pair.Value.Key != null) CopyPiece(pair.Value.Value, pair.Value.Key);
            }
            internal void CommitEquipmentVariants()
            {
                foreach (var pair in EquipmentPieces)
                {
                    var piece = pair.Value.Key; if (piece == null) continue;
                    DebugPieceEdit next = piece.bodyPiece == AppearancePiece.BodyPiece.Body ? Edit.Armor : piece.bodyPiece == AppearancePiece.BodyPiece.Helm ? Edit.Helm
                        : piece.bodyPiece == AppearancePiece.BodyPiece.Gloves ? Edit.Gloves : piece.bodyPiece == AppearancePiece.BodyPiece.Boots ? Edit.Boots : null;
                    if (next == null || !next.Present) continue;
                    piece.armorType = (AppearancePiece.ArmorType)next.ArmorType; piece.modelVariation = next.Model; piece.materialVariation = next.Material; piece.specialOverride = null;
                }
            }
            internal bool RendererIdentitiesIntact()
            { return (Mesh)combinedMesh.GetValue(Target) == NativeCombinedMesh
                && Renderers.Select(value => value.Renderer).SequenceEqual(Target.GetComponentsInChildren<SkinnedMeshRenderer>(true)) && Renderers.All(value => value.StateIntact()); }
            internal string RendererDiagnostics()
            { return String.Join(" | ", Renderers.Where(value => !value.StateIntact()).Take(12).Select(value => value.Diagnostics()).ToArray()); }
            internal string BoundsContract()
            { return "native automatic=" + Renderers.Count(value => value.AutomaticBounds) + "; pinned native cloth cape=" + Renderers.Count(value => value.ClothBoundsDriver)
                + "; static exact=" + Renderers.Count(value => !value.AutomaticBounds && !value.ClothBoundsDriver)
                + "; flags / quality / cloth driver identities restored exactly; derived current bounds finite and valid, static bounds equal original"; }
            internal void RestoreRenderer()
            {
                foreach (var renderer in Renderers) renderer.Restore();
                var original = new HashSet<SkinnedMeshRenderer>(Renderers.Select(value => value.Renderer));
                // Native generation may add a renderer absent from the original. Disable
                // only that generated visual; do not destroy any gameplay object.
                foreach (var extra in Target.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(value => !original.Contains(value))) extra.enabled = false;
                RestoreBase(); RestoreEquipmentVariants();
            }
        }

        private sealed class RendererSnapshot
        {
            internal readonly SkinnedMeshRenderer Renderer;
            internal readonly Mesh Mesh;
            internal readonly Material[] Materials;
            internal readonly bool RebuildOwnedMesh;
            private readonly bool readable;
            private readonly int vertexCount, subMeshCount;
            private readonly Vector3[] vertices, normals;
            private readonly Vector4[] tangents;
            private readonly Vector2[] uv, uv2;
            private readonly Color[] colors;
            private readonly BoneWeight[] weights;
            private readonly Matrix4x4[] poses;
            private readonly int[][] triangles;
            private readonly Bounds bounds, localBounds;
            private readonly Transform[] bones;
            private readonly Transform rootBone;
            private readonly bool enabled;
            private readonly bool activeInHierarchy;
            private readonly bool updateWhenOffscreen;
            private readonly SkinQuality quality;
            private readonly Vector3 localPosition, localScale;
            private readonly Quaternion localRotation;
            private readonly Dictionary<Material, Dictionary<string, Color>> materialColors;
            private readonly NPCAppearance appearanceTarget;
            internal readonly Component ClothBoundsDriver;
            internal bool AutomaticBounds { get { return updateWhenOffscreen; } }
            internal RendererSnapshot(NPCAppearance target, SkinnedMeshRenderer renderer, bool rebuildOwnedMesh)
            {
                appearanceTarget = target; ClothBoundsDriver = NativeClothBoundsDriver(target, renderer);
                Renderer = renderer; Mesh = renderer.sharedMesh; Materials = renderer.sharedMaterials; enabled = renderer.enabled;
                activeInHierarchy = renderer.gameObject.activeInHierarchy;
                updateWhenOffscreen = renderer.updateWhenOffscreen; quality = renderer.quality;
                RebuildOwnedMesh = rebuildOwnedMesh;
                localPosition = renderer.transform.localPosition; localScale = renderer.transform.localScale; localRotation = renderer.transform.localRotation;
                bones = renderer.bones; rootBone = renderer.rootBone; localBounds = renderer.localBounds;
                materialColors = Materials.Where(value => value).Distinct().ToDictionary(value => value,
                    value => new[] { "_TintColor1", "_TintColor2" }.Where(value.HasProperty).ToDictionary(property => property, value.GetColor));
                if (!Mesh) return;
                readable = Mesh.isReadable; vertexCount = Mesh.vertexCount; subMeshCount = Mesh.subMeshCount; bounds = Mesh.bounds;
                // Generate writes NPCAppearance.m_mesh. Imported weapon / cape meshes
                // remain borrowed assets, including GPU-only meshes with no CPU arrays.
                if (!RebuildOwnedMesh) return;
                if (!readable) throw new InvalidOperationException("The appearance-owned mesh has no readable restoration data.");
                vertices = Mesh.vertices; normals = Mesh.normals; tangents = Mesh.tangents; uv = Mesh.uv; uv2 = Mesh.uv2; colors = Mesh.colors;
                weights = Mesh.boneWeights; poses = Mesh.bindposes;
                triangles = Enumerable.Range(0, Mesh.subMeshCount).Select(Mesh.GetTriangles).ToArray();
            }
            internal void Restore()
            {
                if (!Renderer) throw new InvalidOperationException("The original appearance renderer was destroyed.");
                if (Mesh && RebuildOwnedMesh)
                {
                    Mesh.Clear(); Mesh.vertices = vertices; Mesh.normals = normals; Mesh.tangents = tangents; Mesh.uv = uv; Mesh.uv2 = uv2; Mesh.colors = colors;
                    Mesh.boneWeights = weights; Mesh.bindposes = poses; Mesh.subMeshCount = triangles.Length;
                    for (int index = 0; index < triangles.Length; index++) Mesh.SetTriangles(triangles[index], index);
                    Mesh.bounds = bounds;
                }
                Renderer.sharedMesh = Mesh; Renderer.sharedMaterials = Materials; Renderer.bones = bones; Renderer.rootBone = rootBone;
                Renderer.transform.localPosition = localPosition; Renderer.transform.localScale = localScale; Renderer.transform.localRotation = localRotation;
                foreach (var material in materialColors)
                    if (material.Key) foreach (var color in material.Value)
                        if (material.Key.GetColor(color.Key) != color.Value) material.Key.SetColor(color.Key, color.Value);
                // Native Generate forces automatic offscreen skinning. Restore the
                // captured ownership flags. Automatic bounds follow the current native
                // animated pose; assigning an obsolete earlier-pose AABB is invalid.
                Renderer.quality = quality; Renderer.enabled = enabled; Renderer.updateWhenOffscreen = updateWhenOffscreen;
                if (!updateWhenOffscreen && !ClothBoundsDriver) Renderer.localBounds = localBounds;
            }
            internal bool StateIntact()
            {
                return Renderer && Renderer.sharedMesh == Mesh && Renderer.sharedMaterials.SequenceEqual(Materials)
                    && Materials.All(value => ReferenceEquals(value, null) || value)
                    && (!Mesh || Mesh.isReadable == readable && Mesh.vertexCount == vertexCount && Mesh.subMeshCount == subMeshCount && Mesh.bounds == bounds)
                    && Renderer.enabled == enabled && Renderer.bones.SequenceEqual(bones) && Renderer.rootBone == rootBone
                    && Renderer.gameObject.activeInHierarchy == activeInHierarchy
                    && ReferenceEquals(ClothBoundsDriver, NativeClothBoundsDriver(appearanceTarget, Renderer))
                    && (updateWhenOffscreen || ClothBoundsDriver ? ValidAutomaticBounds(Renderer.localBounds, BoundsRequireNonempty()) : Renderer.localBounds == localBounds)
                    && Renderer.updateWhenOffscreen == updateWhenOffscreen && Renderer.quality == quality
                    && Renderer.transform.localPosition == localPosition && Renderer.transform.localRotation == localRotation && Renderer.transform.localScale == localScale
                    && materialColors.All(value => value.Key && value.Value.All(color => value.Key.GetColor(color.Key) == color.Value));
            }
            internal string Diagnostics()
            {
                if (!Renderer) return "original renderer destroyed";
                return Renderer.name + "[" + Renderer.GetInstanceID() + "]: mesh=" + (Renderer.sharedMesh == Mesh)
                    + ", materials=" + Renderer.sharedMaterials.SequenceEqual(Materials) + ", enabled=" + (Renderer.enabled == enabled)
                    + ", geometry metadata=" + (!Mesh || Mesh.isReadable == readable && Mesh.vertexCount == vertexCount && Mesh.subMeshCount == subMeshCount && Mesh.bounds == bounds)
                    + ", bones=" + (Renderer.bones.SequenceEqual(bones) && Renderer.rootBone == rootBone)
                    + ", transform=" + (Renderer.transform.localPosition == localPosition && Renderer.transform.localRotation == localRotation && Renderer.transform.localScale == localScale)
                    + ", material alive=" + Materials.All(value => ReferenceEquals(value, null) || value)
                    + ", tint colors=" + materialColors.All(value => value.Key && value.Value.All(color => value.Key.GetColor(color.Key) == color.Value))
                    + ", localBounds equal=" + (Renderer.localBounds == localBounds) + ", original localBounds=" + BoundsText(localBounds)
                    + ", current localBounds=" + BoundsText(Renderer.localBounds)
                    + ", bounds ownership valid=" + (updateWhenOffscreen || ClothBoundsDriver ? ValidAutomaticBounds(Renderer.localBounds, BoundsRequireNonempty()) : Renderer.localBounds == localBounds)
                    + ", pinned native cloth driver identity=" + ReferenceEquals(ClothBoundsDriver, NativeClothBoundsDriver(appearanceTarget, Renderer))
                    + ", activeInHierarchy original/current=" + activeInHierarchy + "/" + Renderer.gameObject.activeInHierarchy
                    + ", bounds nonempty required=" + BoundsRequireNonempty()
                    + ", updateWhenOffscreen original/current=" + updateWhenOffscreen + "/" + Renderer.updateWhenOffscreen
                    + ", skin quality original/current=" + quality + "/" + Renderer.quality
                    + ", differing tint values=" + String.Join(" | ", materialColors.Where(value => value.Key).SelectMany(value => value.Value
                        .Where(color => value.Key.GetColor(color.Key) != color.Value).Select(color => value.Key.name + ":" + color.Key
                            + " original=" + ColorText(color.Value) + " current=" + ColorText(value.Key.GetColor(color.Key)))).Take(8).ToArray());
            }
            private static string BoundsText(Bounds value)
            { return "center(" + FloatText(value.center.x) + "," + FloatText(value.center.y) + "," + FloatText(value.center.z)
                + ") size(" + FloatText(value.size.x) + "," + FloatText(value.size.y) + "," + FloatText(value.size.z) + ")"; }
            private static string ColorText(Color value)
            { return "(" + FloatText(value.r) + "," + FloatText(value.g) + "," + FloatText(value.b) + "," + FloatText(value.a) + ")"; }
            private static string FloatText(float value)
            { return value.ToString("R", CultureInfo.InvariantCulture); }
            private bool BoundsRequireNonempty()
            { return RebuildOwnedMesh || enabled && activeInHierarchy && Mesh && vertexCount > 0; }
        }

        public static Component NativeClothBoundsDriver(NPCAppearance target, SkinnedMeshRenderer renderer)
        {
            if (!target || !renderer || nativeCape == null) return null;
            var cape = (GameObject)nativeCape.GetValue(target);
            if (!cape || renderer.transform != cape.transform && !renderer.transform.IsChildOf(cape.transform)) return null;
            var cloth = renderer.GetComponents<Component>().SingleOrDefault(value => value && value.GetType().FullName == "UnityEngine.Cloth");
            if (!cloth) return null;
            var type = cloth.GetType(); var getter = type.GetProperty("enabled", BindingFlags.Public | BindingFlags.Instance).GetGetMethod();
            if (type.Module.ModuleVersionId != ClothMvid || type.MetadataToken != 33554436 || getter == null || getter.MetadataToken != 100663325
                || getter.ReturnType != typeof(bool) || getter.GetParameters().Length != 0 || (getter.GetMethodImplementationFlags() & MethodImplAttributes.InternalCall) == 0)
                throw new InvalidOperationException("Unsupported native cloth cape bounds driver.");
            return (bool)getter.Invoke(cloth, null) ? cloth : null;
        }

        public static bool ValidAutomaticBounds(Bounds value, bool hasGeometry)
        {
            var center = value.center; var size = value.size;
            return Finite(center.x) && Finite(center.y) && Finite(center.z) && Finite(size.x) && Finite(size.y) && Finite(size.z)
                && size.x >= 0 && size.y >= 0 && size.z >= 0 && (!hasGeometry || size.x > 0 || size.y > 0 || size.z > 0);
        }
        private static bool Finite(float value) { return !Single.IsNaN(value) && !Single.IsInfinity(value); }

        public static string RenderedDigest(GameObject actor)
        {
            if (!actor) return String.Empty;
            return RenderedDigest(actor.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(value => value.enabled).OrderBy(value => value.name, StringComparer.Ordinal).ToArray());
        }
        public static string GeneratedMeshDigest(NPCAppearance appearance)
        {
            if (!appearance || combinedMesh == null) return String.Empty;
            var mesh = (Mesh)combinedMesh.GetValue(appearance);
            if (!mesh || !mesh.isReadable || mesh.vertexCount == 0) throw new InvalidOperationException("Native generated mesh proof requires actual readable geometry.");
            var renderers = appearance.GetComponentsInChildren<SkinnedMeshRenderer>(true).Where(value => value.enabled && value.sharedMesh == mesh).ToArray();
            if (renderers.Length == 0) throw new InvalidOperationException("Native generated mesh proof requires its actual enabled renderer.");
            return RenderedDigest(renderers);
        }
        private static string RenderedDigest(SkinnedMeshRenderer[] renderers)
        {
            using (var memory = new MemoryStream()) using (var writer = new BinaryWriter(memory))
            {
                if (renderers.Length > 128) throw new InvalidOperationException("Appearance renderer inspection exceeded its bound.");
                writer.Write(renderers.Length);
                foreach (var renderer in renderers)
                {
                    writer.Write(renderer.name); var mesh = renderer.sharedMesh; writer.Write(mesh ? mesh.vertexCount : 0);
                    if (mesh)
                    {
                        if (mesh.vertexCount > 250000) throw new InvalidOperationException("Appearance mesh inspection exceeded its bound.");
                        writer.Write(mesh.isReadable); writer.Write(mesh.subMeshCount);
                        var bounds = mesh.bounds; writer.Write(bounds.center.x); writer.Write(bounds.center.y); writer.Write(bounds.center.z);
                        writer.Write(bounds.size.x); writer.Write(bounds.size.y); writer.Write(bounds.size.z);
                        if (!mesh.isReadable)
                        {
                            // Imported GPU-only assets are unchanged borrowed objects;
                            // never request inaccessible CPU arrays or clear their data.
                            writer.Write(mesh.GetInstanceID()); writer.Write(mesh.name);
                        }
                        else
                        {
                        foreach (var point in mesh.vertices) { writer.Write(point.x); writer.Write(point.y); writer.Write(point.z); }
                        foreach (var normal in mesh.normals) { writer.Write(normal.x); writer.Write(normal.y); writer.Write(normal.z); }
                        foreach (var point in mesh.uv) { writer.Write(point.x); writer.Write(point.y); }
                        foreach (var point in mesh.uv2) { writer.Write(point.x); writer.Write(point.y); }
                        foreach (var tangent in mesh.tangents) { writer.Write(tangent.x); writer.Write(tangent.y); writer.Write(tangent.z); writer.Write(tangent.w); }
                        foreach (var color in mesh.colors) { writer.Write(color.r); writer.Write(color.g); writer.Write(color.b); writer.Write(color.a); }
                        foreach (var weight in mesh.boneWeights) { writer.Write(weight.boneIndex0); writer.Write(weight.boneIndex1); writer.Write(weight.boneIndex2); writer.Write(weight.boneIndex3); writer.Write(weight.weight0); writer.Write(weight.weight1); writer.Write(weight.weight2); writer.Write(weight.weight3); }
                        foreach (var pose in mesh.bindposes) for (int element = 0; element < 16; element++) writer.Write(pose[element]);
                        writer.Write(mesh.subMeshCount);
                        for (int submesh = 0; submesh < mesh.subMeshCount; submesh++) { var indices = mesh.GetTriangles(submesh); writer.Write(indices.Length); foreach (int index in indices) writer.Write(index); }
                        }
                    }
                    var rendererMaterials = renderer.sharedMaterials; if (rendererMaterials.Length > 256) throw new InvalidOperationException("Appearance material inspection exceeded its bound.");
                    writer.Write(rendererMaterials.Length);
                    foreach (var material in rendererMaterials)
                    {
                        writer.Write(material ? material.name : "null"); if (!material) continue;
                        writer.Write(material.shader ? material.shader.name : "null");
                        foreach (string property in new[] { "_MainTex", "_BumpMap", "_SpecGlossMap", "_TintMap", "_Color", "_SpecColor", "_TintColor1", "_TintColor2" })
                        {
                            bool present = material.HasProperty(property); writer.Write(present); if (!present) continue;
                            if (property.IndexOf("Color", StringComparison.Ordinal) >= 0) { var color = material.GetColor(property); writer.Write(color.r); writer.Write(color.g); writer.Write(color.b); writer.Write(color.a); }
                            else { var texture = material.GetTexture(property); writer.Write(texture ? texture.name : "null"); if (texture) { writer.Write(texture.width); writer.Write(texture.height); } }
                        }
                    }
                }
                writer.Flush(); using (var hash = SHA256.Create()) return BitConverter.ToString(hash.ComputeHash(memory.ToArray())).Replace("-", "");
            }
        }

        private static void Wrapped(string text)
        { if (wrappedLabel == null) wrappedLabel = new GUIStyle(GUI.skin.label) { wordWrap = true }; GUILayout.Label(Loc.Text(text), wrappedLabel); }
        public static void DrawUI()
        {
            Wrapped(Loc.Get("ui.advanced-tools-bb-opens-the-hud-layout-editor-tt-browses-s"));
            GUILayout.BeginHorizontal();
            ToolButton(browserOpen?"Close object browser":"Open object browser",()=>ToggleBrowser(),browserOpen?"Open object browser":"Close object browser");
            ToolButton(session!=null?"Cancel model viewer":"Open model viewer",()=>ToggleModelViewer(),session!=null?"Open model viewer":"Cancel model viewer");
            GUILayout.EndHorizontal(); Wrapped(status);
            DrawEmbedded();
        }
        public static void DrawOverlay()
        {
            if (!enabled || embedded || BepInExOptions.Open || GameState.IsLoading || !GameState.s_playerCharacter) return;
            if (opaqueWindow == null || overlaySkin != GUI.skin)
            {
                overlaySkin = GUI.skin;
                wrappedLabel = null;
                if (!opaqueWindowBackground)
                {
                    opaqueWindowBackground = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
                    opaqueWindowBackground.SetPixel(0, 0, new Color(0.035f, 0.035f, 0.035f, 0.985f)); opaqueWindowBackground.Apply();
                }
                opaqueWindow = new GUIStyle(GUI.skin.window) { border = new RectOffset(0, 0, 0, 0) };
                foreach (var state in new[] { opaqueWindow.normal, opaqueWindow.hover, opaqueWindow.active, opaqueWindow.focused,
                    opaqueWindow.onNormal, opaqueWindow.onHover, opaqueWindow.onActive, opaqueWindow.onFocused })
                { state.background = opaqueWindowBackground; state.textColor = Color.white; }
            }
            if (Event.current.type == EventType.Repaint) OverlayRepaintCount++;
            if (browserOpen) { browserRect = Fit(browserRect, 1120, 650); InGameHUD.BlockClicksInRect(browserRect); browserRect = GUI.Window(BrowserId, browserRect, BrowserWindow, Loc.Get("ui.ie-mod-object-component-reflection-browser"), opaqueWindow); }
            if (session != null) { modelRect = Fit(modelRect, 640, 740); InGameHUD.BlockClicksInRect(modelRect); modelRect = GUI.Window(ModelId, modelRect, ModelWindow, Loc.Get("ui.ie-mod-live-appearance-editor"), opaqueWindow); }
        }
        private static Rect Fit(Rect rect, float width, float height)
        { rect.width = Mathf.Min(width, Screen.width - 24); rect.height = Mathf.Min(height, Screen.height - 24); rect.x = Mathf.Clamp(rect.x, 12, Screen.width - rect.width - 12); rect.y = Mathf.Clamp(rect.y, 12, Screen.height - rect.height - 12); return rect; }
        private static void BrowserWindow(int id)
        {
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.Get("ui.scene-roots"), GUILayout.Width(105))) InspectObject(null);
            if (GUILayout.Button(Loc.Get("ui.parent"), GUILayout.Width(75))) InspectObject(inspected ? inspected.parent : null);
            if (GUILayout.Button(Loc.Get("ui.player"), GUILayout.Width(75))) InspectObject(GameState.s_playerCharacter.transform);
            if (GUILayout.Button(Loc.Get("ui.hud"), GUILayout.Width(75))) { var camera = UIFeatures.HudCamera; InspectObject(camera ? camera.transform : null); }
            GUILayout.FlexibleSpace(); if (GUILayout.Button(Loc.Get("ui.close"), GUILayout.Width(75))) { ToggleBrowser(); GUILayout.EndHorizontal(); return; }
            GUILayout.EndHorizontal(); Wrapped(inspected ? PathOf(inspected) : "Scene roots (including inactive objects)");
            GUILayout.BeginHorizontal();
            GUILayout.BeginVertical(GUILayout.Width(browserRect.width * 0.31f)); GUILayout.Label(Loc.Get("ui.1-hierarchy-choose-an-object"));
            hierarchyScroll = GUILayout.BeginScrollView(hierarchyScroll, GUILayout.Height(Mathf.Max(120f, browserRect.height - 245f)));
            Transform[] children = inspected ? Enumerable.Range(0, inspected.childCount).Take(MaximumRows).Select(inspected.GetChild).ToArray()
                : Resources.FindObjectsOfTypeAll<Transform>().Where(value => !value.parent && value.gameObject.scene.IsValid() && value.hideFlags == HideFlags.None).OrderBy(value => value.name, StringComparer.Ordinal).Take(MaximumRows).ToArray();
            foreach (var child in children)
            {
                GUILayout.BeginHorizontal(); if (GUILayout.Button(child.name + " [" + child.childCount + "]", GUILayout.MaxWidth(browserRect.width * 0.23f))) InspectObject(child);
                GUILayout.Label(child.gameObject.activeSelf ? Loc.Get("ui.on") : Loc.Get("ui.off"), GUILayout.Width(42)); GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView(); GUILayout.EndVertical();
            GUILayout.BeginVertical(GUILayout.Width(browserRect.width * 0.25f)); GUILayout.Label(Loc.Get("ui.2-components-choose-a-component")); componentScroll = GUILayout.BeginScrollView(componentScroll, GUILayout.Height(Mathf.Max(120f, browserRect.height - 245f)));
            if (inspected) foreach (var component in inspected.GetComponents<Component>().Where(value => value).Take(MaximumRows))
                if (GUILayout.Button(component.GetType().Name + (component == selectedComponent ? " ✓" : ""))) SelectComponent(component);
            GUILayout.EndScrollView(); GUILayout.EndVertical();
            GUILayout.BeginVertical(); GUILayout.Label(Loc.Get("ui.3-public-fields-reflected-properties"));
            if (selectedComponent)
            { if (GUILayout.Button((propertiesRead ? Loc.Get("ui.refresh-fields-and-properties") : Loc.Get("ui.read-properties-getters-may-run-code")))) ReadMembers(true); }
            reflectionScroll = GUILayout.BeginScrollView(reflectionScroll, GUILayout.Height(Mathf.Max(120f, browserRect.height - 245f))); foreach (string line in memberLines) Wrapped(line); GUILayout.EndScrollView();
            Wrapped(Loc.Get("ui.resource-creating-unity-getters-are-omitted-inspection-err")); GUILayout.EndVertical();
            GUILayout.EndHorizontal(); Wrapped(status); GUI.DragWindow(new Rect(0, 0, browserRect.width, 22));
        }
        private static string PathOf(Transform value)
        { var parts = new List<string>(); for (int count = 0; value && count < 64; count++, value = value.parent) parts.Add(value.name); parts.Reverse(); return String.Join("/", parts.ToArray()); }
        private static void ModelWindow(int id)
        {
            if (session == null || pending == null) return;
            Wrapped(Loc.Format("ui.editing-0-live-player-appearance", (object)(session.Target.name)));
            Wrapped("Original • "+Description(originalAppearance)); Wrapped("Proposed • "+Description(pending));
            GUILayout.BeginHorizontal(); if (GUILayout.Button(Loc.Get("ui.preview"), GUILayout.Width(125))) PreviewAppearance(pending);
            if (GUILayout.Button(Loc.Get("ui.keep"), GUILayout.Width(125))) { KeepAppearance(); GUILayout.EndHorizontal(); return; }
            if (GUILayout.Button(Loc.Get("ui.cancel-close"), GUILayout.Width(150))) { CancelAppearance(); GUILayout.EndHorizontal(); return; }
            GUILayout.EndHorizontal(); Wrapped(status);
            modelScroll = GUILayout.BeginScrollView(modelScroll, GUILayout.Height(Mathf.Max(120f, modelRect.height - 210f)));
            pending.Race = Choice("Race", pending.Race, new[] { "Human", "Elf", "Dwarf", "Aumaua", "Orlan", "Godlike" });
            if (pending.Race == 5)
            { pending.Body = Choice("Godlike body", pending.Body, new[] { "Human", "Elf", "Dwarf", "Aumaua", "Orlan" }); pending.Subrace = Choice("Godlike type", Mathf.Clamp(pending.Subrace - 8, 0, 3), new[] { "Death", "Fire", "Nature", "Moon" }) + 8; }
            else { pending.Body = pending.Race; pending.Subrace = NormalizeSubrace(pending.Race, pending.Subrace); }
            pending.Gender = Choice("Gender", pending.Gender, new[] { "Male", "Female" });
            pending.Head = GUILayout.Toggle(pending.Head, Loc.Get("ui.head-visible")); pending.HeadModel = Number("Head model", pending.HeadModel, 100); pending.HeadMaterial = Number("Head material", pending.HeadMaterial, 100);
            pending.Hair = GUILayout.Toggle(pending.Hair, Loc.Get("ui.hair-visible")); pending.HairModel = Number("Hair model", pending.HairModel, 100); pending.HairMaterial = Number("Hair material", pending.HairMaterial, 100);
            pending.FacialHair = GUILayout.Toggle(pending.FacialHair, Loc.Get("ui.facial-hair-visible")); pending.FacialHairModel = Number("Facial hair model", pending.FacialHairModel, 100); pending.FacialHairMaterial = Number("Facial hair material", pending.FacialHairMaterial, 100);
            PieceControls("Armor", pending.Armor, true); PieceControls("Helm", pending.Helm, false); PieceControls("Gloves", pending.Gloves, false); PieceControls("Boots", pending.Boots, false);
            Wrapped(Loc.Get("ui.equipment-presence-is-session-only-hiding-equipped-gear-or"));
            Wrapped(Loc.Get("ui.keep-changes-the-native-base-appearance-and-existing-equip"));
            GUILayout.EndScrollView(); GUI.DragWindow(new Rect(0, 0, modelRect.width, 22));
        }
        private static int Choice(string label, int value, string[] choices)
        {
            value = Mathf.Clamp(value, 0, choices.Length - 1); GUILayout.BeginHorizontal(); GUILayout.Label(Loc.Text(label), GUILayout.Width(145));
            if (GUILayout.Button(Loc.Text("◀"), GUILayout.Width(35))) value = Math.Max(0, value - 1); GUILayout.Label(Loc.Text(choices[value]), GUILayout.Width(170));
            if (GUILayout.Button(Loc.Text("▶"), GUILayout.Width(35))) value = Math.Min(choices.Length - 1, value + 1); GUILayout.EndHorizontal(); return value;
        }
        private static int Number(string label, int value, int maximum)
        {
            GUILayout.BeginHorizontal(); GUILayout.Label(Loc.Text(label), GUILayout.Width(145)); if (GUILayout.Button(Loc.Text("−"), GUILayout.Width(35))) value--;
            string input = GUILayout.TextField(value.ToString(CultureInfo.InvariantCulture), GUILayout.Width(170)); int parsed; if (Int32.TryParse(input, out parsed)) value = parsed;
            if (GUILayout.Button(Loc.Text("+"), GUILayout.Width(35))) value++; GUILayout.EndHorizontal(); return Mathf.Clamp(value, 1, maximum);
        }
        private static void PieceControls(string label, DebugPieceEdit piece, bool armor)
        {
            piece.Present = GUILayout.Toggle(piece.Present, Loc.Format("ui.0-visible-temporary-presence-preview", (object)(label)));
            if (armor) piece.ArmorType = Choice("Armor type", Mathf.Clamp(piece.ArmorType - 1, 0, 8), new[] { "Cloth", "Padded", "Hide", "Leather", "Scale", "Mail", "Brigandine", "Plate", "Breastplate" }) + 1;
            piece.Model = Number(label + " model", piece.Model, armor ? 9 : 100); piece.Material = Number(label + " material", piece.Material, armor ? 9 : 100);
        }
    }

    internal sealed class NewIEModDebugHost : MonoBehaviour
    {
        private void OnGUI()
        {
            try { Loc.Draw(DebugTools.DrawOverlay); }
            catch (Exception error) { ModMain.FeatureError("Advanced debug tools", error); }
        }
    }
}
