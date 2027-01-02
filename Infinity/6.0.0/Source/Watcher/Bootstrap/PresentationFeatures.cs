using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static partial class PresentationFeatures
    {
        public const string BackerOwner = "NewIEMod.Presentation.Backers";
        public const string MemorialOwner = "NewIEMod.Presentation.Memorials";
        public const string FogOwner = "NewIEMod.Presentation.Fog";
        public const string WeaponOwner = "NewIEMod.Presentation.WeaponFX";
        private static OwnedPatchSet backers, memorials, fog, weapons;
        private static UISettings current = new UISettings();
        private static bool enabled;
        private static string modPath;
        private static readonly UIOwnership weaponValues = new UIOwnership();
        private static readonly UIOwnership memorialValues = new UIOwnership();
        private static readonly Dictionary<string, string[]> nameLists = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<CharacterStats, string> generatedNames = new Dictionary<CharacterStats, string>();
        private static readonly List<MemorialContainer.Memorial> customMemorials = new List<MemorialContainer.Memorial>();
        private static readonly FieldInfo activeFx = typeof(Equippable).GetField("m_activeFX", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly FieldInfo fogInitialized = typeof(FogOfWar).GetField("m_fogIsInitialized", BindingFlags.Instance | BindingFlags.NonPublic);
        private static readonly MethodInfo refreshFog = typeof(FogOfWar).GetMethod("RefreshFogTexture", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static float nextPrune;
        public static bool BackersActive { get { return backers != null && backers.Active; } }
        public static bool MemorialsActive { get { return memorials != null && memorials.Active; } }
        public static bool FogActive { get { return fog != null && fog.Active; } }
        public static bool WeaponsActive { get { return weapons != null && weapons.Active; } }
        public static int OwnedValueCount { get { return weaponValues.Count + memorialValues.Count; } }

        public static void Initialize(string folder)
        {
            modPath = Path.GetFullPath(folder);
            RequireField(activeFx, typeof(List<GameObject>)); RequireField(fogInitialized, typeof(bool));
            backers = new OwnedPatchSet(BackerOwner,
                new PatchBinding(Target(typeof(CharacterStats), "Name", 100664798, typeof(string)), postfix: Patch("NamePostfix")),
                new PatchBinding(Target(typeof(NPCDialogue), "get_IsUsable", 100665113, typeof(bool)), postfix: Patch("BackerUsablePostfix")),
                new PatchBinding(Target(typeof(NPCDialogue), "Use", 100665116, typeof(bool), typeof(GameObject)), prefix: Patch("BackerUsePrefix")),
                new PatchBinding(Target(typeof(NPCDialogue), "StartConversation", 100665118, typeof(void), typeof(GameObject)), prefix: Patch("BackerConversationPrefix")));
            memorials = new OwnedPatchSet(MemorialOwner,
                new PatchBinding(Target(typeof(MemorialContainer), "get_IsUsable", 100670671, typeof(bool)), postfix: Patch("MemorialUsablePostfix")),
                new PatchBinding(Target(typeof(MemorialContainer), "Use", 100670672, typeof(bool), typeof(GameObject)), prefix: Patch("MemorialUsePrefix")),
                new PatchBinding(Target(typeof(MemorialContainer), "PopulateMemorials", 100670673, typeof(void)), postfix: Patch("PopulateMemorialsPostfix")),
                new PatchBinding(Target(typeof(HighlightCharacter), "GetShouldHighlight", 100665021, typeof(bool)), postfix: Patch("MemorialHighlightPostfix")));
            fog = new OwnedPatchSet(FogOwner, new PatchBinding(Target(typeof(FogOfWar), "UpdateColorBuffer", 100676509, typeof(void)), postfix: Patch("FogColorPostfix")));
            weapons = new OwnedPatchSet(WeaponOwner,
                new PatchBinding(Target(typeof(ItemModComponent), "ApplyEquipFX", 100677767, typeof(void), typeof(Transform), typeof(List<GameObject>)), prefix: Patch("WeaponFxPrefix"), postfix: Patch("WeaponFxPostfix")),
                new PatchBinding(Target(typeof(Equippable), "ApplyItemModEquipFX", 100677519, typeof(void), typeof(Transform), typeof(List<GameObject>)), postfix: Patch("EquippableFxPostfix")));
        }
        public static void Apply(UISettings options, bool active)
        {
            if (options == null) throw new ArgumentNullException(nameof(options));
            options.Validate();
            if (active && options.BackerNames == BackerNamePolicy.Fantasy) LoadNames();
            if (active && !string.IsNullOrEmpty(options.MemorialEntriesPath)) ReadMemorials(options.MemorialEntriesPath);
            else customMemorials.Clear();
            var oldFog = FogActive;
            var oldOpacity = current.FogOpacity;
            weaponValues.Restore(); memorialValues.Restore(); generatedNames.Clear();
            current = options.Clone(); enabled = active;
            Set(backers, active && (options.BackerNames != BackerNamePolicy.Original || options.IndividualBackers.Length>0 || options.DisableBackerDialogs));
            Set(memorials, active && (options.MinimizeTombstones || !string.IsNullOrEmpty(options.MemorialEntriesPath)));
            Set(fog, active && options.ChangeFogOpacity && options.FogOpacity != 1f);
            Set(weapons, active && (options.HideWeaponEffects || options.Effects.Active));
            if (oldFog != FogActive || (FogActive && oldOpacity != current.FogOpacity)) RefreshFogTexture();
            if (WeaponsActive)
                foreach (var item in UnityEngine.Object.FindObjectsOfType<Equippable>()) AdjustEffects(item, activeFx.GetValue(item) as List<GameObject>);
            if (MemorialsActive && customMemorials.Count != 0)
                foreach (var container in UnityEngine.Object.FindObjectsOfType<MemorialContainer>()) ReplaceMemorials(container);
        }
        public static void Tick()
        {
            if (Time.realtimeSinceStartup < nextPrune) return;
            nextPrune = Time.realtimeSinceStartup + 1f;
            weaponValues.Prune(); memorialValues.Prune();
            foreach (var dead in generatedNames.Keys.Where(value => !value).ToArray()) generatedNames.Remove(dead);
        }
        public static void Shutdown()
        {
            var oldFog = FogActive;
            enabled = false;
            var errors = new List<Exception>();
            foreach (var feature in new[] { backers, memorials, fog, weapons })
                try { if (feature != null) feature.Disable(); } catch (Exception error) { errors.Add(error); }
            try { weaponValues.Restore(); memorialValues.Restore(); if (oldFog) RefreshFogTexture(); }
            catch (Exception error) { errors.Add(error); }
            generatedNames.Clear(); nameLists.Clear(); customMemorials.Clear();
            current = new UISettings(); backers = null; memorials = null; fog = null; weapons = null;
            if (errors.Count != 0) throw new AggregateException("Presentation shutdown failed.", errors);
        }
        public static bool IsBacker(GameObject target)
        {
            return target && (target.name.StartsWith("NPC_BACKER", StringComparison.OrdinalIgnoreCase)
                || target.name.StartsWith("NPC_Visceris", StringComparison.OrdinalIgnoreCase)) && target.GetComponent<CharacterStats>();
        }
        private static void NamePostfix(CharacterStats __instance, ref string __result)
        {
            if (!enabled || !__instance || !IsBacker(__instance.gameObject)) return;
            if (readingBacker==__instance) scannedOriginal=__result;
            foreach (var row in current.IndividualBackers)
                if (row.Actor==__instance.gameObject.name && row.Original==__result) { __result=row.Display; return; }
            if (current.BackerNames==BackerNamePolicy.Original) return;
            try
            {
                if (current.BackerNames == BackerNamePolicy.RaceOnly) { __result = GUIUtils.GetRaceString(__instance.CharacterRace, __instance.Gender); return; }
                string name;
                if (!generatedNames.TryGetValue(__instance, out name))
                {
                    var race = __instance.RacialBodyType.ToString().ToLowerInvariant();
                    var key = race + (__instance.Gender == Gender.Female ? "-females" : "-males");
                    string[] names;
                    if (!nameLists.TryGetValue(key, out names)) return;
                    // Stable private hashing. Do not reset Unity's global random state, which affects gameplay.
                    var identity = __instance.gameObject.name + "|" + __result;
                    uint hash = 2166136261;
                    foreach (var character in identity) { hash ^= character; hash *= 16777619; }
                    name = names[hash % (uint)names.Length]; generatedNames[__instance] = name;
                }
                __result = name;
            }
            catch (Exception error) { ModMain.FeatureError("backer display names", error); }
        }
        private static void BackerUsablePostfix(NPCDialogue __instance, ref bool __result) { if (enabled && current.DisableBackerDialogs && __instance && IsBacker(__instance.gameObject)) __result = false; }
        private static bool BackerUsePrefix(NPCDialogue __instance, ref bool __result)
        {
            if (!enabled || !current.DisableBackerDialogs || !__instance || !IsBacker(__instance.gameObject)) return true;
            __result = false; return false;
        }
        private static bool BackerConversationPrefix(NPCDialogue __instance) { return !enabled || !current.DisableBackerDialogs || !__instance || !IsBacker(__instance.gameObject); }
        private static void MemorialUsablePostfix(ref bool __result) { if (enabled && current.MinimizeTombstones) __result = false; }
        private static bool MemorialUsePrefix(ref bool __result) { if (!enabled || !current.MinimizeTombstones) return true; __result = false; return false; }
        private static void MemorialHighlightPostfix(HighlightCharacter __instance, ref bool __result)
        {
            if (enabled && current.MinimizeTombstones && __instance && __instance.GetComponent<MemorialContainer>()) __result = false;
        }
        private static void PopulateMemorialsPostfix(MemorialContainer __instance)
        {
            if (!enabled || string.IsNullOrEmpty(current.MemorialEntriesPath)) return;
            try { ReplaceMemorials(__instance); }
            catch (Exception error) { ModMain.FeatureError("custom memorial entries", error); }
        }
        private static void ReplaceMemorials(MemorialContainer container)
        {
            if (!container) return;
            if (container.StartingIndex < 0 || container.NumMemorials < 0 || (long)container.StartingIndex + container.NumMemorials > customMemorials.Count)
                throw new InvalidOperationException("Custom memorial XML does not cover this tombstone's entry range.");
            var replacement = customMemorials.Skip(container.StartingIndex).Take(container.NumMemorials)
                .Where(entry => !string.IsNullOrWhiteSpace(entry.Name) && !string.IsNullOrWhiteSpace(entry.Description)).ToList();
            memorialValues.Set(container, "entries", () => container.m_Memorials, value => container.m_Memorials = value, replacement);
        }
        private static void FogColorPostfix(Color[] ___m_colorBuffer)
        {
            if (!enabled || !current.ChangeFogOpacity || ___m_colorBuffer == null) return;
            for (var i = 0; i < ___m_colorBuffer.Length; i++) ___m_colorBuffer[i].a *= current.FogOpacity;
        }
        private static void RefreshFogTexture()
        {
            var instance = FogOfWar.Instance;
            if (instance && (bool)fogInitialized.GetValue(instance) && instance.FogTextureA && refreshFog != null) refreshFog.Invoke(instance, null);
        }
        private static void WeaponFxPrefix(List<GameObject> __1, out int __state) { __state = __1 == null ? 0 : __1.Count; }
        private static void WeaponFxPostfix(List<GameObject> __1, int __state)
        {
            if (enabled && current.HideWeaponEffects && __1 != null) HideEffects(__1.Skip(__state));
        }
        private static void EquippableFxPostfix(Equippable __instance, List<GameObject> __1) { AdjustEffects(__instance,__1); }
        private static void HideEffects(IEnumerable<GameObject> effects)
        {
            if (effects == null) return;
            foreach (var effect in effects)
                if (effect && effect.scene.IsValid()) weaponValues.Set(effect, "active", () => effect.activeSelf, value => effect.SetActive(value), false);
        }
        private static void LoadNames()
        {
            if (nameLists.Count != 0) return;
            var loaded = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
            foreach (var race in new[] { "human", "elf", "dwarf", "orlan", "aumaua" })
                foreach (var gender in new[] { "males", "females" })
                {
                    var key = race + "-" + gender;
                    using (var stream = ConfinedFile.OpenRead(Path.Combine(modPath, "Data", "Names"), key + ".txt"))
                        loaded.Add(key, PresentationAssetFile.ReadNames(stream, key));
                }
            foreach (var pair in loaded) nameLists.Add(pair.Key, pair.Value);
        }
        private static void ReadMemorials(string relative)
        {
            MemorialFileEntry[] parsed;
            using (var stream = ConfinedFile.OpenRead(Path.Combine(modPath, "Custom"), relative))
                parsed = MemorialFile.Read(stream);
            var entries = parsed.Select(entry => new MemorialContainer.Memorial(entry.Name, entry.Text)).ToArray();
            customMemorials.Clear(); customMemorials.AddRange(entries);
        }
        private static void Set(OwnedPatchSet feature, bool value) { if (value) feature.Enable(); else feature.Disable(); }
        private static MethodInfo Patch(string name) { return typeof(PresentationFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        private static void RequireField(FieldInfo field, Type type) { if (field == null || field.FieldType != type) throw new InvalidOperationException("Presentation field differs from its native contract."); }
        private static MethodInfo Target(Type type, string name, int token, Type result, params Type[] args)
        {
            var method = type.GetMethod(name, BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, args, null);
            if (method == null || !Compatibility.IsSupportedModule(method.Module)
                || method.MetadataToken != Compatibility.RuntimeToken(method.Module, token) || method.ReturnType != result
                || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported presentation target: " + type.Name + "." + name);
            return method;
        }
    }
}
