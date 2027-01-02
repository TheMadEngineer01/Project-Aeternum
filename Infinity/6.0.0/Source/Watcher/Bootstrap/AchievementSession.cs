#if BEPINEX
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;
using Stat = AchievementTracker.TrackedAchievementStat;
using Condition = AchievementTracker.AchievementCondition;
using Definition = AchievementTracker.Achievement;

namespace NewIEMod
{
    internal static class AchievementSession
    {
        private const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic |
            BindingFlags.Public | BindingFlags.DeclaredOnly;
        private static OwnedPatchSet checks;
        private static AchievementTracker owner;
        private static Guid session;
        private static string query = "";
        private static bool showCatalogue;

        private static bool Matches(AchievementTracker tracker)
        {
            return ModMain.Active && GameState.IsInGameSession && !GameState.IsLoading &&
                owner && owner == tracker && tracker == AchievementTracker.Instance &&
                GameState.s_playerCharacter && session != Guid.Empty && session == GameState.s_playerCharacter.SessionID;
        }

        internal static string Eligibility()
        {
            var tracker=AchievementTracker.Instance;
            if (!tracker) return "Local eligibility unavailable.";
            if (Matches(tracker)) return "A local eligibility override is active for this session.";
            return tracker.DisableAchievements ? "The local tracker reports achievements disabled." :
                "The local tracker is enabled. Platform credit still depends on the provider.";
        }
        private static void Clear()
        {
            owner = null;
            session = Guid.Empty;
        }

        internal static void Tick()
        {
            if (session != Guid.Empty && !GameState.IsLoading && (!GameState.IsInGameSession || !Matches(AchievementTracker.Instance)))
                Clear();
            if (session == Guid.Empty && checks != null && checks.Active) Disable();
        }

        internal static void Disable()
        {
            Clear();
            GameResources.OnPreloadGame -= Clear;
            if (checks != null && checks.Active) checks.Disable();
        }

        private static string Enable(AchievementTracker tracker, Guid id)
        {
            if (!ModMain.Active || !tracker || tracker != AchievementTracker.Instance || !GameState.IsInGameSession ||
                GameState.IsLoading || !GameState.s_playerCharacter || id == Guid.Empty ||
                id != GameState.s_playerCharacter.SessionID)
                throw new InvalidOperationException("The loaded run changed.");
            if (checks == null)
            {
                var target = typeof(AchievementTracker).GetMethod("CheckAchievement", All, null, new[] { typeof(Definition) }, null);
                if (target == null || target.IsStatic || target.ReturnType != typeof(void) ||
                    !Compatibility.IsSupportedModule(target.Module) || target.GetMethodBody().LocalVariables.Count < 6 ||
                    target.GetMethodBody().LocalVariables[5].LocalType != typeof(Condition))
                    throw new InvalidOperationException("Unrecognized native eligibility contract.");
                checks = new OwnedPatchSet("NewIEMod.AchievementSession", new PatchBinding(target,
                    transpiler: typeof(AchievementSession).GetMethod(nameof(FilterChecks), All)));
            }
            checks.Enable();
            GameResources.OnPreloadGame -= Clear;
            GameResources.OnPreloadGame += Clear;
            owner = tracker;
            session = id;
            return Loc.Text("Temporary eligibility is on for this loaded run. No achievement was granted by this change.");
        }

        // Filter the result inside the native checker only. Never change the
        // saved cheat latch, difficulty, challenge settings or completed list.
        private static IEnumerable<CodeInstruction> FilterChecks(IEnumerable<CodeInstruction> instructions)
        {
            var compare = typeof(AchievementTracker).GetMethod("EqualityCompare", All, null,
                new[] { typeof(Stat), typeof(AchievementTracker.ComparisonOperator), typeof(int) }, null);
            var disabled = typeof(AchievementTracker).GetMethod("get_DisableAchievements", All);
            int criteria = 0, latches = 0;
            foreach (var instruction in instructions)
            {
                yield return instruction;
                if (instruction.Calls(compare))
                {
                    criteria++;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Ldarg_1);
                    yield return new CodeInstruction(OpCodes.Ldloc_S, (byte)5);
                    yield return new CodeInstruction(OpCodes.Call, typeof(AchievementSession).GetMethod(nameof(FilterCondition), All));
                }
                else if (instruction.Calls(disabled))
                {
                    latches++;
                    yield return new CodeInstruction(OpCodes.Ldarg_0);
                    yield return new CodeInstruction(OpCodes.Call, typeof(AchievementSession).GetMethod(nameof(FilterLatch), All));
                }
            }
            if (criteria != 1 || latches != 2) throw new InvalidOperationException("Unrecognized native eligibility checks.");
        }

        private static bool FilterLatch(bool disabled, AchievementTracker tracker)
        {
            return disabled && !Matches(tracker);
        }

        private static bool Gate(Condition rule)
        {
            return rule != null && (rule.AchievementStat == Stat.ExpertModeOn || rule.AchievementStat == Stat.TrialOfIronOn ||
                rule.AchievementStat == Stat.PathOfTheDamnedOn);
        }

        private static bool FilterCondition(bool met, AchievementTracker tracker, Definition achievement, Condition rule)
        {
            return met || (Matches(tracker) && MayRelax(achievement, rule));
        }

