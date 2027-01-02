using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml;

namespace NewIEMod.Core
{
    public readonly struct MemorialFileEntry
    {
        internal MemorialFileEntry(string name, string text)
        {
            Name = name;
            Text = text;
        }

        public string Name { get; }
        public string Text { get; }
    }

    public static class MemorialFile
    {
        public const int MaximumBytes = 8 * 1024 * 1024;
        public const int MaximumElementLevels = 16;

        public static MemorialFileEntry[] Read(Stream stream)
        {
            var bytes = PresentationAssetFile.ReadBytes(stream, MaximumBytes, "Memorial XML");
            var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null,
                MaxCharactersInDocument = MaximumBytes };
            XmlDocument document;
            using (var snapshot = new MemoryStream(bytes, false))
                document = BoundedXml.Load(snapshot, settings, MaximumElementLevels, "Memorial XML");
            if (document.DocumentElement == null) throw new ArgumentException("Memorial XML has no root element.");

            var entries = new List<MemorialFileEntry>();
            foreach (XmlElement entry in document.DocumentElement.ChildNodes.OfType<XmlElement>())
            {
                var fields = entry.ChildNodes.OfType<XmlElement>().ToArray();
                if (fields.Length != 2) throw new ArgumentException("Each memorial entry must contain its name and text.");
                entries.Add(new MemorialFileEntry(fields[0].InnerText, fields[1].InnerText));
            }
            if (entries.Count == 0) throw new ArgumentException("Memorial XML contains no entries.");
            return entries.ToArray();
        }
    }
}
