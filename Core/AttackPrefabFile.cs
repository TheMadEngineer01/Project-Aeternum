using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;

namespace NewIEMod.Core
{
    public sealed class AttackPrefabStatusEffectPatch
    {
        public int Index { get; internal set; }
        public float? Duration { get; internal set; }
        public float? Magnitude { get; internal set; }
    }

    public sealed class AttackPrefabAfflictionPatch
    {
        public int Index { get; internal set; }
        public float Duration { get; internal set; }
    }

    public sealed class AttackPrefabPatch
    {
        public string Name { get; internal set; }
        public int? Accuracy { get; internal set; }
        public float? MinDamage { get; internal set; }
        public float? MaxDamage { get; internal set; }
        public float? Range { get; internal set; }
        public float? DTBypass { get; internal set; }
        public float? BlastRadius { get; internal set; }
        public float? BlastAngle { get; internal set; }
        public string DamageType { get; internal set; }
        public string DefendedBy { get; internal set; }
        public string Speed { get; internal set; }
        public IReadOnlyList<AttackPrefabStatusEffectPatch> StatusEffectChanges { get; internal set; }
        public IReadOnlyList<AttackPrefabAfflictionPatch> AfflictionChanges { get; internal set; }
        public AttackPrefabPatch ExtraAOE { get; internal set; }
    }

    public sealed class AttackPrefabData
    {
        private readonly HashSet<string> exportNames;

        internal AttackPrefabData(Dictionary<string, AttackPrefabPatch> changes, HashSet<string> exports, bool exportAll)
        {
            Changes = new ReadOnlyDictionary<string, AttackPrefabPatch>(changes);
            exportNames = exports;
            ExportNames = Array.AsReadOnly(exports.OrderBy(name => name, StringComparer.Ordinal).ToArray());
            ExportAll = exportAll;
        }

        public IReadOnlyDictionary<string, AttackPrefabPatch> Changes { get; private set; }
        public IReadOnlyCollection<string> ExportNames { get; private set; }
        public bool ExportAll { get; private set; }

        public bool TryGetPatch(string nativeName, out AttackPrefabPatch patch)
        {
            return Changes.TryGetValue(PrefabName(nativeName), out patch);
        }

        public bool ShouldExport(string nativeName)
        {
            return ExportAll || exportNames.Contains(PrefabName(nativeName));
        }

        private static string PrefabName(string nativeName)
        {
            const string cloneSuffix = "(Clone)";
            if (nativeName == null) return String.Empty;
            return nativeName.EndsWith(cloneSuffix, StringComparison.Ordinal)
                ? nativeName.Substring(0, nativeName.Length - cloneSuffix.Length)
                : nativeName;
        }
    }

    public static class AttackPrefabFile
    {
        public const string DefaultRelativePath = "Custom/abilitydata.xml";
        public const int MaximumBytes = 1024 * 1024;
        public const int MaximumEntries = 1000;
        public const int MaximumEffects = 256;
        public const int MaximumNestedAreas = 8;

        private const string SchemaInstance = "http://www.w3.org/2001/XMLSchema-instance";
        private const string Xmlns = "http://www.w3.org/2000/xmlns/";
        private static readonly string[] DamageTypes = { "Slash", "Crush", "Pierce", "Burn", "Freeze", "Shock", "Corrode", "Count", "None", "All", "Raw" };
        private static readonly string[] Defenses = { "Deflect", "Fortitude", "Reflex", "Will", "Count", "None" };
        private static readonly string[] Speeds = { "Instant", "Short", "Long" };
        private static readonly string[] PatchFields = { "Name", "MinDamage", "MaxDamage", "Accuracy", "Range", "DTBypass",
            "BlastRadius", "BlastAngle", "DamageType", "DefendedBy", "Speed", "StatusEffectChanges", "AfflictionChanges", "ExtraAOE" };

