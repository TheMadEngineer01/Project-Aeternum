using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        sealed class Entry
        {
            internal string Id, Name, Text;
            internal bool Native, Star;
            internal int Group;
        }
        static readonly List<Entry> lines = new List<Entry>();
        static readonly UTF8Encoding strictUtf8 = new UTF8Encoding(false,true);
        static bool confirmHistory;
        static string historyNotice="", snapshotName="", pendingAction="", pendingFile="", pendingDigest="";
        static int retention=128;
        static string SnapshotPath(string label)
        {
            if (label==null || !Regex.IsMatch(label,@"\A[a-zA-Z0-9_-]{0,48}\z")) throw new InvalidDataException();
            string dir=Path.Combine(Root,"InfinityToolkit");
            if (!Directory.Exists(dir) || (File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) throw new IOException();
            string path=Path.Combine(dir,Project+(label.Length==0 ? "" : "."+label)+".dialogue.tsv");
            if (File.Exists(path) && (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) throw new IOException();
            return path;
        }
        static string EncodeField(string value,int max)
        {
            if (value==null || value.Length>max || value.IndexOf('\0')>=0) throw new InvalidDataException();
            return Convert.ToBase64String(strictUtf8.GetBytes(value));
        }
        static string DecodeField(string field,int max)
        {
            string value=strictUtf8.GetString(Convert.FromBase64String(field));
            if (value.Length>max || value.IndexOf('\0')>=0) throw new InvalidDataException();
            return value;
        }
        static List<Entry> ReadEntries(string path)
        {
            if (new FileInfo(path).Length>12*1024*1024) throw new InvalidDataException();
            var result=new List<Entry>();
            using (var f=new StreamReader(path,strictUtf8,false))
            {
                string header=f.ReadLine();
                bool legacy=header=="InfinityHistory1\t"+Project;
                if (!legacy && header!="InfinityHistory2\t"+Project) throw new InvalidDataException();
                string row;
                while ((row=f.ReadLine())!=null)
                {
                    var parts=row.Split('\t');
                    if (result.Count>=(legacy?128:512) || parts.Length!=(legacy?4:6) || (parts[0]!="0" && parts[0]!="1"))
                        throw new InvalidDataException();
                    var entry=new Entry { Native=parts[0]=="1",Id=DecodeField(parts[1],256),
                        Name=DecodeField(parts[2],512),Text=DecodeField(parts[3],4096) };
                    if (!legacy)
                    {
                        if (!int.TryParse(parts[4],NumberStyles.None,CultureInfo.InvariantCulture,out entry.Group) ||
                            entry.Group>1000000000 || (parts[5]!="0" && parts[5]!="1")) throw new InvalidDataException();
                        entry.Star=parts[5]=="1";
                    }
                    result.Add(entry);
                }
            }
            return result;
        }
        static string SnapshotDigest(string path)
        {
            if (!File.Exists(path)) return "";
            ReadEntries(path);
            return Digest(path);
        }
        static void SaveEntries(string path,string expected)
        {
            if (lines.Count==0 || lines.Count>512) throw new InvalidDataException();
            var temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                using (var output=new StreamWriter(new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None),strictUtf8))
                {
                    output.WriteLine("InfinityHistory2\t"+Project);
                    foreach (Entry line in lines)
                        output.WriteLine((line.Native?"1":"0")+"\t"+EncodeField(line.Id,256)+"\t"+EncodeField(line.Name,512)+
                            "\t"+EncodeField(line.Text,4096)+"\t"+line.Group.ToString(CultureInfo.InvariantCulture)+"\t"+(line.Star?"1":"0"));
                }
                if (ReadEntries(temp).Count!=lines.Count || SnapshotDigest(path)!=expected) throw new InvalidDataException();
                if (expected.Length>0) File.Replace(temp,path,null);
                else File.Move(temp,path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        static bool Includes(Entry row,string query,string who,int mode,bool bookmarked)
        {
            if (bookmarked && !row.Star || mode==1 && !row.Native || mode==2 && row.Native) return false;
            if (who.Length!=0 && row.Name.IndexOf(who,StringComparison.OrdinalIgnoreCase)<0) return false;
            return query.Length==0 || row.Text.IndexOf(query,StringComparison.OrdinalIgnoreCase)>=0;
        }
        static void TrimHistory(int limit)
        {
            if (limit<32 || limit>512) throw new ArgumentOutOfRangeException("limit");
            while (lines.Count>limit) lines.RemoveAt(0);
        }
        static bool SessionChanged(Guid before,Guid after,bool loaded,bool wasLoaded,int scenes,int priorScenes)
        {
            // Saving can change LoadedFileName. LoadedGame instead marks an actual
            // load, even when the Watcher and the filename are the same.
            return before!=after || (loaded && !wasLoaded) || scenes<priorScenes ||
                (after==Guid.Empty && scenes!=priorScenes);
        }
    }
}
