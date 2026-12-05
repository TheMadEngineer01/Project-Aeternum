using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static class AbilityUseFeatures
    {
        public const string Owner = "NewIEMod.AbilityUse";
        public const int PatchCount = 10;
        private static OwnedPatchSet patches;
        private static AbilityUseSettings current = new AbilityUseSettings();
        private static ConditionalWeakTable<GenericAbility, CombatOnlyLease> leases = new ConditionalWeakTable<GenericAbility, CombatOnlyLease>();
        private static readonly List<WeakReference> tracked = new List<WeakReference>();
        private static bool initialized;
        private static FieldInfo abilityInitialized;
        public static bool Activated { get { return patches != null && patches.Active && current.AllowCombatOnlyAbilitiesOutsideCombat; } }
        public static AbilityUseSettings Current { get { return current.Clone(); } }
        public static int OwnedFieldCount { get { return tracked.Count(reference => { var value = reference.Target as GenericAbility; CombatOnlyLease lease;
            return value && leases.TryGetValue(value, out lease) && lease.Owned; }); } }

        public static void Initialize()
        {
            if (Activated || tracked.Count != 0) throw new InvalidOperationException("Ability-use ownership must be removed before initialization.");
            abilityInitialized = typeof(GenericAbility).GetField("m_initialized", BindingFlags.Instance | BindingFlags.NonPublic);
            if (abilityInitialized == null || abilityInitialized.FieldType != typeof(bool)) throw new InvalidOperationException("Unsupported native ability initialization field.");
            patches = new OwnedPatchSet(Owner,
                new PatchBinding(Method(100673947), prefix: Patch("BeforeAbility")),
                new PatchBinding(Method(100673953), prefix: Patch("BeforeAbility")),
                new PatchBinding(Method(100673987), prefix: Patch("BeforeAbility")),
                new PatchBinding(Method(100674059), prefix: Patch("BeforeAbility")),
                new PatchBinding(Method(100664456), prefix: Patch("BeforeCharacterRestore")),
                new PatchBinding(Method(100664522), prefix: Patch("BeforeCombatEnd")),
                new PatchBinding(Method(100677261), prefix: Patch("BeforeConsumable")),
                new PatchBinding(Method(100677263), prefix: Patch("BeforeConsumable")),
                new PatchBinding(Method(100673764), prefix: Patch("BeforeChantInit"), postfix: Patch("AfterChantInit")));
            current = new AbilityUseSettings(); initialized = true;
        }
        public static void Configure(AbilityUseSettings value)
        {
            if (!initialized) throw new InvalidOperationException("Ability-use options are not initialized.");
            if (value == null) throw new ArgumentNullException("value"); value.Validate();
            var previous = current; var selected = value.Clone();
            try
            {
                if (selected.AllowCombatOnlyAbilitiesOutsideCombat)
                {
                    patches.Enable(); current = selected; ApplyLiveInstances();
                }
                else
                {
                    patches.Disable(); current = selected; RestoreLeases();
                }
            }
            catch (Exception failure)
            {
                current = previous;
                try
                {
                    patches.Disable();
                    if (previous.AllowCombatOnlyAbilitiesOutsideCombat) { patches.Enable(); ApplyLiveInstances(); }
                    else RestoreLeases();
                }
                catch (Exception rollback) { throw new AggregateException("Ability-use configuration and rollback failed.", failure, rollback); }
                throw;
            }
        }
        public static void Disable() { if (initialized) Configure(new AbilityUseSettings()); }
        private static bool Live(GenericAbility value) { return value && value.gameObject.scene.IsValid(); }
        private static void ApplyLiveInstances()
        {
            tracked.RemoveAll(reference => !(reference.Target as GenericAbility));
            foreach (var value in Resources.FindObjectsOfTypeAll<GenericAbility>()) ApplyInstance(value);
        }
        private static void ApplyInstance(GenericAbility value)
        {
            if (!Activated || !Live(value)) return;
            CombatOnlyLease lease;
            if (!leases.TryGetValue(value, out lease))
            {
                lease = new CombatOnlyLease(value.CombatOnly); leases.Add(value, lease); tracked.Add(new WeakReference(value));
            }
            bool selected;
            if (lease.TryApply(value.CombatOnly, out selected)) value.CombatOnly = selected;
        }
        private static void RestoreLeases()
        {
            foreach (var reference in tracked)
            {
                var value = reference.Target as GenericAbility; CombatOnlyLease lease; bool selected;
                if (value && leases.TryGetValue(value, out lease) && lease.TryRestore(value.CombatOnly, out selected)) value.CombatOnly = selected;
            }
            tracked.Clear(); leases = new ConditionalWeakTable<GenericAbility, CombatOnlyLease>();
        }
        private static void BeforeAbility(GenericAbility __instance)
        { try { ApplyInstance(__instance); } catch (Exception error) { ModMain.FeatureError("ability-use instance", error); } }
        private static void BeforeChantInit(Chant __instance, out bool __state)
        { __state = (bool)abilityInitialized.GetValue(__instance); }
        private static void AfterChantInit(Chant __instance, bool __state)
        {
            try
            {
                // This pinned first-init body writes true after calling the base Init.
                // Repeated Init returns before that write and must preserve foreign edits.
                if (!Activated || !Live(__instance) || __state || !(bool)abilityInitialized.GetValue(__instance) || !__instance.CombatOnly) return;
                CombatOnlyLease existing; bool trackedBefore = leases.TryGetValue(__instance, out existing);
                leases.Remove(__instance); leases.Add(__instance, new CombatOnlyLease(true));
                if (!trackedBefore) tracked.Add(new WeakReference(__instance));
                ApplyInstance(__instance);
            }
            catch (Exception error) { ModMain.FeatureError("ability-use native chant initialization", error); }
        }
        private static void BeforeCharacterRestore(CharacterStats __instance)
        {
            try
            {
                // Status-effect origins can be restored before an actor's ability list
                // is rebuilt. Apply only to instantiated scene components, never assets.
                if (Activated && __instance && __instance.gameObject.scene.IsValid()) ApplyLiveInstances();
            }
            catch (Exception error) { ModMain.FeatureError("ability-use restore", error); }
        }
        private static void BeforeCombatEnd(CharacterStats __instance)
        {
            try
            {
                if (!Activated || !__instance || !__instance.gameObject.scene.IsValid()) return;
                foreach (var ability in __instance.ActiveAbilities) ApplyInstance(ability);
                // The native getter returns the exact m_statusEffects list consumed
                // by HandleGameUtilitiesOnCombatEnd, including restored origins.
                foreach (var effect in __instance.ActiveStatusEffects) if (effect != null) ApplyInstance(effect.AbilityOrigin);
            }
            catch (Exception error) { ModMain.FeatureError("ability-use combat end", error); }
        }
        private static void BeforeConsumable(Consumable __instance)
        { try { if (__instance) ApplyInstance(__instance.GetComponent<GenericAbility>()); }
            catch (Exception error) { ModMain.FeatureError("ability-use consumable", error); } }

        public static void DrawUI(Action<AbilityUseSettings> configure)
        {
            var draft = ModMain.Preferences.AbilityUse.Clone();
            bool selected = OptionsGui.Toggle(draft.AllowCombatOnlyAbilitiesOutsideCombat, "Allow combat-only abilities outside combat");
            if (selected != draft.AllowCombatOnlyAbilitiesOutsideCombat) { draft.AllowCombatOnlyAbilitiesOutsideCombat = selected; configure(draft); }
            GUILayout.Label("Original / Blues CombatOnlyMod and Rewrite AllowCombatOnlyAbilitiesToBeUsedAnytime. Cooldowns, spell uses, prerequisites and target restrictions still apply.");
            GUILayout.Label("Active combat-only abilities and their effects can remain outside combat while enabled. Disabling restores owned restrictions; subsequent native updates, combat-end cleanup and reload can deactivate or remove those effects.");
            GUILayout.Label("Used resources, active effects and ability activation can become saved game data. Disabling does not undo spent uses, completed casts or their saved consequences. The combat-only flag itself is not a saved field.");
        }
        private sealed class Contract
        {
            internal readonly string Type, Name, Hash;
            internal Contract(string type, string name, string hash) { Type = type; Name = name; Hash = hash; }
        }
        private static readonly Dictionary<int, Contract> contracts = new Dictionary<int, Contract> {
            {100673947,new Contract("GenericAbility","Init","AA9B344428BD8D1ECD53C9F5CBA708867EFEFC11F73DA1B6F436CC0DF7D4FBC9")},
            {100673953,new Contract("GenericAbility","Restored","A9C66368F5968D5F42462DD1C2440B3E02C8D4499775ACACA9F36136AC38495A")},
            {100673987,new Contract("GenericAbility","Update","3FBE76ADBE2A2A5F543DE6E7B79DA62ADA533FD7E6537B6EF4F0A890D2B87D9A")},
            {100674059,new Contract("GenericAbility","CalculateWhyNotReady","69C3B2438FBCD43C8231F8140D2A51A4595E79B3A7C90A5CA68192758BD914C9")},
            {100664456,new Contract("CharacterStats","Restored","81FD6350501F5876E3E11B4EB9FEE93FFB5FA296D7947277A3D46E24BF483942")},
            {100664522,new Contract("CharacterStats","HandleGameUtilitiesOnCombatEnd","AF47DC0A6917ED56BE738BAFF0EB859966F202178446BECA1578F8C5B85ECFD6")},
            {100677261,new Contract("Consumable","get_UsableOutOfCombat","90E003050A608D01A8F7799A75A92B8B072A4F101D95488C3DD32450C05233C4")},
            {100677263,new Contract("Consumable","CanUse","EA4760F0025E59BB9F9EEC0A30CB7C7AEF582606E6F585A783061FBE90A15119")},
            {100673764,new Contract("Chant","Init","CDA199EDCD8EA768AA943DDAA4D60B8A2DC98DB571D73E8A274676A651AB0946")}
        };
        private static MethodInfo Patch(string name) { return typeof(AbilityUseFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        private static MethodInfo Method(int token)
        {
            var expected = contracts[token];
            var module = typeof(GameState).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (!Compatibility.IsSupportedModule(module) || method == null
                || method.DeclaringType.FullName != expected.Type || method.Name != expected.Name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported ability-use native target: " + expected.Type + "." + expected.Name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "")
                    != Compatibility.RuntimeHash(method, expected.Hash))
                    throw new InvalidOperationException("Unsupported ability-use native body: " + expected.Type + "." + expected.Name);
            return method;
        }
    }
}
