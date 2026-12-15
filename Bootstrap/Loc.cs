using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    internal static class Loc
    {
        private static LocalizationCatalog catalog = LocalizationCatalog.Load(null, "en");
        private static string directory;
        private static string requested;
        private static Action<string> log;
        private static readonly ModLanguagePresentation presentation = new ModLanguagePresentation();

        internal static string Language { get { return catalog.Language; } }
        internal static IReadOnlyList<string> Available { get; private set; } = new[] { "en" };

        internal static void Initialize(string root, Action<string> diagnostic)
        {
            directory = Path.Combine(root, "Localization");
            log = diagnostic;
            Available = LocalizationCatalog.DiscoverLanguages(directory);
            requested = null;
        }

        internal static void Refresh(string language)
        {
            string locale = LocalizationCatalog.NormalizeLanguage(String.IsNullOrWhiteSpace(language)
                ? ModLanguagePresentation.NativeLocale : language);
            if (locale == requested) return;
            requested = locale;
            var next = LocalizationCatalog.Load(directory, locale, log);
            if (!presentation.CanRender(next.Language))
            {
                log?.Invoke("Localization " + locale + " fell back to English because a Hangul font was unavailable.");
                next = LocalizationCatalog.Load(directory, "en", log);
            }
            catalog = next;
        }

        internal static void Draw(Action action)
        {
            var original = GUI.skin;
            var localized = presentation.GetSkin(original, Language);
#if BEPINEX
            if (BepInExOptions.Open) localized = presentation.ScaleText(localized, ModMain.Preferences.Toolkit.Active.TextPercent);
#endif
            if (localized != original) GUI.skin = localized;
            try { action(); }
            finally { if (localized != original) GUI.skin = original; }
        }

        internal static void ReleasePresentation() { presentation.Dispose(); }

        internal static string Get(string id) { return catalog.Get(id); }
        internal static string Text(string original) { return catalog.Translate(original); }
        internal static string Format(string id, params object[] args) { return catalog.Format(id, args); }
        internal static Texture Text(Texture texture) { return texture; }

        internal static GUIContent Text(GUIContent original)
        {
            if (original == null) return null;
            string text = Text(original.text);
            string tooltip = Text(original.tooltip);
            return text == original.text && tooltip == original.tooltip ? original : new GUIContent(text, original.image, tooltip);
        }

        internal static string[] Choices(string[] originals)
        {
            string[] translated = null;
            for (int index = 0; index < originals.Length; index++)
            {
                string value = Text(originals[index]);
                if (value != originals[index] && translated == null) translated = (string[])originals.Clone();
                if (translated != null) translated[index] = value;
            }
            return translated ?? originals;
        }

        internal static string LanguageName(string code)
        {
            try
            {
                var culture = CultureInfo.GetCultureInfo(code);
                return culture.TwoLetterISOLanguageName == "ko" && !Language.StartsWith("ko", StringComparison.Ordinal)
                    ? culture.EnglishName : culture.NativeName;
            }
            catch (CultureNotFoundException) { return code; }
        }
    }
}
