#if BEPINEX
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Security.Cryptography;
using Microsoft.Win32;
using UnityEngine;
using NewIEMod.Core;

namespace NewIEMod
{
    // The game owns the keys. Only Unity reads and changes values. Windows is
    // used to enumerate persisted names, which PlayerPrefs cannot enumerate.
    internal static class WatcherNativeArchive
    {
        const int Limit=8*1024*1024;
        static readonly Encoding Text=new UTF8Encoding(false,true);
        static void Require(bool ok) { if (!ok) throw new InvalidDataException("Unverified preferences"); }
        internal static string Key(string key)
        {
            Require(!String.IsNullOrWhiteSpace(key) && key.Length<=256 && !key.Any(Char.IsControl));
            return key;
        }
        internal static string[] Names()
        {
            using (var registry=Registry.CurrentUser.OpenSubKey(@"Software\Obsidian Entertainment\Pillars of Eternity",false))
            {
                Require(registry!=null);
                return registry.GetValueNames().Select(raw=>{
                    int cut=raw.LastIndexOf("_h",StringComparison.Ordinal);
                    Require(cut>0 && raw.Length>cut+2 && raw.Skip(cut+2).All(c=>c>='0' && c<='9'));
                    return Key(raw.Substring(0,cut));
                }).OrderBy(k=>k,StringComparer.Ordinal).ToArray();
            }
        }
        internal static string Hash(byte[] bytes)
        {
            using(var sha=SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
        }
        internal static byte[] Snapshot(string[] names)
        {
            Require(names.Length>0 && names.Length<=4096 && names.Distinct(StringComparer.OrdinalIgnoreCase).Count()==names.Length);
            using(var buffer=new MemoryStream())
            using(var output=new BinaryWriter(buffer,Text))
            {
                output.Write(0x57415431);
                output.Write(names.Length);
                foreach(string name in names)
                {
                    Require(PlayerPrefs.HasKey(Key(name)));
                    var i=PlayerPrefs.GetInt(name,0);
                    var f=PlayerPrefs.GetFloat(name,0f);
                    var s=PlayerPrefs.GetString(name,"");
                    bool integer=i==PlayerPrefs.GetInt(name,1);
                    bool number=f==PlayerPrefs.GetFloat(name,1f);
                    bool word=s==PlayerPrefs.GetString(name,"?");
                    Require((integer?1:0)+(number?1:0)+(word?1:0)==1);
                    output.Write(name);
                    if (integer) { output.Write((byte)1); output.Write(i); }
                    else if (number) { Require(!Single.IsNaN(f) && !Single.IsInfinity(f)); output.Write((byte)2); output.Write(f); }
                    else { Require(s!=null && s.Length<=Limit && !s.Contains("\0")); output.Write((byte)3); output.Write(s); }
                    Require(buffer.Length<=Limit);
                }
                return buffer.ToArray();
            }
        }
        internal static byte[] Read(string root,string id)
        {
            Require(id!=null && id.Length==64 && id.All(Uri.IsHexDigit));
            using(var stream=ConfinedFile.OpenRead(root,"Watcher-"+id+".prefs"))
            using(var reader=new BinaryReader(stream,Text))
            {
                Require(stream.Length>8 && stream.Length<=Limit);
                var bytes=reader.ReadBytes((int)stream.Length);
                Require(bytes.Length==stream.Length && Hash(bytes)==id);
                return bytes;
            }
        }
        internal static string[] Decode(byte[] bytes,out Action[] restore, System.Collections.Generic.List<int> offsets=null)
        {
            using(var buffer=new MemoryStream(bytes))
            using(var reader=new BinaryReader(buffer,Text))
            {
                Require(bytes.Length<=Limit && reader.ReadInt32()==0x57415431);
                int count=reader.ReadInt32();
                Require(count>0 && count<=4096);
                var keys=new string[count];
                restore=new Action[count];
                for(int j=0;j<count;j++)
                {
                    if (offsets!=null) offsets.Add((int)buffer.Position);
                    string name=keys[j]=Key(reader.ReadString());
                    switch(reader.ReadByte())
                    {
                        case 1: int i=reader.ReadInt32(); restore[j]=()=>PlayerPrefs.SetInt(name,i); break;
                        case 2: float f=reader.ReadSingle(); Require(!Single.IsNaN(f) && !Single.IsInfinity(f));
                                restore[j]=()=>PlayerPrefs.SetFloat(name,f); break;
                        case 3: string s=reader.ReadString(); Require(!s.Contains("\0")); restore[j]=()=>PlayerPrefs.SetString(name,s); break;
                        default: throw new InvalidDataException();
                    }
                }
                Require(buffer.Position==buffer.Length && keys.Distinct(StringComparer.OrdinalIgnoreCase).Count()==keys.Length);
                if (offsets!=null) offsets.Add(bytes.Length);
                return keys;
            }
        }
        // Bind confirmation to exactly the missing keys. A restart can recreate
        // defaults and an interrupted recovery may have restored part of a file.
        internal static byte[] Missing(byte[] bytes)
        {
            Action[] unused;
            var positions=new System.Collections.Generic.List<int>();
            var keys=Decode(bytes,out unused,positions);
            var missing=Enumerable.Range(0,keys.Length).Where(i=>!PlayerPrefs.HasKey(keys[i])).ToArray();
            if (missing.Length==0) return null;
            using(var buffer=new MemoryStream())
            using(var writer=new BinaryWriter(buffer,Text))
            {
                writer.Write(0x57415431);
                writer.Write(missing.Length);
                foreach(int i in missing)
                    writer.Write(bytes,positions[i],positions[i+1]-positions[i]);
                return buffer.ToArray();
            }
        }
        internal static void Restore(byte[] bytes)
        {
            Action[] actions;
            var names=Decode(bytes,out actions);
            for(int j=0;j<names.Length;j++)
            {
                Require(!PlayerPrefs.HasKey(names[j]));
                actions[j]();
            }
            PlayerPrefs.Save();
            Require(Snapshot(names).SequenceEqual(bytes));
        }
        internal static void Delete(string root,byte[] bytes,bool all)
        {
            string id=Hash(bytes),leaf="Watcher-"+id+".prefs";
            if (!File.Exists(Path.Combine(root,leaf)))
                ConfinedFile.CreateNew(root,leaf,stream=>stream.Write(bytes,0,bytes.Length));
            var verified=Read(root,id);
            Require(bytes.SequenceEqual(verified));
            Action[] actions;
            var names=Decode(verified,out actions);
            PlayerPrefs.Save();
            Require((!all || names.SequenceEqual(Names())) && Snapshot(names).SequenceEqual(bytes));
            try
            {
                foreach(string name in names) PlayerPrefs.DeleteKey(name);
                PlayerPrefs.Save();
                Require(!names.Any(PlayerPrefs.HasKey));
            }
            catch
            {
                var missing=Missing(verified);
                if (missing!=null) Restore(missing);
                throw;
            }
        }
    }

