using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace NewIEMod.Core
{
    public sealed class LocalizationCatalog
    {
        private const string CanonicalLanguage = "en";
        private const string EnglishResource = "NewIEMod.Core.Localization.en.xml";
        private const int MaximumPackBytes = 4 * 1024 * 1024;
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        private static readonly Regex Identifier = new Regex(@"\A[A-Za-z][A-Za-z0-9._-]{0,159}\z", RegexOptions.CultureInvariant);
        private static readonly Regex LanguageTag = new Regex(@"\A[a-zA-Z]{2,8}(-[a-zA-Z0-9]{1,8}){0,5}\z", RegexOptions.CultureInvariant);
        private static readonly Regex FormatToken = new Regex(
            @"\G(?:\{\{|\}\}|[^{}]+|\{(?<index>[0-9]{1,2}) *(?:, *(?<alignment>-?[0-9]{1,3}) *)?(?::(?<format>[^{}]{0,128}))?\})",
            RegexOptions.CultureInvariant);
        private static readonly Regex NumberedStart = new Regex(@"(?<!\{)\{[0-9]", RegexOptions.CultureInvariant);
        private static readonly Lazy<Dictionary<string, string>> EmbeddedEnglish =
            new Lazy<Dictionary<string, string>>(ReadEnglish);
        private static readonly Lazy<Dictionary<string, string>> EnglishIdentifiers =
            new Lazy<Dictionary<string, string>>(IndexEnglish);

        private readonly Dictionary<string, string> strings;
        private readonly CultureInfo culture;

        private LocalizationCatalog(string requested, string language, Dictionary<string, string> strings)
        {
            RequestedLanguage = requested;
            Language = language;
            this.strings = strings;
            try { culture = CultureInfo.GetCultureInfo(language); }
            catch (CultureNotFoundException) { culture = CultureInfo.InvariantCulture; }
        }

        public string RequestedLanguage { get; private set; }
        public string Language { get; private set; }

        // English is always available, even if the external directory or an edited pack is missing.
        public static LocalizationCatalog Load(string directory, string language, Action<string> diagnostic = null)
        {
            var requested = NormalizeLanguage(language);
            var canonical = EmbeddedEnglish.Value;
            var values = new Dictionary<string, string>(canonical, StringComparer.Ordinal);
            if (String.IsNullOrEmpty(directory))
                return new LocalizationCatalog(requested, CanonicalLanguage, values);

            ApplyExternal(directory, CanonicalLanguage, canonical, values, diagnostic);
            string active = CanonicalLanguage;
            foreach (string locale in LanguageParents(requested).Reverse())
                if (locale != CanonicalLanguage && ApplyExternal(directory, locale, canonical, values, diagnostic))
                    active = locale;

            if (active == CanonicalLanguage && !String.Equals(requested.Split('-')[0], CanonicalLanguage, StringComparison.Ordinal))
                diagnostic?.Invoke("Localization " + requested + " fell back to English.");

            return new LocalizationCatalog(requested, active, values);
        }

        public string Get(string id)
        {
            return id != null && strings.TryGetValue(id, out string text) ? text : id;
        }

        // Keep the English text used by existing UI identities separate from what players see.
        public string Translate(string original)
        {
            return original != null && EnglishIdentifiers.Value.TryGetValue(original, out string id) ? Get(id) : original;
        }

        public string Format(string id, params object[] args)
        {
            string text = Get(id);
            if (text == null) return null;
            if (args == null) args = Array.Empty<object>();
            try { return String.Format(culture, text, args); }
            catch (FormatException)
            {
                // An incorrect call site must not prevent a player from opening the options.
                if (!EmbeddedEnglish.Value.TryGetValue(id, out string english))
                    return id;
                try { return String.Format(CultureInfo.InvariantCulture, english, args); }
                catch (FormatException) { return english; }
            }
        }

        public static string NormalizeLanguage(string language)
        {
            string tag = NormalizeTag(language);
            return tag == "es" ? "es-ES" : tag ?? CanonicalLanguage;
        }

        public static IReadOnlyList<string> DiscoverLanguages(string directory)
        {
            var languages = new SortedSet<string>(StringComparer.OrdinalIgnoreCase) { CanonicalLanguage };
            if (String.IsNullOrEmpty(directory))
                return languages.ToArray();

            try
            {
                foreach (string name in ConfinedFile.EnumerateReadableChildNames(directory, IsCanonicalPackName))
                    languages.Add(NormalizeLanguage(Path.GetFileNameWithoutExtension(name)));
            }
            catch (Exception error) when (IsPackProblem(error)) { }
            return languages.ToArray();
        }

        private static bool IsCanonicalPackName(string name)
        {
            if (!name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) return false;
            string tag = NormalizeTag(name.Substring(0, name.Length - 4));
            return tag != null && String.Equals(name, tag + ".xml", StringComparison.OrdinalIgnoreCase);
        }

        private static string NormalizeTag(string language)
        {
            if (String.IsNullOrWhiteSpace(language))
                return null;

            string tag = language.Trim().Replace('_', '-');
            if (!LanguageTag.IsMatch(tag))
                return null;

            // Locale file names use the standard language, script, and region casing.
            var parts = tag.Split('-');
            parts[0] = parts[0].ToLowerInvariant();
            for (int index = 1; index < parts.Length; index++)
            {
                string part = parts[index].ToLowerInvariant();
                if (part.Length == 2 && part.All(Char.IsLetter))
                    part = part.ToUpperInvariant();
                else if (part.Length == 4 && part.All(Char.IsLetter))
                    part = Char.ToUpperInvariant(part[0]) + part.Substring(1);
                parts[index] = part;
            }
            return String.Join("-", parts);
        }

        private static IEnumerable<string> LanguageParents(string tag)
        {
            while (true)
            {
                yield return tag;
                int separator = tag.LastIndexOf('-');
                if (separator < 0) yield break;
                tag = tag.Substring(0, separator);
            }
        }

        private static Dictionary<string, string> ReadEnglish()
        {
            using (var resource = typeof(LocalizationCatalog).Assembly.GetManifestResourceStream(EnglishResource))
            {
                if (resource == null) throw new InvalidOperationException("The embedded English localization catalog is missing.");
                return ReadCatalog(resource, CanonicalLanguage);
            }
        }

        private static Dictionary<string, string> IndexEnglish()
        {
            var identifiers = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var entry in EmbeddedEnglish.Value)
                if (!identifiers.ContainsKey(entry.Value))
                    identifiers.Add(entry.Value, entry.Key);
            return identifiers;
        }

        private static bool ApplyExternal(string directory, string locale, Dictionary<string, string> canonical,
            Dictionary<string, string> values, Action<string> diagnostic)
        {
            Dictionary<string, string> pack;
            try
            {
                using (var file = ConfinedFile.OpenRead(directory, locale + ".xml"))
                    pack = ReadCatalog(file, locale);
            }
            catch (Exception error) when (IsPackProblem(error))
            {
                if (!(error is FileNotFoundException) && !(error is DirectoryNotFoundException))
                    diagnostic?.Invoke("Localization " + locale + " was ignored (" + error.GetType().Name + ").");
                return false;
            }

            int accepted = 0, invalid = 0, unknown = 0;
            var invalidExamples = new List<string>();
            foreach (var entry in pack)
            {
                if (!canonical.TryGetValue(entry.Key, out string english))
                    unknown++;
                else if (!PreservesPlaceholders(english, entry.Value))
                {
                    invalid++;
                    if (invalidExamples.Count < 5) invalidExamples.Add(entry.Key);
                }
                else
                {
                    values[entry.Key] = entry.Value;
                    accepted++;
                }
            }

            if (accepted != canonical.Count || unknown != 0)
                diagnostic?.Invoke(String.Format(CultureInfo.InvariantCulture,
                    "Localization {0} loaded {1}/{2} entries. Fallback is available for the rest ({3} invalid, {4} unknown).",
                    locale, accepted, canonical.Count, invalid, unknown));
            if (invalidExamples.Count != 0)
                diagnostic?.Invoke("Localization " + locale + " rejected translation IDs including " + String.Join(", ", invalidExamples) + ".");
            return accepted != 0;
        }

        private static bool IsPackProblem(Exception error)
        {
            return error is IOException || error is InvalidDataException || error is UnauthorizedAccessException
                || error is XmlException || error is DecoderFallbackException || error is PlatformNotSupportedException;
        }

        private static Dictionary<string, string> ReadCatalog(Stream source, string expectedLocale)
        {
            byte[] bytes = PresentationAssetFile.ReadBytes(source, MaximumPackBytes, "The localization catalog");
            // XmlReader otherwise auto-detects UTF-16 and accepts declarations for other encodings.
            int start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
            Utf8.GetCharCount(bytes, start, bytes.Length - start);
            if (Array.IndexOf(bytes, (byte)0, start, bytes.Length - start) >= 0)
                throw new InvalidDataException("Localization documents must use UTF-8.");

            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaximumPackBytes,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true
            };

            XmlDocument document;
            using (var snapshot = new MemoryStream(bytes, false))
                document = BoundedXml.Load(snapshot, settings, 2, "The localization catalog");
            foreach (XmlNode node in document.ChildNodes)
                if (node is XmlDeclaration declaration && declaration.Encoding.Length != 0
                    && !String.Equals(declaration.Encoding, "utf-8", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Localization documents must declare UTF-8 encoding.");

            var root = document.DocumentElement;
            if (root == null || root.Name != "localization" || root.NamespaceURI.Length != 0
                || root.Attributes.Count != 1 || NormalizeTag(root.GetAttribute("language")) != expectedLocale)
                throw new InvalidDataException("The localization root language must match its file name.");

            var entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (XmlNode node in root.ChildNodes)
            {
                if (IsWhitespace(node))
                    continue;

                if (!(node is XmlElement text) || text.Name != "text" || text.Attributes.Count != 1
                    || !Identifier.IsMatch(text.GetAttribute("id"))
                    || text.ChildNodes.Cast<XmlNode>().Any(child => child.NodeType != XmlNodeType.Text
                        && child.NodeType != XmlNodeType.CDATA && !IsWhitespace(child)))
                    throw new InvalidDataException("Expected a text entry with a single valid localization id.");

                string id = text.GetAttribute("id");
                if (entries.ContainsKey(id))
                    throw new InvalidDataException("The localization catalog contains a duplicate id.");
                entries.Add(id, text.InnerText);
            }

            return entries;
        }

        private static bool IsWhitespace(XmlNode node)
        {
            return node.NodeType == XmlNodeType.Whitespace || node.NodeType == XmlNodeType.SignificantWhitespace;
        }

        private static bool PreservesPlaceholders(string english, string translation)
        {
            if (String.IsNullOrWhiteSpace(translation))
                return false;

            var expected = FormatArguments(english);
            var actual = FormatArguments(translation);
            if (expected == null || expected.Length == 0)
                return !NumberedStart.IsMatch(english) && (actual == null
                    ? !NumberedStart.IsMatch(translation) : actual.Length == 0);
            return actual != null && expected.SequenceEqual(actual, StringComparer.Ordinal);
        }

        private static string[] FormatArguments(string text)
        {
            var arguments = new List<string>();
            for (int offset = 0; offset < text.Length;)
            {
                Match token = FormatToken.Match(text, offset);
                if (!token.Success)
                    return null;
                if (token.Groups["index"].Success)
                {
                    int index = Int32.Parse(token.Groups["index"].Value, CultureInfo.InvariantCulture);
                    int alignment = token.Groups["alignment"].Success
                        ? Int32.Parse(token.Groups["alignment"].Value, CultureInfo.InvariantCulture) : 0;
                    arguments.Add(index.ToString(CultureInfo.InvariantCulture) + "," +
                        alignment.ToString(CultureInfo.InvariantCulture) + ":" + token.Groups["format"].Value);
                }
                offset += token.Length;
            }
            arguments.Sort(StringComparer.Ordinal);
            return arguments.ToArray();
        }
    }
}
