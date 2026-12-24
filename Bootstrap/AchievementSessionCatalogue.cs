#if BEPINEX
using System;
using System.Collections.Generic;
using System.IO;
using System.Xml;
using NewIEMod.Core;

namespace NewIEMod
{
    // Optional local annotations. The API ID must match an existing native
    // definition. This reader cannot contribute new objectives or tracker entries.
    internal static class AchievementDescriptions
    {
        private static string directory;
        private static string loaded;
        private static Dictionary<string, string> entries;
        internal static void Initialize(string root)
        {
            directory = root;
            loaded = null;
            entries = null;
        }

        internal static Dictionary<string, string> Parse(Stream input)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            var options = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = 131072, IgnoreComments = true, IgnoreWhitespace = true };
            using (var xml = XmlReader.Create(input, options))
            {
                if (xml.MoveToContent() != XmlNodeType.Element || xml.Name != "Descriptions" ||
                    xml.HasAttributes || xml.IsEmptyElement) throw new InvalidDataException("Descriptions");
                xml.ReadStartElement();
                while (xml.MoveToContent() == XmlNodeType.Element)
                {
                    string id = xml.GetAttribute("id");
                    if (xml.Name != "Achievement" || xml.AttributeCount != 1 || String.IsNullOrWhiteSpace(id) ||
                        id.Length > 128 || id.Trim() != id || result.ContainsKey(id) || result.Count >= 512)
                        throw new InvalidDataException("Achievement");
                    string description = xml.ReadElementContentAsString().Trim();
                    if (description.Length == 0 || description.Length > 1024 || description.Contains("<") ||
                        description.Contains(">")) throw new InvalidDataException("Description text");
                    result.Add(id, description);
                }
                xml.ReadEndElement();
                if (!xml.EOF) throw new InvalidDataException("Trailing content");
            }
            return result;
        }

        private static void Load(string language)
        {
            string name = "AchievementDescriptions." + language + ".xml";
            try
            {
                using (var stream = ConfinedFile.OpenRead(directory, name))
                    foreach (var entry in Parse(stream)) entries[entry.Key] = entry.Value;
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception error) { ModMain.FeatureError("Invalid " + name, error); }
        }

        internal static string Get(string id)
        {
            if (String.IsNullOrWhiteSpace(id) || directory == null) return null;
            if (entries == null || loaded != Loc.Language)
            {
                loaded = Loc.Language;
                entries = new Dictionary<string, string>(StringComparer.Ordinal);
                Load("en");
                if (loaded != "en") Load(loaded);
            }
            return entries.TryGetValue(id, out var text) ? text : null;
        }

        internal static bool Matches(string label, string rules, string description, string term)
        {
            return (label + " " + rules + " " + description).IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }
    }
}
#endif
