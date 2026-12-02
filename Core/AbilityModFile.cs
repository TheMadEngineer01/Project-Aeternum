using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Xml;

namespace NewIEMod
{
    public enum AbilityToolbarGrouping { Native, OriginalAndBlues, Rewrite }
}

namespace NewIEMod.Core
{
    [DataContract]
    public sealed class AbilityStatusEffectEntry
    {
        [DataMember(EmitDefaultValue = false)] public float? Value;
        [DataMember(EmitDefaultValue = false)] public float? Duration;
        public AbilityStatusEffectEntry Clone() { return (AbilityStatusEffectEntry)MemberwiseClone(); }
    }

    [DataContract]
    public sealed class AbilityModEntry
    {
        [DataMember(IsRequired = true)] public string Name;
        [DataMember(EmitDefaultValue = false)] public int? MinimumDamage;
        [DataMember(EmitDefaultValue = false)] public int? MaximumDamage;
        [DataMember(EmitDefaultValue = false)] public int? AccuracyBonus;
        [DataMember(EmitDefaultValue = false)] public int? Range;
        [DataMember(EmitDefaultValue = false)] public int? DTBypass;
        [DataMember(EmitDefaultValue = false)] public int? Speed;
        [DataMember(EmitDefaultValue = false)] public int? Push;
        [DataMember(EmitDefaultValue = false)] public string DefendedBy;
        [DataMember(EmitDefaultValue = false)] public int? BlastRadius;
        [DataMember(EmitDefaultValue = false)] public int? BlastAngle;
        [DataMember(EmitDefaultValue = false)] public bool? Modal;
        [DataMember(EmitDefaultValue = false)] public string UseType;
        [DataMember(EmitDefaultValue = false)] public int? Uses;
        [DataMember(EmitDefaultValue = false)] public AbilityStatusEffectEntry[] StatusEffectMods;
        [DataMember(EmitDefaultValue = false)] public bool? MainCharacterOnly;
        [DataMember(EmitDefaultValue = false)] public bool? PartyMembersOnly;
        [DataMember(EmitDefaultValue = false)] public int? DurationOverride;

        public AbilityModEntry Clone()
        {
            var value = (AbilityModEntry)MemberwiseClone();
            value.StatusEffectMods = StatusEffectMods == null ? null : StatusEffectMods.Select(entry => entry.Clone()).ToArray();
            return value;
        }
        public bool AppliesTo(bool mainCharacter, bool partyMember)
        { return (!(MainCharacterOnly ?? false) || mainCharacter) && (!(PartyMembersOnly ?? false) || partyMember); }
        public void Validate()
        {
            if (String.IsNullOrWhiteSpace(Name) || Name.Length > 256 || Name != Name.Trim())
                throw new InvalidDataException("Each ability entry requires a name of at most 256 characters without surrounding whitespace.");
            foreach (int? value in new[] { MinimumDamage, MaximumDamage, Range, DTBypass, Push, BlastRadius, Uses, DurationOverride })
                if (value.HasValue && (value.Value < 0 || value.Value > 1000000))
                    throw new InvalidDataException("Ability damage, distance, penetration, uses and duration must be between 0 and 1000000.");
            if (AccuracyBonus.HasValue && (AccuracyBonus.Value < -1000000 || AccuracyBonus.Value > 1000000))
                throw new InvalidDataException("AccuracyBonus must be between -1000000 and 1000000.");
            if (MinimumDamage.HasValue && MaximumDamage.HasValue && MinimumDamage.Value > MaximumDamage.Value)
                throw new InvalidDataException("MinimumDamage cannot exceed MaximumDamage.");
            if (Speed.HasValue && (Speed.Value < 0 || Speed.Value > 2))
                throw new InvalidDataException("Speed must be 0 (Instant), 1 (Short) or 2 (Long).");
            if (BlastAngle.HasValue && (BlastAngle.Value < 0 || BlastAngle.Value > 360))
                throw new InvalidDataException("BlastAngle must be between 0 and 360 degrees.");
            ValidateChoice(DefendedBy, new[] { "NONE", "DEFLECT", "FORTITUDE", "REFLEX", "WILL" }, "DefendedBy");
            ValidateChoice(UseType, new[] { "NONE", "PERENCOUNTER", "PERREST", "CHARGED", "PERSTRONGHOLDTURN" }, "UseType");
            if (StatusEffectMods == null) return;
            if (StatusEffectMods.Length > AbilityModFile.MaximumEffects) throw new InvalidDataException("Too many positional status-effect edits.");
            foreach (var effect in StatusEffectMods)
            {
                if (effect == null) throw new InvalidDataException("Positional status-effect entries cannot be null; use an empty object to retain a position.");
                if (effect.Value.HasValue && (Single.IsNaN(effect.Value.Value) || Single.IsInfinity(effect.Value.Value) || Math.Abs(effect.Value.Value) > 1000000f))
                    throw new InvalidDataException("Status-effect Value must be a finite number between -1000000 and 1000000.");
                if (effect.Duration.HasValue && (Single.IsNaN(effect.Duration.Value) || Single.IsInfinity(effect.Duration.Value)
                    || effect.Duration.Value < 0f || effect.Duration.Value > 1000000f))
                    throw new InvalidDataException("Status-effect Duration must be finite and between 0 and 1000000.");
            }
        }
        private static void ValidateChoice(string value, string[] choices, string name)
        {
            // Missing, null and whitespace strings retain the historical 'unspecified' meaning.
            if (!String.IsNullOrWhiteSpace(value) && !choices.Contains(value.ToUpperInvariant()))
                throw new InvalidDataException(name + " contains an unsupported value.");
        }
    }

