using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Xml;

namespace NewIEMod
{
    // Both reference stores have the same 3.10.0.90434 base game variable file.
    // Do not generalize a naming convention into a flag type. Only recognize
    // consecutive, explicitly numbered entries in the author's own documentation.
    internal static class WatcherJournalRanges
    {
        const string Known = "0D2764B45A8BF322A47858D7CA055C76901623A00C2DDC1733D8A1339215A246";
        static readonly Dictionary<string,int> ranges = new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        static bool loaded;

        internal static int Maximum(string text)
        {
            if (String.IsNullOrEmpty(text) || text.Length > 1500 ||
                Regex.IsMatch(text, @"(?i)etc\b|template|\.\.\.|…|[<>]|\b(?:and up|or more|unused|reserved)\b")) return -1;
            string[] fields = Regex.Split(text.Trim().TrimEnd(';'), @"[;,\s]+(?=\d+\s*=)");
            if (fields.Length < 2 || fields.Length > 24) return -1;
            for (int n = 0; n < fields.Length; ++n)
                if (!Regex.IsMatch(fields[n].Trim(), "^" + n.ToString(CultureInfo.InvariantCulture) + @"\s*=\s*[^0-9=;]+$"))
                    return -1;
            return fields.Length - 1;
        }

        static void Load(string path)
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 4*1024*1024) return;
            var bytes = File.ReadAllBytes(path);
            using (var hash = SHA256.Create())
                if (BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","") != Known) return;
            var doc = new XmlDocument { XmlResolver = null };
            using (var stream = new MemoryStream(bytes,false))
            using (var reader = XmlReader.Create(stream,new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null, MaxCharactersInDocument = 4194304 })) doc.Load(reader);
            foreach (XmlNode row in doc.SelectNodes("/GlobalVariablesData/GlobalVariables/GlobalVariable"))
            {
                string key = row["Tag"]?.InnerText;
                if (String.IsNullOrWhiteSpace(key)) continue;
                int maximum = Maximum(row["Comments"]?.InnerText);
                int initial;
                if (ranges.ContainsKey(key) || !Int32.TryParse(row["InitialValue"]?.InnerText, out initial) ||
                    initial < 0 || initial > maximum) maximum = -1;
                ranges[key] = maximum;
            }
        }

        internal static int Limit(string path, string name, int current)
        {
            if (!loaded)
            {
                loaded = true;
                try { Load(path); }
                catch (Exception) { ranges.Clear(); }
            }
            int max;
            return name != null && ranges.TryGetValue(name, out max) && current >= 0 && current <= max ? max : -1;
        }
    }
}
