using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;
using Mode = GenericAbility.CooldownMode;

namespace NewIEMod
{
    // Leave the native rest subscription and stored CooldownType alone. A per-rest ability
    // borrows the encounter timer only after the engine has debited a real use.
    internal static partial class WatcherRecharge
    {
        const string Owner = "NewIEMod.Infinity.Recovery";
        static OwnedPatchSet hooks;
        static MethodInfo[] targets;
        static FieldInfo timer;
        static int lastCheck;
        internal static bool Ready { get; private set; }
        internal static string Message { get; private set; }
        sealed class Ticket
        {
            internal PartyMemberAI Actor;
            internal Guid Session;
            internal int Area;
            internal string Key;
        }
        static readonly Dictionary<GenericAbility,Ticket> pending = new Dictionary<GenericAbility,Ticket>();

        static MethodInfo Method(string name)
        {
            return typeof(WatcherRecharge).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        static MethodInfo Verified(string name, string first, string second)
        {
            var method = typeof(GenericAbility).GetMethod(name, BindingFlags.DeclaredOnly | BindingFlags.Instance |
                BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            if (method == null || !Compatibility.IsSupportedModule(method.Module) || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unrecognized ability method.");
            using (var sha = SHA256.Create())
            {
                var hex = BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "");
                if (hex != first && hex != second) throw new InvalidOperationException("Ability method changed.");
            }
            return method;
        }

        static bool Contested()
        {
            foreach (var target in targets)
            {
                var info = Harmony.GetPatchInfo(target);
                if (info == null) continue;
                foreach (var other in info.Owners)
                    if (other != Owner && !(target.Name == "Update" && other == AbilityUseFeatures.Owner)) return true;
            }
            return false;
        }

        static bool Requested()
        {
            var prefs = ModMain.Preferences;
            return prefs != null && !prefs.Abilities.EnableAbilityMods &&
                (prefs.PartyRules.Any || prefs.EquipmentRules.Enabled);
        }

        internal static void Configure(bool enabled)
        {
            Ready = false;
            pending.Clear();
            ClearSelection();
            Message = null;
            if (!enabled)
            {
                if (hooks != null && hooks.Active) hooks.Disable();
                return;
            }
            try
            {
                if (hooks == null)
                {
                    timer = typeof(GenericAbility).GetField("m_perEncounterResetTimer",BindingFlags.NonPublic | BindingFlags.Instance);
                    if (timer == null || timer.FieldType != typeof(float)) throw new InvalidOperationException("Unknown timer.");
                    targets = new[] {
                        Verified("ActivateCooldown","F4D2568E0BFA5680CD832E682DF94E9B0E206899DB540FA6D8A8FE8078F500C4","BC602921C335D026B899D507498313497107C76020ACBFBDED656816EB81070C"),
                        Verified("Update","3FBE76ADBE2A2A5F543DE6E7B79DA62ADA533FD7E6537B6EF4F0A890D2B87D9A","9F7BD40942EFC9D30774AA17AA5DA03DD7D90C6BBAA429369C20529CE789A1B2"),
                        Verified("GetFrequencyString","3A15D31DBFDD906A9C3B80A78600447AED1F459AE4329F9E1EBF61B12EDB10D3","3E2ECCC43D2B1C4361D45C85F6C47AF42B458931EE5158DA315CD5539849DA6C"),
                        Verified("get_MaxCooldown","4398D9E1324A302DFD0F44FC08B041A6FEF95866C7417355F41DC29022D3151A",null)
                    };
                    hooks = new OwnedPatchSet(Owner,
                        new PatchBinding(targets[0],transpiler:Method("Route")),
                        new PatchBinding(targets[1],transpiler:Method("Route")),
                        new PatchBinding(targets[2],transpiler:Method("Route")),
                        new PatchBinding(targets[3],postfix:Method("Limit")));
                }
                if (Requested())
                {
                    if (Contested()) throw new InvalidOperationException("Another mod changes these abilities.");
                    hooks.Enable();
                }
                lastCheck = Time.frameCount;
                Ready = true;
            }
            catch (Exception error) { Stop(error); }
        }

        static void Stop(Exception error)
        {
            Ready = false;
            pending.Clear();
            Message = "Party and equipment recovery suspended. Check for a conflicting mod, then restart to retry.";
            ModMain.FeatureError("ability recovery",error);
        }

        internal static void Tick()
        {
            if (!Ready) return;
            try
            {
                if (hooks != null && hooks.Active != Requested())
                {
                    pending.Clear();
                    if (!hooks.Active)
                    {
                        if (Contested()) throw new InvalidOperationException("Another mod changes these abilities.");
                        hooks.Enable();
                    }
                    else hooks.Disable();
                }
                if (GameState.IsLoading || !GameState.IsInGameSession)
                {
                    if (pending.Count != 0) pending.Clear();
                    if (selected != null) ClearSelection();
                }
                if (Time.frameCount - lastCheck < 90) return;
                lastCheck = Time.frameCount;
                if (hooks != null && hooks.Active && Contested()) throw new InvalidOperationException("Another mod changes these abilities.");
                if (pending.Count > 0)
                    foreach (var ability in pending.Keys.ToArray())
                        if (!ability || !pending[ability].Actor || (float)timer.GetValue(ability) <= 0f) pending.Remove(ability);
            }
            catch (Exception error) { Stop(error); }
        }

        static IEnumerable<CodeInstruction> Route(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            string name = __originalMethod.Name;
            int seen = 0;
            foreach (var line in instructions)
            {
                var field = line.operand as FieldInfo;
                if (line.opcode == OpCodes.Ldfld && field != null && field.DeclaringType == typeof(GenericAbility) && field.Name == "CooldownType")
                {
                    ++seen;
                    if (name != "ActivateCooldown" || seen == 2)
                    {
                        line.opcode = OpCodes.Call;
                        line.operand = Method(name == "Update" ? "Updating" : name == "ActivateCooldown" ? "Spending" : "Frequency");
                    }
                }
                yield return line;
            }
            int expected = name == "Update" ? 1 : name == "ActivateCooldown" ? 2 : name == "GetFrequencyString" ? 4 : -1;
            if (seen != expected) throw new InvalidOperationException("Unexpected ability frequency reads.");
        }

        static Mode Spending(GenericAbility a) { return Resolve(a,true,false); }
        static Mode Updating(GenericAbility a) { return Resolve(a,false,true); }
        static Mode Frequency(GenericAbility a) { return Resolve(a,false,false); }

        static bool Eligible(GenericAbility a)
        {
            if (!a || a.GetType() != typeof(GenericAbility) || a.CooldownType != Mode.PerRest ||
                (a.EffectType != GenericAbility.AbilityType.Ability && a.EffectType != GenericAbility.AbilityType.Racial) ||
                a.AppliedViaMod || a.IsWatcherAbility || a.Modal || a.Passive || a.HideFromUi || a.TriggerOnHit || (int)a.Grouping != 0 ||
                a.MasteryLevel != 0 || a.Cooldown < 1 || a.Cooldown > 100 || a.DisplayName == null ||
                a.DisplayName.StringID <= 0 || (a.DisplayName.Package == 0 && (int)a.DisplayName.StringTable == 6 && a.DisplayName.StringID == 26) ||
                !a.gameObject.scene.IsValid() || !a.Owner || !a.OwnerAI ||
                a.OwnerAI.Secondary || !a.OwnerAI.IsActiveInParty || !a.Owner.activeInHierarchy ||
                a.OwnerAI.gameObject != a.Owner || a.GetComponentInParent<Consumable>()) return false;
            var members = PartyMemberAI.PartyMembers;
            int slot = a.OwnerAI.Slot;
            if (members == null || slot < 0 || slot >= members.Length || members[slot] != a.OwnerAI) return false;
            var stats = a.Owner.GetComponent<CharacterStats>();
            return stats && stats.IsPartyMember && stats.ActiveAbilities.Contains(a);
        }

        static string Key(GenericAbility a)
        {
            var label = a.DisplayName;
            var name = a.gameObject.name;
            if (String.IsNullOrEmpty(name) || name.Length > 165) return null;
            if (name.EndsWith("(Clone)", StringComparison.Ordinal)) name = name.Substring(0,name.Length-7);
            return (int)a.EffectType + "/" + label.Package + "/" + (int)label.StringTable + "/" + label.StringID + "/" + name;
        }

        static bool Live()
        {
            return Ready && ModMain.Active && !GameState.IsLoading && GameState.IsInGameSession &&
                GameState.Instance && !GameState.Instance.TrialOfIron && GameState.s_playerCharacter;
        }

        static Mode Resolve(GenericAbility a, bool activating, bool updating)
        {
            var native = a.CooldownType;
            if (!Ready || native != Mode.PerRest) return native;
            try
            {
                if (WatcherEquipment.IsConverted(a,activating,updating)) return Mode.PerEncounter;
                var rules = ModMain.Preferences.PartyRules;
                if (!rules.Any || (updating && !pending.ContainsKey(a)) || !Live() ||
                    ModMain.Preferences.Abilities.EnableAbilityMods || !Eligible(a)) return native;
                var key = Key(a);
                if (key == null || !rules.Encounter(a.EffectType == GenericAbility.AbilityType.Racial, rules.Find(key)))
                    return native;
                if (activating)
                    pending[a] = new Ticket { Actor=a.OwnerAI, Key=key, Session=GameState.s_playerCharacter.SessionID, Area=GameState.NumSceneLoads };
                if (updating)
                {
                    var item = pending[a];
                    if (item.Actor != a.OwnerAI || item.Key != key || item.Area != GameState.NumSceneLoads ||
                        item.Session != GameState.s_playerCharacter.SessionID || (float)timer.GetValue(a) <= 0f)
                    {
                        pending.Remove(a);
                        return native;
                    }
                }
                return Mode.PerEncounter;
            }
            catch (Exception error) { Stop(error); return native; }
        }

        static void Limit(GenericAbility __instance, ref float __result)
        {
            try
            {
                if (!Ready || __instance.CooldownType != Mode.PerRest || ModMain.Preferences.PartyRules.Overrides.Length == 0 ||
                    !Live() || ModMain.Preferences.Abilities.EnableAbilityMods || !Eligible(__instance)) return;
                var rule = ModMain.Preferences.PartyRules.Find(Key(__instance));
                if (rule != null && rule.Limit > 0) __result = rule.Limit;
            }
            catch (Exception error) { Stop(error); }
        }
    }
}
