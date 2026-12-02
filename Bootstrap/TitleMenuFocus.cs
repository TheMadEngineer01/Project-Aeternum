using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewIEMod
{
    internal enum TitleMenuCommand { None, Open, Up, Down, Left, Right, Accept, Back, PreviousTab, NextTab }

    internal sealed class TitleMenuFocus
    {
        internal const string TabLabel = "Settings tabs";
        private const float ScrollPadding = 8f;
        private static readonly Color FocusColor = new Color(1f, 0.83f, 0.43f, 1f);

        internal sealed class Entry
        {
            internal readonly string Label, Key;
            internal Rect ScreenBounds;
            internal Entry(string label, int occurrence)
            {
                Label = label;
                Key = "ie-mod:" + label + ":" + occurrence;
            }
        }

        private readonly Dictionary<string, int> occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly TitleOptionsTextEntry textEntry = new TitleOptionsTextEntry();
        private List<Entry> rows = new List<Entry>(), repaintRows = new List<Entry>();
        private Rect viewport;
        private TitleMenuCommand pending;
        private string pendingKey;
        private bool followFocus, resetScroll;

        internal bool ControllerMode { get; set; }
        internal bool KeyboardEntry { get { return textEntry.NeedsPhysicalKeyboard; } }
        internal int Index { get; private set; }
        internal string Label { get { return Index >= 0 && Index < rows.Count ? rows[Index].Label : null; } }

        internal void Reset()
        {
            rows.Clear();
            repaintRows.Clear();
            Index = 0;
            pending = TitleMenuCommand.None;
            pendingKey = null;
            followFocus = false;
            resetScroll = false;
            textEntry.Clear();
            viewport = default(Rect);
        }

        internal void BeginPass()
        {
            occurrences.Clear();
            if (Event.current.type == EventType.Repaint) repaintRows.Clear();
        }

        internal Entry Control(string label)
        {
            if (!GUI.enabled) return null;
            int count;
            occurrences.TryGetValue(label, out count);
            occurrences[label] = count + 1;
            return new Entry(label, count);
        }

        internal void Record(Entry entry)
        {
            if (Event.current.type != EventType.Repaint) return;
            Rect bounds = GUILayoutUtility.GetLastRect();
            entry.ScreenBounds = new Rect(GUIUtility.GUIToScreenPoint(bounds.position), bounds.size);
            int index = repaintRows.Count;
            repaintRows.Add(entry);
            if (ControllerMode && (entry.Key == SelectedKey() || SelectedKey() == null && index == Index))
                DrawFocus(bounds);
        }

        private static void DrawFocus(Rect bounds)
        {
            if (bounds.width <= 4f || bounds.height <= 4f) return;
            Color color = GUI.color;
            try
            {
                const float thickness = 2f;
                GUI.color = FocusColor;
                GUI.DrawTexture(new Rect(bounds.x, bounds.y, bounds.width, thickness), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(bounds.x, bounds.yMax - thickness, bounds.width, thickness), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(bounds.x, bounds.y, thickness, bounds.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(bounds.xMax - thickness, bounds.y, thickness, bounds.height), Texture2D.whiteTexture);
            }
            finally { GUI.color = color; }
        }

        internal void EndPass(Rect scrollViewport)
        {
            if (Event.current.type != EventType.Repaint) return;
            viewport = new Rect(GUIUtility.GUIToScreenPoint(scrollViewport.position), scrollViewport.size);
            string previousKey = SelectedKey();
            var previous = rows;
            rows = repaintRows;
            repaintRows = previous;
            int retained = previousKey == null ? -1 : rows.FindIndex(item => item.Key == previousKey);
            Index = retained >= 0 ? retained : Mathf.Clamp(Index, 0, Math.Max(0, rows.Count - 1));
        }

        internal void Handle(TitleMenuCommand command)
        {
            if (rows.Count == 0 || command == TitleMenuCommand.None) return;
            switch (command)
            {
                case TitleMenuCommand.Up:
                case TitleMenuCommand.Down:
                    Index = Mathf.Clamp(Index + (command == TitleMenuCommand.Up ? -1 : 1), 0, rows.Count - 1);
                    followFocus = true;
                    break;
                case TitleMenuCommand.PreviousTab:
                case TitleMenuCommand.NextTab:
                    int tabIndex = rows.FindIndex(item => item.Label == TabLabel);
                    if (tabIndex < 0) return;
                    Index = tabIndex;
                    pendingKey = SelectedKey();
                    pending = command;
                    ResetScroll();
                    break;
                case TitleMenuCommand.Accept:
                case TitleMenuCommand.Left:
                case TitleMenuCommand.Right:
                    pendingKey = SelectedKey();
                    pending = command;
                    followFocus = true;
                    break;
            }
        }

        internal void SelectLabel(string label)
        {
            int index = rows.FindIndex(item => item.Label == label);
            if (index < 0) return;
            Index = index;
            followFocus = true;
        }

        internal bool Take(Entry entry, TitleMenuCommand command)
        {
            if (Event.current.type != EventType.Layout || pending != command || entry.Key != pendingKey) return false;
            ClearPending();
            return true;
        }

        internal int HorizontalStep(Entry entry, bool tabs)
        {
            if (Take(entry, TitleMenuCommand.Left) || tabs && Take(entry, TitleMenuCommand.PreviousTab)) return -1;
            if (Take(entry, TitleMenuCommand.Right) || tabs && Take(entry, TitleMenuCommand.NextTab)) return 1;
            return 0;
        }

        internal void ClearPending()
        {
            pending = TitleMenuCommand.None;
            pendingKey = null;
        }

        internal string ReadText(Entry entry, string value)
        {
            return Event.current.type == EventType.Layout ? textEntry.Read(entry.Key, value) : value;
        }

        internal void BeginText(Entry entry, string value) { textEntry.Begin(entry.Key, value); }
        internal void ResetScroll() { resetScroll = true; }

        internal Vector2 AdjustScroll(Vector2 position)
        {
            if (Event.current.type != EventType.Layout) return position;
            if (resetScroll)
            {
                resetScroll = false;
                followFocus = false;
                position.y = 0f;
            }
            else if (followFocus && rows.Count != 0 && viewport.height > ScrollPadding * 2f)
            {
                followFocus = false;
                Rect focused = rows[Index].ScreenBounds;
                float top = viewport.yMin + ScrollPadding;
                float bottom = viewport.yMax - ScrollPadding;
                if (focused.yMin < top) position.y = Mathf.Max(0f, position.y - (top - focused.yMin));
                else if (focused.yMax > bottom) position.y += focused.yMax - bottom;
            }
            return position;
        }

        private string SelectedKey() { return Index >= 0 && Index < rows.Count ? rows[Index].Key : null; }
    }
}
