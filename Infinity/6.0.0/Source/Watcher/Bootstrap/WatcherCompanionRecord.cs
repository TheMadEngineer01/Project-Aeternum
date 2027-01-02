#if BEPINEX
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using NewIEMod.Core;

namespace NewIEMod
{
    // Immutable local records for a particular save. Never open the save for writing.
    internal static class WatcherCompanionRecord
    {
        private const int MaxArchive = 64 * 1024 * 1024; // Same bound as HostSafetyRoster.
        private const int MaxDocument = 4096, MaxCompanions = 11;
        private const string Extension = ".savegame";
        private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);

        private static void Require(bool valid)
        {
            if (!valid) throw new InvalidDataException("Invalid companion edit record or save identity.");
        }

        internal static string Key(string saves, string leaf)
        {
            Require(!String.IsNullOrWhiteSpace(saves) && Path.IsPathRooted(saves) &&
                !String.IsNullOrWhiteSpace(leaf) && leaf.Length <= 255 &&
                leaf.EndsWith(Extension, StringComparison.OrdinalIgnoreCase) &&
                !String.IsNullOrWhiteSpace(leaf.Substring(0, leaf.Length - Extension.Length)) &&
                leaf.IndexOfAny(Path.GetInvalidFileNameChars()) == -1 &&
                String.Equals(leaf, Path.GetFileName(leaf), StringComparison.Ordinal));
            // The delimiter cannot appear in a valid leaf. Never key on the display title.
            byte[] prefix = Utf8.GetBytes(leaf + "\0");
            using (var file = ConfinedFile.OpenRead(saves, leaf))
            using (var hash = SHA256.Create())
            {
                long size = file.Length;
                Require(size >= 22 && size <= MaxArchive);
                hash.TransformBlock(prefix, 0, prefix.Length, prefix, 0);
                var buffer = new byte[65536];
                for (long remaining = size; remaining > 0;)
                {
                    int count = file.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                    Require(count > 0);
                    hash.TransformBlock(buffer, 0, count, buffer, 0);
                    remaining -= count;
                }
                Require(file.ReadByte() == -1 && file.Length == size);
                hash.TransformFinalBlock(buffer, 0, 0);
                return BitConverter.ToString(hash.Hash).Replace("-", "").ToLowerInvariant();
            }
        }

        private static string RelativePath(string root, string key, Guid session)
        {
            Require(!String.IsNullOrWhiteSpace(root) && Path.IsPathRooted(root) && session != Guid.Empty &&
                key != null && key.Length == 64 && key.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f')));
            return Path.Combine("CompanionEdits", key + ".xml");
        }

        private static byte[] Existing(string root, string path)
        {
            Stream stream;
            try { stream = ConfinedFile.OpenRead(root, path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            using (stream)
            {
                Require(stream.Length > 0 && stream.Length <= MaxDocument);
                var bytes = new byte[(int)stream.Length];
                for (int offset = 0; offset < bytes.Length;)
                {
                    int count = stream.Read(bytes, offset, bytes.Length - offset);
                    Require(count > 0);
                    offset += count;
                }
                Require(stream.ReadByte() == -1);
                return bytes;
            }
        }

        private static void CheckValues(Guid actor, int[] fields)
        {
            Require(actor != Guid.Empty && fields != null && fields.Length == 12);
            bool any = false;
            for (int i = 0; i < 6; i++)
            {
                int desired = fields[i], original = fields[i + 6];
                if (desired == 0 && original == 0) continue;
                Require(desired >= 1 && desired <= 1000 && original >= 1 && original <= 1000);
                any = true;
            }
            Require(any);
        }

        private static byte[] Encode(string key, Guid session, Dictionary<Guid, int[]> values)
        {
            Require(values != null && values.Count > 0 && values.Count <= MaxCompanions);
            using (var memory = new MemoryStream())
            {
                using (var xml = XmlWriter.Create(memory, new XmlWriterSettings { Encoding = Utf8, OmitXmlDeclaration = true }))
                {
                    xml.WriteStartElement("CompanionEdits");
                    xml.WriteAttributeString("version", "1");
                    xml.WriteAttributeString("key", key);
                    xml.WriteAttributeString("session", session.ToString("N"));
                    foreach (var pair in values.OrderBy(p => p.Key))
                    {
                        var fields = pair.Value == null ? null : (int[])pair.Value.Clone();
                        CheckValues(pair.Key, fields);
                        xml.WriteStartElement("Companion");
                        xml.WriteAttributeString("id", pair.Key.ToString("N"));
                        xml.WriteAttributeString("values", String.Join(",", fields.Select(n => n.ToString(CultureInfo.InvariantCulture))));
                        xml.WriteEndElement();
                    }
                    xml.WriteEndElement();
                }
                Require(memory.Length <= MaxDocument);
                return memory.ToArray();
            }
        }

        internal static Dictionary<Guid, int[]> Read(string root, string key, Guid session)
        {
            var bytes = Existing(root, RelativePath(root, key, session));
            var result = new Dictionary<Guid, int[]>();
            if (bytes == null) return result;
            using (var input = new MemoryStream(bytes, false))
            using (var xml = XmlReader.Create(input, new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxDocument }))
            {
                Require(xml.Read() && xml.NodeType == XmlNodeType.Element && xml.Name == "CompanionEdits" &&
                    xml.AttributeCount == 3 && xml.GetAttribute("version") == "1" &&
                    xml.GetAttribute("key") == key && xml.GetAttribute("session") == session.ToString("N"));
                while (xml.Read() && xml.NodeType == XmlNodeType.Element)
                {
                    Require(result.Count < MaxCompanions && xml.Name == "Companion" &&
                        xml.IsEmptyElement && xml.AttributeCount == 2);
                    Guid id;
                    Require(Guid.TryParseExact(xml.GetAttribute("id"), "N", out id) && !result.ContainsKey(id));
                    string[] parts = (xml.GetAttribute("values") ?? "").Split(',');
                    Require(parts.Length == 12);
                    var fields = new int[12];
                    for (int i = 0; i < fields.Length; i++)
                        Require(Int32.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out fields[i]));
                    CheckValues(id, fields);
                    result.Add(id, fields);
                }
                Require(xml.NodeType == XmlNodeType.EndElement && xml.Name == "CompanionEdits" && !xml.Read());
            }
            // Only the single canonical form we produced is accepted.
            Require(bytes.SequenceEqual(Encode(key, session, result)));
            return result;
        }

        internal static void Write(string root, string key, Guid session, Dictionary<Guid, int[]> values)
        {
            string path = RelativePath(root, key, session);
            byte[] document = Encode(key, session, values);
            var current = Existing(root, path);
            if (current != null)
            {
                if (!current.SequenceEqual(document))
                    throw new IOException("A different companion edit record already exists for this save.");
                return;
            }
            // The confined create publishes a flushed file atomically only if the slot is still vacant.
            ConfinedFile.CreateNew(root, path, stream => stream.Write(document, 0, document.Length));
        }
    }
}
#endif