        public static AttackPrefabData Load(string modRoot, string relativePath = DefaultRelativePath)
        {
            if (String.IsNullOrWhiteSpace(relativePath) || relativePath.Length > 1024 || relativePath.IndexOf(':') >= 0
                || relativePath.Replace('\\', '/').Split('/').Any(part => part == ".." || part == "."))
                throw new ArgumentException("Supply a relative attack-data file path under the mod folder.", nameof(relativePath));

            using (var file = File.Open(AbilityModFile.ResolvePath(modRoot, relativePath), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (file.Length > MaximumBytes) throw new InvalidDataException("Attack-data XML is limited to one MiB.");
                var bytes = new byte[(int)file.Length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int count = file.Read(bytes, read, bytes.Length - read);
                    if (count == 0) throw new EndOfStreamException("Attack-data XML ended during the read.");
                    read += count;
                }
                if (file.ReadByte() >= 0) throw new InvalidDataException("Attack-data XML changed during the read.");
                return Parse(bytes);
            }
        }

        public static AttackPrefabData Parse(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));
            if (bytes.Length > MaximumBytes) throw new InvalidDataException("Attack-data XML is limited to one MiB.");
            var settings = new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                MaxCharactersInDocument = MaximumBytes,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true
            };
            var document = new XmlDocument { XmlResolver = null };
            using (var stream = new MemoryStream(bytes, false))
            {
                // Bound document depth before constructing a tree, including unknown elements.
                using (var reader = XmlReader.Create(stream, settings))
                    while (reader.Read())
                        if (reader.Depth > MaximumNestedAreas + 8)
                            throw new InvalidDataException("Attack-data XML is nested too deeply.");
                stream.Position = 0;
                using (var reader = XmlReader.Create(stream, settings)) document.Load(reader);
            }

            XmlElement root = document.DocumentElement;
            RequireElement(root, "AbilityActionData");
            var members = Members(root, "AbilityChanges", "AbilityExports", "ExportAll");
            var changes = new Dictionary<string, AttackPrefabPatch>(StringComparer.Ordinal);
            foreach (var entry in Entries(Find(members, "AbilityChanges"), "AbilityChange", MaximumEntries))
            {
                var patch = Patch(entry, 0);
                if (changes.ContainsKey(patch.Name)) throw new InvalidDataException("Duplicate attack prefab name: " + patch.Name);
                changes.Add(patch.Name, patch);
            }

