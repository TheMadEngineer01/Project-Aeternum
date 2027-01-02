using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace NewIEMod
{
    public enum CharacterStatFileFormat { RewriteJson, OriginalXml }
    public enum CharacterStatScope { PartyAndRoster, AllLoadedCharacters }
}

namespace NewIEMod.Core
{
    [DataContract]
    public sealed class CharacterStatEntry
    {
        [DataMember] public string Name;
        [DataMember(EmitDefaultValue = false)] public int? Might;
        [DataMember(EmitDefaultValue = false)] public int? Constitution;
        [DataMember(EmitDefaultValue = false)] public int? Dexterity;
        [DataMember(EmitDefaultValue = false)] public int? Perception;
        [DataMember(EmitDefaultValue = false)] public int? Intellect;
        [DataMember(EmitDefaultValue = false)] public int? Resolve;
        [DataMember(EmitDefaultValue = false)] public int? Athletics;
        [DataMember(EmitDefaultValue = false)] public int? Lore;
        [DataMember(EmitDefaultValue = false)] public int? Mechanics;
        [DataMember(EmitDefaultValue = false)] public int? Stealth;
        [DataMember(EmitDefaultValue = false)] public int? Survival;

        public int?[] Attributes { get { return new[] { Might, Constitution, Dexterity, Perception, Intellect, Resolve }; } }
        public int?[] SkillBonuses { get { return new[] { Athletics, Lore, Mechanics, Stealth, Survival }; } }
        public CharacterStatEntry Clone() { return (CharacterStatEntry)MemberwiseClone(); }
        public void Validate()
        {
            if (String.IsNullOrWhiteSpace(Name) || Name.Length > 256 || Name != Name.Trim())
                throw new ArgumentException("Each character entry needs a name of at most 256 characters without surrounding whitespace.");
            foreach (var value in Attributes)
                if (value.HasValue && (value.Value < 1 || value.Value > 1000))
                    throw new ArgumentOutOfRangeException("Base attributes must be between 1 and 1000.");
            foreach (var value in SkillBonuses)
                if (value.HasValue && (value.Value < -1000 || value.Value > 1000))
                    throw new ArgumentOutOfRangeException("Skill bonuses must be between -1000 and 1000.");
        }
    }

    [DataContract]
    internal sealed class RewriteCharacterStatDocument
    {
        [DataMember(Name = "companionStats", IsRequired = true)] public CharacterStatEntry[] Entries { get; set; }
    }

    // The formats preserve historical data semantics. Parsing finishes and validates the
    // entire document before callers receive a single entry or change a native actor.
    public static class CharacterStatFile
    {
        public const int MaximumBytes = 1024 * 1024;
        public const int MaximumEntries = 1000;
        private static readonly string[] AttributeNames = { "Might", "Constitution", "Dexterity", "Perception", "Intellect", "Resolve" };
        private static readonly char[] InvalidFileNameCharacters = Path.GetInvalidFileNameChars();

        public static string ValidatePath(string relativePath, bool forTemplate = false)
        {
            if (String.IsNullOrWhiteSpace(relativePath) || relativePath.Length > 1024)
                throw new ArgumentException("Select a character stat file under Custom/ or Data/Examples/.", "relativePath");

            string path = relativePath.Replace('\\', '/');
            string[] components = path.Split('/');
            if (components.Length > 20 || components.Any(component => component.Length == 0 || component == "." || component == ".."
                || component.IndexOfAny(InvalidFileNameCharacters) >= 0))
                throw new ArgumentException("Select a relative character stat file with valid path components.", "relativePath");

            bool custom = components.Length >= 2 && String.Equals(components[0], "Custom", StringComparison.OrdinalIgnoreCase);
            bool example = components.Length >= 3 && String.Equals(components[0], "Data", StringComparison.OrdinalIgnoreCase)
                && String.Equals(components[1], "Examples", StringComparison.OrdinalIgnoreCase);
            if (!custom && (forTemplate || !example))
                throw new ArgumentException(forTemplate ? "Create editable templates inside Custom/. Packaged examples are in Data/Examples/."
                    : "Select a character stat file under Custom/ or Data/Examples/.", "relativePath");
            return path;
        }

        public static void CreateEmptyTemplate(string modRoot, string relativePath, CharacterStatFileFormat format)
        {
            string path = ValidatePath(relativePath, forTemplate: true);
            string template;
            switch (format)
            {
                case CharacterStatFileFormat.RewriteJson:
                    template = "{\"companionStats\":[]}";
                    break;
                case CharacterStatFileFormat.OriginalXml:
                    template = "<?xml version=\"1.0\" encoding=\"utf-8\"?><root/>";
                    break;
                default:
                    throw new ArgumentOutOfRangeException("format");
            }
            var bytes = Encode(template);
            ConfinedFile.CreateNew(modRoot, path, stream => stream.Write(bytes, 0, bytes.Length));
        }

        public static CharacterStatEntry[] Load(string modRoot, string relativePath, CharacterStatFileFormat format)
        {
            using (var stream = ConfinedFile.OpenRead(modRoot, ValidatePath(relativePath)))
            {
                long length = stream.Length;
                if (length > MaximumBytes) throw new InvalidDataException("Character stat files are limited to one MiB.");
                var bytes = new byte[(int)length];
                int read = 0;
                while (read < bytes.Length)
                {
                    int count = stream.Read(bytes, read, bytes.Length - read);
                    if (count == 0) throw new EndOfStreamException("Character stat file ended during the read.");
                    read += count;
                }
                if (stream.ReadByte() != -1) throw new InvalidDataException("Character stat file changed during the read.");
                return Parse(bytes, format);
            }
        }

