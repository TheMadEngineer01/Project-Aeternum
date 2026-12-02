using System;
using UnityEngine;

namespace NewIEMod
{
    [Serializable]
    public sealed class KeyBinding
    {
        // These two field names and types preserve the settings serialized by version 1.0.
        public KeyCode keyCode;
        public byte modifiers;

        public void Change(KeyCode key, byte requiredModifiers)
        {
            keyCode = key;
            modifiers = requiredModifiers;
        }

        public bool Pressed()
        {
            return IsKeyboardKey(keyCode) && modifiers == CurrentModifiers() && Input.GetKey(keyCode);
        }

        internal static bool IsKeyboardKey(KeyCode key)
        {
            return key > KeyCode.None && key < KeyCode.Mouse0 && key != KeyCode.LeftControl && key != KeyCode.RightControl
                && key != KeyCode.LeftShift && key != KeyCode.RightShift && key != KeyCode.LeftAlt && key != KeyCode.RightAlt
                && key != KeyCode.AltGr;
        }

        internal static byte CurrentModifiers()
        {
            int keys = 0;
            if (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) keys |= 1;
            if (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) keys |= 2;
            if (Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt)) keys |= 4;
            return (byte)keys;
        }

        public override string ToString()
        {
            if (keyCode == KeyCode.None) return "Unassigned";
            return ((modifiers & 1) == 0 ? "" : "Ctrl+")
                + ((modifiers & 2) == 0 ? "" : "Shift+")
                + ((modifiers & 4) == 0 ? "" : "Alt+") + keyCode;
        }
    }
}
