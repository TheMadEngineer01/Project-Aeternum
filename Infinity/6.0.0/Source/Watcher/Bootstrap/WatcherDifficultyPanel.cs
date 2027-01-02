#if BEPINEX
using System;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class WatcherGameplay
    {
        private sealed partial class Rules
        {
            internal int EnemyHealth = 100, EnemyLevel = 100, EnemyRecovery = 100, EnemyDamage = 100;
            internal int PartyHealth = 100, PartyLevel = 100, PartyRecovery = 100, PartyDamage = 100;
            internal int EnemyStats, EnemyDisengage, EnemyCrit, PartyStats, PartyDisengage, PartyCrit;
        }

        // One definition for display, individual reset, full reset and bounds checks.
        private sealed class DifficultyControl
        {
            internal readonly string Label;
            internal readonly int Minimum, Maximum, Default;
            internal readonly Func<Rules, int> Read;
            internal readonly Action<Rules, int> Write;

            internal DifficultyControl(string label, int min, int max, Func<Rules, int> read, Action<Rules, int> write)
            {
                Label = label;
                Minimum = min;
                Maximum = max;
                Default = min > 0 ? 100 : 0;
                Read = read;
                Write = write;
            }

            internal void Draw(Rules draft)
            {
                int value = Read(draft);
                bool ratio = Default == 100;
                string shown = ratio ? value + "%" : value.ToString("+0;-0;0");
                GUILayout.Label(Loc.Text(Label) + "   " + shown);
                GUILayout.BeginHorizontal();
                try
                {
                    int next = Mathf.RoundToInt(OptionsGui.SteppedSlider(Label, value, Minimum, Maximum, 1f));
                    if (OptionsGui.ChoiceButton("Reset value", "Reset value: " + Label, Label)) next = Default;
                    if (next != value) Write(draft, Mathf.Clamp(next, Minimum, Maximum));
                }
                finally { GUILayout.EndHorizontal(); }
            }
        }

        private static readonly DifficultyControl[] difficultyControls =
        {
            new DifficultyControl("Enemy accuracy and defenses", -50, 50, x => x.EnemyStats, (x,v) => x.EnemyStats = v),
            new DifficultyControl("Enemy Health and Endurance", 25, 500, x => x.EnemyHealth, (x,v) => x.EnemyHealth = v),
            new DifficultyControl("Enemy combat level", 50, 200, x => x.EnemyLevel, (x,v) => x.EnemyLevel = v),
            new DifficultyControl("Enemy recovery time", 25, 500, x => x.EnemyRecovery, (x,v) => x.EnemyRecovery = v),
            new DifficultyControl("Enemy attack damage", 25, 500, x => x.EnemyDamage, (x,v) => x.EnemyDamage = v),
            new DifficultyControl("Enemy disengagement accuracy", -50, 50, x => x.EnemyDisengage, (x,v) => x.EnemyDisengage = v),
            new DifficultyControl("Enemy hit to crit (points)", -100, 100, x => x.EnemyCrit, (x,v) => x.EnemyCrit = v),
            new DifficultyControl("Party accuracy and defenses", -50, 50, x => x.PartyStats, (x,v) => x.PartyStats = v),
            new DifficultyControl("Party Health and Endurance", 25, 500, x => x.PartyHealth, (x,v) => x.PartyHealth = v),
            new DifficultyControl("Party combat level", 50, 200, x => x.PartyLevel, (x,v) => x.PartyLevel = v),
            new DifficultyControl("Party recovery duration", 25, 500, x => x.PartyRecovery, (x,v) => x.PartyRecovery = v),
            new DifficultyControl("Party attack damage", 25, 500, x => x.PartyDamage, (x,v) => x.PartyDamage = v),
            new DifficultyControl("Party disengagement accuracy", -50, 50, x => x.PartyDisengage, (x,v) => x.PartyDisengage = v),
            new DifficultyControl("Party hit to crit (points)", -100, 100, x => x.PartyCrit, (x,v) => x.PartyCrit = v)
        };

        private static bool ValidDifficulty(Rules value)
        {
            if (value == null) return false;
            foreach (var item in difficultyControls)
            {
                int n = item.Read(value);
                if (n < item.Minimum || n > item.Maximum) return false;
            }
            return true;
        }

        private static bool OverlappingDifficulty(Rules value)
        {
            return (value.EnemyDamage != 100 && value.Incoming != 100) ||
                (value.PartyDamage != 100 && value.Outgoing != 100) ||
                (value.PartyRecovery != 100 && value.RecoveryRate != 100);
        }

        private static bool showDifficulty, editParty;
        private static Rules difficultyDraft, difficultyOrigin;
        private static Guid draftSession;

        private static void ClearDifficultyDraft()
        {
            difficultyDraft = difficultyOrigin = null;
            draftSession = Guid.Empty;
        }

        private static void DifficultyChoices()
        {
            showDifficulty = OptionsGui.Toggle(showDifficulty, "Custom difficulty");
            if (!showDifficulty || !GameState.s_playerCharacter)
            {
                ClearDifficultyDraft();
                return;
            }

            Guid current = GameState.s_playerCharacter.SessionID;
            if (current == Guid.Empty || GameState.IsLoading) return;
            if (difficultyOrigin != rules || draftSession != current)
            {
                difficultyOrigin = rules;
                difficultyDraft = rules.Copy();
                draftSession = current;
            }

            GUILayout.Label(Loc.Text("Combat only. 100% and +0 keep the game settings. Apply both sides together. Loading a save clears changes."));
            editParty = OptionsGui.Toggle(editParty, "Edit party instead of enemies");
            int first = editParty ? 7 : 0;
            for (int i = first; i < first + 7; ++i) difficultyControls[i].Draw(difficultyDraft);

            bool pending = false;
            foreach (var item in difficultyControls)
                if (item.Read(difficultyDraft) != item.Read(rules)) { pending = true; break; }
            if (pending) GUILayout.Label(Loc.Text("Unapplied changes"));
            if (OverlappingDifficulty(difficultyDraft))
                GUILayout.Label(Loc.Text("Reset the matching damage or recovery setting to 100% first."));
            bool apply = OptionsGui.Button("Apply custom difficulty");
            bool reset = OptionsGui.Button("Reset both sides");
            if (!(reset || (apply && pending)) || rules != difficultyOrigin || current != draftSession ||
                !GameState.s_playerCharacter || GameState.s_playerCharacter.SessionID != current) return;
            var next = rules.Copy();
            foreach (var item in difficultyControls)
                item.Write(next, reset ? item.Default : item.Read(difficultyDraft));
            if (Configure(next)) ClearDifficultyDraft();
        }
    }
}
#endif
