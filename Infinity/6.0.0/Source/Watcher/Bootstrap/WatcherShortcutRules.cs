using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;

namespace NewIEMod
{
    // Serializable records contain action IDs and input values only. A profile cannot
    // grant gameplay permissions, enable the console or skip an action's review.
    public sealed class WatcherShortcutKey
    {
        public string Action, Device, Code;
        public int Modifiers, Hold;
        public bool Double;
        public WatcherShortcutKey Copy() { return (WatcherShortcutKey)MemberwiseClone(); }
        internal bool Matches(WatcherShortcutKey other)
        {
            return other != null && other.Device == Device && other.Code == Code && other.Modifiers == Modifiers;
        }
        internal bool Equal(WatcherShortcutKey other)
        {
            return Matches(other) && other.Action == Action && other.Hold == Hold && other.Double == Double;
        }
        public override string ToString()
        {
            string[] names = Device == "Controller" ? new[] {"LB+", "RB+", "LT+", "RT+"} : new[] {"Ctrl+", "Shift+", "Alt+"};
            string result = "";
            for (int i = 0; i < names.Length; i++) if ((Modifiers & (1 << i)) != 0) result += names[i];
            return result + Code + (Double ? " twice" : Hold > 0 ? " for " + Hold + " ms" : "");
        }
    }

    public sealed class WatcherShortcutProfile
    {
        public string Name = "Custom";
        public List<WatcherShortcutKey> Keys = new List<WatcherShortcutKey>();
        public WatcherShortcutProfile Copy()
        {
            return new WatcherShortcutProfile { Name = Name, Keys = Keys.Select(k => k.Copy()).ToList() };
        }
        internal WatcherShortcutKey Get(string action, string device)
        {
            return Keys.FirstOrDefault(k => k.Action == action && k.Device == device);
        }
        internal void Set(string action, string device, WatcherShortcutKey key)
        {
            Keys.RemoveAll(k => k.Action == action && k.Device == device);
            if (key != null) Keys.Add(key.Copy());
        }
        internal int Differences(WatcherShortcutProfile other)
        {
            return Keys.Count(k => !k.Equal(other.Get(k.Action, k.Device))) +
                other.Keys.Count(k => Get(k.Action, k.Device) == null);
        }
        internal string Conflict(WatcherShortcutKey key, Func<WatcherShortcutKey,string> external)
        {
            var match = Keys.FirstOrDefault(k => k.Action != key.Action && k.Matches(key));
            return match == null ? external(key) : match.Action;
        }
        internal static bool ValidName(string name)
        {
            return !String.IsNullOrWhiteSpace(name) && name.Length <= 40 && name.Trim() == name &&
                name.All(c => Char.IsLetterOrDigit(c) || " _-&".Contains(c));
        }
        internal void Validate(Func<WatcherShortcutKey,bool> supported)
        {
            if (!ValidName(Name) || Keys == null || Keys.Count > 360)
                throw new InvalidDataException("Invalid profile name or size.");
            var slots = new HashSet<string>();
            foreach (var k in Keys)
                if (k == null || String.IsNullOrEmpty(k.Action) || String.IsNullOrEmpty(k.Code)
                    || (k.Device != "Keyboard" && k.Device != "Mouse" && k.Device != "Controller")
                    || k.Modifiers < 0 || k.Modifiers > (k.Device == "Controller" ? 15 : 7)
                    || k.Hold != 0 && (k.Hold < 250 || k.Hold > 2000 || k.Double)
                    || !slots.Add(k.Action + "/" + k.Device) || !supported(k))
                    throw new InvalidDataException("Unsupported or duplicate shortcut entry.");
        }

        internal static WatcherShortcutProfile Read(byte[] bytes, Func<WatcherShortcutKey,bool> supported)
        {
            if (bytes == null || bytes.Length == 0 || bytes.Length > 131072) throw new InvalidDataException("Missing or oversized profile.");
            var serializer = new XmlSerializer(typeof(WatcherShortcutProfile));
            serializer.UnknownNode += (sender, args) => { throw new InvalidDataException("Unrecognized profile data."); };
            using (var stream = new MemoryStream(bytes, false))
            using (var xml = XmlReader.Create(stream, new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 131072 }))
            {
                var profile = (WatcherShortcutProfile)serializer.Deserialize(xml);
                if (xml.MoveToContent() != XmlNodeType.None || profile == null) throw new InvalidDataException();
                profile.Validate(supported);
                return profile;
            }
        }
    }

    public sealed class WatcherShortcutLibrary
    {
        // Existing keyboard bindings stay in their original 5.1 settings fields.
        public WatcherShortcutProfile Additional = new WatcherShortcutProfile();
        public List<WatcherShortcutProfile> Profiles = new List<WatcherShortcutProfile>();
        public bool Migrated, SwitchDevices;
        public string KeyboardProfile = "", ControllerProfile = "";
        public WatcherShortcutLibrary Copy()
        {
            return new WatcherShortcutLibrary {
                Additional = Additional.Copy(), Profiles = Profiles.Select(p => p.Copy()).ToList(),
                Migrated = Migrated, SwitchDevices = SwitchDevices, KeyboardProfile = KeyboardProfile,
                ControllerProfile = ControllerProfile };
        }
    }

    // Only a fresh primary-button edge can arm a gesture. A lost modifier,
    // focus, controller or blocked context invalidates it until release.
    internal sealed class WatcherShortcutGesture
    {
        private bool armed, pressed;
        private float start, first = -1;
        internal bool Pending { get { return pressed || first >= 0; } }
        internal bool Poll(WatcherShortcutKey key, bool down, bool edge, int mods, float now, bool allowed)
        {
            if (!allowed || (down && mods != key.Modifiers))
            {
                armed = pressed = false; first = -1;
                return false;
            }
            if (first >= 0 && (now < first || now - first > .38f)) first = -1;
            if (!down) { armed = true; pressed = false; return false; }
            if (edge && armed)
            {
                armed = false;
                if (key.Double)
                {
                    if (first >= 0) { first = -1; return true; }
                    first = now; return false;
                }
                if (key.Hold == 0) return true;
                start = now; pressed = true;
            }
            if (!pressed || now - start < key.Hold * .001f) return false;
            pressed = false;
            return true;
        }
    }
}
