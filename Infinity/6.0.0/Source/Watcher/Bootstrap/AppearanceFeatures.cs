using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static class AppearanceFeatures
    {
        public const string BlueOwner = "NewIEMod.Utility.BlueCircles", CapeOwner = "NewIEMod.Utility.HideCapes";
        private static OwnedPatchSet blue, capes;
        private static MethodInfo fetchColors, circleColor, changedColor;
        private static FieldInfo selectedMaterial, capeMesh, circleRenderer, circleOwner;
        private static CirclePaletteMode paletteMode;
        private static RewriteCircleColor rewriteColor;
        private static readonly Dictionary<Material, Material> clones = new Dictionary<Material, Material>();
        private static readonly Dictionary<Material, Material> originals = new Dictionary<Material, Material>();
        private sealed class PaletteReferences { public Material OriginalSelected, OwnedSelected, OriginalRing, OwnedRing; }
        private static readonly Dictionary<SelectionCircle, PaletteReferences> historicalReferences = new Dictionary<SelectionCircle, PaletteReferences>();
        private static readonly Dictionary<MethodBase, int> visibilityCalls = new Dictionary<MethodBase, int>();
        private sealed class HiddenCape { public NPCAppearance Appearance; public GameObject Mesh; }
        private static readonly Dictionary<Renderer, HiddenCape> hiddenRenderers = new Dictionary<Renderer, HiddenCape>();
        public static bool BlueActive { get { return blue != null && blue.Active; } }
        public static bool CapesActive { get { return capes != null && capes.Active; } }
        public static CirclePaletteMode PaletteMode { get { return paletteMode; } }
        public static RewriteCircleColor FriendlyColor { get { return rewriteColor; } }
        public static int OwnedMaterialCount { get { return clones.Count; } }
        public static int OwnedPaletteReferenceCount { get { return historicalReferences.Count; } }
        public static int HiddenRendererCount { get { return hiddenRenderers.Count; } }
        public static int NativeCapeShowRequests { get; private set; }
        public static int NativeCapeHideRequests { get; private set; }
        public static int NativeAlphaCapeRequests { get; private set; }

        public static void Initialize()
        {
            if (BlueActive || CapesActive || clones.Count != 0 || historicalReferences.Count != 0 || hiddenRenderers.Count != 0)
                throw new InvalidOperationException("Appearance features must be disabled and restored before initialization.");
            fetchColors = Target(typeof(InGameHUD), "FetchColors", 100666353, typeof(void));
            circleColor = Target(typeof(Faction), "SetSelectionCircleColor", 100665678, typeof(void));
            changedColor = Target(typeof(SelectionCircle), "OnColorChanged", 100665238, typeof(void), typeof(Color));
            selectedMaterial = Field(typeof(SelectionCircle), "m_selectedMaterial", typeof(Material));
            circleRenderer = Field(typeof(SelectionCircle), "m_Circle", typeof(MeshRenderer));
            circleOwner = Field(typeof(SelectionCircle), "m_Owner", typeof(GameObject));
            if (circleOwner.MetadataToken != Compatibility.RuntimeToken(circleOwner.Module, 67110019)) throw new InvalidOperationException("Unsupported selection circle owner field.");
            capeMesh = Field(typeof(NPCAppearance), "m_capeMeshObject", typeof(GameObject));
            var getPalette = Target(typeof(SelectionCircleMaterials), "Get", 100671586, typeof(Material), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool));
            var setMaterial = Target(typeof(SelectionCircle), "SetMaterial", 100665255, typeof(void), typeof(bool), typeof(bool), typeof(bool), typeof(bool));
            VerifyBody(fetchColors, "04918FFC7F681FA49E6A217A00E1E54036FD139903FBA17004B9B8584125A4B2");
            VerifyBody(getPalette, "C9165DB40D44BA4A7CAAF4C0A80596F2BD8033EC8DA0CC29303C313B4BB17051");
            VerifyBody(setMaterial, "818CEA3C6A32B3162C3CA93302092CE19FA1DA165E6EAC52EDFD343391328056");
            var playerTeam = typeof(Team).GetMethod("GetTeamByTag", BindingFlags.Static | BindingFlags.Public | BindingFlags.DeclaredOnly, null, new[] { typeof(string) }, null);
            if (playerTeam == null || playerTeam.MetadataToken != Compatibility.RuntimeToken(playerTeam.Module, 100673648)
                || playerTeam.ReturnType != typeof(Team))
                throw new InvalidOperationException("Unsupported player-team lookup.");
            VerifyBody(playerTeam, "BBD0A2A648B2AE80C5803BD89C5F264FA0A10F321E0D5D02E3A55214B9925B55");
            paletteMode = CirclePaletteMode.Native;
            rewriteColor = RewriteCircleColor.Green;
            blue = new OwnedPatchSet(BlueOwner,
                new PatchBinding(getPalette, postfix: Patch("PaletteMaterial")),
                new PatchBinding(fetchColors, postfix: Patch("BlueColors")),
                new PatchBinding(setMaterial, transpiler: Patch("ObservePaletteChoices")));
            visibilityCalls.Clear();
            NativeCapeShowRequests = NativeCapeHideRequests = NativeAlphaCapeRequests = 0;
            var capeBindings = new List<PatchBinding> {
                new PatchBinding(Target(typeof(NPCAppearance), "AttachCape", 100665093, typeof(void), typeof(Transform)), postfix: Patch("CapeAttached"))
            };
            AddCapeVisibility(capeBindings, typeof(AlphaControl), "SetAlphaValues", 100664299,
                "F7DCF97DDE5DEE245CD9C86920F02D5ED29EB59C7970A8591DA7FCA847C2898F", 3);
            AddCapeVisibility(capeBindings, typeof(AlphaControl), "TempEnableRenderers", 100664298,
                "FF3998A3A9F23167D1D8B949C75C2CFF0D1CA042D35845C6D3B447BA31468821", 1);
            AddCapeVisibility(capeBindings, typeof(CharacterStats), "SetInvisible", 100664792,
                "6F11C9FEBAEE7F7A36163F8EBA9248F36AF903B9D5418EA4C76EB6D8522E04D1", 1, typeof(bool));
            AddCapeVisibility(capeBindings, typeof(Item), "set_Renders", 100677718,
                "0BC162F73BD0AA7F422EBC67175164DC31481B4C8DAB1DB021092F20A7EB7C7B", 1, typeof(bool));
            AddCapeVisibility(capeBindings, typeof(Cutscene), "PauseObjects", 100678514,
                "23AA3EF15FCB7FF81774E41C080E6C3AA987BDD24DF779028DC4FBE14AA869DB", 1);
            AddCapeVisibility(capeBindings, typeof(Cutscene), "UnPauseObject", 100678515,
                "5FAB9F63E086BD037C7C1DE5A60CF3E0C136D541AB0945EF1D91C487B64C3681", 1, typeof(GameObject));
            AddCapeVisibility(capeBindings, typeof(Cutscene), "UnPauseObjects", 100678516,
                "734EB75C0A15E73CDAEA458E9E9DD925F7C9229F5E9BBBFD089220BDDA8E72F2", 1);
            AddCapeVisibility(capeBindings, typeof(AI.Achievement.PerformAction), "OnEnter", 100684125,
                "66B10240B18D0184FC576536403B5EEBB5E3CE907FEA3A890DE726FBD8471101", 1);
            AddCapeVisibility(capeBindings, typeof(AI.Achievement.PerformAction), "RestoreHiddenObjects", 100684128,
                "6A1E52B39AD3FBDBD1DE67416F48C3CFF9BD4EF4A6F6941FDA5CB8A573A49E1E", 1);
            capes = new OwnedPatchSet(CapeOwner, capeBindings.ToArray());
        }
        private static void AddCapeVisibility(List<PatchBinding> bindings, Type type, string name, int token, string bodyHash, int calls, params Type[] arguments)
        {
            var method = Target(type, name, token, typeof(void), arguments);
            if (!Compatibility.IsSupportedModule(type.Module) || method.IsStatic)
                throw new InvalidOperationException("Unsupported native cape visibility target: " + type.FullName + "." + name);
            using (var hash = SHA256.Create())
            {
                string actual = BitConverter.ToString(hash.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "");
                if (actual != Compatibility.RuntimeHash(method, bodyHash)) throw new InvalidOperationException("Unsupported native cape visibility body: " + type.FullName + "." + name + "; actual SHA256=" + actual);
            }
            visibilityCalls.Add(method, calls);
            bindings.Add(new PatchBinding(method, transpiler: Patch("ObserveCapeVisibility")));
        }
        public static void Apply(bool blueCircles, bool hideCapes)
        { Apply(blueCircles ? CirclePaletteMode.ModernBlue : CirclePaletteMode.Native, RewriteCircleColor.Green, hideCapes); }

        public static void Apply(CirclePaletteMode mode, RewriteCircleColor color, bool hideCapes)
        {
            if (blue == null || capes == null) throw new InvalidOperationException("Appearance features have not been initialized.");
            if (!Enum.IsDefined(typeof(CirclePaletteMode), mode)) throw new ArgumentOutOfRangeException("mode");
            if (!Enum.IsDefined(typeof(RewriteCircleColor), color)) throw new ArgumentOutOfRangeException("color");
            bool oldBlue = BlueActive, oldCapes = CapesActive;
            var oldMode = paletteMode;
            var oldColor = rewriteColor;
            try
            {
                paletteMode = mode; rewriteColor = color;
                Set(blue, custom || mode != CirclePaletteMode.Native); Set(capes, hideCapes);
                if (oldBlue != BlueActive || oldMode != mode || oldColor != color) RefreshBlue();
                if (oldCapes != CapesActive) RefreshCapes();
            }
            catch (Exception transition)
            {
                try { paletteMode = oldMode; rewriteColor = oldColor; Set(blue, oldBlue); Set(capes, oldCapes); RefreshBlue(); RefreshCapes(); }
                catch (Exception rollback) { throw new AggregateException(transition, rollback); }
                throw;
            }
        }
        private static void Set(OwnedPatchSet feature, bool enabled) { if (enabled) feature.Enable(); else feature.Disable(); }
        private static MethodInfo Patch(string name) { return typeof(AppearanceFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        private static MethodInfo Target(Type type, string name, int token, Type result, params Type[] parameters)
        {
            var method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, parameters, null);
            if (!Compatibility.IsSupportedModule(type.Module)
                || method == null || method.IsStatic || method.MetadataToken != Compatibility.RuntimeToken(method.Module, token) || method.ReturnType != result || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported appearance target: " + type.Name + "." + name);
            return method;
        }
        private static void VerifyBody(MethodInfo method, string expectedHash)
        {
            if (!Compatibility.IsSupportedModule(method.Module) || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported appearance method: " + method);
            using (var hash = SHA256.Create())
            {
                string actual = BitConverter.ToString(hash.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "");
                if (actual != Compatibility.RuntimeHash(method, expectedHash)) throw new InvalidOperationException("Unsupported appearance body: " + method + "; actual SHA256=" + actual);
            }
        }
        private static FieldInfo Field(Type type, string name, Type fieldType)
        {
            var field = type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field == null || field.FieldType != fieldType) throw new InvalidOperationException("Unsupported appearance field: " + type.Name + "." + name);
            return field;
        }
        private static Color Blue(Color original) { return new Color(0f, 0.45f, 1f, original.a); }
        public static bool OriginalPaletteEligible(bool friendly, bool colorblind, bool stealthed, bool dominated, bool playerPartyMember)
        { return friendly && !colorblind && !stealthed && !dominated && !playerPartyMember; }
        public static Color RewritePaletteColor(RewriteCircleColor choice, Color original)
        {
            switch (choice)
            {
                case RewriteCircleColor.Green: return original; // Rewrite index zero is its native/default choice.
                case RewriteCircleColor.Yellow: return new Color(1f, 1f, 0f, original.a);
                case RewriteCircleColor.Blue: return new Color(0f, 0f, 1f, original.a);
                case RewriteCircleColor.Cyan: return new Color(0f, 1f, 1f, original.a);
                case RewriteCircleColor.Magenta: return new Color(1f, 0f, 1f, original.a);
                case RewriteCircleColor.White: return new Color(1f, 1f, 1f, original.a);
                case RewriteCircleColor.Orange: return new Color(1f, 0.6471f, 0f, original.a);
                case RewriteCircleColor.Purple: return new Color(0.5020f, 0f, 0.5020f, original.a);
                default: throw new ArgumentOutOfRangeException("choice");
            }
        }
        private static IEnumerable<CodeInstruction> ObservePaletteChoices(IEnumerable<CodeInstruction> instructions)
        {
            var native = Target(typeof(SelectionCircleMaterials), "Get", 100671586, typeof(Material), typeof(bool), typeof(bool), typeof(bool), typeof(bool), typeof(bool));
            var code = instructions.ToList();
            var calls = code.Where(item => (item.opcode == OpCodes.Call || item.opcode == OpCodes.Callvirt) && Equals(item.operand, native)).ToArray();
            if (calls.Length != 2) throw new InvalidOperationException("Native circle palette call count changed.");
            for (int index = calls.Length - 1; index >= 0; index--)
            {
                var call = calls[index];
                int at = code.IndexOf(call);
                var owner = new CodeInstruction(OpCodes.Ldarg_0);
                owner.labels.AddRange(call.labels); call.labels.Clear();
                owner.blocks.AddRange(call.blocks); call.blocks.Clear();
                code.Insert(at, owner);
                code.Insert(at + 1, new CodeInstruction(index == 0 ? OpCodes.Ldc_I4_1 : OpCodes.Ldc_I4_0));
                call.opcode = OpCodes.Call; call.operand = Patch("NativePaletteChoice");
            }
            return code;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Material NativePaletteChoice(SelectionCircleMaterials palette, bool friendly, bool colorblind, bool selected, bool stealthed, bool dominated, SelectionCircle circle, bool selectedCache)
        {
            if (!custom && BlueActive && (paletteMode == CirclePaletteMode.OriginalAzure || paletteMode == CirclePaletteMode.OriginalIECyan)
                && OriginalPaletteEligible(friendly, colorblind, stealthed, dominated, IsPlayerPartyCircle(circle)))
            {
                // The historical override uses the selected azure on the visible ring and unselected navy in its hover cache.
                Material native = palette.Get(friendly, colorblind, selected, stealthed, dominated);
                Material historical = palette.Get(true, true, !selectedCache, false, false);
                PaletteMaterial(true, true, !selectedCache, false, false, ref historical);
                RecordHistoricalReference(circle, native, historical, selectedCache);
                return historical;
            }
            RetireHistoricalReference(circle, selectedCache);
            Material result = palette.Get(friendly, colorblind, selected, stealthed, dominated);
            if (BlueActive) PaletteMaterial(friendly, colorblind, selected, stealthed, dominated, ref result);
            return result;
        }
        private static void RecordHistoricalReference(SelectionCircle circle, Material native, Material owned, bool selectedCache)
        {
            PaletteReferences references;
            if (!historicalReferences.TryGetValue(circle, out references))
                historicalReferences.Add(circle, references = new PaletteReferences());
            if (selectedCache) { references.OriginalSelected = native; references.OwnedSelected = owned; }
            else { references.OriginalRing = native; references.OwnedRing = owned; }
        }
        private static void RetireHistoricalReference(SelectionCircle circle, bool selectedCache)
        {
            PaletteReferences references;
            if (!circle || !historicalReferences.TryGetValue(circle, out references)) return;
            if (selectedCache) references.OwnedSelected = null; else references.OwnedRing = null;
            if (!references.OwnedSelected && !references.OwnedRing) historicalReferences.Remove(circle);
        }
        private static bool IsPlayerPartyCircle(SelectionCircle circle)
        {
            try
            {
                if (!circle) return true;
                var owner = (GameObject)circleOwner.GetValue(circle);
                if (!owner) return true;
                var party = owner.GetComponent<PartyMemberAI>();
                var faction = owner.GetComponent<Faction>();
                return party && faction && faction.CurrentTeam == Team.GetTeamByTag("player");
            }
            catch (Exception failure) { ModMain.FeatureError("circle palette eligibility", failure); return true; }
        }
        private static void PaletteMaterial(bool __0, bool __1, bool __2, bool __3, bool __4, ref Material __result)
        {
            if (!BlueActive || !__result || originals.ContainsKey(__result)) return;
            if (custom)
            {
                if (!WatcherTuning.UseTint(__1,__3,__4)) return;
                var tint=__0 ? friendTint : foeTint;
                if (__2) tint=Color.Lerp(tint,new Color(1f,1f,1f,tint.a),.22f);
                tint.a*=__result.color.a;
                ColorMaterial(ref __result,tint);
                return;
            }
            if (!__0) return;
            if (paletteMode == CirclePaletteMode.ModernBlue) { BlueMaterial(__0, ref __result); return; }
            if (paletteMode == CirclePaletteMode.OriginalIECyan && __1 && __2 && !__3)
                ColorMaterial(ref __result, new Color(0.25f, 1f, 1f, __result.color.a));
            else if (paletteMode == CirclePaletteMode.RewriteFriendly && rewriteColor != RewriteCircleColor.Green && !__3 && (!__1 || !__2))
                ColorMaterial(ref __result, RewritePaletteColor(rewriteColor, __result.color));
        }
        private static void BlueMaterial(bool __0, ref Material __result)
        {
            // The target's first argument means friendly. Hostile and dominated-hostile materials retain their original appearance.
            if (!__0 || !__result || originals.ContainsKey(__result)) return;
            ColorMaterial(ref __result, Blue(__result.color));
        }
        private static void ColorMaterial(ref Material result, Color color)
        {
            try
            {
                Material clone;
                if (!clones.TryGetValue(result, out clone) || !clone)
                {
                    clone = new Material(result) { name = result.name + " (New IE Mod circle palette)" };
                    clones[result] = clone;
                    originals[clone] = result;
                }
                clone.color = color;
                result = clone;
            }
            catch (Exception error) { ModMain.FeatureError("blue circle material", error); }
        }
        private static void BlueColors(InGameHUD __instance)
        {
            try
            {
                if (custom)
                {
                    if (!__instance.UseColorBlindSettings) { __instance.FriendlyColor=friendTint; __instance.FoeColor=foeTint; }
                    return;
                }
                if (paletteMode == CirclePaletteMode.ModernBlue)
                { __instance.FriendlyColor = Blue(__instance.FriendlyColor); __instance.FriendlyColorColorBlind = Blue(__instance.FriendlyColorColorBlind); }
                else if (paletteMode == CirclePaletteMode.RewriteFriendly)
                {
                    __instance.FriendlyColor = RewritePaletteColor(rewriteColor, __instance.FriendlyColor);
                    __instance.FriendlyColorColorBlind = RewritePaletteColor(rewriteColor, __instance.FriendlyColorColorBlind);
                }
                else if (paletteMode == CirclePaletteMode.OriginalIECyan)
                    __instance.FriendlyColorColorBlind = new Color(0.25f, 1f, 1f, __instance.FriendlyColorColorBlind.a);
            }
            catch (Exception error) { ModMain.FeatureError("blue circle color", error); }
        }
        internal static GameObject CapeFor(NPCAppearance appearance)
        { return appearance && capeMesh != null ? (GameObject)capeMesh.GetValue(appearance) : null; }
        static bool custom;
        static Color friendTint,foeTint;
        internal static void SetCustomPalette(bool enabled,Color friend,Color foe)
        {
            if (enabled==custom && (!enabled || (friend==friendTint && foe==foeTint))) return;
            bool wasCustom=custom, active=BlueActive;
            Color oldFriend=friendTint, oldFoe=foeTint;
            try
            {
                custom=enabled; friendTint=friend; foeTint=foe;
                Set(blue,custom || paletteMode!=CirclePaletteMode.Native);
                RefreshBlue();
            }
            catch
            {
                custom=wasCustom; friendTint=oldFriend; foeTint=oldFoe;
                Set(blue,active); RefreshBlue(); throw;
            }
        }
        private static void RefreshBlue()
        {
            var failures = new List<Exception>();
            foreach (var pair in historicalReferences.ToArray())
            {
                try
                {
                    if (pair.Key)
                    {
                        bool changed = false;
                        var renderer = (MeshRenderer)circleRenderer.GetValue(pair.Key);
                        if (pair.Value.OwnedSelected && (Material)selectedMaterial.GetValue(pair.Key) == pair.Value.OwnedSelected)
                        { selectedMaterial.SetValue(pair.Key, pair.Value.OriginalSelected); changed = true; }
                        if (renderer && pair.Value.OwnedRing && renderer.sharedMaterial == pair.Value.OwnedRing)
                        { renderer.sharedMaterial = pair.Value.OriginalRing; changed = true; }
                        if (changed && renderer && renderer.sharedMaterial) changedColor.Invoke(pair.Key, new object[] { renderer.sharedMaterial.color });
                    }
                    historicalReferences.Remove(pair.Key);
                }
                catch (Exception failure) { failures.Add(failure); }
            }
            // A mode change must retire old copies on inactive circles too, before requesting the new native palette.
            {
                // Restore our exact references even on inactive circles before destroying owned materials.
                foreach (var renderer in Resources.FindObjectsOfTypeAll<Renderer>())
                {
                    try
                    {
                        if (!renderer) continue;
                        var materials = renderer.sharedMaterials;
                        bool changed = false;
                        for (int i = 0; i < materials.Length; i++)
                        {
                            Material original;
                            if (materials[i] && originals.TryGetValue(materials[i], out original)) { materials[i] = original; changed = true; }
                        }
                        if (changed) renderer.sharedMaterials = materials;
                    }
                    catch (Exception failure) { failures.Add(failure); }
                }
                foreach (var circle in Resources.FindObjectsOfTypeAll<SelectionCircle>())
                {
                    try
                    {
                        if (!circle) continue;
                        var current = (Material)selectedMaterial.GetValue(circle);
                        Material original;
                        if (current && originals.TryGetValue(current, out original))
                        {
                            selectedMaterial.SetValue(circle, original);
                            var renderer = (MeshRenderer)circleRenderer.GetValue(circle);
                            if (renderer && renderer.sharedMaterial) changedColor.Invoke(circle, new object[] { renderer.sharedMaterial.color });
                        }
                    }
                    catch (Exception failure) { failures.Add(failure); }
                }
                // Keep unresolved live references owned for recovery; never destroy a material still in use.
                PruneUnusedMaterials();
                if (originals.Count != 0) failures.Add(new InvalidOperationException("Live circle references still use owned blue materials."));
            }
            try { if (InGameHUD.Instance) fetchColors.Invoke(InGameHUD.Instance, null); }
            catch (Exception failure) { failures.Add(failure); }
            foreach (var faction in Faction.ActiveFactionComponents.ToArray())
            {
                try { if (faction) circleColor.Invoke(faction, null); }
                catch (Exception failure) { failures.Add(failure); }
            }
            if (failures.Count != 0) throw new AggregateException("Circle refresh/restoration failed.", failures);
        }
        private static void CapeAttached(NPCAppearance __instance, GameObject ___m_capeMeshObject)
        {
            try { HideMesh(__instance, ___m_capeMeshObject); }
            catch (Exception error) { ModMain.FeatureError("cape appearance", error); }
        }
        private static IEnumerable<CodeInstruction> ObserveCapeVisibility(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            int expected;
            if (!visibilityCalls.TryGetValue(__originalMethod, out expected)) throw new InvalidOperationException("Unregistered native cape visibility writer.");
            var native = typeof(Renderer).GetProperty("enabled", BindingFlags.Public | BindingFlags.Instance).GetSetMethod();
            var code = instructions.ToList();
            var calls = code.Where(item => (item.opcode == OpCodes.Call || item.opcode == OpCodes.Callvirt) && Equals(item.operand, native)).ToArray();
            if (calls.Length != expected) throw new InvalidOperationException("Native cape visibility call count changed: " + __originalMethod);
            var adapter = Patch(__originalMethod.DeclaringType == typeof(AlphaControl) ? "NativeAlphaVisibility" : "NativeOtherVisibility");
            foreach (var call in calls) { call.opcode = OpCodes.Call; call.operand = adapter; }
            return code;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NativeAlphaVisibility(Renderer renderer, bool requested) { NativeCapeVisibility(renderer, requested, true); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void NativeOtherVisibility(Renderer renderer, bool requested) { NativeCapeVisibility(renderer, requested, false); }
        private static void NativeCapeVisibility(Renderer renderer, bool requested, bool alphaWriter)
        {
            HiddenCape current = null;
            bool cape = false;
            try { if (CapesActive && renderer) cape = FindCurrentCape(renderer, out current); }
            catch (Exception failure) { ModMain.FeatureError("native cape visibility", failure); }
            // Preserve the exact native setter behavior for noncape objects, including null/destroyed references.
            renderer.enabled = cape && requested ? false : requested;
            if (!renderer) return;
            if (cape)
            {
                if (alphaWriter) NativeAlphaCapeRequests++;
                if (requested) NativeCapeShowRequests++; else NativeCapeHideRequests++;
            }
            // A native false request supersedes our previous false even when the numerical value is unchanged.
            // Ownership exists only while suppressing a latest native true; our own false is never a native request.
            if (cape && requested) hiddenRenderers[renderer] = current;
            else hiddenRenderers.Remove(renderer);
        }
        private static bool SameCurrentCape(Renderer renderer, HiddenCape item)
        {
            return renderer && item != null && item.Appearance && item.Appearance.gameObject.scene.IsValid() &&
                item.Mesh && item.Mesh.scene.IsValid() && (GameObject)capeMesh.GetValue(item.Appearance) == item.Mesh &&
                renderer.transform.IsChildOf(item.Mesh.transform);
        }
        private static bool FindCurrentCape(Renderer renderer, out HiddenCape item)
        {
            if (hiddenRenderers.TryGetValue(renderer, out item) && SameCurrentCape(renderer, item)) return true;
            foreach (var appearance in renderer.GetComponentsInParent<NPCAppearance>(true))
            {
                if (!appearance || !appearance.gameObject.scene.IsValid()) continue;
                var candidate = new HiddenCape { Appearance = appearance, Mesh = (GameObject)capeMesh.GetValue(appearance) };
                if (SameCurrentCape(renderer, candidate)) { item = candidate; return true; }
            }
            item = null;
            return false;
        }
        private static void HideMesh(NPCAppearance appearance, GameObject mesh)
        {
            if (!appearance || !appearance.gameObject.scene.IsValid() || !mesh || !mesh.scene.IsValid()) return;
            foreach (var renderer in mesh.GetComponentsInChildren<Renderer>(true))
            {
                if (!renderer.enabled) continue; // No ownership is claimed for a pre-existing disabled renderer.
                hiddenRenderers[renderer] = new HiddenCape { Appearance = appearance, Mesh = mesh };
                renderer.enabled = false;
            }
        }
        private static void RefreshCapes()
        {
            var failures = new List<Exception>();
            if (CapesActive)
            {
                foreach (var appearance in Resources.FindObjectsOfTypeAll<NPCAppearance>())
                {
                    try { if (appearance) HideMesh(appearance, (GameObject)capeMesh.GetValue(appearance)); }
                    catch (Exception failure) { failures.Add(failure); }
                }
            }
            else
            {
                foreach (var pair in hiddenRenderers.ToArray())
                {
                    try
                    {
                        if (SameCurrentCape(pair.Key, pair.Value) && !pair.Key.enabled) pair.Key.enabled = true;
                        hiddenRenderers.Remove(pair.Key);
                    }
                    catch (Exception failure) { failures.Add(failure); }
                }
            }
            if (failures.Count != 0) throw new AggregateException("Cape refresh/restoration failed.", failures);
        }
        public static void PruneDestroyedReferences()
        {
            foreach (var circle in historicalReferences.Keys.ToArray()) if (!circle) historicalReferences.Remove(circle);
            PruneDestroyedCapes();
            PruneUnusedMaterials();
        }
        public static void RefreshLoadedWorld()
        {
            // Deserialization can overwrite renderer visibility after AttachCape. Reacquire live scene objects
            // only at the verified completed level-load boundary; ordinary updates do not enforce visibility.
            PruneDestroyedReferences();
            if (BlueActive) RefreshBlue();
            if (CapesActive) RefreshCapes();
        }
        public static void PruneDestroyedCapes()
        {
            foreach (var pair in hiddenRenderers.ToArray()) if (!SameCurrentCape(pair.Key, pair.Value)) hiddenRenderers.Remove(pair.Key);
        }
        private static void PruneUnusedMaterials()
        {
            if (originals.Count == 0) return;
            var inUse = new HashSet<Material>();
            foreach (var renderer in Resources.FindObjectsOfTypeAll<Renderer>()) if (renderer)
                foreach (var material in renderer.sharedMaterials) if (material) inUse.Add(material);
            foreach (var circle in Resources.FindObjectsOfTypeAll<SelectionCircle>()) if (circle)
            {
                var material = (Material)selectedMaterial.GetValue(circle);
                if (material) inUse.Add(material);
            }
            foreach (var pair in originals.ToArray()) if (!pair.Key || !inUse.Contains(pair.Key))
            {
                if (pair.Key) UnityEngine.Object.Destroy(pair.Key);
                originals.Remove(pair.Key);
                Material value;
                if (clones.TryGetValue(pair.Value, out value) && value == pair.Key) clones.Remove(pair.Value);
            }
        }
    }
}
