using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewIEMod
{
    internal enum TitleMenuCommand { None, Open, Up, Down, Left, Right, Accept, Back, PreviousTab, NextTab }
    internal enum OptionsPane { Toolbar, Categories, Content, Actions }

    internal sealed partial class TitleMenuFocus
    {
        private const float ScrollPadding = 8f;
        private static readonly Color FocusColor = new Color(1f, 0.83f, 0.43f, 1f);

        internal sealed class Entry
        {
            internal readonly string Label, Key, HelpKey;
            internal readonly OptionsPane Area;
            internal OptionsPane Pane { get { return Area == OptionsPane.Actions ? OptionsPane.Content : Area; } }
            internal readonly bool Selectable, Adjustable;
            internal Rect ScreenBounds;
            internal float LayoutTop;
            internal Entry(string label, string helpKey, OptionsPane pane, int occurrence, bool selectable, bool adjustable)
            {
                Label = label;
                HelpKey = helpKey ?? label;
                Key = "ie-mod:" + pane + ":" + label + ":" + occurrence;
                Area = pane;
                Selectable = selectable;
                Adjustable = adjustable;
            }
        }

        private readonly Dictionary<string, int> occurrences = new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly TitleOptionsTextEntry textEntry = new TitleOptionsTextEntry();
        private List<Entry> rows = new List<Entry>(), repaintRows = new List<Entry>();
        private readonly Rect[] viewports = new Rect[(int)OptionsPane.Actions + 1];
        private OptionsPane pane;
        private readonly List<Entry> repaintActions = new List<Entry>();
        private Entry hover, repaintHover;
        private TitleMenuCommand pending;
        private string pendingKey;
        private bool followFocus, resetScroll;

        internal bool ControllerMode { get; set; }
        internal bool NavigationActive { get; private set; }
        internal bool KeyboardEntry { get { return textEntry.NeedsPhysicalKeyboard; } }
        internal int Index { get; private set; }
        private Entry Selected { get { return Index >= 0 && Index < rows.Count ? rows[Index] : null; } }
        internal string Label { get { return Selected?.Label; } }
        internal string HelpLabel { get { return (NavigationActive ? Selected : hover)?.HelpKey; } }
        internal bool TextFocused
        {
            get { return (GUI.GetNameOfFocusedControl() ?? String.Empty).StartsWith("ie-mod:", StringComparison.Ordinal); }
        }

        internal void Reset()
        {
            adjustment = returnCategory = null;
            enterAfterRepaint = false;
            rows.Clear();
            repaintRows.Clear();
            Index = 0;
            pending = TitleMenuCommand.None;
            pendingKey = null;
            followFocus = false;
            resetScroll = false;
            textEntry.Clear();
            hover = repaintHover = null;
            NavigationActive = ControllerMode;
            Array.Clear(viewports, 0, viewports.Length);
        }

        internal void BeginPass()
        {
            occurrences.Clear();
            repaintActions.Clear();
            if (Event.current.type == EventType.Repaint)
            {
                repaintRows.Clear();
                repaintHover = null;
            }
        }

        internal void SetPane(OptionsPane value, Rect viewport)
        {
            pane = value;
            viewports[(int)value] = new Rect(GUIUtility.GUIToScreenPoint(viewport.position) / BepInExOptions.Scale, viewport.size);
        }

        internal void UsePointer()
        {
            EndAdjustment();
            NavigationActive = false;
            ClearPending();
        }

        internal void UseNavigation() { NavigationActive = true; }

        internal void FollowTextInput()
        {
            string key = GUI.GetNameOfFocusedControl();
            int index = rows.FindIndex(item => item.Key == key);
            if (index < 0) return;
            Index = index;
            NavigationActive = true;
        }

        internal Entry Control(string label, string helpKey = null, bool adjustable = false)
        {
            string identity = pane + ":" + label;
            int count;
            occurrences.TryGetValue(identity, out count);
            occurrences[identity] = count + 1;
            return new Entry(label, helpKey, pane, count, GUI.enabled, adjustable);
        }

        internal void Record(Entry entry)
        {
            if (Event.current.type == EventType.Repaint) Record(entry, GUILayoutUtility.GetLastRect());
        }

        internal void Record(Entry entry, Rect bounds)
        {
            if (Event.current.type != EventType.Repaint) return;
            entry.LayoutTop = bounds.y;
            entry.ScreenBounds = new Rect(GUIUtility.GUIToScreenPoint(bounds.position) / BepInExOptions.Scale, bounds.size);
            Vector2 pointer = GUIUtility.GUIToScreenPoint(Event.current.mousePosition) / BepInExOptions.Scale;
            if (entry.ScreenBounds.Contains(pointer) && viewports[(int)entry.Area].Contains(pointer))
                repaintHover = entry;
            if (!entry.Selectable) return;
            int index = repaintRows.Count;
            (entry.Area == OptionsPane.Actions ? repaintActions : repaintRows).Add(entry);
            if (NavigationActive && (entry.Key == SelectedKey() || SelectedKey() == null && index == Index))
                DrawFocus(bounds);
        }

        internal static bool StrongFocus;
        internal static int FocusPalette;
        private static void DrawFocus(Rect bounds)
        {
            if (bounds.width <= 4f || bounds.height <= 4f) return;
            Color color = GUI.color;
            try
            {
                float thickness = Mathf.Min(StrongFocus ? 4f : 2f, Mathf.Min(bounds.width, bounds.height)*.5f);
                GUI.color = FocusPalette==2 ? new Color(.34f,.71f,.91f,1f) :
                    FocusPalette==3 ? new Color(1f,.68f,.04f,1f) :
                    StrongFocus || FocusPalette==1 ? new Color(1f,1f,1f,1f) : FocusColor;
                GUI.DrawTexture(new Rect(bounds.x, bounds.y, bounds.width, thickness), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(bounds.x, bounds.yMax - thickness, bounds.width, thickness), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(bounds.x, bounds.y, thickness, bounds.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(bounds.xMax - thickness, bounds.y, thickness, bounds.height), Texture2D.whiteTexture);
            }
            finally { GUI.color = color; }
        }

        internal void EndPass()
        {
            if (Event.current.type != EventType.Repaint) return;
            bool wasRail = OnRail;
            bool wasAction = Selected?.Area == OptionsPane.Actions;
            int firstAction = repaintRows.Count;
            repaintRows.AddRange(repaintActions);
            string previousKey = SelectedKey();
            var previous = rows;
            rows = repaintRows;
            repaintRows = previous;
            int retained = previousKey == null ? -1 : rows.FindIndex(item => item.Key == previousKey);
            Index = retained >= 0 ? retained : Mathf.Clamp(Index, 0, Math.Max(0, rows.Count - 1));
            if (wasAction && retained < 0 && repaintActions.Count > 0) Index = firstAction;
            if (wasRail && retained < 0) SelectLabel(RailHeader);
            if (enterAfterRepaint)
            {
                enterAfterRepaint = false;
                SelectFirst(OptionsPane.Content);
            }
            if (!Adjusting) EndAdjustment();
            hover = repaintHover;
        }

        internal void Handle(TitleMenuCommand command)
        {
            if (rows.Count == 0 || command == TitleMenuCommand.None) return;
            NavigationActive = true;
            if (ControllerMode && NavigateController(command)) return;
            switch (command)
            {
                case TitleMenuCommand.Up:
                case TitleMenuCommand.Down:
                    Index = Mathf.Clamp(Index + (command == TitleMenuCommand.Up ? -1 : 1), 0, rows.Count - 1);
                    followFocus = true;
                    break;
                case TitleMenuCommand.Right:
                    if (Selected.Pane == OptionsPane.Categories)
                    {
                        SelectFirst(OptionsPane.Content);
                        return;
                    }
                    goto case TitleMenuCommand.Accept;
                case TitleMenuCommand.Left:
                    if (Selected.Pane == OptionsPane.Content && !Selected.Adjustable)
                    {
                        SelectFirst(OptionsPane.Categories);
                        return;
                    }
                    goto case TitleMenuCommand.Accept;
                case TitleMenuCommand.Accept:
                    pendingKey = SelectedKey();
                    pending = command;
                    followFocus = true;
                    break;
            }
        }

        private void SelectFirst(OptionsPane target)
        {
            int index = rows.FindIndex(item => item.Pane == target);
            if (index < 0) return;
            Index = index;
            followFocus = true;
        }

        internal void FocusReview()
        {
            int cancel = rows.FindIndex(item => item.Pane == OptionsPane.Content && item.Label == "Cancel");
            if (cancel >= 0) Index = cancel;
            followFocus = false; // Start at the summary even when the review spans several screens.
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
            if (!entry.Selectable || Event.current.type != EventType.Layout || pending != command || entry.Key != pendingKey) return false;
            ClearPending();
            return true;
        }

        internal int HorizontalStep(Entry entry)
        {
            if (Take(entry, TitleMenuCommand.Left)) return -1;
            if (Take(entry, TitleMenuCommand.Right)) return 1;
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

        internal void BeginText(Entry entry, string value) { textEntry.Begin(entry.Key, value, entry.Pane == OptionsPane.Categories && entry.Label == "menu.filter"); }
        internal void ResetScroll() { resetScroll = true; }

        internal Vector2 AdjustScroll(Vector2 position, OptionsPane target)
        {
            if (Event.current.type != EventType.Layout) return position;
            if (resetScroll && target == OptionsPane.Content)
            {
                resetScroll = false;
                return Vector2.zero;
            }
            if (OnRail) return position;
            Rect viewport = viewports[(int)target];
            if (followFocus && Selected?.Area == target && viewport.height > ScrollPadding * 2f)
            {
                followFocus = false;
                Rect focused = Selected.ScreenBounds;
                // Category buttons are direct children of the scroll view. Its local
                // row and scroll offsets share units even when GUI.matrix scales the panel.
                if (target == OptionsPane.Categories && BepInExOptions.Scale != 1f)
                    focused.y = viewport.y + Selected.LayoutTop - position.y;
                float top = viewport.yMin + ScrollPadding;
                float bottom = viewport.yMax - ScrollPadding;
                if (focused.yMin < top) position.y = Mathf.Max(0f, position.y - (top - focused.yMin));
                else if (focused.yMax > bottom) position.y += focused.yMax - bottom;
                if (target == OptionsPane.Content && viewport.width > ScrollPadding * 2f)
                {
                    float left = viewport.xMin + ScrollPadding;
                    float right = viewport.xMax - ScrollPadding;
                    if (focused.xMin < left) position.x = Mathf.Max(0f, position.x - (left - focused.xMin));
                    else if (focused.xMax > right && focused.width <= right - left)
                        position.x += focused.xMax - right;
                    else if (focused.xMin > right) position.x += focused.xMin - left;
                }
            }
            return position;
        }

        private string SelectedKey() { return Index >= 0 && Index < rows.Count ? rows[Index].Key : null; }
    }
}
