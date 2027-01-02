using System;
using System.IO;
using System.Linq;
using System.Text;

namespace NewIEMod.Core
{
    [Serializable]
    public struct WatcherBacker
    {
        public string Actor, Original, Replacement;
        public bool SameTarget(WatcherBacker item) => Actor==item.Actor && Original==item.Original;
        public string Display => String.IsNullOrEmpty(Replacement) ? Original : Replacement;
    }

    public static class WatcherAppearanceFiles
    {
        public static string[] Browse(string custom,bool png)
        {
            string suffix=png ? ".png" : ".xml";
            return ConfinedFile.EnumerateReadableChildNames(custom,name=>name.EndsWith(suffix,StringComparison.OrdinalIgnoreCase))
                .Take(256).OrderBy(s=>s,StringComparer.OrdinalIgnoreCase).ToArray();
        }
        public static MemorialFileEntry[] Memorials(string custom,string file)
        {
            using (var stream=ConfinedFile.OpenRead(custom,file)) return MemorialFile.Read(stream);
        }
        public static bool CoversMemorials(int entries,int start,int count)
        {
            return start>=0 && count>=0 && (long)start+count<=entries;
        }
        public static WatcherBacker[] Read(string custom)
        {
            using (var stream=ConfinedFile.OpenRead(custom,"BackerNames.tsv"))
            {
                var bytes=PresentationAssetFile.ReadBytes(stream,262144,"Backer names");
                var text=new UTF8Encoding(false,true).GetString(bytes).TrimStart('\ufeff');
                var lines=text.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries);
                if (lines.Length==0 || lines.Length>256) throw new InvalidDataException("Provide one to 256 backer names.");
                var result=new WatcherBacker[lines.Length];
                for (int i=0;i<lines.Length;i++)
                {
                    string[] fields=lines[i].TrimEnd('\r').Split('\t');
                    if (fields.Length!=3) throw new InvalidDataException("Expected three tab-separated fields on row "+(i+1)+".");
                    result[i]=new WatcherBacker {Actor=fields[0],Original=fields[1],Replacement=fields[2]};
                }
                Validate(result);
                return result;
            }
        }
        public static void Validate(WatcherBacker[] entries)
        {
            if (entries==null || entries.Length>256) throw new ArgumentException("Only 256 backer overrides are supported.");
            for (int i=0;i<entries.Length;i++)
            {
                var row=entries[i];
                if (String.IsNullOrWhiteSpace(row.Actor) || row.Actor.Length>180 ||
                    !(row.Actor.StartsWith("NPC_BACKER",StringComparison.OrdinalIgnoreCase) ||
                      row.Actor.StartsWith("NPC_Visceris",StringComparison.OrdinalIgnoreCase)) ||
                    String.IsNullOrWhiteSpace(row.Original) || row.Original.Length>120 || row.Replacement==null ||
                    row.Replacement.Length>80 || row.Replacement.Trim()!=row.Replacement ||
                    row.Actor.Any(Char.IsControl) || row.Original.Any(Char.IsControl) || row.Replacement.Any(Char.IsControl) ||
                    row.Replacement.IndexOfAny(new[]{'<','>','[',']'})>=0 || entries.Take(i).Any(row.SameTarget))
                    throw new ArgumentException("Invalid or duplicate backer entry on row "+(i+1)+".");
            }
        }
        public static WatcherBacker[] Put(WatcherBacker[] entries,WatcherBacker target,bool remove)
        {
            var result=entries.Where(e=>!e.SameTarget(target)).ToList();
            if (!remove) result.Add(target);
            var next=result.ToArray();
            Validate(next);
            return next;
        }
        public static WatcherBacker[] Filter(WatcherBacker[] entries,string search)
        {
            if (String.IsNullOrEmpty(search)) return entries;
            return entries.Where(b=>(b.Original??"").IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0 ||
                (b.Actor??"").IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0 ||
                (b.Display??"").IndexOf(search,StringComparison.OrdinalIgnoreCase)>=0).ToArray();
        }
        public static WatcherBacker[] Merge(WatcherBacker[] entries,WatcherBacker[] preview)
        {
            Validate(preview);
            var next=entries.Where(b=>!preview.Any(b.SameTarget)).Concat(preview).ToArray();
            Validate(next);
            return next;
        }
    }
}
