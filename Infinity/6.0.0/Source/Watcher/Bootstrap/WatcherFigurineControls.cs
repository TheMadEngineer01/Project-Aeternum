using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewIEMod
{
    [Serializable]
    public sealed class FigurineChoice
    {
        public int Item;
        public int Recovery = -1, Charges = -1, Duration = -1;
    }

    [Serializable]
    public sealed class FigurinePreferences
    {
        public bool Enabled;
        public int Recovery, Charges, Duration;
        internal static readonly int[] Seconds = {0,10,20,30,45,60,90,120};
        internal int SecondsFor(int id)
        {
            int choice = Choice(id).Duration;
            return Seconds[choice < 0 ? Duration : choice];
        }
        public FigurineChoice[] Overrides = new FigurineChoice[0];

        // Stable item IDs, independent of labels, localization and dropdown ordering.
        internal const int Unlimited = 10;
        internal static readonly int[] Ids = { 711,2368,691,708,707,709,710,712,2255 };
        internal FigurineChoice Choice(int id)
        {
            foreach (var row in Overrides) if (row.Item == id) return row;
            return new FigurineChoice { Item = id };
        }
        public FigurinePreferences Validated()
        {
            if (Duration < 0 || Duration >= Seconds.Length || Recovery < 0 || Recovery > 2 || Charges < 0 || Charges > Unlimited ||
                Overrides == null || Overrides.Length > Ids.Length) return new FigurinePreferences();
            var ids = new HashSet<int>();
            var safe = new List<FigurineChoice>();
            foreach (var row in Overrides)
            {
                if (row == null || Array.IndexOf(Ids, row.Item) < 0 || !ids.Add(row.Item) ||
                    row.Duration < -1 || row.Duration >= Seconds.Length || row.Recovery < -1 || row.Recovery > 2 || row.Charges < -1 || row.Charges > Unlimited)
                    return new FigurinePreferences();
                if (row.Duration != -1 || row.Recovery != -1 || row.Charges != -1)
                    safe.Add(new FigurineChoice { Item=row.Item, Duration=row.Duration, Recovery=row.Recovery, Charges=row.Charges });
            }
            return new FigurinePreferences { Enabled=Enabled, Duration=Duration, Recovery=Recovery, Charges=Charges, Overrides=safe.ToArray() };
        }
        internal void Set(int id, int recovery, int charges, int duration = -1)
        {
            if (id == 0) { Recovery = recovery; Charges = charges; Duration = duration; return; }
            var rows = new List<FigurineChoice>(Overrides);
            rows.RemoveAll(x => x.Item == id);
            if (duration != -1 || recovery != -1 || charges != -1)
                rows.Add(new FigurineChoice { Item=id, Duration=duration, Recovery=recovery, Charges=charges });
            Overrides = rows.ToArray();
        }
        internal void Resolve(int id, out int recovery, out int charges)
        {
            var row = Choice(id);
            recovery = row.Recovery < 0 ? Recovery : row.Recovery;
            charges = row.Charges < 0 ? Charges : row.Charges;
        }
    }

    public static partial class AbilityFeatures
    {
        private static readonly string[] FigurineNames = { "All figurines", "Ashwood Cameo", "Blighted Coals",
            "Bronze Horn", "Ebony Spider", "Iridescent Scarab", "Ivory Wurm", "Oaken Scarab", "Obsidian Lamp",
            "The Nautilus of Or-Grammon" };
        private static readonly string[] GlobalRecovery = { "Native", "Per rest", "Per encounter" };
        private static readonly string[] LocalRecovery = { "Use global", "Native", "Per rest", "Per encounter" };
        private static readonly string[] GlobalCharges = { "Native", "1", "2", "3", "4", "5", "6", "7", "8", "9", "Unlimited" };
        private static readonly string[] LocalCharges = { "Use global", "Native", "1", "2", "3", "4", "5", "6", "7", "8", "9", "Unlimited" };
        private static int figurineIndex;
        private static string figurineFeedback = "";

        private static void EditFigurines(Action<FigurinePreferences> edit)
        {
            if (ModMain.Preferences == null) return;
            if (GameState.IsLoading || (GameState.IsInGameSession && (GameState.InCombat ||
                !GameState.Instance || GameState.Instance.TrialOfIron || GameState.IsCutsceneOrConversationRunning())))
            {
                figurineFeedback = "Change rules at the title screen or outside combat and dialogue in a regular save.";
                return;
            }
            var next = (ModMain.Preferences.FigurineRules ?? new FigurinePreferences()).Validated();
            edit(next);
            ModMain.Preferences.FigurineRules = next.Validated();
            ConfigureFigurines(figurineMaster);
            figurineFeedback = "Settings updated. Use Save preferences to keep changes after quitting.";
        }

        internal static void DrawFigurines()
        {
            if (ModMain.Preferences == null) return;
            var prefs = (ModMain.Preferences.FigurineRules ?? new FigurinePreferences()).Validated();
            GUILayout.Label("Figurine recovery and charges");
            bool enabled = OptionsGui.Toggle(prefs.Enabled, "Enable figurine rules");
            if (enabled != prefs.Enabled) EditFigurines(p => p.Enabled = enabled);
            GUILayout.Label("Active party quick slots only. Native is one use per rest. Individual choices override each global setting.");
            int index = figurineIndex;
            int id = index == 0 ? 0 : FigurinePreferences.Ids[index - 1];
            if (id != 0) GUILayout.Label("Item " + id + "   /   " + Figurines[id]);
            int offset = index == 0 ? 0 : 1;
            var row = id == 0 ? new FigurineChoice { Recovery=prefs.Recovery, Charges=prefs.Charges, Duration=prefs.Duration } : prefs.Choice(id);
            ModMain.DrawChoice("Figurine", index, FigurineNames, value => figurineIndex = value, 8131);
            ModMain.DrawChoice("Figurine recovery", row.Recovery + offset, id == 0 ? GlobalRecovery : LocalRecovery,
                value => EditFigurines(p => p.Set(id, value - offset, row.Charges, row.Duration)), 8132);
            ModMain.DrawChoice("Figurine charges", row.Charges + offset, id == 0 ? GlobalCharges : LocalCharges,
                value => EditFigurines(p => p.Set(id, row.Recovery, value - offset, row.Duration)), 8133);
            ModMain.DrawChoice("Summon duration", row.Duration + offset, id == 0 ? DurationOptions : LocalDurationOptions,
                value => EditFigurines(p => p.Set(id,row.Recovery,row.Charges,value - offset)), 8134);
            int seconds = prefs.SecondsFor(id);
            GUILayout.Label((seconds == 0 ? "Native duration" : "Requested duration " + seconds + " seconds") +
                ". Applies to new summons. The game manages simultaneous summons and combat end.");
            int recovery, charges;
            prefs.Resolve(id, out recovery, out charges);
            GUILayout.Label(FigurineNames[index] + "   /   " + GlobalRecovery[recovery] + "   /   " +
                (charges == 0 ? "Native charges" : GlobalCharges[charges]) + "   /   Individual rules: " + prefs.Overrides.Length);
            GUILayout.Label("Spent uses stay spent until recovery. A lower limit can leave a figurine exhausted until then. Unlimited keeps one use ready.");
            if (id != 0 && OptionsGui.Button("Use global settings for this figurine"))
                EditFigurines(p => p.Set(id, -1, -1));
            if (OptionsGui.Button("Reset all figurine rules to native and disable"))
                EditFigurines(p => { p.Enabled = false; p.Recovery = p.Charges = p.Duration = 0; p.Overrides = new FigurineChoice[0]; });
            GUILayout.Label(figurineStatus);
            if (figurineFeedback.Length != 0) GUILayout.Label(figurineFeedback);
        }
    }
}
