#if INFINITY_UMM
using System;
using System.Collections.Generic;
using UnityEngine;

namespace NewIEMod
{
    internal sealed class ModLanguagePresentation : IDisposable
    {
        private static readonly string[] HangulFontFamilies = { "Malgun Gothic", "Gulim", "Batang" };

        private Font hangulFont;
        private bool lookedForHangulFont;
        private GUISkin baseSkin;
        private GUISkin hangulSkin;

        internal static string NativeLocale
        {
            get
            {
                // This is the committed text language used by the game's string tables.
                string folder = StringTableManager.CurrentLanguage?.Folder;
                if (String.IsNullOrEmpty(folder)) return "en";
                return String.Equals(folder, "es", StringComparison.OrdinalIgnoreCase) ? "es-ES" : folder;
            }
        }

        internal bool CanRender(string locale)
        {
            return !NeedsHangul(locale) || GetHangulFont();
        }

        internal GUISkin GetSkin(GUISkin ordinarySkin, string locale)
        {
            if (!NeedsHangul(locale) || !ordinarySkin) return ordinarySkin;
            var font = GetHangulFont();
            if (!font) return ordinarySkin;
            if (baseSkin == ordinarySkin && hangulSkin) return hangulSkin;

            if (hangulSkin) UnityEngine.Object.Destroy(hangulSkin);
            var skin = UnityEngine.Object.Instantiate(ordinarySkin);
            skin.hideFlags = HideFlags.HideAndDontSave;
            skin.font = font;
            skin.box = new GUIStyle(skin.box) { font = font };
            skin.button = new GUIStyle(skin.button) { font = font };
            skin.label = new GUIStyle(skin.label) { font = font };
            skin.textArea = new GUIStyle(skin.textArea) { font = font };
            skin.textField = new GUIStyle(skin.textField) { font = font };
            skin.toggle = new GUIStyle(skin.toggle) { font = font };
            skin.window = new GUIStyle(skin.window) { font = font };
            baseSkin = ordinarySkin;
            hangulSkin = skin;
            return skin;
        }

#if BEPINEX
        private GUISkin scaled, scaleSource;
        private int textScale;
        internal GUISkin ScaleText(GUISkin source, int percent)
        {
            if (!source || percent == 100) return source;
            if (scaled && scaleSource == source && textScale == percent) return scaled;
            if (scaled) UnityEngine.Object.Destroy(scaled);
            scaleSource = source;
            textScale = percent;
            scaled = UnityEngine.Object.Instantiate(source);
            scaled.hideFlags = HideFlags.HideAndDontSave;
            scaled.label = ScaleStyle(source.label, percent);
            scaled.button = ScaleStyle(source.button, percent);
            scaled.toggle = ScaleStyle(source.toggle, percent);
            scaled.textField = ScaleStyle(source.textField, percent);
            scaled.textArea = ScaleStyle(source.textArea, percent);
            scaled.box = ScaleStyle(source.box, percent);
            return scaled;
        }

        private static GUIStyle ScaleStyle(GUIStyle style, int percent)
        {
            int size = style.fontSize > 0 ? style.fontSize : 13;
            return new GUIStyle(style) { fontSize = Mathf.RoundToInt(size * percent / 100f), wordWrap = true };
        }
#endif

        public void Dispose()
        {
#if BEPINEX
            if (scaled) UnityEngine.Object.Destroy(scaled);
            scaled = scaleSource = null;
#endif
            if (hangulSkin) UnityEngine.Object.Destroy(hangulSkin);
            if (hangulFont) UnityEngine.Object.Destroy(hangulFont);
            hangulSkin = null;
            hangulFont = null;
            baseSkin = null;
            lookedForHangulFont = false;
        }

        private Font GetHangulFont()
        {
            if (lookedForHangulFont) return hangulFont;
            lookedForHangulFont = true;
            var installed = new HashSet<string>(Font.GetOSInstalledFontNames() ?? Array.Empty<string>(),
                StringComparer.OrdinalIgnoreCase);
            foreach (string family in HangulFontFamilies)
            {
                if (!installed.Contains(family)) continue;
                var candidate = Font.CreateDynamicFontFromOSFont(family, 13);
                if (!candidate) continue;
                if (candidate.HasCharacter('한') && candidate.HasCharacter('글') && candidate.HasCharacter('A'))
                {
                    candidate.hideFlags = HideFlags.HideAndDontSave;
                    hangulFont = candidate;
                    break;
                }
                UnityEngine.Object.Destroy(candidate);
            }
            return hangulFont;
        }

        private static bool NeedsHangul(string locale)
        {
            return String.Equals(locale, "ko", StringComparison.OrdinalIgnoreCase)
                || (locale != null && locale.StartsWith("ko-", StringComparison.OrdinalIgnoreCase));
        }
    }
}

#endif
