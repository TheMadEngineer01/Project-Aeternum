using System;
using System.Linq;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;
#if !BEPINEX
using UnityModManagerNet;
#endif

namespace NewIEMod
{
    public static class CheatFeatures
    {
        public const string Owner = "NewIEMod.Console.Availability";
        private static readonly string[] Names = { "Teleport selected party to cursor", "Damage character under cursor", "Restore health and clear afflictions", "Advance eight hours and one stronghold turn", "Unlock container under cursor", "Reset spell uses / restore one spent ability use" };
        private static readonly ShortcutLatch latch = new ShortcutLatch();
        private static OwnedPatchSet patches;
        private static ConsoleSettings current = new ConsoleSettings();
        private static bool enabled;
        private static string signature;
        public static bool Active { get { return enabled && current.CheatKeysEnabled; } }
        public static bool AvailabilityActive { get { return enabled && patches != null && patches.Active; } }
        public static ConsoleSettings CurrentSettings { get { return current.Clone(); } }
        public static string LastResult { get; private set; }
        public static int AcceptedActions { get; private set; }
        public static void Initialize()
        {
            if (AvailabilityActive) throw new InvalidOperationException("Console availability must be disabled before initialization.");
            var availability = AchievementFeatures.Contract(typeof(CommandLineRun), "MethodIsAvailable", 100675585,
                "D9422193DBE442419A47B0F7E147ABC99239475FD761B052A979527DEC2006C7", new[] { typeof(MethodInfo) });
            AchievementFeatures.Contract(typeof(Health), "ApplyDamageDirectly", 100672424,
                "375D42654CC00EB8CFDD5757FE8B65B2EB0FA9B9C3302A9BD0DFA6336CE2B7FE", new[] { typeof(float), typeof(bool) });
            AchievementFeatures.Contract(typeof(Health), "AddHealth", 100672428,
                "53806DFFD909F339CCE362CF1E310ECEC39BDE5B082304022CB8D668D1A2FB9E", new[] { typeof(float) });
            AchievementFeatures.Contract(typeof(Health), "AddStamina", 100672427,
                "5EA0F3242C28636D80A187B7873735B527FFF6159839CCB9FA37745577D8BDD0", new[] { typeof(float), typeof(bool) });
            AchievementFeatures.Contract(typeof(Health), "OnRevive", 100672439,
                "936D067642D5788C6A4E954937B10A4F6A1C9F61ADACFF809DA0817E0F5DADA1", Type.EmptyTypes);
            AchievementFeatures.Contract(typeof(CharacterStats), "ClearEffectsFromAfflictions", 100664499,
                "8A7874A7468252E1361367FCEDA9CA67D1DD659E8B2FD543771A2CE3E4798910", Type.EmptyTypes);
            AchievementFeatures.Contract(typeof(Scripts), "AdvanceTimeByHoursNoRest", 100672712,
                "7B0FE91474C97DE1648ED7A75CA7BAF41AE13D78D026FD91CD64A87B849394E8", new[] { typeof(int) });
            AchievementFeatures.Contract(typeof(Stronghold), "AddTurns", 100673077,
                "355654541CBCF2262556A424C21E94970B60AF862E1997A8071DC7D2BF3A3EEF", new[] { typeof(int) });
            AchievementFeatures.Contract(typeof(Stronghold), "AdvanceOneTurn", 100673078,
                "2E193F8C416B6327F695C21AE48600F81DBA71B6446AF53BE84CE85D976FEEDA", Type.EmptyTypes);
            patches = new OwnedPatchSet(Owner, new PatchBinding(availability,
                prefix: typeof(CheatFeatures).GetMethod("BeforeAvailability", BindingFlags.NonPublic | BindingFlags.Static)));
            current = new ConsoleSettings(); enabled = false; AcceptedActions = 0; Reset();
        }
        public static void Apply(ConsoleSettings value, bool active)
        {
            if (patches == null) throw new InvalidOperationException("Console availability is not initialized.");
            if (value == null) throw new ArgumentNullException("value"); value.Validate();
            var previous = current; bool wasEnabled = enabled; var selected = value.Clone();
            try { if (active) patches.Enable(); else patches.Disable(); current = selected; enabled = active; Reset(); }
            catch { current = previous; enabled = wasEnabled; if (wasEnabled) patches.Enable(); else patches.Disable(); Reset(); throw; }
        }
        public static void Reset() { latch.Reset(); signature = null; LastResult = null; }
        private static bool BeforeAvailability(MethodInfo method, ref bool __result)
        {
            if (!AvailabilityActive || method == null) return true;
            bool registered = ConsoleRegistration.Active && ConsoleCommands.IsRegistered(method);
            bool native = method.DeclaringType == typeof(CommandLine) && method.IsPublic && method.IsStatic;
            if (registered)
            {
                bool cheat = method.IsDefined(typeof(CheatAttribute), true);
                __result = !cheat || current.Availability == ConsoleAvailabilityMode.OriginalBlues
                    || (GameState.Instance && GameState.Instance.CheatsEnabled); return false;
            }
            if (native && current.Availability == ConsoleAvailabilityMode.OriginalBlues) { __result = true; return false; }
            return true;
        }
        public static bool ConsoleOpen
        {
            get
            {
                foreach (var line in Resources.FindObjectsOfTypeAll<UICommandLine>())
                    if (line && line.gameObject.scene.IsValid() && line.CommandLabel && line.CommandLabel.transform.parent
                        && line.Active) return true;
                return false;
            }
        }
        public static bool ContextAllows(bool active)
        {
            if (!active || !Active) return false;
#if BEPINEX
            if (BepInExOptions.ControllerActive) return false;
#endif
            return ShortcutLatch.ContextAllows(active && Active, Application.isFocused && GameState.ApplicationIsFocused,
                GameState.Instance && GameState.Instance.CurrentMap != null && InGameHUD.Instance,
                GameState.IsLoading, Cutscene.CutsceneActive, UIWindowManager.KeyInputAvailable,
                GameInput.BlockAllKeys || GameInput.DisableInput,
                UICamera.inputHasFocus || (UIInput.current && UIInput.current.selected) || ConsoleOpen,
#if BEPINEX
                BepInExOptions.Open) && !UINoClick.MouseOverUI;
#else
                UnityModManager.UI.Instance && UnityModManager.UI.Instance.Opened) && !UINoClick.MouseOverUI;
#endif
        }
        public static void Tick(bool active)
        {
            if (!active || !Active) { latch.Reset(); signature = null; return; }
            try
            {
                var bindings = current.CheatKeys.Bindings();
                string selected = String.Join(";", bindings.Select(value => (int)value.keyCode + ":" + value.modifiers));
                if (selected != signature) { latch.Reset(); signature = selected; }
                var pressed = bindings.Select(value => value.keyCode != KeyCode.None && value.Pressed()).ToArray();
                int action = latch.Poll(ContextAllows(active), pressed);
                if (action < 0) return;
                string conflict = Conflict(bindings[action], bindings, action);
                if (conflict != null) { Result("Cheat key blocked: conflicts with " + conflict, false); return; }
                Execute(action);
            }
            catch (Exception error) { latch.Reset(); ModMain.FeatureError("cheat keys", error); }
        }
        public static bool Execute(int action)
        {
            if (!ContextAllows(true)) return false;
            bool changed;
            switch (action)
            {
                case 0: changed = TeleportSelectedTo(GameInput.WorldMousePosition, GameState.s_playerCharacter && GameState.s_playerCharacter.IsMouseOnWalkMesh()); break;
                case 1: changed = DamageTarget(GameCursor.CharacterUnderCursor); break;
                case 2: changed = RestoreTarget(GameCursor.CharacterUnderCursor); break;
                case 3: changed = AdvanceCheatTime(); break;
                case 4: changed = UnlockTarget(GameCursor.GenericUnderCursor, PartyMemberAI.GetSelectedPartyMembers().FirstOrDefault(value => value)); break;
                case 5: changed = ReplenishTarget(GameCursor.CharacterUnderCursor); break;
                default: return false;
            }
            if (changed) AcceptedActions++;
            return Result(changed ? Names[action] + ": completed." : Names[action] + ": no eligible target or action unavailable.", changed);
        }
        private static bool Live(GameObject value) { return value && value.scene.IsValid(); }
        public static bool TeleportSelectedTo(Vector3 position, bool cursorOnWalkMesh)
        {
            if (!Active || !cursorOnWalkMesh || !Finite(position.x) || !Finite(position.y) || !Finite(position.z)) return false;
            var selected = PartyMemberAI.GetSelectedPartyMembers().Where(Live).ToArray();
            foreach (var member in selected) member.transform.position = position;
            return selected.Length != 0;
        }
        private static bool Finite(float value) { return !Single.IsNaN(value) && !Single.IsInfinity(value); }
        public static bool DamageTarget(GameObject target)
        {
            if (!Active || !Live(target)) return false; var health = target.GetComponent<Health>(); if (!health) return false;
            bool previous = health.CanBeTargeted;
            try { health.CanBeTargeted = true; health.ApplyDamageDirectly(50000f, false); return true; }
            finally { if (health) health.CanBeTargeted = previous; }
        }
        public static bool RestoreTarget(GameObject target)
        {
            if (!Active || !Live(target)) return false; bool changed = false;
            var health = target.GetComponent<Health>(); var stats = target.GetComponent<CharacterStats>();
            if (health)
            {
                if (health.Unconscious) health.OnRevive();
                health.AddHealth(health.MaxHealth - health.CurrentHealth);
                health.AddStamina(health.MaxStamina - health.CurrentStamina, true); changed = true;
            }
            if (stats) { stats.ClearEffectsFromAfflictions(); changed = true; }
            return changed;
        }
        public static bool AdvanceCheatTime()
        {
            var clock = WorldTime.Instance; int hours, seconds;
            if (!Active || !clock || clock.CurrentTime == null || !ConsolePolicy.TryTimeAdvance("8", false,
                clock.HoursPerDay, clock.MinutesPerHour, clock.SecondsPerMinute, clock.CurrentTime.TotalSeconds, out hours, out seconds)) return false;
            var stronghold = GameState.Stronghold;
            Scripts.AdvanceTimeByHoursNoRest(hours);
            if (stronghold != null) { stronghold.AddTurns(1); stronghold.AdvanceOneTurn(); }
            return true;
        }
        public static bool UnlockTarget(GameObject target, GameObject actor)
        {
            if (!Active || !Live(target) || !Live(actor)) return false; var container = target.GetComponent<OCL>();
            return container && container.Unlock(actor);
        }
        public static bool ReplenishTarget(GameObject target)
        {
            if (!Active || !Live(target)) return false; var stats = target.GetComponent<CharacterStats>(); if (!stats) return false;
            var counts = stats.SpellCastCount;
            if (counts != null) for (int index = 0; index < counts.Length; index++) counts[index] = 0;
            foreach (var ability in stats.ActiveAbilities.ToArray()) if (ability) ability.RestoreCooldown();
            return true;
        }
        private static bool Result(string message, bool success) { LastResult = message; global::Console.AddMessage(message, success ? Color.green : Color.yellow); return success; }
        private static bool Same(KeyBinding first, KeyBinding second)
        { return first != null && second != null && first.keyCode != KeyCode.None && first.keyCode == second.keyCode && first.modifiers == second.modifiers; }
        public static string Conflict(KeyBinding binding, KeyBinding[] bindings, int ownIndex)
        {
            if (binding == null || binding.keyCode == KeyCode.None) return null;
            for (int index = 0; index < bindings.Length; index++) if (index != ownIndex && Same(binding, bindings[index])) return Names[index];
            var preferences = ModMain.Preferences;
            if (preferences != null && preferences.Shortcuts != null && preferences.Shortcuts.Bindings().Any(value => Same(binding, value))) return "another IE Mod shortcut";
            return ShortcutFeatures.Conflict(binding, new[] { binding }, 0);
        }
        public static void DrawUI(Action<ConsoleSettings> configure)
        {
            var draft = ModMain.Preferences.Console.Clone();
            ModMain.DrawChoice("Native console command availability", (int)draft.Availability,
                new[] { "Game default — native cheat gate", "Original / Blues — all native commands available" },
                value => { draft.Availability = (ConsoleAvailabilityMode)value; configure(draft); }, 3300);
            ModMain.DrawChoice("IRoll20s achievement eligibility", (int)draft.IRoll20sAchievements,
                new[] { "Game default — enabling cheats disables eligibility", "Rewrite — preserve existing eligibility" },
                value => { draft.IRoll20sAchievements = (IRoll20sAchievementPolicy)value; configure(draft); }, 3301);
            bool advance = OptionsGui.Toggle(draft.AdvanceStrongholdTimeWithCommands, "WaitHours / WaitDays also notify stronghold time changes (Rewrite)");
            if (advance != draft.AdvanceStrongholdTimeWithCommands) { draft.AdvanceStrongholdTimeWithCommands = advance; configure(draft); }
            GUILayout.Label(StatusMessageForUI());
            GUILayout.Label("Preserve eligibility affects future IRoll20s calls. It never clears an existing disabled flag. Use CheckAchievements / CheckAchievementStatus to inspect it, and ReenableAchievements / EnableAchievements for an explicit change. No command awards achievements.");
            bool keys = OptionsGui.Toggle(draft.CheatKeysEnabled, "Enable cheat keys (Blues)");
            if (keys != draft.CheatKeysEnabled) { draft.CheatKeysEnabled = keys; configure(draft); }
            if (OptionsGui.Button("Assign historical Ctrl+J / Y / R / T / L / S bindings")) { draft.CheatKeys = CheatKeySettings.Historical(); configure(draft); }
            var bindings = draft.CheatKeys.Bindings();
            for (int index = 0; index < bindings.Length; index++)
            {
                int captured = index;
                GUILayout.BeginHorizontal(); GUILayout.Label(Names[index], GUILayout.Width(350f));
                ShortcutFeatures.DrawBinding(bindings[index], Names[index], value =>
                { var next = ModMain.Preferences.Console.Clone(); next.CheatKeys.Bindings()[captured].Change(value.keyCode, value.modifiers); configure(next); });
                GUILayout.EndHorizontal(); string conflict = Conflict(bindings[index], bindings, index);
                if (conflict != null) GUILayout.Label(Names[index] + ": conflicts with " + conflict + "; this binding is blocked.");
            }
            GUILayout.Label("Cheat actions change the current game: health, afflictions, location, time, locks and spent uses can persist in saves. Disabling the option stops future actions; it does not undo completed actions. The time cheat advances eight hours and one stronghold turn independently of the WaitHours / WaitDays option. The restore-use key resets all spell counts and calls the native RestoreCooldown once per active ability, restoring one spent ability use per press.");
            if (!String.IsNullOrEmpty(LastResult)) GUILayout.Label(LastResult);
            if (!String.IsNullOrEmpty(AchievementFeatures.LastTimeResult)) GUILayout.Label(AchievementFeatures.LastTimeResult);
        }
        private static string StatusMessageForUI() { return AchievementFeatures.StatusMessage(); }
    }
}
