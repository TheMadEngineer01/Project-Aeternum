using System;

namespace NewIEMod.Core
{
    // A blocked gesture must be released before it can become a gameplay command.
    public sealed class ShortcutLatch
    {
        private bool[] previous;
        private bool armed;
        public void Reset() { previous = null; armed = false; }
        public int Poll(bool eligible, bool[] pressed)
        {
            if (pressed == null) throw new ArgumentNullException("pressed");
            if (previous == null || previous.Length != pressed.Length) { previous = new bool[pressed.Length]; armed = false; }
            int edge = -1, count = 0;
            bool any = false;
            for (int index = 0; index < pressed.Length; index++)
            {
                any |= pressed[index];
                if (pressed[index] && !previous[index]) { edge = index; count++; }
                previous[index] = pressed[index];
            }
            if (!eligible) { armed = false; return -1; }
            if (!armed) { if (!any) armed = true; return -1; }
            return count == 1 ? edge : -1;
        }
        public static bool ContextAllows(bool active, bool focused, bool worldLoaded, bool loading, bool cutscene,
            bool nativeInputAvailable, bool nativeInputBlocked, bool textFocused, bool managerOpened)
        {
            return active && focused && worldLoaded && !loading && !cutscene && nativeInputAvailable
                && !nativeInputBlocked && !textFocused && !managerOpened;
        }
    }
}
