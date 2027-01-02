using System;
using System.Collections.Generic;

namespace NewIEMod
{
    // Serialized with the existing IE Mod preferences. No file is required to use the controls.
    [Serializable]
    public sealed class PartyUse
    {
        public string Key = "";
        public string Label = "";
        public int Rule; // 0 inherit, 1 keep rest, 2 encounter
        public int Limit; // zero leaves the entire native maximum calculation intact
    }

    [Serializable]
    public sealed class PartyRecovery
    {
        public bool ClassEncounter, RacialEncounter;
        public PartyUse[] Overrides = new PartyUse[0];

        internal bool Any { get { return ClassEncounter || RacialEncounter || Overrides.Length != 0; } }

        internal PartyUse Find(string key)
        {
            foreach (var row in Overrides) if (row.Key == key) return row;
            return null;
        }

        internal bool Encounter(bool racial, PartyUse row)
        {
            return row != null && row.Rule != 0 ? row.Rule == 2 : racial ? RacialEncounter : ClassEncounter;
        }

        internal static bool Valid(PartyUse row)
        {
            return row != null && !String.IsNullOrWhiteSpace(row.Key) && row.Key.Length <= 240 &&
                row.Label != null && row.Label.Length <= 160 && row.Limit >= 0 && row.Limit <= 10 &&
                row.Rule >= 0 && row.Rule <= 2 && row.Key.IndexOfAny(new[] { '\r','\n','\t','\0' }) < 0;
        }

        internal PartyRecovery Validated()
        {
            var copy = new PartyRecovery { ClassEncounter = ClassEncounter, RacialEncounter = RacialEncounter };
            if (Overrides == null || Overrides.Length > 128) return new PartyRecovery();
            var keys = new HashSet<string>(StringComparer.Ordinal);
            var rules = new List<PartyUse>();
            foreach (var row in Overrides)
            {
                if (!Valid(row) || !keys.Add(row.Key)) return new PartyRecovery();
                if (row.Rule != 0 || row.Limit != 0)
                    rules.Add(new PartyUse { Key=row.Key, Label=row.Label, Rule=row.Rule, Limit=row.Limit });
            }
            copy.Overrides = rules.ToArray();
            return copy;
        }

        internal bool Put(PartyUse selected)
        {
            if (!Valid(selected)) return false;
            var list = new List<PartyUse>(Overrides);
            list.RemoveAll(row => row.Key == selected.Key);
            if (selected.Rule != 0 || selected.Limit != 0)
            {
                if (list.Count >= 128) return false;
                list.Add(new PartyUse { Key=selected.Key, Label=selected.Label, Rule=selected.Rule, Limit=selected.Limit });
            }
            Overrides = list.ToArray();
            return true;
        }
    }

    internal static class WatcherHudPreset
    {
        // Only the four touched flags are saved. Preserve layouts, scaling and artwork.
        internal static int Capture(UISettings ui)
        {
            return (ui.EnableCustomUI ? 1 : 0) | (ui.HideHudTexture ? 2 : 0) |
                   (ui.HideButtonBackgrounds ? 4 : 0) | (ui.DisablePortraitHighlights ? 8 : 0);
        }

        internal static UISettings WithFlags(UISettings ui, int mask)
        {
            if (mask < 0 || mask > 15) throw new ArgumentOutOfRangeException("mask");
            var next = ui.Clone();
            next.EnableCustomUI = (mask & 1) != 0;
            next.HideHudTexture = (mask & 2) != 0;
            next.HideButtonBackgrounds = (mask & 4) != 0;
            next.DisablePortraitHighlights = (mask & 8) != 0;
            return next;
        }
    }
}
