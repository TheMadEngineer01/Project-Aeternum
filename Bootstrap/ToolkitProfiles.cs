using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Serialization;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public sealed class GameplayProfile
    {
        public string Name = "Custom";
        public int HealBelow;
        public int XpPercent = 100;
        public int InterfacePercent = 100;
        public int TextPercent = 100;
        public int SpeedPercent = 100;
        public bool Walk;
        public bool FastScout;
        public bool NoShake;

        internal GameplayProfile Copy() { return (GameplayProfile)MemberwiseClone(); }

        internal void Validate()
        {
            if (String.IsNullOrWhiteSpace(Name) || Name.Length > 40 || Name != Name.Trim()
                || Name.Any(ch => Char.IsControl(ch) || ch == '<' || ch == '>')
                || HealBelow < 0 || HealBelow > 100 || XpPercent < 50 || XpPercent > 300
                || InterfacePercent < 85 || InterfacePercent > 125 || TextPercent < 90 || TextPercent > 130
                || SpeedPercent < 50 || SpeedPercent > 200)
                throw new InvalidDataException("Invalid gameplay profile.");
        }

        internal static int ScaleAward(int value, int percent)
        {
            if (value <= 0 || percent == 100 || percent < 50 || percent > 300) return value;
            long result = Math.Max(1L, ((long)value * percent + 50) / 100);
            // Do not enlarge anomalous grants that could overflow the native bonus or party total.
            return result > Int32.MaxValue / 100 ? value : (int)result;
        }

        internal bool Same(GameplayProfile other)
        {
            return other != null && Name == other.Name && HealBelow == other.HealBelow &&
                XpPercent == other.XpPercent && SpeedPercent == other.SpeedPercent &&
                InterfacePercent == other.InterfacePercent && TextPercent == other.TextPercent &&
                Walk == other.Walk && FastScout == other.FastScout && NoShake == other.NoShake;
        }

        internal string Summary()
        {
            return String.Format(Loc.Text("Heal below {0}% · XP {1}% · Speed {2}% · Interface {3}% · Text {4}%"),
                HealBelow, XpPercent, SpeedPercent, InterfacePercent, TextPercent) + "\n" +
                String.Format(Loc.Text("Walk {0} · Fast scouting {1} · Suppress shake {2}"),
                    Flag(Walk), Flag(FastScout), Flag(NoShake));
        }

        private static string Flag(bool value) { return value ? Loc.Text("On") : Loc.Text("Off"); }
    }

    public sealed class ToolkitSettings
    {
        public GameplayProfile Active = new GameplayProfile();
        public GameplayProfile[] Saved = Array.Empty<GameplayProfile>();

        internal void Validate()
        {
            if (Active == null) Active = new GameplayProfile();
            try { Active.Validate(); }
            catch (InvalidDataException) { Active = new GameplayProfile(); }
            if (Saved == null || Saved.Length > 16) Saved = Array.Empty<GameplayProfile>();
            Saved = Saved.Where(profile => {
                if (profile == null) return false;
                try { profile.Validate(); return true; }
                catch (InvalidDataException) { return false; }
            }).GroupBy(profile => profile.Name, StringComparer.OrdinalIgnoreCase).Select(group => group.First()).ToArray();
        }
    }

    internal static class ToolkitProfiles
    {
        private const string Exchange = "GameplayProfile.xml";
        private const int MaximumBytes = 16384;
        private static string directory;
        internal static string ProfileDirectory { get { return directory; } }
        private static GameplayProfile draft;
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(GameplayProfile));
        private static readonly GameplayProfile[] Presets = {
            new GameplayProfile { Name = "Game defaults" },
            new GameplayProfile { Name = "Exploration", SpeedPercent = 150, FastScout = true },
            new GameplayProfile { Name = "Reading", TextPercent = 120, InterfacePercent = 110, NoShake = true }
        };

        internal static void Initialize(string root) { directory = root; Reset(); }
        internal static void Reset() { draft = null; }

        // Window controls edit only display values. Keep a matching draft in sync
        // without overwriting a deliberately different preset or imported draft.
        internal static void ChangeDisplay(int ui, int text)
        {
            var active = ModMain.Preferences.Toolkit.Active;
            if (draft != null)
            {
                if (draft.InterfacePercent == active.InterfacePercent) draft.InterfacePercent = ui;
                if (draft.TextPercent == active.TextPercent) draft.TextPercent = text;
            }
            active.InterfacePercent = Mathf.Clamp(ui, 85, 125);
            active.TextPercent = Mathf.Clamp(text, 90, 130);
        }

        internal static GameplayProfile Current()
        {
            var settings = ModMain.Preferences;
            var result = settings.Toolkit.Active.Copy();
            result.Walk = settings.WalkOutsideCombat;
            result.FastScout = settings.FastScouting;
            result.NoShake = settings.SuppressCameraShake;
            result.SpeedPercent = Mathf.RoundToInt(settings.ExplorationSpeed * 100f);
            return result;
        }

        internal static GameplayProfile Decode(byte[] data)
        {
            if (data == null || data.Length < 1 || data.Length > MaximumBytes) throw new InvalidDataException();
            var xml = new XmlDocument { XmlResolver = null };
            var rules = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaximumBytes, IgnoreComments = true, IgnoreWhitespace = true };
            using (var stream = new MemoryStream(data, false))
            using (var reader = XmlReader.Create(stream, rules)) xml.Load(reader);
            var node = xml.DocumentElement;
            if (node == null || node.Name != "GameplayProfile" || node.NamespaceURI.Length != 0 ||
                node.Attributes.Cast<XmlAttribute>().Any(a => a.Prefix != "xmlns")) throw new InvalidDataException();
            var fields = typeof(GameplayProfile).GetFields();
            if (node.ChildNodes.Count != fields.Length ||
                fields.Any(f => node.SelectNodes(f.Name).Count != 1 || node[f.Name].HasAttributes ||
                    node[f.Name].ChildNodes.Count != 1 || node[f.Name].FirstChild.NodeType != XmlNodeType.Text))
                throw new InvalidDataException();
            using (var reader = new XmlNodeReader(xml))
            {
                var profile = (GameplayProfile)Serializer.Deserialize(reader);
                profile.Validate();
                return profile;
            }
        }

        internal static void Encode(Stream stream, GameplayProfile value)
        {
            value.Validate();
            using (var writer = XmlWriter.Create(stream, new XmlWriterSettings {
                Encoding = new UTF8Encoding(false, true), Indent = true, CloseOutput = false }))
                Serializer.Serialize(writer, value);
        }

        private static void Transfer(bool write)
        {
            try
            {
                var file = new EditableXmlFile(directory, Exchange, MaximumBytes);
                var bytes = file.Read();
                if (!write)
                {
                    draft = Decode(bytes);
                    Toolkit.Status(Loc.Text("Imported into the draft. Review it before applying."));
                    return;
                }
                var copy = draft.Copy();
                copy.Validate();
                string prior = bytes == null ? Loc.Text("No file") : Decode(bytes).Summary();
                Toolkit.Preference("Export profile", Exchange, prior, copy.Name + "\n" + copy.Summary(),
                    "Back up the existing XML before replacing it. Import reads only this file.", () => copy.Same(draft),
                    () => {
                        file.Write(s => Encode(s, copy));
                        return copy.Same(Decode(file.Read())) ? Loc.Text("Export verified.") : Loc.Text("Export could not be verified.");
                    });
            }
            catch (Exception error) when (error is IOException || error is InvalidDataException ||
                error is InvalidOperationException || error is XmlException || error is UnauthorizedAccessException)
            {
                Toolkit.Status(Loc.Text("Check GameplayProfile.xml in the plugin folder. No settings were applied."));
            }
        }

        private static void Store()
        {
            var settings = ModMain.Preferences.Toolkit;
            var replace = settings.Saved.FirstOrDefault(p => String.Equals(p.Name, draft.Name, StringComparison.OrdinalIgnoreCase));
            if (replace == null && settings.Saved.Length >= 16)
            { Toolkit.Status(Loc.Text("All 16 slots are full. Use an existing name to replace a profile.")); return; }
            var copy = draft.Copy();
            var old = settings.Saved;
            Toolkit.Preference("Store named profile", copy.Name, replace == null ? Loc.Text("Empty") : replace.Summary(),
                copy.Summary(), "This updates the list in memory. Save preferences to keep it. Export a copy first to recover a replaced profile.",
                () => ReferenceEquals(old, settings.Saved) && copy.Same(draft), () => {
                    settings.Saved = old.Where(p => p != replace).Concat(new[] { copy }).ToArray();
                    return Loc.Text("Profile stored. Save preferences to keep it.");
                });
        }

        internal static void ReviewProfile(GameplayProfile value)
        {
            value.Validate();
            var copy = value.Copy();
            var before = Current();
            Toolkit.Preference("Apply gameplay profile", copy.Name, before.Summary(), copy.Summary(),
                "Save preferences to keep these options. Changed health and XP persist in game saves. Keep a separate save to recover them.",
                () => before.Same(Current()), () => {
                    if (!ModMain.ApplyProfile(copy)) return Loc.Text("Profile was refused.");
                    return Current().Same(copy) ? Loc.Text("Profile applied.") + "\n" + Current().Summary() : Loc.Text("Check the active settings.");
                });
        }

        private static int Slider(string label, int value, int min, int max, int step)
        {
            GUILayout.Label(Loc.Text(label) + "  " + value + "%");
            float input = OptionsGui.SteppedSlider(label, value, min, max, step, GUILayout.Width(290f));
            if (Mathf.Approximately(input, value)) return value;
            return Mathf.Clamp(Mathf.RoundToInt(input / step) * step, min, max);
        }

        internal static void Draw()
        {
            GUILayout.Label(Loc.Text("Profiles from 2.0.1 remain compatible. Shortcut assignments are saved in preferences. Session tools and temporary eligibility stay out of profiles."));
            var active = Current();
            if (draft == null) draft = active.Copy();
            GUILayout.Label(Loc.Text("Active settings") + "  ·  " + active.Name);
            GUILayout.Label(active.Summary());
            GUILayout.Label(Loc.Text("Select a preset or saved profile to edit a draft."));
            foreach (var preset in Presets)
                if (OptionsGui.Button(preset.Name)) draft = preset.Copy();
            foreach (var saved in ModMain.Preferences.Toolkit.Saved)
                if (OptionsGui.ChoiceButton(Loc.Text("Saved") + "  ·  " + saved.Name, "profile-" + saved.Name)) draft = saved.Copy();
            GUILayout.Label(Loc.Text("Profile name"));
            draft.Name = OptionsGui.PathField("Profile name", draft.Name ?? "", GUILayout.Width(300f));
            draft.HealBelow = Slider("Auto-heal below", draft.HealBelow, 0, 100, 5);
            GUILayout.Label(Loc.Text("Zero disables automatic healing. Only conscious party members recover health during unpaused exploration outside combat and Trial of Iron."));
            draft.XpPercent = Slider("Party XP awards", draft.XpPercent, 50, 300, 25);
            GUILayout.Label(Loc.Text("Affects positive party awards before the native bonus. Individual grants are unchanged."));
            draft.SpeedPercent = Slider("Exploration speed", draft.SpeedPercent, 50, 200, 25);
            draft.Walk = OptionsGui.Toggle(draft.Walk, "Walk outside combat");
            draft.FastScout = OptionsGui.Toggle(draft.FastScout, "Scout at the character's running speed outside combat");
            draft.NoShake = OptionsGui.Toggle(draft.NoShake, "Suppress camera shake");
            draft.InterfacePercent = Slider("Interface scale", draft.InterfacePercent, 85, 125, 5);
            draft.TextPercent = Slider("Text scale", draft.TextPercent, 90, 130, 5);
            if (OptionsGui.Button("Reset draft to active settings")) draft = active.Copy();
            try
            {
                draft.Validate();
                if (OptionsGui.Button("Review profile")) ReviewProfile(draft);
                if (OptionsGui.Button("Store named profile")) Store();
                if (OptionsGui.Button("Export draft to GameplayProfile.xml")) Transfer(true);
            }
            catch (InvalidDataException) { GUILayout.Label(Loc.Text("Enter a name of 1 to 40 characters with no surrounding spaces or markup.")); }
            if (OptionsGui.Button("Import GameplayProfile.xml into draft")) Transfer(false);
        }
    }
}
