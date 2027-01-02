using System.IO;
using System.Xml;

namespace NewIEMod.Core
{
    internal static class BoundedXml
    {
        internal static XmlDocument Load(Stream snapshot, XmlReaderSettings settings, int maximumElementLevels, string description)
        {
            // Count the root as level one and scan the entire snapshot before constructing a tree.
            using (var reader = XmlReader.Create(snapshot, settings))
                while (reader.Read())
                    if (reader.NodeType == XmlNodeType.Element && reader.Depth >= maximumElementLevels)
                        throw new InvalidDataException(description + " exceeds its limit of " + maximumElementLevels + " XML element levels.");

            snapshot.Position = 0;
            var document = new XmlDocument { XmlResolver = null };
            using (var reader = XmlReader.Create(snapshot, settings)) document.Load(reader);
            return document;
        }
    }
}