        internal static bool MayRelax(Definition achievement, Condition rule)
        {
            // A challenge flag must not become a sufficient objective.
            if (achievement == null || achievement.ConditionLogicalOperator != AchievementTracker.LogicalOperator.And ||
                achievement.Conditions == null || !Gate(rule) || !achievement.Conditions.Contains(rule)) return false;
            return achievement.Conditions.Any(other => other != null && !Gate(other));
        }

        internal static void Draw()
        {
            var tracker = AchievementTracker.Instance;
            bool active = Matches(tracker);
            bool desired = OptionsGui.Toggle(active, "Restore achievement eligibility for this loaded run");
            if (active != desired)
            {
                if (!desired) Disable();
                else if (ModMain.Active && tracker && GameState.s_playerCharacter && GameState.IsInGameSession && !GameState.IsLoading)
                {
                    var id = GameState.s_playerCharacter.SessionID;
                    Toolkit.Preference("Restore achievement eligibility for this loaded run", "Native achievement checks",
                        "Game default", "Temporary eligibility",
                        "The game can report earned achievements to your account. This cannot undo or replay earlier awards. Loading a save or disabling IE Mod turns it off.",
                        () => tracker && tracker == AchievementTracker.Instance && !Matches(tracker) &&
                            GameState.s_playerCharacter && GameState.s_playerCharacter.SessionID == id, () => Enable(tracker, id));
                }
                else Toolkit.Status(Loc.Text("Enable IE Mod and load a game first."));
            }
            GUILayout.Label(Loc.Text("Temporarily waives the cheat flag and challenge gates alongside other required objectives. Keeps actual difficulty, objectives and history. Resets on load, restart or disable. Storefront delivery is unverified."));
            if (tracker) GUILayout.Label(Loc.Text("Storefront integration") + "  ·  " + ServiceStatus());
            DrawCatalogue(tracker);
        }

        // Read only the game's already-created manager. Its Instance property
        // may create a service, so never call a storefront accessor here.
        private static string ServiceStatus()
        {
            try
            {
                string label = InfinityToolkit.Hub.Store;
                if (label != "Steam" && label != "GOG") return Loc.Text("Unavailable");
                var host = typeof(AchievementTracker).Assembly;
                bool steam = label == "Steam";
                var type = host.GetType(steam ? "SteamManager" : "GOGManager");
                if (type == null) return Loc.Text("Unavailable");
                var manager = type.GetField("s_instance", All)?.GetValue(null) as UnityEngine.Object;
                bool ready = manager && Equals(true, type.GetField(steam ? "m_appUsesSteam" : "m_appUsesGOG", All)?.GetValue(null)) &&
                    Equals(true, type.GetField(steam ? "m_bInitialized" : "m_isInitialized", All)?.GetValue(manager)) &&
                    (steam || Equals(true, type.GetField("m_areAchievementsEnabled", All)?.GetValue(manager)));
                return label + "  ·  " + (ready ? Loc.Text("Manager initialized. Delivery unknown.") : Loc.Text("Unavailable"));
            }
            catch (Exception error)
            {
                ModMain.FeatureError("achievement integration status", error);
                return Loc.Text("Unavailable");
            }
        }

        private static void DrawCatalogue(AchievementTracker tracker)
        {
            showCatalogue = OptionsGui.Toggle(showCatalogue, "Browse achievement requirements");
            if (!showCatalogue) return;
            if (!tracker || tracker.Achievements == null || !tracker.Achievements.Any(HasCatalogueEntry))
            {
                GUILayout.Label(Loc.Text("Achievement data unavailable. Load a game first."));
                return;
            }
            GUILayout.Label(Loc.Text("Search names, IDs, conditions and available local descriptions. Account progress is unavailable."));
            var history = typeof(AchievementTracker).GetField("m_completedAchievements", All)?.GetValue(tracker) as List<string>;
            query = OptionsGui.PathField("Search achievements", query);
            if (query.Length > 100) query = query.Substring(0, 100);
            string filter = query.Trim();
            int matches = 0;
            foreach (var definition in tracker.Achievements)
            {
                if (!HasCatalogueEntry(definition)) continue;
                string label = (definition.AchievementName ?? "") + "  ·  " + (definition.AchievementAPIName ?? "");
                string rules = definition.Conditions == null ? "" : String.Join(" " + definition.ConditionLogicalOperator + " ",
                    definition.Conditions.Where(x => x != null).Select(x => x.AchievementStat + " " + x.CompareOperator + " " + x.CompareValue));
                string description = AchievementDescriptions.Get(definition.AchievementAPIName);
                if (!AchievementDescriptions.Matches(label, rules, description, filter)) continue;
                string state = history == null ? Loc.Text("Local record unavailable") :
                    history.Contains(definition.AchievementName) ? Loc.Text("Recorded locally") : Loc.Text("No local record");
                GUILayout.Label(label + "  ·  " + state + "\n" + rules +
                    (description == null ? "" : "\n" + description), GUI.skin.box);
                matches++;
            }
            if (matches == 0) GUILayout.Label(Loc.Text("No matching achievements."));
        }

        private static bool HasCatalogueEntry(Definition definition)
        {
            return definition != null && (!string.IsNullOrWhiteSpace(definition.AchievementName) ||
                !string.IsNullOrWhiteSpace(definition.AchievementAPIName));
        }
    }
}
#endif
