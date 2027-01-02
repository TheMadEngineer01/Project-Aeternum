using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace InfinityToolkit
{
    internal sealed class Voice
    {
        internal string Name = "", Locale = "";
        internal int Rate, Pitch, Volume = 80;
        internal Voice Copy() { return (Voice)MemberwiseClone(); }
    }

    internal static partial class Narration
    {
        static readonly object sync = new object();
        static long generation;
        internal static string WatcherLast, WatcherSpeaker;
        static Process speaking;
        internal static volatile string Status = "Ready for local playback.";
        internal static readonly Dictionary<string,Voice> Voices = new Dictionary<string,Voice>();
        internal static readonly Dictionary<string,string> Aliases = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        internal static Voice For(string key)
        {
            Voice v;
            if (Voices.TryGetValue(key, out v)) return v;
            if (Voices.TryGetValue("", out v)) return v.Copy();
            return new Voice();
        }
        static bool Clean(string s) { return s.Length <= 128 && s.IndexOfAny(new char[]{'\n','\r','\t','\0'}) < 0; }
        internal static bool Valid(Voice v)
        {
            return Clean(v.Name) && Regex.IsMatch(v.Locale, @"\A[a-zA-Z0-9-]{0,32}\z") &&
                v.Rate >= -10 && v.Rate <= 10 && v.Volume >= 0 && v.Volume <= 100 && v.Pitch >= -40 && v.Pitch <= 40;
        }
        internal static string Text(string input)
        {
            string plain = Regex.Replace(input.Length > 4096 ? input.Substring(0,4096) : input, @"</?(?:b|i|color|size|material)(?:=[^<>]*)?>", "");
            return Regex.Replace(plain, @"[\p{L}\p{M}\p{Nd}’'-]+", delegate(Match m) {
                string replacement;
                return Aliases.TryGetValue(m.Value, out replacement) ? replacement : m.Value;
            });
        }
        private static void CancelWorker()
        {
            lock (sync)
            {
                generation++;
                if (speaking != null)
                {
                    try { if (!speaking.HasExited) speaking.Kill(); } catch (Exception) { }
                    speaking = null;
                }
                Status = "Stopped.";
            }
        }
        static void RunVoice(string root, string key, string text, Voice voice)
        {
            if (voice.Volume == 0 || !Valid(voice) || String.IsNullOrEmpty(text)) return;
            WatcherLast=text;
            WatcherSpeaker=key;
            string plain = Text(text);
            if (plain.Length > 8192) { Status = "Line too long after pronunciation changes."; return; }
            long ticket;
            lock(sync) { ticket = generation; Status = "Starting local voice..."; }
            ThreadPool.QueueUserWorkItem(delegate {
                try
                {
                    bool win = Path.DirectorySeparatorChar == '\\';
                    string path = win ? Path.Combine(Path.Combine(root,"InfinityToolkit"),"LocalVoice.exe") : "/usr/bin/espeak-ng";
                    if (!File.Exists(path) || (win && Hub.Digest(path) != Worker.Expected))
                        throw new InvalidOperationException();
                    string arguments = "";
                    if (win)
                    {
                        plain = voice.Name + "\n" + voice.Locale + "\n" + voice.Rate.ToString(CultureInfo.InvariantCulture) +
                            "\n" + voice.Pitch.ToString(CultureInfo.InvariantCulture) + "\n" + voice.Volume.ToString(CultureInfo.InvariantCulture) + "\n" + plain;
                    }
                    else
                    {
                        string engine = voice.Name.Length == 0 ? voice.Locale : voice.Name;
                        if (!Regex.IsMatch(engine, @"\A[a-zA-Z0-9+_-]{0,40}\z")) throw new ArgumentException();
                        arguments = "--stdin -b 1 -s " + (175+voice.Rate*10) + " -p " + (50+voice.Pitch) + " -a " + voice.Volume +
                            (engine.Length == 0 ? "" : " -v " + engine);
                    }
                    using (Process worker = new Process())
                    {
                        worker.StartInfo = new ProcessStartInfo(path,arguments) { CreateNoWindow=true, UseShellExecute=false, RedirectStandardInput=true };
                        lock(sync)
                        {
                            if (ticket != generation) return;
                            worker.Start();
                            speaking = worker;
                            Status = "Speaking.";
                        }
                        try
                        {
                            byte[] input = Encoding.UTF8.GetBytes(plain);
                            worker.StandardInput.BaseStream.Write(input,0,input.Length);
                            worker.StandardInput.Close();
                            if (!worker.WaitForExit(180000)) { worker.Kill(); throw new TimeoutException(); }
                            lock(sync) if (generation == ticket)
                                Status = worker.ExitCode == 0 ? "Finished." : "Voice, language or audio device unavailable.";
                        }
                        finally
                        {
                            lock(sync) if (speaking == worker)
                            {
                                try { if (!worker.HasExited) worker.Kill(); } catch (Exception) { }
                                speaking = null;
                            }
                        }
                    }
                }
                catch (Exception) { lock(sync) if (generation == ticket) Status = "Local voice unavailable. Check the worker and installed voices."; }
            });
        }

        // Opt-in preferences only. Never store dialogue, platform identities or game state.
        internal static void Read(string file)
        {
            if (!File.Exists(file)) return;
            if (new FileInfo(file).Length > 131072) throw new InvalidDataException();
            Dictionary<string,Voice> voices = new Dictionary<string,Voice>();
            Dictionary<string,string> aliases = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in File.ReadAllLines(file, new UTF8Encoding(false,true)))
            {
                string[] parts = line.Split('\t');
                if (parts.Length == 3 && parts[0] == "alias" && parts[1].Length != 0 && Clean(parts[1]) && Clean(parts[2]))
                    aliases.Add(parts[1],parts[2]);
                else if (parts.Length == 7 && parts[0] == "voice" && Clean(parts[1]))
                {
                    Voice v = new Voice { Name=parts[2], Locale=parts[3], Rate=int.Parse(parts[4],CultureInfo.InvariantCulture),
                        Pitch=int.Parse(parts[5],CultureInfo.InvariantCulture), Volume=int.Parse(parts[6],CultureInfo.InvariantCulture) };
                    if (!Valid(v)) throw new InvalidDataException();
                    voices.Add(parts[1], v);
                }
                else throw new InvalidDataException();
            }
            Voices.Clear(); Aliases.Clear();
            foreach (KeyValuePair<string,Voice> v in voices) Voices.Add(v.Key,v.Value);
            foreach (KeyValuePair<string,string> a in aliases) Aliases.Add(a.Key,a.Value);
        }
        internal static void Save(string file)
        {
            StringBuilder b = new StringBuilder();
            foreach (KeyValuePair<string,Voice> pair in Voices)
            {
                Voice v = pair.Value;
                if (!Clean(pair.Key) || !Valid(v)) throw new InvalidDataException();
                b.AppendFormat(CultureInfo.InvariantCulture,"voice\t{0}\t{1}\t{2}\t{3}\t{4}\t{5}\n",pair.Key,v.Name,v.Locale,v.Rate,v.Pitch,v.Volume);
            }
            foreach (KeyValuePair<string,string> a in Aliases)
            {
                if (!Clean(a.Key) || !Clean(a.Value) || a.Key.Length == 0) throw new InvalidDataException();
                b.Append("alias\t"+a.Key+"\t"+a.Value+"\n");
            }
            if (Encoding.UTF8.GetByteCount(b.ToString()) > 131072) throw new InvalidDataException();
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllText(temp,b.ToString(),new UTF8Encoding(false));
                if (File.Exists(file)) File.Replace(temp,file,file+".bak");
                else File.Move(temp,file);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
