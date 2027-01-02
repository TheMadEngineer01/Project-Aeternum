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
        internal static readonly string[] Names = { "Teleport selected party to cursor", "Damage character under cursor", "Restore health and clear afflictions", "Advance eight hours and one stronghold turn", "Unlock container under cursor", "Reset spell uses / restore one spent ability use" };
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
        public static void Reset() { if (ConsoleReview.HotkeyPending) ConsoleReview.Cancel(); latch.Reset(); signature = null; LastResult = null; reviewing = false; }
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
            if (WatcherShortcuts.Suppress || InfinityToolkit.Hub.Visible || !active || !Active) { latch.Reset(); signature = null; return; }
            try
            {
                var bindings = current.CheatKeys.Bindings();
                string selected = String.Join(";", bindings.Select(value => (int)value.keyCode + ":" + value.modifiers));
                if (selected != signature) { latch.Reset(); signature = selected; }
                var pressed = bindings.Select(value => value.keyCode != KeyCode.None && value.Pressed()).ToArray();
                int action = latch.Poll(ContextAllows(active), pressed);
                if (action < 0 || !Input.GetKeyDown(bindings[action].keyCode)) return;
                string conflict = Conflict(bindings[action], bindings, action);
                if (conflict != null) { Result(Loc.Format("ui.cheat-key-blocked-conflicts-with-0", (object)ShortcutFeatures.DisplayConflict(conflict)), false); return; }
                Execute(action);
            }
            catch (Exception error)
            {
                Reset();
                ModMain.FeatureError("cheat keys", error);
                Result(Loc.Text("The action could not be verified. Check the current state before continuing or reload your earlier save."), false);
            }
        }
        public static bool Execute(int action)
        {
            if (!ContextAllows(true)) return false;
            LastResult = null;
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
            if (LastResult != null) return changed;
            if (ConsoleReview.HotkeyPending) ConsoleReview.Cancel();
            return Result(Loc.Format("ui.0-no-eligible-target-or-action-unavailable", Loc.Text(Names[action])), false);
        }
        // Keep reviews visible when the normal game log is collapsed. No input
        // handlers or focus changes: cursor and selected actors must stay in place.
        private static bool reviewing;
        private static float feedbackUntil;
        internal static void DrawFeedback()
        {
            if (!Active || String.IsNullOrEmpty(LastResult) || Event.current.type != EventType.Repaint || !InGameHUD.Instance ||
                (reviewing ? !ConsoleReview.HotkeyPending : Time.realtimeSinceStartup > feedbackUntil)) return;
#if BEPINEX
            if (BepInExOptions.Open) return;
#endif
            float width = Mathf.Min(800f, Mathf.Max(100f, Screen.width - 48f));
            var style = new GUIStyle(GUI.skin.box) { wordWrap = true, richText = false, alignment = TextAnchor.MiddleLeft };
            var text = new GUIContent(LastResult);
            float height = style.CalcHeight(text, width) + 12f;
            GUI.Box(new Rect((Screen.width - width) * 0.5f, 56f, width, height), text, style);
        }

        private static string Plain(string name)
        {
            return new string((name ?? "").Select(c => Char.IsControl(c) ? ' ' : c == '<' ? '‹' : c == '>' ? '›' : c).ToArray());
        }

        private static string Label(GameObject target) { return Plain(target.name) + " #" + target.GetInstanceID(); }

        private static bool Review(int action, string target, string before, string after, string identity)
        {
            bool confirmed = ConsoleReview.Confirm(Loc.Text(Names[action]), target, before, after,
                ConsoleReview.Effect + " " + Loc.Get("ui.hotkey-review"), ConsoleReview.Recovery,
                text => Result(text, false), allowCombat: true, binding: "hotkey/" + action + "/" + identity);
            reviewing = ConsoleReview.HotkeyPending;
            return confirmed;
        }

        private static bool Verify(bool success, string details)
        {
            return Result((success ? Loc.Text("Verified") : Loc.Text("Readback failed. Reload your separate save before continuing."))
                + " · " + details, success);
        }

        private static string Number(float number) { return number.ToString("R", System.Globalization.CultureInfo.InvariantCulture); }
        private static string Coordinates(Vector3 point) { return "(" + Number(point.x) + ", " + Number(point.y) + ", " + Number(point.z) + ")"; }
        private static string Flag(bool value) { return Loc.Get(value ? "ui.enabled" : "ui.disabled"); }
        private static bool Live(GameObject value) { return value && value.scene.IsValid(); }
        public static bool TeleportSelectedTo(Vector3 position, bool cursorOnWalkMesh)
        {
            if (!Active || !cursorOnWalkMesh || !Finite(position.x) || !Finite(position.y) || !Finite(position.z)) return false;
            var selected = PartyMemberAI.GetSelectedPartyMembers().Where(Live).ToArray();
            if (selected.Length == 0) return false;
            string actors = String.Join(", ", selected.Select(Label));
            string origin = String.Join(" · ", selected.Select(actor => Coordinates(actor.transform.position)));
            if (!Review(0, actors, origin, Coordinates(position), String.Join("/", selected.Select(actor => actor.GetInstanceID())))) return false;
            foreach (var member in selected) member.transform.position = position;
            return Verify(selected.All(actor => Live(actor) && actor.transform.position == position), actors + " → " + Coordinates(position));
        }
        private static bool Finite(float value) { return !Single.IsNaN(value) && !Single.IsInfinity(value); }

        private static string Vitals(Health health, CharacterStats stats, bool restored)
        {
            string afflictions = "—";
            if (stats)
            {
                var names = restored ? new string[0] : stats.ActiveStatusEffects.Where(effect => effect.AfflictionOrigin != null)
                    .Select(effect => Plain(effect.AfflictionOrigin.name)).Distinct().ToArray();
                afflictions = names.Length == 0 ? "0" : String.Join(", ", names);
            }
            return Loc.Format("ui.restore-review",
                health ? Number(restored ? health.MaxHealth : health.CurrentHealth) : "—",
                health ? Number(restored ? health.MaxStamina : health.CurrentStamina) : "—",
                afflictions);
        }

        public static bool DamageTarget(GameObject target)
        {
            if (!Active || !Live(target)) return false;
            var health = target.GetComponent<Health>();
            if (!health || health.IsDeadOrUnconscious) return false;
            bool previous = health.CanBeTargeted;
            float hp = health.CurrentHealth, stamina = health.CurrentStamina;
            string actor = Label(target);
            if (!Review(1, actor, Vitals(health, null, false), Loc.Get("ui.damage-review"), health.GetInstanceID() + "/" + previous)) return false;
            try { health.CanBeTargeted = true; health.ApplyDamageDirectly(50000f, false); }
            finally { if (health) health.CanBeTargeted = previous; }
            return Verify(health && (health.CurrentHealth < hp || health.CurrentStamina < stamina || health.IsDeadOrUnconscious),
                actor + " · " + Vitals(health, null, false));
        }

        public static bool RestoreTarget(GameObject target)
        {
            if (!Active || !Live(target)) return false;
            var health = target.GetComponent<Health>();
            var stats = target.GetComponent<CharacterStats>();
            if ((!health && !stats) || (health && health.Dead)) return false;
            string identity = health ? health.GetInstanceID() + "/" + health.Unconscious : "—";
            if (stats) identity += "/" + stats.GetInstanceID() + "/" + String.Join("/", stats.ActiveStatusEffects
                .Where(effect => effect.AfflictionOrigin != null).Select(effect => effect.AfflictionOrigin.GetInstanceID()
                    + ":" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(effect)));
            string actor = Label(target), proposed = Vitals(health, stats, true);
            if (!Review(2, actor, Vitals(health, stats, false), proposed, identity)) return false;
            if (health)
            {
                if (health.Unconscious) health.OnRevive();
                health.AddHealth(health.MaxHealth - health.CurrentHealth);
                health.AddStamina(health.MaxStamina - health.CurrentStamina, true);
            }
            if (stats) stats.ClearEffectsFromAfflictions();
            string actual = Vitals(health, stats, false);
            return Verify(Live(target) && actual == proposed && (!health || !health.Unconscious), actor + " · " + actual);
        }
        public static bool AdvanceCheatTime()
        {
            var clock = WorldTime.Instance; int hours, seconds;
            if (!Active || !clock || clock.CurrentTime == null || !ConsolePolicy.TryTimeAdvance("8", false,
                clock.HoursPerDay, clock.MinutesPerHour, clock.SecondsPerMinute, clock.CurrentTime.TotalSeconds, out hours, out seconds)) return false;
            bool verified = AchievementFeatures.ReviewedTime(clock, hours, seconds, false,
                Loc.Text(Names[3]), true, text => Result(text, false), out var state);
            reviewing = ConsoleReview.HotkeyPending;
            return verified && Verify(true, state);
        }

        public static bool UnlockTarget(GameObject target, GameObject actor)
        {
            if (!Active || !Live(target) || !Live(actor)) return false;
            var container = target.GetComponent<OCL>();
            // Native Unlock unconditionally sets Closed and can fire a script.
            if (!container || container.CurrentState != OCL.State.Locked) return false;
            string pair = Label(actor) + " → " + Label(target);
            if (!Review(4, pair, Loc.Format("ui.lock-review", Flag(true)), Loc.Format("ui.lock-review", Flag(false)),
                actor.GetInstanceID() + "/" + container.GetInstanceID() + "/" + container.LockDifficulty)) return false;
            bool unlocked = container.Unlock(actor);
            return Verify(unlocked && container && (container.CurrentState == OCL.State.Closed || container.CurrentState == OCL.State.Open),
                pair + " · " + Loc.Format("ui.lock-review", container ? Flag(container.CurrentState == OCL.State.Locked) : "—"));
        }

        // UsesLeft() clamps overdrawn counters. Read the exact native count for
        // stale checks and verify the single decrement performed by RestoreCooldown.
        private static readonly FieldInfo Spent = typeof(GenericAbility).GetField("m_cooldownCounter",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        private static readonly FieldInfo AbilityOwner = typeof(GenericAbility).GetField("m_ownerStats",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
        public static bool ReplenishTarget(GameObject target)
        {
            if (!Active || !Live(target) || Spent == null || Spent.FieldType != typeof(int)) return false;
            var stats = target.GetComponent<CharacterStats>(); if (!stats) return false;
            var counts = stats.SpellCastCount;
            // GenericSpell.RestoreCooldown may also decrement the owner's tier
            // counter. Check every owner and indexed tier *before* resetting counts.
            if (!GameState.Instance || AbilityOwner == null || AbilityOwner.FieldType != typeof(CharacterStats)) return false;
            var abilities = stats.ActiveAbilities.Where(ability => ability).Distinct().ToArray();
            var owners = new string[abilities.Length];
            for (int i = 0; i < abilities.Length; i++)
            {
                var owner = (CharacterStats)AbilityOwner.GetValue(abilities[i]);
                if (owner && owner != stats) return false;
                owners[i] = owner ? owner.GetInstanceID().ToString() : "—";
                var spell = abilities[i] as GenericSpell;
                if (!spell) continue;
                owners[i] += ":" + spell.SpellLevel + ":" + spell.IsFree + ":" + GenericSpell.IgnoreSpellLimits;
                if (owner && spell.CooldownType != GenericAbility.CooldownMode.PerEncounter && !GenericSpell.IgnoreSpellLimits &&
                    !spell.IsFree && (counts == null || spell.SpellLevel < 1 || spell.SpellLevel > counts.Length)) return false;
            }
            var before = abilities.Select(ability => (int)Spent.GetValue(ability)).ToArray();
            var proposed = (int[])before.Clone();
            for (int i = 0; i < abilities.Length; i++)
                if (abilities[i].Grouping == 0 && abilities[i].CooldownType != 0 && proposed[i] > 0) proposed[i]--;
            string Describe(int[] spells, int[] counters)
            {
                var changed = Enumerable.Range(0, abilities.Length).Where(i => before[i] != proposed[i] || before[i] != counters[i])
                    .Select(i => Plain(abilities[i].name) + " #" + abilities[i].GetInstanceID() + " " + counters[i]).ToArray();
                return Loc.Format("ui.restore-uses", spells == null || spells.Length == 0 ? "—" : String.Join(", ", spells),
                    changed.Length == 0 ? "—" : String.Join(", ", changed));
            }
            string actor = Label(target);
            string identity = stats.GetInstanceID() + "/" + String.Join("/", abilities.Select(a =>
                a.GetInstanceID() + ":" + (int)a.Grouping + ":" + (int)a.CooldownType)) + "/" + String.Join(",", before) + "/" + String.Join(",", owners);
            if (!Review(5, actor, Describe(counts, before), Describe(counts == null ? null : new int[counts.Length], proposed), identity)) return false;
            if (counts != null) Array.Clear(counts, 0, counts.Length);
            foreach (var ability in abilities) ability.RestoreCooldown();
            var actual = abilities.Select(ability => (int)Spent.GetValue(ability)).ToArray();
            return Verify(stats && stats.SpellCastCount == counts && (counts == null || counts.All(count => count == 0))
                && actual.SequenceEqual(proposed), actor + " · " + Describe(counts, actual));
        }

        private static bool Result(string message, bool success)
        {
            LastResult = message;
            reviewing = false;
            feedbackUntil = Time.realtimeSinceStartup + 5f;
            global::Console.AddMessage(message, success ? Color.green : Color.yellow);
            return success;
        }
        private static bool Same(KeyBinding first, KeyBinding second)
        { return first != null && second != null && first.keyCode != KeyCode.None && first.keyCode == second.keyCode && first.modifiers == second.modifiers; }
#if BEPINEX
        internal static bool AddsMovementConflict(CheatKeySettings currentKeys, CheatKeySettings proposedKeys)
        {
            var prior = currentKeys?.Bindings();
            var next = proposedKeys?.Bindings();
            if (next == null) return false;
            for (int i = 0; i < next.Length; i++)
            {
                if (prior != null && i < prior.Length && Same(prior[i], next[i])) continue;
                if (WatcherExploration.Reserved(next[i])) return true;
            }
            return false;
        }
#endif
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
            GUILayout.Label(Loc.Text(StatusMessageForUI()));
            GUILayout.Label(Loc.Get("ui.preserve-eligibility-affects-future-iroll20s-calls-it-neve"));
#if BEPINEX
            ConsoleRegistration.DrawCatalog();
            AchievementSession.Draw();
#endif
            bool keys = OptionsGui.Toggle(draft.CheatKeysEnabled, "Enable cheat keys (Blues)");
            if (keys != draft.CheatKeysEnabled) { draft.CheatKeysEnabled = keys; configure(draft); }
            if (OptionsGui.Button("Review historical Ctrl+J / Y / R / T / L / S bindings"))
                WatcherShortcuts.ReviewClassic();
            var bindings = draft.CheatKeys.Bindings();
            for (int index = 0; index < bindings.Length; index++)
            {
                int captured = index;
                GUILayout.BeginHorizontal(); GUILayout.Label(Loc.Text(Names[index]), GUILayout.Width(350f));
                ShortcutFeatures.DrawBinding(bindings[index], Names[index], value =>
                { var next = ModMain.Preferences.Console.Clone(); next.CheatKeys.Bindings()[captured].Change(value.keyCode, value.modifiers);
                    string why = Conflict(value, next.CheatKeys.Bindings(), captured);
                    if (why != null) { Result("Shortcut blocked by " + ShortcutFeatures.DisplayConflict(why), false); return; }
                    configure(next); });
                GUILayout.EndHorizontal(); string conflict = Conflict(bindings[index], bindings, index);
                if (conflict != null) GUILayout.Label(Loc.Format("ui.0-conflicts-with-1-this-binding-is-blocked", (object)Loc.Text(Names[index]), (object)ShortcutFeatures.DisplayConflict(conflict)));
            }
            GUILayout.Label(Loc.Get("ui.cheat-actions-change-the-current-game-health-afflictions-l"));
            if (!String.IsNullOrEmpty(LastResult) && (!reviewing || ConsoleReview.HotkeyPending)) GUILayout.Label(Loc.Text(LastResult));
            if (!String.IsNullOrEmpty(AchievementFeatures.LastTimeResult)) GUILayout.Label(Loc.Text(AchievementFeatures.LastTimeResult));
        }
        private static string StatusMessageForUI() { return AchievementFeatures.StatusMessage(); }
    }
}
