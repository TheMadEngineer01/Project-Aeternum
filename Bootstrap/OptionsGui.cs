using UnityEngine;

namespace NewIEMod
{
    // BepInEx tracks focus and help for these existing controls inside its options window.
    internal static class OptionsGui
    {
#if BEPINEX
        internal static TitleMenuFocus Focus { get; set; }
#endif

        internal static bool Button(string label, params GUILayoutOption[] options)
        {
            return ChoiceButton(label, label, options);
        }

        internal static bool ChoiceButton(string label, string focusLabel, params GUILayoutOption[] options)
        {
            return ChoiceButton(label, focusLabel, focusLabel, options);
        }

        internal static bool ChoiceButton(string label, string focusLabel, string helpKey, params GUILayoutOption[] options)
        {
            return StyledButton(label, focusLabel, helpKey, GUI.skin.button, options);
        }

        internal static bool StyledButton(string label, string focusLabel, string helpKey, GUIStyle style, params GUILayoutOption[] options)
        {
#if BEPINEX
            var control = Focus?.Control(focusLabel, helpKey);
#endif
            bool clicked = GUILayout.Button(Loc.Text(label), style, options);
#if BEPINEX
            if (control != null)
            {
                Focus.Record(control);
                if (Focus.Take(control, TitleMenuCommand.Accept)) { GUI.changed = true; return true; }
            }
#endif
            return clicked;
        }

        internal static bool Toggle(bool value, string label, params GUILayoutOption[] options)
        {
#if BEPINEX
            var control = Focus?.Control(label);
#endif
            bool result = GUILayout.Toggle(value, Loc.Text(label), options);
#if BEPINEX
            if (control != null && Event.current.type == EventType.Repaint)
                WatcherTheme.DrawToggle(GUILayoutUtility.GetLastRect(), result);
            if (control != null)
            {
                Focus.Record(control);
                if (Focus.Take(control, TitleMenuCommand.Accept)) { GUI.changed = true; return !value; }
            }
#endif
            return result;
        }

        internal static int Tabs(int value, string[] choices, int columns, params GUILayoutOption[] options)
        {
            return GUILayout.SelectionGrid(value, Loc.Choices(choices), columns, options);
        }

        internal static int SelectionGrid(int value, string[] choices, int columns, params GUILayoutOption[] options)
        {
            return SelectionGrid(choices.Length == 0 ? "Choice" : "Choice: " + choices[0], value, choices, columns, options);
        }

        internal static int SelectionGrid(string key, int value, string[] choices, int columns, params GUILayoutOption[] options)
        {
#if BEPINEX
            var control = choices.Length == 0 ? null : Focus?.Control(key, adjustable: true);
            if (control != null)
            {
                int step = Focus.HorizontalStep(control);
                if (step != 0)
                {
                    int next = Mathf.Clamp(value + step, 0, choices.Length - 1);
                    if (next != value)
                    {
                        value = next;
                        GUI.changed = true;
                    }
                }
            }
#endif
            int result = GUILayout.SelectionGrid(value, Loc.Choices(choices), columns, options);
#if BEPINEX
            if (control != null) Focus.Record(control);
#endif
            return result;
        }

        internal static float HorizontalSlider(float value, float minimum, float maximum, params GUILayoutOption[] options)
        {
            return HorizontalSlider("Slider", value, minimum, maximum, options);
        }

        internal static float HorizontalSlider(string key, float value, float minimum, float maximum, params GUILayoutOption[] options)
        {
            float step = (maximum - minimum) / 100f;
            if (minimum == Mathf.Round(minimum) && maximum == Mathf.Round(maximum) && maximum - minimum >= 3f)
                step = Mathf.Max(1f, step);
            return SteppedSlider(key, value, minimum, maximum, step, options);
        }

        internal static float SteppedSlider(string key, float value, float minimum, float maximum, float step, params GUILayoutOption[] options)
        {
#if BEPINEX
            var control = Focus?.Control(key, adjustable: true);
            if (control != null)
            {
                int direction = Focus.HorizontalStep(control);
                if (direction != 0)
                {
                    float next = Mathf.Clamp(value + direction * step, minimum, maximum);
                    if (next != value) { value = next; GUI.changed = true; }
                }
            }
#endif
            float result = GUILayout.HorizontalSlider(value, minimum, maximum, options);
#if BEPINEX
            if (control != null) Focus.Record(control);
#endif
            return result;
        }

        internal static string PathField(string key, string value, params GUILayoutOption[] options)
        {
#if BEPINEX
            var control = Focus?.Control(key);
            if (control != null)
            {
                value = Focus.ReadText(control, value);
                GUI.SetNextControlName(control.Key);
            }
#endif
            string result = GUILayout.TextField(value, options);
#if BEPINEX
            if (control != null)
            {
                Focus.Record(control);
                if (Focus.Take(control, TitleMenuCommand.Accept))
                {
                    GUI.FocusControl(control.Key);
                    if (Focus.ControllerMode) Focus.BeginText(control, result);
                }
            }
#endif
            return result;
        }

        internal static Vector2 BeginScrollView(Vector2 position, params GUILayoutOption[] options)
        {
#if BEPINEX
            // One viewport lets focus scroll to any setting. The older host keeps its own nested scroll.
            if (Focus != null) return position;
#endif
            return GUILayout.BeginScrollView(position, options);
        }

        internal static void EndScrollView()
        {
#if BEPINEX
            if (Focus != null) return;
#endif
            GUILayout.EndScrollView();
        }
    }
}