        public static CharacterStatEntry[] Parse(byte[] bytes, CharacterStatFileFormat format)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length > MaximumBytes) throw new InvalidDataException("Character stat files are limited to one MiB.");
            CharacterStatEntry[] entries;
            // The XML scan and parse must see the same bytes even for a caller-owned buffer.
            var snapshot = format == CharacterStatFileFormat.OriginalXml ? (byte[])bytes.Clone() : bytes;
            using (var stream = new MemoryStream(snapshot, false))
            {
                if (format == CharacterStatFileFormat.RewriteJson)
                {
                    WatcherCharacterFile.InspectRewrite(snapshot);
                    var serializer = new DataContractJsonSerializer(typeof(RewriteCharacterStatDocument));
                    var document = serializer.ReadObject(stream) as RewriteCharacterStatDocument;
                    if (document == null || document.Entries == null) throw new InvalidDataException("JSON requires a companionStats array.");
                    entries = document.Entries;
                }
                else if (format == CharacterStatFileFormat.OriginalXml)
                {
                    var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                        MaxCharactersInDocument = MaximumBytes, IgnoreComments = true, IgnoreWhitespace = true };
                    // The root, NPC, and attribute levels leave only scalar text inside each attribute.
                    var document = BoundedXml.Load(stream, settings, 3, "Original character-stat XML");
                    if (document.DocumentElement == null || document.DocumentElement.Name != "root" || document.DocumentElement.HasAttributes)
                        throw new InvalidDataException("Original XML requires a root element containing NPC entries.");
                    var result = new List<CharacterStatEntry>();
                    foreach (XmlNode node in document.DocumentElement.ChildNodes)
                    {
                        var element = node as XmlElement;
                        if (element == null || element.Name != "NPC" || element.Attributes.Count!=1 || !element.HasAttribute("name"))
                            throw new InvalidDataException("Original XML entries must be NPC elements with a name attribute.");
                        if (element.ChildNodes.Cast<XmlNode>().Any(x=>!(x is XmlElement) || x.Attributes.Count!=0 || !AttributeNames.Contains(x.Name)))
                            throw new InvalidDataException("Entry "+(result.Count+1)+" • use exactly Might, Constitution, Dexterity, Perception, Intellect and Resolve.");
                        var values = new int?[6];
                        for (int index = 0; index < AttributeNames.Length; index++)
                        {
                            var matches = element.ChildNodes.OfType<XmlElement>().Where(child => child.Name == AttributeNames[index]).ToArray();
                            if (matches.Length != 1) throw new InvalidDataException("Original XML requires exactly one value for each of its six base attributes.");
                            int parsed;
                            if (!Int32.TryParse(matches[0].InnerText, NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                                throw new InvalidDataException("Original XML attributes must be whole numbers.");
                            values[index] = parsed;
                        }
                        if (element.ChildNodes.OfType<XmlElement>().Any(child => !AttributeNames.Contains(child.Name)))
                            throw new InvalidDataException("Original XML supports only its six named base attributes.");
                        result.Add(new CharacterStatEntry { Name = element.GetAttribute("name"), Might = values[0], Constitution = values[1],
                            Dexterity = values[2], Perception = values[3], Intellect = values[4], Resolve = values[5] });
                        if (result.Count > MaximumEntries) throw new InvalidDataException("Too many character entries.");
                    }
                    entries = result.ToArray();
                }
                else throw new ArgumentOutOfRangeException("format");
            }
            if (entries.Length > MaximumEntries) throw new InvalidDataException("Too many character entries.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in entries)
            {
                string at="Entry "+(names.Count+1)+" • ";
                if (entry == null || !entry.Attributes.Concat(entry.SkillBonuses).Any(x=>x.HasValue))
                    throw new InvalidDataException(at+"Use at least one base attribute or skill. Empty templates have zero entries.");
                try
                {
                    entry.Validate();
                    if (format==CharacterStatFileFormat.RewriteJson)
                        WatcherCharacterFile.ValidateRecipient(entry.Name);
                }
                catch (ArgumentException ex) { throw new InvalidDataException(at+ex.Message,ex); }
                if (!names.Add(entry.Name)) throw new InvalidDataException(at+"Duplicate character name: " + entry.Name);
            }
            return entries.Select(entry => entry.Clone()).ToArray();
        }

        public static CharacterStatEntry MatchRewrite(IEnumerable<CharacterStatEntry> entries, bool mainCharacter,
            bool hiredAdventurer, string overrideName, string displayName, string internalName)
        {
            var list = entries.ToArray();
            if (mainCharacter) return list.FirstOrDefault(entry => entry.Name == "Main Character");
            CharacterStatEntry match = null;
            if (hiredAdventurer && !String.IsNullOrEmpty(overrideName)) match = list.FirstOrDefault(entry => entry.Name == overrideName);
            if (match == null && !String.IsNullOrEmpty(displayName)) match = list.FirstOrDefault(entry => entry.Name == displayName);
            // The root Rewrite 1.4.4 path adds this case-sensitive internal-name fallback.
            return match ?? list.FirstOrDefault(entry => !String.IsNullOrEmpty(internalName)
                && internalName.IndexOf(entry.Name, StringComparison.Ordinal) >= 0);
        }

        public static bool MatchesOriginal(CharacterStatEntry entry, string internalName, string displayName)
        {
            if (entry == null) throw new ArgumentNullException("entry");
            return (!String.IsNullOrEmpty(internalName) && internalName.IndexOf(entry.Name, StringComparison.OrdinalIgnoreCase) >= 0)
                || (!String.IsNullOrEmpty(displayName) && displayName.IndexOf(entry.Name, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        public static byte[] Encode(string text) { return new UTF8Encoding(false, true).GetBytes(text); }
    }
}
