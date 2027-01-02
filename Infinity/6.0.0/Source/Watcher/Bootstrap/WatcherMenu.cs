using System;
using System.IO;
using System.Xml;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    // Independent of Settings.xml so a bad shortcut never locks out the settings panel.
    internal static class WatcherMenu
    {
        const string FileName = "MenuKey.xml";
        static EditableXmlFile file;
        static KeyBinding custom;
        static string message;
        static int frame = -1;
        internal static KeyBinding Default(bool overlay)
        {
            return new KeyBinding { keyCode = overlay ? KeyCode.F11 : KeyCode.F10, modifiers = 1 };
        }
        private static readonly KeyBinding normal = Default(false), coexistence = Default(true);
        internal static KeyBinding Active { get { return custom ?? (Compatibility.UsesUmmCoexistence ? coexistence : normal); } }
        private static bool InfinityKey(KeyBinding key)
        {
            if (key == null) return false;
            if (key.modifiers == 3 && key.keyCode == KeyCode.Home) return true;
            if (key.modifiers == 1 && key.keyCode == KeyCode.F7)
                return InfinityToolkit.Hub.PrimaryShortcut == "Ctrl + F7";
            if (key.modifiers != 3 || (key.keyCode != KeyCode.I && key.keyCode != KeyCode.U &&
                key.keyCode != KeyCode.Y)) return false;
            return InfinityToolkit.Hub.PrimaryShortcut == "Ctrl + Shift + " + key.keyCode;
        }
        internal static bool Reserved(KeyBinding test)
        {
            var current = Active;
            return InfinityKey(test) || (test != null && test.keyCode == current.keyCode && test.modifiers == current.modifiers);
        }
        internal static void Session(KeyBinding key)
        {
            custom = key.keyCode == KeyCode.None ? null : key;
            message = null;
            frame = Time.frameCount;
        }
        internal static bool Pressed()
        {
            var binding = Active;
            if (WatcherShortcuts.Suppress || InfinityKey(binding) || Time.frameCount == frame || !Input.GetKeyDown(binding.keyCode)
                || Input.GetKey(KeyCode.LeftWindows) || Input.GetKey(KeyCode.RightWindows) || Input.GetKey(KeyCode.AltGr)
                || KeyBinding.CurrentModifiers() != binding.modifiers) return false;
            frame = Time.frameCount;
            return true;
        }
        internal static bool Allowed(KeyBinding proposed, bool overlay)
        {
            if (InfinityKey(proposed) || proposed == null || !Enum.IsDefined(typeof(KeyCode), proposed.keyCode)
                || !KeyBinding.IsKeyboardKey(proposed.keyCode) || proposed.modifiers > 7) return false;
            switch (proposed.keyCode)
            {
                case KeyCode.Escape: case KeyCode.Return: case KeyCode.KeypadEnter: case KeyCode.Tab:
                case KeyCode.UpArrow: case KeyCode.DownArrow: case KeyCode.LeftArrow: case KeyCode.RightArrow:
                case KeyCode.Backspace: case KeyCode.Delete: case KeyCode.Space:
                case KeyCode.LeftWindows: case KeyCode.RightWindows: case KeyCode.LeftCommand: case KeyCode.RightCommand:
                    return false;
                case KeyCode.F4: if ((proposed.modifiers & 4) != 0) return false; break;
                case KeyCode.F10: if (overlay && proposed.modifiers == 1) return false; break;
            }
            return true;
        }
        internal static KeyBinding Parse(byte[] data)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = 1024, IgnoreComments = true, IgnoreWhitespace = true };
            using (var stream = new MemoryStream(data, false))
            using (var xml = XmlReader.Create(stream, settings))
            {
                KeyCode key;
                byte mods;
                if (xml.MoveToContent() != XmlNodeType.Element || xml.Name != "MenuKey" || !xml.IsEmptyElement ||
                    xml.AttributeCount != 2 || !Enum.TryParse(xml.GetAttribute("key"), true, out key)
                    || !String.Equals(key.ToString(), xml.GetAttribute("key"), StringComparison.OrdinalIgnoreCase)
                    || !Byte.TryParse(xml.GetAttribute("modifiers"), out mods) || mods > 7 || xml.Read())
                    throw new InvalidDataException(FileName);
                return new KeyBinding {keyCode = key, modifiers = mods};
            }
        }
        static bool Safe(KeyBinding binding)
        {
            if (!Allowed(binding, Compatibility.UsesUmmCoexistence) || WatcherExploration.Reserved(binding)) return false;
            if (Reserved(binding)) return true;
            var keys = ModMain.Preferences?.Shortcuts?.Bindings() ?? new KeyBinding[0];
            return ShortcutFeatures.Conflict(binding, keys, -1) == null;
        }
        internal static void Initialize(string root)
        {
            file = null; custom = null; frame = -1; message = null;
            try
            {
                var config = new EditableXmlFile(root, FileName, 1024);
                var snapshot = config.Read();
                file = config;
                if (snapshot == null) return;
                var binding = Parse(snapshot);
                if (!Safe(binding)) throw new InvalidDataException(FileName);
                custom = binding;
            }
            catch (Exception ex)
            {
                message = "Invalid menu shortcut. The default is active.";
                ModMain.FeatureError("MenuKey.xml fallback", ex);
            }
        }
        static void Change(KeyBinding binding)
        {
            try
            {
                if (file == null) throw new IOException(FileName);
                if (binding.keyCode == KeyCode.None)
                {
                    file.Delete();
                    custom = null;
                }
                else
                {
                    if (!Safe(binding)) { message = "Choose another key. This binding is reserved or in use."; return; }
                    file.Write(stream => {
                        using (var xml = XmlWriter.Create(stream, new XmlWriterSettings {OmitXmlDeclaration=true}))
                        {
                            xml.WriteStartElement("MenuKey");
                            xml.WriteAttributeString("key", binding.keyCode.ToString());
                            xml.WriteAttributeString("modifiers", binding.modifiers.ToString(System.Globalization.CultureInfo.InvariantCulture));
                            xml.WriteEndElement();
                        }
                    });
                    custom = binding;
                }
                frame = Time.frameCount;
                message = "Menu shortcut saved.";
            }
            catch (Exception ex)
            {
                message = "Could not save the shortcut. Check MenuKey.xml and restart.";
                ModMain.FeatureError("MenuKey.xml write", ex);
            }
        }
        internal static void Draw()
        {
            const string label = "Open toolkit menu";
            GUILayout.BeginHorizontal();
            GUILayout.Label(Loc.Text(label));
            BepInExOptions.DrawBinding(Active, label, Change);
            GUILayout.EndHorizontal();
            if (OptionsGui.Button("Reset menu shortcut")) Change(new KeyBinding());
            if (message != null) GUILayout.Label(Loc.Text(message));
        }
    }
}
