using UnityEngine;

namespace NewIEMod
{
    // The original controls still draw and handle mouse input. Only the BepInEx
    // title-window scope supplies an additional controller action.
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
#if BEPINEX
            var control = Focus?.Control(focusLabel);
#endif
            bool clicked = GUILayout.Button(label, options);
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
            bool result = GUILayout.Toggle(value, label, options);
#if BEPINEX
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
            return Grid(value, choices, columns, true, options);
        }

        internal static int SelectionGrid(int value, string[] choices, int columns, params GUILayoutOption[] options)
        {
            return Grid(value, choices, columns, false, options);
        }

        private static int Grid(int value, string[] choices, int columns, bool tabs, GUILayoutOption[] options)
        {
#if BEPINEX
            var control = choices.Length == 0 ? null : Focus?.Control(tabs ? TitleMenuFocus.TabLabel : "Choice: " + choices[0]);
            if (control != null)
            {
                int step = Focus.HorizontalStep(control, tabs);
                if (step != 0)
                {
                    int next = tabs ? (value + step + choices.Length) % choices.Length
                        : Mathf.Clamp(value + step, 0, choices.Length - 1);
                    if (next != value)
                    {
                        value = next;
                        GUI.changed = true;
                        if (tabs) Focus.ResetScroll();
                    }
                }
            }
#endif
            int result = GUILayout.SelectionGrid(value, choices, columns, options);
#if BEPINEX
            if (control != null)
            {
                Focus.Record(control);
                if (tabs && result != value) Focus.ResetScroll();
            }
#endif
            return result;
        }

        internal static float HorizontalSlider(float value, float minimum, float maximum, params GUILayoutOption[] options)
        {
#if BEPINEX
            var control = Focus?.Control("Slider");
            if (control != null)
            {
                int direction = Focus.HorizontalStep(control, false);
                if (direction != 0)
                {
                    float step = (maximum - minimum) / 100f;
                    if (minimum == Mathf.Round(minimum) && maximum == Mathf.Round(maximum) && maximum - minimum >= 3f)
                        step = Mathf.Max(1f, step);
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
                    Focus.BeginText(control, result);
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
