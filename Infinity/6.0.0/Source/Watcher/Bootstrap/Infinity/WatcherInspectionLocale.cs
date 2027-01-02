#if INFINITY_UMM
using System;
using System.Collections.Generic;
using UnityEngine;

namespace InfinityToolkit
{
    // Standalone inspection is deliberately independent of the BepInEx host.
    // Reuse the same reviewed strings and font fallback without enabling edits.
    public static partial class Hub
    {
        static readonly NewIEMod.ModLanguagePresentation inspectionSkin = new NewIEMod.ModLanguagePresentation();
        static readonly string[] inspectionCodes = { "en", "de", "es-ES", "fr", "it", "ko", "pl", "ru" };
        static readonly string[] inspectionNames = { "English", "Deutsch", "Español", "Français", "Italiano", "한국어", "Polski", "Русский" };
        static int requestedLocale = -1, currentLocale;
        static int InspectionIndex(string language)
        {
            if (String.IsNullOrEmpty(language)) return 0;
            string root = language.Split('-','_')[0];
            for (int j=0; j<inspectionCodes.Length; ++j)
                if (String.Equals(inspectionCodes[j].Split('-')[0], root, StringComparison.OrdinalIgnoreCase))
                    return j;
            return 0;
        }
        static string InspectionText(string english)
        {
            string[] options;
            return currentLocale > 0 && english != null && inspectionWords.TryGetValue(english,out options)
                ? options[currentLocale-1] : english;
        }
        static void InspectionLanguageMenu()
        {
            if (Click(W("Toolkit language")+"   /   "+(requestedLocale < 0 ? W("Automatic")+"   /   " : "")+
                inspectionNames[currentLocale]))
            {
                requestedLocale++;
                while (requestedLocale < inspectionCodes.Length && !inspectionSkin.CanRender(inspectionCodes[requestedLocale]))
                    requestedLocale++;
                if (requestedLocale >= inspectionCodes.Length) requestedLocale = -1;
            }
            if (Click("English")) requestedLocale = 0;
            if (Click(W("Use game language"))) requestedLocale = -1;
        }
        static void InspectionDraw()
        {
            if (Event.current != null && Event.current.type == EventType.Layout)
            {
                int index = requestedLocale >= 0 ? requestedLocale : InspectionIndex(NewIEMod.ModLanguagePresentation.NativeLocale);
                currentLocale = inspectionSkin.CanRender(inspectionCodes[index]) ? index : 0;
            }
            var original = GUI.skin;
            try
            {
                GUI.skin = inspectionSkin.GetSkin(original,inspectionCodes[currentLocale]);
                Draw();
            }
            finally { GUI.skin = original; }
        }
        static void ResetInspectionLanguage()
        {
            requestedLocale = -1;
            currentLocale = 0;
            inspectionSkin.Dispose();
        }
    }
}
#endif
