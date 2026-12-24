#if BEPINEX
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace NewIEMod
{
    // Read only the Pillars 3.10 roster contract. Never load a type named by
    // a save, run the game's object deserializer or write to a save archive.
    internal sealed class HostSafetyRoster
    {
        private const int MaxMembers = 12;
        private const int MaxArchive = 64 * 1024 * 1024;
        private const int MaxObjects = 32 * 1024 * 1024;
        private const int MaxMetadata = 256 * 1024;
        private static readonly byte[] ObjectStart = Encoding.ASCII.GetBytes("\x01\x04Root\x01\nObjectName\x01\tLevelName");
        private static readonly byte[] PartyName = Encoding.ASCII.GetBytes("\rPartyMemberAI");
        private static readonly byte[] SlotKey = Encoding.ASCII.GetBytes("\x0c" + "AssignedSlot");
        private static readonly UTF8Encoding Strict = new UTF8Encoding(false, true);
        private readonly HashSet<Guid> actors = new HashSet<Guid>();
        private readonly HashSet<int> occupied = new HashSet<int>();
        private readonly byte[] data;
        private int offset, end, primary, highest = -1;

        private HostSafetyRoster(byte[] bytes) { data = bytes; }

        internal static int RequiredSlots(string root, string fileName)
        {
            if (String.IsNullOrWhiteSpace(root) || String.IsNullOrWhiteSpace(fileName) ||
                !fileName.EndsWith(".savegame", StringComparison.OrdinalIgnoreCase) ||
                fileName.IndexOfAny(Path.GetInvalidFileNameChars()) != -1 ||
                !String.Equals(Path.GetFileName(fileName), fileName, StringComparison.Ordinal))
                throw new InvalidDataException("Invalid save selection.");
            string path = Path.Combine(root, fileName);
            Require((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                // Native saves use single-disk ZIPs without comments or ZIP64.
                // Bound directory allocation before ZipArchive materializes it.
                Require(stream.Length >= 22 && stream.Length <= MaxArchive);
                stream.Position = stream.Length - 22;
                var trailer = new byte[22];
                Require(stream.Read(trailer, 0, trailer.Length) == trailer.Length &&
                    BitConverter.ToInt32(trailer, 0) == 0x06054b50 && BitConverter.ToInt32(trailer, 4) == 0 &&
                    BitConverter.ToUInt16(trailer, 8) == BitConverter.ToUInt16(trailer, 10) &&
                    BitConverter.ToUInt16(trailer, 20) == 0);
                int count = BitConverter.ToUInt16(trailer, 10);
                long length = BitConverter.ToUInt32(trailer, 12);
                Require(count >= 3 && count <= 4096 && length <= 2097152 &&
                    length + BitConverter.ToUInt32(trailer, 16) == stream.Length - 22);
                stream.Position = 0;
                using (var zip = new ZipArchive(stream, ZipArchiveMode.Read))
                {
                    var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    Require(zip.Entries.Count == count);
                    int portraits = 0;
                    foreach (var entry in zip.Entries)
                    {
                        string name = entry.FullName;
                        Require(name.Length > 0 && name.Length <= 255 && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0 &&
                            name != "." && name != ".." && names.Add(name));
                        int index;
                        if (!name.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                            !Int32.TryParse(Path.GetFileNameWithoutExtension(name), out index)) continue;
                        Require(index >= 0 && index < MaxMembers && entry.Length > 0);
                        portraits++;
                    }
                    CheckMetadata(Read(zip.GetEntry("saveinfo.xml"), MaxMetadata));
                    return new HostSafetyRoster(Read(zip.GetEntry("MobileObjects.save"), MaxObjects)).Inspect(portraits);
                }
            }
        }

        private static byte[] Read(ZipArchiveEntry entry, int maximum)
        {
            Require(entry != null && entry.Length > 0 && entry.Length <= maximum);
            var data = new byte[(int)entry.Length];
            using (var input = entry.Open())
            {
                int offset = 0;
                while (offset < data.Length)
                {
                    int n = input.Read(data, offset, data.Length - offset);
                    Require(n > 0);
                    offset += n;
                }
                Require(input.ReadByte() == -1);
            }
            return data;
        }

        private static void CheckMetadata(byte[] xml)
        {
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaxMetadata };
            bool properties = false, version = false, session = false, map = false;
            using (var reader = XmlReader.Create(new MemoryStream(xml, false), settings))
            {
                while (reader.Read())
                {
                    if (reader.NodeType != XmlNodeType.Element) continue;
                    Require(reader.Depth < 32);
                    if (reader.Depth == 0)
                        Require(reader.Name == "Complex" && reader.GetAttribute("name") == "Root" &&
                            reader.GetAttribute("type") == "SaveGameInfo, Assembly-CSharp");
                    else if (reader.Depth == 1)
                    {
                        Require(!properties && reader.Name == "Properties");
                        properties = true;
                    }
                    else if (reader.Depth == 2)
                    {
                        string value = reader.GetAttribute("value");
                        switch (reader.GetAttribute("name"))
                        {
                            case "SessionID":
                                Guid id;
                                Require(!session && reader.Name == "Simple" && Guid.TryParse(value, out id) && id != Guid.Empty);
                                session = true;
                                break;
                            case "SaveVersion":
                                Require(!version && reader.Name == "Simple" && value == "2");
                                version = true;
                                break;
                            case "MapName":
                                Require(!map && reader.Name == "Simple" && !String.IsNullOrWhiteSpace(value));
                                map = true;
                                break;
                        }
                    }
                }
            }
            Require(properties && session && version && map);
        }

        private int Inspect(int portraits)
        {
            // SharpSerializer size-optimized stream. A standalone Int32 count
            // precedes independently typed ObjectPersistencePacket records.
            end = data.Length;
            Require(Number() == 1 && Text() == "Root" && Number() == 1 && Text() == "System.Int32, mscorlib");
            Node(6, 0, 0);
            Require(Byte() == 1);
            int packets = Int32Value();
            Require(packets > 0 && packets <= 65536);
            int packet = offset;
            for (int i = 0; i < packets; i++)
            {
                int width = data[packet];
                Require(width == 1 || width == 2);
                int first = packet + width + 1;
                Require(Match(first, ObjectStart) && (width == 2 || data[packet + 1] >= 17));
                int next = Find(ObjectStart, first + ObjectStart.Length, data.Length);
                end = next < 0 ? data.Length : next - (data[next - 2] == 1 && data[next - 1] >= 17 ? 2 : 3);
                Require(end - packet >= 128 && (i == packets - 1) == (next < 0));
                int party = Find(PartyName, packet, end);
                int slot = Find(SlotKey, packet, end);
                if (party >= 0 || slot >= 0)
                {
                    Require(party >= 0 && slot > party && Find(PartyName, party + 1, end) < 0 &&
                        Find(SlotKey, slot + 1, end) < 0);
                    InspectActor(packet, party);
                }
                packet = end;
            }
            // Portrait count is only an independent cross-check. A party of
            // six can still occupy slot twelve. Animal companions are separate.
            Require(primary > 0 && primary == portraits && highest >= 0);
            return highest + 1;
        }

        private void InspectActor(int packet, int namePosition)
        {
            offset = packet;
            var names = Table();
            var types = Table();
            Require(names.Length >= 20 && names[0] == "Root" && names[6] == "GUID" &&
                names[7] == "ObjectID" && names[16] == "ComponentPackets" && names[17] == null &&
                names[18] == "TypeString" && names[19] == "Variables" &&
                types.Length >= 5 && types[0] == "ObjectPersistencePacket, Assembly-CSharp" &&
                types[1] == null && types[2] == "ComponentPersistencePacket, Assembly-CSharp" &&
                types[3] == "System.String, mscorlib" && types[4] == "System.Object, mscorlib");
            Node(2, 0, 0);
            Require(Number() == 13);
            for (int i = 1; i <= 3; i++) { Node(6, i, 1); Text(); }
            for (int i = 4; i <= 5; i++) { Node(6, i, 1); Require(Byte() == 1 && Byte() <= 1); }
            Node(6, 6, 1);
            Require(Byte() == 1);
            var guid = GuidValue();
            Node(6, 7, 1);
            Guid other;
            Require(guid != Guid.Empty && Guid.TryParse(Text(), out other) && other == guid && actors.Add(guid));
            // Skip unrelated component bodies. Validate both the enclosing
            // component and every key and typed value in its 3.10 dictionary.
            Require(namePosition >= offset + 13);
            offset = namePosition - 13;
            Node(2, 17, 1);
            Require(Number() == 2);
            Node(6, 18, 1);
            Require(Text() == "PartyMemberAI");
            Node(3, 19, 1);
            Require(Number() == 3 && Number() == 4 && Number() == 0 && Number() == 11);
            Integer(types, "FormationStyle");
            int slot = Integer(types, "AssignedSlot");
            bool secondary = Flag(types, "Secondary");
            Flag(types, "AddedThroughScript");
            Reference(types, "m_prevWaypoint");
            Reference(types, "m_currentWaypoint");
            bool inSlot = Flag(types, "IsInSlot");
            bool active = Flag(types, "IsActiveInParty");
            Reference(types, "Summoner");
            Integer(types, "SummonType", "AIController+AISummonType, Assembly-CSharp");
            Integer(types, "Aggression", "AIController+AggressionType, Assembly-CSharp");
            Require(inSlot == active);
            if (!active) { Require(slot == -1); return; }
            Require(slot >= 0 && occupied.Add(slot));
            if (secondary)
            {
                // A reduced save can legitimately retain its pet at 12..17
                // until the game reassigns it. Never count a pet as primary.
                Require(slot >= 6 && slot < 60);
                return;
            }
            Require(slot < MaxMembers);
            primary++;
            highest = Math.Max(highest, slot);
        }

        private string[] Table()
        {
            int count = Number();
            Require(count > 0 && count <= 2048);
            var table = new string[count];
            for (int i = 0; i < count; i++) table[i] = Text();
            return table;
        }

        private void Key(string key) { Node(6, 17, 1); Require(Text() == key); }

        private void Scalar(string[] types, string type)
        {
            Require(Byte() == 6 && Number() == 17);
            int index = Number();
            Require(index >= 0 && index < types.Length && types[index] == type && Byte() == 1);
        }

        private int Integer(string[] types, string key, string type = "System.Int32, mscorlib")
        {
            Key(key);
            Scalar(types, type);
            return Int32Value();
        }

        private bool Flag(string[] types, string key)
        {
            Key(key);
            Scalar(types, "System.Boolean, mscorlib");
            int value = Byte();
            Require(value <= 1);
            return value == 1;
        }

        private void Reference(string[] types, string key)
        {
            Key(key);
            if (offset < end && data[offset] == 5) Node(5, 17, 1);
            else { Scalar(types, "System.Guid, mscorlib"); GuidValue(); }
        }

        private void Node(int kind, int name, int type) { Require(Byte() == kind && Number() == name && Number() == type); }
        private int Byte() { Require(offset < end); return data[offset++]; }
        private int Number()
        {
            switch (Byte())
            {
                case 0: return 0;
                case 1: return Byte();
                case 2: return Byte() | (Byte() << 8);
                case 4: return Int32Value();
                default: throw new InvalidDataException("Invalid save record width.");
            }
        }

        private int Int32Value()
        {
            Require(end - offset >= 4);
            offset += 4;
            return BitConverter.ToInt32(data, offset - 4);
        }

        private Guid GuidValue()
        {
            Require(end - offset >= 16);
            var bytes = new byte[16];
            Buffer.BlockCopy(data, offset, bytes, 0, 16);
            offset += 16;
            return new Guid(bytes);
        }

        private string Text()
        {
            int present = Byte();
            if (present == 0) return null;
            Require(present == 1);
            int n = Byte();
            if (n >= 128) n = (n & 127) | (Byte() << 7);
            Require(n <= 8192 && n <= end - offset);
            offset += n;
            return Strict.GetString(data, offset - n, n);
        }

        private bool Match(int position, byte[] needle)
        {
            if (position < 0 || position > data.Length - needle.Length) return false;
            for (int j = 0; j < needle.Length; j++)
                if (data[position + j] != needle[j]) return false;
            return true;
        }

        private int Find(byte[] needle, int first, int limit)
        {
            int last = limit - needle.Length;
            while (first <= last)
            {
                int at = Array.IndexOf(data, needle[0], first, last - first + 1);
                if (at < 0) break;
                if (Match(at, needle)) return at;
                first = at + 1;
            }
            return -1;
        }

        private static void Require(bool condition)
        {
            if (!condition) throw new InvalidDataException("Unrecognized or ambiguous 3.10 party data.");
        }
    }
}
#endif
