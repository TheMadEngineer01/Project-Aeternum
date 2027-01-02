using System;
using System.Reflection;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static class AchievementFeatures
    {
        public const string Owner = "NewIEMod.Console.Achievements";
        private static OwnedPatchSet patches;
        private static ConsoleSettings current = new ConsoleSettings();
        private static bool enabled;
        private static FieldInfo disabledField;
        public static bool Active { get { return enabled && patches != null && patches.Active; } }
        public static ConsoleSettings CurrentSettings { get { return current.Clone(); } }
        public static string LastTimeResult { get; private set; }
        public static int TimeCommandsAccepted { get; private set; }
        public static void Initialize()
        {
            if (Active) throw new InvalidOperationException("Achievement policy must be disabled before initialization.");
            var native = Contract(typeof(CommandLine), "IRoll20s", 100665354,
                "222806C6517DB239EDF0D94283BAE3E18E5BB34FD9846A36815B04E673E8308E", Type.EmptyTypes);
            Contract(typeof(AchievementTracker), "get_DisableAchievements", 100672298,
                "4952508A4A6CEA590BF86A66E22E36949D5668231E0683E431E48F93BBC55CFF", Type.EmptyTypes);
            Contract(typeof(AchievementTracker), "set_DisableAchievements", 100672299,
                "FA882D7F92355BB43B24BB477B55A46CC85D202008084C43A2C2A2ABDD239686", new[] { typeof(bool) });
            disabledField = typeof(AchievementTracker).GetField("m_disableAchievements", BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            if (disabledField == null || disabledField.FieldType != typeof(bool)) throw new InvalidOperationException("Unsupported achievement eligibility field.");
            Contract(typeof(WorldTime), "AdvanceTimeByHours", 100675113,
                "F85B27220A8D03B87FC3130685FCA2409C88D0335F9F46A882EAEAD1F508F1DF", new[] { typeof(int), typeof(bool) });
            Contract(typeof(EternityDateTime), "AddHours", 100665611,
                "5EC5F689A09533F8BE39102EFC4F7933AA1AE47389BC085ED012064FE9763C90", new[] { typeof(int) });
            Contract(typeof(EternityDateTime), "AddDays", 100665612,
                "6F923C1422F0A3FC6EBD6A713F944A33C99C21D8F6092BA0205E7735BB4E1716", new[] { typeof(int) });
            patches = new OwnedPatchSet(Owner, new PatchBinding(native,
                prefix: typeof(AchievementFeatures).GetMethod("BeforeIRoll20s", BindingFlags.NonPublic | BindingFlags.Static)));
            current = new ConsoleSettings(); enabled = false; LastTimeResult = null; TimeCommandsAccepted = 0;
        }
        public static void Apply(ConsoleSettings value, bool active)
        {
            if (patches == null) throw new InvalidOperationException("Achievement policy is not initialized.");
            if (value == null) throw new ArgumentNullException("value"); value.Validate(); var selected = value.Clone();
            var previous = current; bool wasEnabled = enabled;
            try
            {
                if (active && selected.IRoll20sAchievements == IRoll20sAchievementPolicy.PreserveEligibility) patches.Enable(); else patches.Disable();
                current = selected; enabled = active;
            }
            catch
            {
                current = previous; enabled = wasEnabled;
                if (wasEnabled && previous.IRoll20sAchievements == IRoll20sAchievementPolicy.PreserveEligibility) patches.Enable(); else patches.Disable();
                throw;
            }
        }
        private static bool BeforeIRoll20s()
        {
            if (!Active || current.IRoll20sAchievements != IRoll20sAchievementPolicy.PreserveEligibility) return true;
            var state = GameState.Instance;
            if (!state) { global::Console.AddMessage(Loc.Get("ui.iroll20s-no-loaded-game-state"), Color.yellow); return false; }
            // The native cheat toggle remains explicit. A prior achievement-disable flag is never cleared here.
            state.CheatsEnabled = !state.CheatsEnabled;
            global::Console.AddMessage((state.CheatsEnabled ? Loc.Get("ui.cheats-enabled") : Loc.Get("ui.cheats-disabled")));
            global::Console.AddMessage(Loc.Text(StatusMessage())); return false;
        }
        public static string StatusMessage()
        {
            var tracker = AchievementTracker.Instance;
            return !tracker ? Loc.Get("ui.achievement-eligibility-unavailable-no-achievement-tracker")
                : tracker.DisableAchievements ? Loc.Get("ui.achievement-eligibility-disabled-for-this-playthrough")
                : Loc.Get("ui.achievement-eligibility-enabled-for-this-playthrough-platf");
        }
        public static void OriginalCheckAchievements() { global::Console.AddMessage(Loc.Text(StatusMessage())); }
        public static void RewriteCheckAchievementStatus() { global::Console.AddMessage(Loc.Text(StatusMessage())); }
        public static void OriginalReenableAchievements() { Reenable("ReenableAchievements"); }
        public static void RewriteEnableAchievements() { Reenable("EnableAchievements"); }
        private static void Reenable(string command)
        {
            if (!enabled) { global::Console.AddMessage(Loc.Format("ui.0-the-mod-is-inactive", (object)(command)), Color.yellow); return; }
            var tracker = AchievementTracker.Instance;
            if (!tracker) { global::Console.AddMessage(Loc.Format("ui.0-no-achievement-tracker", (object)(command)), Color.yellow); return; }
            if (!tracker.DisableAchievements) { global::Console.AddMessage(Loc.Format("ui.0-achievement-eligibility-is-already-enabled", (object)(command))); return; }
            if (!ConsoleReview.Confirm(command, Loc.Text("IRoll20s achievement eligibility") + " #" + tracker.GetInstanceID(),
                StatusMessage(), Loc.Get("ui.achievement-eligibility-enabled-for-this-playthrough-platf"),
                Loc.Get("ui.preserve-eligibility-affects-future-iroll20s-calls-it-neve"),
                ConsoleReview.Recovery + " " + Loc.Get("ui.achievement-recover"),
                text => global::Console.AddMessage(text, Color.yellow))) return;
            // The native public setter intentionally latches disabled=true, so explicit reenabling uses the pinned field.
            try
            {
                disabledField.SetValue(tracker, false);
                if (!tracker || tracker != AchievementTracker.Instance || tracker.DisableAchievements)
                    throw new InvalidOperationException(command + ": native eligibility flag did not clear.");
            }
            catch (Exception error)
            {
                ModMain.FeatureError("eligibility change", error);
                global::Console.AddMessage(Loc.Text("Readback failed. Reload your separate save before continuing."), Color.red);
                return;
            }
            global::Console.AddMessage(Loc.Format("ui.0-achievement-eligibility-enabled-no-achievements-were-awa", (object)(command)), Color.green);
        }
        public static void WaitHours(string value) { AdvanceTime(value, false); }
        public static void WaitDays(string value) { AdvanceTime(value, true); }
        public static bool AdvanceTime(string value, bool days)
        {
            string command = days ? "WaitDays" : "WaitHours"; int hours, seconds;
            var clock = WorldTime.Instance;
            if (!enabled || !clock || clock.CurrentTime == null)
            { LastTimeResult = Loc.Format("ui.0-unavailable-mod-inactive-or-world-clock-absent", (object)(command)); global::Console.AddMessage(Loc.Text(LastTimeResult), Color.yellow); return false; }
            if (!ConsolePolicy.TryTimeAdvance(value, days, clock.HoursPerDay, clock.MinutesPerHour, clock.SecondsPerMinute,
                clock.CurrentTime.TotalSeconds, out hours, out seconds))
            { LastTimeResult = Loc.Format("ui.0-rejected-require-a-positive-whole-number-within-the-worl", (object)(command)); global::Console.AddMessage(Loc.Text(LastTimeResult), Color.yellow); return false; }
            if (!ReviewedTime(clock, hours, seconds, days, command, false,
                text => { LastTimeResult = text; global::Console.AddMessage(text, Color.yellow); }, out var state)) return false;
            TimeCommandsAccepted++;
            LastTimeResult = Loc.Format("ui.0-advanced-1-hours-2-seconds-stronghold-time-jumps-3", command, hours, seconds,
                Loc.Get(current.AdvanceStrongholdTimeWithCommands ? "ui.enabled-e8c89c33e900" : "ui.disabled-4535006d5d34")) + " · " + state;
            global::Console.AddMessage(Loc.Text(LastTimeResult)); return true;
        }
        // Snapshot both the live seconds and the exact native turn counters. A ticking
        // clock is a changed request. Pausing the game lets the same proposal be repeated.
        internal static bool ReviewedTime(WorldTime clock, int hours, int seconds, bool days,
            string command, bool shortcut, Action<string> show, out string readback)
        {
            readback = null;
            if (GameState.IsLoading || !GameState.Instance || !GameState.IsInGameSession || !GameState.s_playerCharacter)
            {
                ConsoleReview.Cancel();
                show(Loc.Text("This save cannot be edited right now."));
                return false;
            }
            bool notify = shortcut || current.AdvanceStrongholdTimeWithCommands;
            var hold = GameState.Stronghold;
            int before = clock.CurrentTime.TotalSeconds;
            int turn = hold ? hold.CurrentTurn : 0, queued = hold ? hold.AvailableTurns : 0;
            bool award = shortcut && hold && hold.Activated;
            bool advance = shortcut && hold && !hold.Disabled && (award || queued > 0);
            if (before < 0 || seconds <= 0 || hours <= 0 || before > Int32.MaxValue - seconds ||
                (hold && (turn < 0 || queued < 0 || (award && queued == Int32.MaxValue) || (advance && turn == Int32.MaxValue))))
            {
                ConsoleReview.Cancel();
                show(Loc.Format("ui.0-rejected-require-a-positive-whole-number-within-the-worl", command));
                return false;
            }
            int after = before + seconds, next = turn + (advance ? 1 : 0);
            int remaining = queued + (award ? 1 : 0) - (advance ? 1 : 0);
            string Display(int time, int count, int queue)
            {
                return Loc.Format("ui.clock-review", time, hold ? count + " (+" + queue + ")" : "—");
            }
            string owner = "WorldTime #" + clock.GetInstanceID() + (hold ? " · " + Loc.Text("Caed Nua") + " #" + hold.GetInstanceID() : "");
            string binding = (shortcut ? "hotkey/3/" : "clock/") + hours + "/" + seconds + "/" + days + "/" + notify
                + "/" + (hold && hold.Activated) + "/" + (hold && hold.Disabled);
            if (!ConsoleReview.Confirm(command, owner, Display(before, turn, queued), Display(after, next, remaining),
                Loc.Format("ui.clock-effect", hours, Loc.Get(notify ? "ui.enabled" : "ui.disabled")) + " " + Loc.Get("ui.hotkey-review"),
                ConsoleReview.Recovery, show, binding: binding)) return false;
            try
            {
                if (shortcut)
                {
                    Scripts.AdvanceTimeByHoursNoRest(hours);
                    // Preserve the original two native calls. Do not give a replacement
                    // stronghold or a changed queue an unreviewed extra turn.
                    if (!clock || clock != WorldTime.Instance || clock.CurrentTime == null || clock.CurrentTime.TotalSeconds != after ||
                        hold != GameState.Stronghold || (hold && (hold.CurrentTurn != turn || hold.AvailableTurns != queued ||
                        hold.Activated != award || (!hold.Disabled && (award || queued > 0)) != advance)))
                        throw new InvalidOperationException("The stronghold changed during the time jump.");
                    if (hold) { hold.AddTurns(1); hold.AdvanceOneTurn(); }
                }
                else if (notify) clock.AdvanceTimeByHours(hours, false);
                else if (days) clock.CurrentTime.AddDays(hours / clock.HoursPerDay);
                else clock.CurrentTime.AddHours(hours);
                if (!clock || clock != WorldTime.Instance || clock.CurrentTime == null || clock.CurrentTime.TotalSeconds != after ||
                    hold != GameState.Stronghold || (hold && (hold.CurrentTurn != next || hold.AvailableTurns != remaining)))
                    throw new InvalidOperationException("Native clock or turn readback differed from review.");
                readback = Display(clock.CurrentTime.TotalSeconds, hold ? hold.CurrentTurn : 0, hold ? hold.AvailableTurns : 0);
                return true;
            }
            catch (Exception error)
            {
                ModMain.FeatureError("time change", error);
                show(Loc.Text("Readback failed. Reload your separate save before continuing."));
                return false;
            }
        }
        internal static MethodInfo Contract(Type type, string name, int token, string hash, Type[] arguments)
        {
            var method = type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly,
                null, arguments, null);
            if (!Compatibility.IsSupportedModule(type.Module) || method == null || method.MetadataToken != Compatibility.RuntimeToken(method.Module, token)
                || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported console contract: " + type.FullName + "." + name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "")
                    != Compatibility.RuntimeHash(method, hash))
                    throw new InvalidOperationException("Unsupported console native body: " + type.FullName + "." + name);
            return method;
        }
    }
}