    [DataContract]
    internal sealed class AbilityModDocument
    {
        [DataMember(Name = "moddedAbilities", IsRequired = true)] public AbilityModEntry[] Entries = null;
    }

    public static class AbilityModFile
    {
        public const int MaximumBytes = 1024 * 1024, MaximumEntries = 1000, MaximumEffects = 256;
        private static readonly HashSet<string> Fields = new HashSet<string>(new[] {
            "Name", "MinimumDamage", "MaximumDamage", "AccuracyBonus", "Range", "DTBypass", "Speed", "Push", "DefendedBy",
            "BlastRadius", "BlastAngle", "Modal", "UseType", "Uses", "StatusEffectMods", "MainCharacterOnly", "PartyMembersOnly", "DurationOverride"
        }, StringComparer.Ordinal);
        private static readonly HashSet<string> Strings = new HashSet<string>(new[] { "Name", "DefendedBy", "UseType" }, StringComparer.Ordinal);
        private static readonly HashSet<string> Booleans = new HashSet<string>(new[] { "Modal", "MainCharacterOnly", "PartyMembersOnly" }, StringComparer.Ordinal);

        public static byte[] Encode(string text) { return new UTF8Encoding(false, true).GetBytes(text); }
        public static string ResolvePath(string modRoot, string relativePath)
        {
            string path = Compatibility.ResolveFile(modRoot, relativePath);
            // Refuse reparse-point indirection in existing path components. A lexically
            // confined filename must also stay in its declared folder on disk.
            string root = Path.GetFullPath(modRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            for (string component = path; !String.Equals(component, root, StringComparison.OrdinalIgnoreCase); component = Path.GetDirectoryName(component))
            {
                if (String.IsNullOrEmpty(component)) throw new InvalidDataException("Ability file escapes the mod folder.");
                if ((File.Exists(component) || Directory.Exists(component)) && (File.GetAttributes(component) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Ability files cannot traverse symbolic links or junctions.");
            }
            return path;
        }
        public static AbilityModEntry[] Load(string modRoot, string relativePath)
        {
            using (var stream = File.Open(ResolvePath(modRoot, relativePath), FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > MaximumBytes) throw new InvalidDataException("Ability files are limited to one MiB.");
                var bytes = new byte[(int)stream.Length]; int read = 0;
                while (read < bytes.Length)
                {
                    int count = stream.Read(bytes, read, bytes.Length - read);
                    if (count == 0) throw new EndOfStreamException("Ability file ended during the read.");
                    read += count;
                }
                return Parse(bytes);
            }
        }
        public static AbilityModEntry[] Parse(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException("bytes");
            if (bytes.Length > MaximumBytes) throw new InvalidDataException("Ability files are limited to one MiB.");
            // The JSON reader exposes member names and primitive types before any
            // deserialization. Reject misspellings, duplicate members and stringified
            // scalars instead of silently accepting a partially understood document.
            var document = new XmlDocument { XmlResolver = null };
            var quotas = new XmlDictionaryReaderQuotas { MaxDepth = 16, MaxArrayLength = MaximumBytes,
                MaxStringContentLength = MaximumBytes, MaxNameTableCharCount = MaximumBytes, MaxBytesPerRead = 4096 };
            using (var reader = JsonReaderWriterFactory.CreateJsonReader(bytes, quotas)) document.Load(reader);
            var root = document.DocumentElement;
            if (root == null || root.GetAttribute("type") != "object") throw new InvalidDataException("Ability JSON requires one root object.");
            var top = Members(root, new HashSet<string>(new[] { "moddedAbilities" }, StringComparer.Ordinal));
            if (top.Length != 1 || top[0].GetAttribute("type") != "array") throw new InvalidDataException("Ability JSON requires a moddedAbilities array.");
            foreach (XmlElement entry in top[0].ChildNodes.OfType<XmlElement>())
            {
                if (entry.GetAttribute("type") != "object") throw new InvalidDataException("Ability entries must be objects.");
                foreach (var field in Members(entry, Fields))
                {
                    string type = field.GetAttribute("type");
                    if (type == "null" && field.Name != "Name") continue;
                    if (field.Name == "StatusEffectMods")
                    {
                        if (type != "array") throw new InvalidDataException("StatusEffectMods must be an array.");
                        foreach (XmlElement effect in field.ChildNodes.OfType<XmlElement>())
                        {
                            if (effect.GetAttribute("type") != "object") throw new InvalidDataException("Status-effect edits must be objects.");
                            foreach (var scalar in Members(effect, new HashSet<string>(new[] { "Value", "Duration" }, StringComparer.Ordinal)))
                                if (scalar.GetAttribute("type") != "number" && scalar.GetAttribute("type") != "null")
                                    throw new InvalidDataException("Status-effect values and durations must be JSON numbers or null.");
                        }
                    }
                    else if (type != (Strings.Contains(field.Name) ? "string" : Booleans.Contains(field.Name) ? "boolean" : "number"))
                        throw new InvalidDataException("Wrong JSON scalar type for " + field.Name + ".");
                }
            }
            AbilityModDocument parsed;
            using (var stream = new MemoryStream(bytes, false))
                parsed = (AbilityModDocument)new DataContractJsonSerializer(typeof(AbilityModDocument)).ReadObject(stream);
            if (parsed == null || parsed.Entries == null || parsed.Entries.Length > MaximumEntries)
                throw new InvalidDataException("Ability JSON requires at most 1000 entries.");
            var names = new HashSet<string>(StringComparer.InvariantCultureIgnoreCase);
            foreach (var entry in parsed.Entries)
            {
                if (entry == null) throw new InvalidDataException("Ability entries cannot be null.");
                entry.Validate();
                if (!names.Add(entry.Name)) throw new InvalidDataException("Duplicate ability or talent name: " + entry.Name);
            }
            return parsed.Entries.Select(entry => entry.Clone()).ToArray();
        }
        private static XmlElement[] Members(XmlElement element, HashSet<string> allowed)
        {
            var members = element.ChildNodes.OfType<XmlElement>().ToArray();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var member in members)
                if (!allowed.Contains(member.Name) || !seen.Add(member.Name)) throw new InvalidDataException("Unknown or duplicate JSON member: " + member.Name);
            return members;
        }
        public static AbilityModEntry Match(IEnumerable<AbilityModEntry> entries, string displayName, bool mainCharacter, bool partyMember)
        {
            return String.IsNullOrEmpty(displayName) ? null : entries.FirstOrDefault(entry => entry.AppliesTo(mainCharacter, partyMember)
                && String.Equals(entry.Name, displayName, StringComparison.InvariantCultureIgnoreCase));
        }
    }
}