            var exportNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var entry in Entries(Find(members, "AbilityExports"), "Name", MaximumEntries))
                exportNames.Add(RequiredName(Text(entry, trim: false)));

            return new AttackPrefabData(changes, exportNames, ReadExportAll(Find(members, "ExportAll")));
        }

        private static AttackPrefabPatch Patch(XmlElement entry, int depth)
        {
            if (depth > MaximumNestedAreas) throw new InvalidDataException("Too many nested ExtraAOE edits.");
            var fields = Members(entry, PatchFields);
            string name = Text(Find(fields, "Name"), trim: false);
            var extra = Find(fields, "ExtraAOE");
            var patch = new AttackPrefabPatch
            {
                Name = depth == 0 ? RequiredName(name) : name,
                Accuracy = Integer(Find(fields, "Accuracy")),
                MinDamage = Number(Find(fields, "MinDamage")),
                MaxDamage = Number(Find(fields, "MaxDamage")),
                Range = Number(Find(fields, "Range")),
                DTBypass = Number(Find(fields, "DTBypass")),
                BlastRadius = Number(Find(fields, "BlastRadius")),
                BlastAngle = Number(Find(fields, "BlastAngle")),
                DamageType = EnumName(Find(fields, "DamageType"), DamageTypes),
                DefendedBy = EnumName(Find(fields, "DefendedBy"), Defenses),
                Speed = EnumName(Find(fields, "Speed"), Speeds),
                StatusEffectChanges = Entries(Find(fields, "StatusEffectChanges"), "StatusEffectChange", MaximumEffects)
                    .Select(StatusEffect).ToList().AsReadOnly(),
                AfflictionChanges = Entries(Find(fields, "AfflictionChanges"), "AfflictionChange", MaximumEffects)
                    .Select(Affliction).ToList().AsReadOnly(),
                ExtraAOE = extra == null ? null : Patch(extra, depth + 1)
            };
            return patch;
        }

        private static AttackPrefabStatusEffectPatch StatusEffect(XmlElement entry)
        {
            var fields = Members(entry, "Index", "Duration", "Magnitude");
            var duration = Number(Find(fields, "Duration"));
            var magnitude = Number(Find(fields, "Magnitude"));
            if (!duration.HasValue && !magnitude.HasValue)
                throw new InvalidDataException("StatusEffectChange needs a Duration or Magnitude.");
            return new AttackPrefabStatusEffectPatch { Index = Index(fields), Duration = duration, Magnitude = magnitude };
        }

        private static AttackPrefabAfflictionPatch Affliction(XmlElement entry)
        {
            var fields = Members(entry, "Index", "Duration");
            var duration = Number(Find(fields, "Duration"));
            if (!duration.HasValue) throw new InvalidDataException("AfflictionChange needs a Duration.");
            return new AttackPrefabAfflictionPatch { Index = Index(fields), Duration = duration.Value };
        }

        private static int Index(XmlElement[] fields)
        {
            var value = Integer(Find(fields, "Index"));
            if (!value.HasValue || value.Value < 0) throw new InvalidDataException("Effect Index must be a non-negative integer.");
            return value.Value;
        }

        private static bool ReadExportAll(XmlElement element)
        {
            if (element == null) return false;
            var nil = element.GetAttributeNode("nil", SchemaInstance);
            string value = Text(element, nil);
            if (nil != null)
            {
                bool isNil = XmlConvert.ToBoolean(nil.Value);
                if (isNil && value == null) return false;
                if (isNil) throw new InvalidDataException("A nil ExportAll cannot contain a value.");
            }
            if (value == null) throw new InvalidDataException("ExportAll needs a Boolean value.");
            return XmlConvert.ToBoolean(value);
        }

        private static string RequiredName(string name)
        {
            if (String.IsNullOrWhiteSpace(name) || name.Length > 512 || name.Any(Char.IsControl))
                throw new InvalidDataException("Attack prefab names must contain between 1 and 512 printable characters.");
            return name;
        }

        private static float? Number(XmlElement element)
        {
            string text = Text(element);
            if (text == null) return null;
            float number;
            if ((!Single.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number)
                 && !Single.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out number))
                 || Single.IsNaN(number) || Single.IsInfinity(number))
                throw new InvalidDataException(element.Name + " needs a finite number.");
            return number;
        }

        private static int? Integer(XmlElement element)
        {
            string text = Text(element);
            if (text == null) return null;
            int number;
            if (!Int32.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                throw new InvalidDataException(element.Name + " needs an integer.");
            return number;
        }

        private static string EnumName(XmlElement element, string[] names)
        {
            string text = Text(element);
            if (text == null) return null;
            if (names.Contains(text, StringComparer.Ordinal)) return text;
            int number;
            if (Int32.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out number) && number >= 0 && number < names.Length)
                return names[number];
            throw new InvalidDataException("Unknown " + element.Name + " value: " + text);
        }

        private static XmlElement Find(IEnumerable<XmlElement> fields, string name)
        {
            return fields.FirstOrDefault(field => field.Name == name);
        }

        private static XmlElement[] Members(XmlElement element, params string[] allowed)
        {
            var children = ChildElements(element).ToArray();
            var used = new HashSet<string>(StringComparer.Ordinal);
            foreach (var child in children)
                if (!allowed.Contains(child.Name, StringComparer.Ordinal) || !used.Add(child.Name))
                    throw new InvalidDataException("Unknown or duplicate attack-data element: " + child.Name);
            return children;
        }

        private static IEnumerable<XmlElement> Entries(XmlElement list, string itemName, int maximum)
        {
            if (list == null) yield break;
            int count = 0;
            foreach (var child in ChildElements(list))
            {
                if (++count > maximum) throw new InvalidDataException("Too many entries in " + list.Name + ".");
                RequireElement(child, itemName);
                yield return child;
            }
        }

        private static IEnumerable<XmlElement> ChildElements(XmlElement parent)
        {
            ValidateAttributes(parent, null);
            foreach (XmlNode child in parent.ChildNodes)
            {
                var element = child as XmlElement;
                if (element != null)
                {
                    RequireElement(element, element.LocalName);
                    yield return element;
                }
                else if (!String.IsNullOrWhiteSpace(child.Value))
                    throw new InvalidDataException("Unexpected text inside " + parent.Name + ".");
            }
        }

        private static string Text(XmlElement element, XmlAttribute allowed = null, bool trim = true)
        {
            if (element == null) return null;
            ValidateAttributes(element, allowed);
            if (element.ChildNodes.OfType<XmlElement>().Any())
                throw new InvalidDataException("Unexpected markup inside " + element.Name + ".");
            string text = trim ? element.InnerText.Trim() : element.InnerText;
            return text.Length == 0 ? null : text;
        }

        private static void RequireElement(XmlElement element, string name)
        {
            if (element == null || element.Name != name || element.NamespaceURI.Length != 0)
                throw new InvalidDataException("Expected attack-data XML element " + name + ".");
        }

        private static void ValidateAttributes(XmlElement element, XmlAttribute allowed)
        {
            foreach (XmlAttribute attribute in element.Attributes)
                if (attribute.NamespaceURI != Xmlns && !ReferenceEquals(attribute, allowed))
                    throw new InvalidDataException("Unexpected attribute on " + element.Name + ": " + attribute.Name);
        }
    }
}