    public static partial class ConsoleCommands
    {
        static void ChangeNativePreferences(string command,string name,bool all,bool recover)
        {
            string id=null;
            try
            {
                if (!ModMain.Active || GameState.IsLoading || GameState.InCombat ||
                    (GameState.Instance && GameState.Instance.TrialOfIron) ||
                    (GameState.Option!=null && GameState.Option.TrialOfIron))
                { Refuse("Native preferences cannot be changed in this state."); return; }
                var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "TheMadEngineer","InfinityToolkit","Pillars","PreferenceBackups");
                if (!Path.IsPathRooted(root)) throw new InvalidDataException();
                byte[] bytes=recover ? WatcherNativeArchive.Read(root,name) :
                    WatcherNativeArchive.Snapshot(all ? WatcherNativeArchive.Names() : new[]{WatcherNativeArchive.Key(name)});
                id=WatcherNativeArchive.Hash(bytes);
                if (recover) bytes=WatcherNativeArchive.Missing(bytes);
                if (bytes==null) { Refuse("No missing preferences. Existing values are protected."); return; }
                Action[] actions;
                var names=WatcherNativeArchive.Decode(bytes,out actions);
                string review=id+"-"+WatcherNativeArchive.Hash(bytes);
                if (!ConsoleReview.Confirm(command,all?"All persisted Pillars preferences":name,
                    names.Length+" preferences "+(recover?"missing":"in game"),recover?"Restore missing keys only":"Delete",
                    "Affects the current Windows user. Restart the game afterwards.",
                    "Keep the private backup. Restore with PlayerPrefs_Restore "+id,Refuse,false,false,review)) return;
                if (recover) WatcherNativeArchive.Restore(bytes);
                else { Directory.CreateDirectory(root); WatcherNativeArchive.Delete(root,bytes,all); }
                Success((recover?"Restored ":"Deleted ")+names.Length+" preferences. Backup "+id+" in "+root);
            }
            catch { Refuse("Could not verify the preference operation. Check the private backup"+(id==null?".":" "+id+".")); }
        }

        [IEConsoleCommand, Cheat]
        public static void PlayerPrefs_Restore(string id)
        {
            ChangeNativePreferences("PlayerPrefs_Restore",id,false,true);
        }
    }
}
#endif
