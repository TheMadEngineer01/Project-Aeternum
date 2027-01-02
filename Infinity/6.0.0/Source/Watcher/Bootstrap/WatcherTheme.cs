using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace NewIEMod
{
    // An owned skin, never a mutation of the game's GUI or another mod's styles.
    internal static class WatcherTheme
    {
        internal static readonly Color Ink = new Color32(9, 22, 35, 255);
        internal static readonly Color Panel = new Color32(22, 40, 57, 255);
        internal static readonly Color Gold = new Color32(222, 182, 103, 255);
        internal static readonly Color Ivory = new Color32(250, 241, 218, 255);
        private static readonly Color Line = new Color32(69, 88, 103, 255);
        private static readonly Color Teal = new Color32(99, 221, 200, 255);
        private static readonly Color Hover = new Color32(38, 61, 78, 255);
        private static readonly Color Bronze = new Color32(74, 62, 40, 255);
        private static readonly Dictionary<string, Texture2D> art = new Dictionary<string, Texture2D>();
        private static readonly List<Texture2D> owned = new List<Texture2D>();
        private static Font face, serif;
        private static GUISkin skin, origin;
        private static Texture2D button, press, selected, field, hover, highlight, row, thumb, track, accent;
        private static int size, spacing;
        private static bool dense;
        internal static float TextScale { get { return size * .01f; } }
        internal static float ContentWidth { get; set; }
        internal static GUIStyle Heading, Title, Subtitle, Page, Small, Help, Sidebar, Chosen, Framed, Primary, Symbol, Exit;

        private static Texture2D Flat(Color fill, Color edge, bool bar = false)
        {
            const int side = 12;
            var tex = new Texture2D(side, side, TextureFormat.RGBA32, false) {
                wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point, hideFlags = HideFlags.HideAndDontSave };
            owned.Add(tex);
            var pixels = new Color32[side * side];
            for (int y = 0; y < side; ++y)
                for (int x = 0; x < side; ++x)
                    pixels[y * side + x] = bar ? (x < 4 ? edge : fill) :
                        (x == 0 || y == 0 || x == side - 1 || y == side - 1 ? edge : fill);
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        private static Font FontIfAvailable(string[] families)
        {
            var installed = new HashSet<string>(Font.GetOSInstalledFontNames() ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
            foreach (string family in families)
            {
                if (!installed.Contains(family)) continue;
                var font = Font.CreateDynamicFontFromOSFont(family, 17);
                if (!font) continue;
                font.hideFlags = HideFlags.HideAndDontSave;
                return font;
            }
            return null;
        }

        private static void Palette()
        {
            if (button) return;
            button = Flat(Panel, Line);
            hover = Flat(Hover, Gold);
            press = Flat(Bronze, Gold);
            selected = Flat(new Color32(77, 65, 44, 255), Gold, true);
            field = Flat(new Color32(8, 19, 30, 255), Line);
            highlight = Flat(Teal, Ivory);
            row = Flat(new Color32(20, 37, 54, 170), new Color32(20, 37, 54, 170));
            track = Flat(Ink, Line);
            thumb = Flat(Gold, Ivory);
            accent = Flat(Gold, new Color32(253, 222, 160, 255));
            face = FontIfAvailable(new[] { "Segoe UI", "Arial" });
            serif = FontIfAvailable(new[] { "Georgia", "Cambria", "Times New Roman" });
        }

        private static GUIStyleState State(Texture2D texture, Color color)
        {
            return new GUIStyleState { background = texture, textColor = color };
        }

        private static GUIStyle Surface(GUIStyle basis, Texture2D normal, Texture2D over, Texture2D down, Texture2D on)
        {
            return new GUIStyle(basis) {
                normal = State(normal, Ivory), hover = State(over, Ivory), active = State(down, Ivory),
                focused = State(over, Ivory), onNormal = State(on, Ivory), onHover = State(on, Ivory),
                onActive = State(down, Ivory), onFocused = State(on, Ivory),
                border = new RectOffset(4, 4, 4, 4), overflow = new RectOffset(),
                contentOffset = basis.contentOffset
            };
        }

        private static GUIStyle Type(GUIStyle basis, Font font, float points, FontStyle style = FontStyle.Normal)
        {
            return new GUIStyle(basis) {
                font = font, fontStyle = style, fontSize = Math.Max(11, Mathf.RoundToInt(points * TextScale)),
                fixedWidth = 0, fixedHeight = 0, wordWrap = true, alignment = TextAnchor.MiddleLeft,
                padding = new RectOffset(3, 3, 2, 2), margin = new RectOffset(2, 2, 2+spacing, 2+spacing),
                // Unity 2019 clips the descenders on Windows dynamic fonts.
                contentOffset = face && font == face ? new Vector2(0, -Mathf.Round(points * TextScale * .2f)) : Vector2.zero,
                clipping = TextClipping.Clip, richText = false
            };
        }

        internal static GUISkin Get(GUISkin source, int percent, bool compact, int rowSpacing=0)
        {
            int gap=Math.Max(0,Math.Min(12,rowSpacing));
            if (skin && source == origin && size == percent && compact == dense && gap==spacing) return skin;
            spacing=gap;
            Palette();
            if (skin) Object.Destroy(skin);
            origin = source;
            size = percent;
            dense = compact;
            skin = Object.Instantiate(source);
            skin.hideFlags = HideFlags.HideAndDontSave;
            bool korean = Loc.Language.StartsWith("ko", StringComparison.OrdinalIgnoreCase);
            Font body = korean || !face ? source.font : face;
            Font display = korean || !serif ? body : serif;
            int pad = compact ? 3 : 5;
            float text = compact ? 15 : 16;
            skin.font = body;
            var label = Type(Surface(source.label, null, null, null, null), body, text);
            label.border = new RectOffset();
            skin.label = label;
            var btn = Type(Surface(source.button, button, hover, press, press), body, text);
            btn.padding = new RectOffset(8, 8, pad, pad);
            btn.margin = new RectOffset(2, 2, 3+spacing, 3+spacing);
            btn.alignment = TextAnchor.MiddleCenter;
            skin.button = btn;
            var box = Type(Surface(source.box, field, field, field, field), body, text);
            box.padding = new RectOffset(9, 9, 7, 7);
            skin.box = box;
            var toggle = Type(Surface(source.toggle, null, row, row, null), body, text);
            toggle.padding = new RectOffset(43, 4, pad, pad);
            toggle.stretchWidth = true;
            skin.toggle = toggle;
            var edit = Type(Surface(source.textField, field, hover, field, hover), body, text);
            edit.wordWrap = false;
            edit.padding = new RectOffset(8, 8, pad, pad);
            skin.textField = edit;
            skin.textArea = new GUIStyle(edit) { wordWrap = true, alignment = TextAnchor.UpperLeft };
            skin.settings.cursorColor = Ivory;
            skin.settings.selectionColor = new Color(.18f,.45f,.51f,.85f);
            skin.horizontalSlider = Surface(source.horizontalSlider, track, track, track, track);
            skin.horizontalSlider.fixedHeight = 24f;
            skin.horizontalSlider.padding = new RectOffset(2, 2, 4, 4);
            skin.horizontalSlider.margin = new RectOffset(4, 4, 4+spacing, 4+spacing);
            skin.horizontalSliderThumb = Surface(source.horizontalSliderThumb, thumb, accent, highlight, thumb);
            skin.horizontalSliderThumb.fixedWidth = 15;
            skin.horizontalSliderThumb.fixedHeight = 16;
            skin.verticalScrollbar = Surface(source.verticalScrollbar, field, field, field, field);
            skin.verticalScrollbar.fixedWidth = 13;
            skin.verticalScrollbar.padding = new RectOffset(2, 2, 2, 2);
            skin.verticalScrollbarThumb = Surface(source.verticalScrollbarThumb, hover, press, thumb, hover);
            skin.verticalScrollbarThumb.fixedWidth = 9;
            skin.verticalScrollbarUpButton = new GUIStyle(GUIStyle.none);
            skin.verticalScrollbarDownButton = new GUIStyle(GUIStyle.none);
            skin.horizontalScrollbar = Surface(source.horizontalScrollbar, field, field, field, field);
            skin.horizontalScrollbar.fixedHeight = 13;
            skin.horizontalScrollbar.padding = new RectOffset(2, 2, 2, 2);
            skin.horizontalScrollbarThumb = Surface(source.horizontalScrollbarThumb, hover, press, thumb, hover);
            skin.horizontalScrollbarThumb.fixedHeight = 9;
            skin.horizontalScrollbarLeftButton = new GUIStyle(GUIStyle.none);
            skin.horizontalScrollbarRightButton = new GUIStyle(GUIStyle.none);
            Heading = Type(label, display, compact ? 19 : 22, FontStyle.Bold);
            Page = Type(label, display, compact ? 23 : 29, FontStyle.Bold);
            Title = Type(label, display, compact ? 22 : 29, FontStyle.Bold);
            Subtitle = Type(label, display, compact ? 15 : 19, FontStyle.Italic);
            Small = Type(label, body, 13);
            Small.normal.textColor = new Color32(200, 206, 205, 255);
            Help = Type(label, body, compact ? 14 : 16);
            Help.alignment = TextAnchor.UpperLeft;
            Sidebar = Surface(btn, row, hover, press, selected);
            Sidebar.alignment = TextAnchor.MiddleLeft;
            Sidebar.padding = new RectOffset(compact ? 9 : 15, 5, 2, 2);
            Sidebar.margin = new RectOffset(0, 0, 0, 1+spacing);
            Chosen = new GUIStyle(Sidebar) { normal = State(selected, Ivory), hover = State(press, Ivory) };
            Framed = Surface(btn, FlatFrame(), hover, press, press);
            Framed.fontSize = Math.Max(12, Mathf.RoundToInt(15 * TextScale));
            Primary = Surface(btn, accent, thumb, press, press);
            Primary.normal.textColor = Primary.hover.textColor = Ink;
            Symbol = Surface(btn, null, hover, press, null);
            Symbol.padding = new RectOffset();
            Exit = new GUIStyle(Symbol) { fontSize = 26, contentOffset = face && body == face ? new Vector2(0, -6) : Vector2.zero, hover = State(press, new Color32(255, 147, 128, 255)) };
            return skin;
        }

        private static Texture2D frame;
        private static Texture2D FlatFrame() { return frame ? frame : frame = Flat(Ink, Gold); }

        private static Texture2D Asset(string name)
        {
            Texture2D texture;
            if (art.TryGetValue(name, out texture)) return texture;
            using (var stream = typeof(WatcherTheme).Assembly.GetManifestResourceStream("NewIEMod.Art." + name + ".png"))
            {
                if (stream == null || stream.Length > 4194304) throw new InvalidDataException("Missing artwork: " + name);
                var buffer = new byte[stream.Length];
                int read = 0;
                while (read < buffer.Length)
                {
                    int n = stream.Read(buffer, read, buffer.Length - read);
                    if (n == 0) throw new EndOfStreamException();
                    read += n;
                }
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) {
                    name = "Watcher " + name, hideFlags = HideFlags.HideAndDontSave,
                    filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
                owned.Add(texture);
                if (!ImageConversion.LoadImage(texture, buffer, true)) throw new InvalidDataException("Invalid artwork: " + name);
            }
            art.Add(name, texture);
            return texture;
        }

        internal static void DrawIcon(Rect rect, string name)
        {
            if (Event.current.type == EventType.Repaint)
                GUI.DrawTexture(rect, Asset(name), ScaleMode.ScaleToFit, true);
        }

        internal static void DrawKeep(Rect rect) { DrawIcon(rect, "CaedNua"); }

        internal static void Corners(float w, float h, float side)
        {
            var leaf = Asset("Corner");
            for (int i = 0; i < 4; i++)
            {
                bool right = (i & 1) != 0, bottom = i > 1;
                GUI.DrawTextureWithTexCoords(new Rect(right ? w - side - 5 : 5, bottom ? h - side - 5 : 5, side, side),
                    leaf, new Rect(right ? 1 : 0, bottom ? 1 : 0, right ? -1 : 1, bottom ? -1 : 1));
            }
        }

        internal static void Fill(Rect r, Color color)
        {
            if (Event.current.type != EventType.Repaint || r.width <= 0 || r.height <= 0) return;
            var previous = GUI.color;
            try { GUI.color = color; GUI.DrawTexture(r, Texture2D.whiteTexture); }
            finally { GUI.color = previous; }
        }

        internal static void Border(Rect r, Color c, float weight = 1)
        {
            Fill(new Rect(r.x, r.y, r.width, weight), c);
            Fill(new Rect(r.x, r.yMax - weight, r.width, weight), c);
            Fill(new Rect(r.x, r.y, weight, r.height), c);
            Fill(new Rect(r.xMax - weight, r.y, weight, r.height), c);
        }

        internal static void DrawToggle(Rect r, bool on)
        {
            var trackRect = new Rect(r.x + 4, Mathf.Floor(r.center.y) - 8, 31, 16);
            Fill(trackRect, on ? (Color)new Color32(22, 92, 89, 255) : Ink);
            Border(trackRect, on ? Teal : (r.Contains(Event.current.mousePosition) ? Gold : Line));
            Fill(new Rect(trackRect.x + (on ? 18 : 3), trackRect.y + 3, 10, 10), on ? Teal : Ivory);
        }

        internal static void Release()
        {
            if (skin) Object.Destroy(skin);
            skin = origin = null;
            if (face) Object.Destroy(face);
            if (serif) Object.Destroy(serif);
            face = serif = null;
            foreach (var tex in owned) if (tex) Object.Destroy(tex);
            owned.Clear();
            art.Clear();
            frame = button = press = hover = field = selected = thumb = highlight = track = row = accent = null;
            Heading = Title = Subtitle = Page = Small = Help = Sidebar = Chosen = Framed = Primary = Symbol = Exit = null;
        }
    }
}
