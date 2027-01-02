using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Xml;

namespace NewIEMod.Core
{
    /// <summary>One confined snapshot for parsing, review and revalidation.</summary>
    public static class WatcherCharacterFile
    {
        public static readonly string[] Fields = { "Might", "Constitution", "Dexterity", "Perception",
            "Intellect", "Resolve", "Athletics", "Lore", "Mechanics", "Stealth", "Survival" };

        internal static void InspectRewrite(byte[] bytes)
        {
            // DataContractJsonSerializer silently ignores unknown fields, including
            // misspellings that would remove a requested override during editing.
            var quotas = new XmlDictionaryReaderQuotas { MaxDepth=8, MaxStringContentLength=4096,
                MaxArrayLength=CharacterStatFile.MaximumBytes, MaxNameTableCharCount=8192 };
            var doc = new XmlDocument { XmlResolver=null };
            using (var reader=JsonReaderWriterFactory.CreateJsonReader(bytes,quotas)) doc.Load(reader);
            var root=doc.DocumentElement;
            var array=root==null ? null : root.FirstChild as XmlElement;
            if (root==null || root.ChildNodes.Count!=1 || root.GetAttribute("type")!="object" ||
                array==null || array.Name!="companionStats" || array.GetAttribute("type")!="array")
                throw new InvalidDataException("Use one companionStats array. Check capitalization and remove extra fields.");
            int index=0;
            foreach (XmlElement row in array.ChildNodes)
            {
                string at="Entry "+(++index)+" • ";
                if (index>CharacterStatFile.MaximumEntries || row.GetAttribute("type")!="object")
                    throw new InvalidDataException(at+"Expected a character object within the 1,000-entry limit.");
                var keys=new HashSet<string>(StringComparer.Ordinal);
                foreach (XmlElement field in row.ChildNodes)
                {
                    string key=field.Name;
                    var expected=Fields.Concat(new[]{"Name"}).FirstOrDefault(k=>String.Equals(k,key,StringComparison.OrdinalIgnoreCase));
                    if (key!=expected) throw new InvalidDataException(at+"Unknown field "+key+". "+
                        (expected==null ? "Use Name or a supported attribute or skill." : "Use "+expected+"."));
                    if (!keys.Add(key)) throw new InvalidDataException(at+"Repeated field "+key+".");
                    if (key=="Name")
                    {
                        if (field.GetAttribute("type")!="string") throw new InvalidDataException(at+"Name must be text.");
                        continue;
                    }
                    string type=field.GetAttribute("type");
                    if (type=="null") continue;
                    int n, low=Array.IndexOf(Fields,key)<6 ? 1 : -1000;
                    if (type!="number" || !Int32.TryParse(field.InnerText, NumberStyles.AllowLeadingSign,
                        CultureInfo.InvariantCulture,out n) || n<low || n>1000)
                        throw new InvalidDataException(at+key+" must be a whole number from "+low+" to 1000.");
                }
            }
        }
        public static string[] Browse(string root, string folder, CharacterStatFileFormat format)
        {
            string prefix=CharacterStatFile.ValidatePath(folder+"/example.json");
            string path=ConfinedFile.ResolvePath(root,prefix);
            string ext=format==CharacterStatFileFormat.OriginalXml ? ".xml" : ".json";
            return ConfinedFile.EnumerateReadableChildNames(Path.GetDirectoryName(path),
                name=>name.EndsWith(ext,StringComparison.OrdinalIgnoreCase)).Take(256)
                .OrderBy(x=>x,StringComparer.OrdinalIgnoreCase).Select(x=>folder+"/"+x).ToArray();
        }
        public static byte[] Read(string root, string path)
        {
            using (var file=ConfinedFile.OpenRead(root,CharacterStatFile.ValidatePath(path)))
            {
                if (file.Length>CharacterStatFile.MaximumBytes) throw new InvalidDataException("Limit files to one MiB.");
                var bytes=new byte[(int)file.Length];
                for (int i=0;i<bytes.Length;)
                {
                    int n=file.Read(bytes,i,bytes.Length-i);
                    if (n==0) throw new EndOfStreamException();
                    i+=n;
                }
                if (file.ReadByte()!=-1) throw new InvalidDataException("File changed during read.");
                return bytes;
            }
        }
        public static string Stamp(byte[] bytes,string scope)
        {
            // Bind consent to the exact bytes, selected file and import policy.
            using (var hash=SHA256.Create())
                return Convert.ToBase64String(hash.ComputeHash(Encoding.UTF8.GetBytes(scope+"\n"+
                    Convert.ToBase64String(hash.ComputeHash(bytes)))));
        }
        public const string IdentityPrefix="@id:";
        public static void ValidateRecipient(string name)
        {
            if (!name.StartsWith(IdentityPrefix,StringComparison.OrdinalIgnoreCase)) return;
            Guid id;
            if (!Guid.TryParseExact(name.Substring(IdentityPrefix.Length),"D",out id) || id==Guid.Empty)
                throw new ArgumentException("After @id: enter a nonempty persistent actor ID with hyphens.");
        }
        public static byte[] Encode(CharacterStatEntry[] rows, CharacterStatFileFormat format)
        {
            if (rows==null || rows.Length>CharacterStatFile.MaximumEntries) throw new InvalidDataException("Too many entries.");
            using (var stream=new MemoryStream())
            {
                if (format==CharacterStatFileFormat.RewriteJson)
                    new DataContractJsonSerializer(typeof(RewriteCharacterStatDocument)).WriteObject(stream,
                        new RewriteCharacterStatDocument { Entries=rows });
                else
                {
                    using (var writer=XmlWriter.Create(stream,new XmlWriterSettings { Encoding=new UTF8Encoding(false,true) }))
                    {
                        writer.WriteStartElement("root");
                        foreach (var row in rows)
                        {
                            if (row.Name=="Main Character")
                                throw new InvalidDataException("Main Character identifies the Watcher only in JSON. Enter the Watcher's exact name for original XML.");
                            if (row.Name.StartsWith(IdentityPrefix,StringComparison.OrdinalIgnoreCase))
                                throw new InvalidDataException("Original XML matches names. Replace the actor ID with an unambiguous name before export.");
                            if (row.Attributes.Any(n=>!n.HasValue) || row.SkillBonuses.Any(n=>n.HasValue))
                                throw new InvalidDataException("Original XML needs all six base attributes and cannot store skill bonuses.");
                            writer.WriteStartElement("NPC");
                            writer.WriteAttributeString("name",row.Name);
                            for (int i=0;i<6;i++) writer.WriteElementString(Fields[i],row.Attributes[i].Value.ToString(CultureInfo.InvariantCulture));
                            writer.WriteEndElement();
                        }
                        writer.WriteEndElement();
                    }
                }
                byte[] result=stream.ToArray();
                CharacterStatFile.Parse(result,format);
                return result;
            }
        }
        public static void Create(string root,string path,CharacterStatFileFormat format,CharacterStatEntry[] rows)
        {
            path=CharacterStatFile.ValidatePath(path,true);
            string ext=format==CharacterStatFileFormat.RewriteJson ? ".json" : ".xml";
            if (!path.EndsWith(ext,StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Use "+ext+" for this format.");
            var bytes=Encode(rows,format);
            ConfinedFile.CreateNew(root,path,stream=>stream.Write(bytes,0,bytes.Length));
            if (!Read(root,path).SequenceEqual(bytes)) throw new IOException("Could not verify the new file. Check it before retrying.");
        }
    }
}
