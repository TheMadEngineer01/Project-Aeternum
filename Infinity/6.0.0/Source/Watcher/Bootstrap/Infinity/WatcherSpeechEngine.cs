using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace InfinityToolkit
{
    internal static partial class Narration
    {
        internal sealed class Phrase
        {
            internal readonly string Key, Text;
            internal readonly Voice Draft;
            internal Phrase(string key,string text,Voice draft=null)
            { Key=key ?? ""; Text=text ?? ""; Draft=draft==null ? null : draft.Copy(); }
        }

        // Only the game thread changes this queue. The pinned worker runs a single
        // utterance, so Resume always replays the current line from its beginning.
        static readonly Queue<Phrase> remaining = new Queue<Phrase>();
        static Phrase current;
        static string folder;
        internal static bool Paused { get; private set; }
        internal static bool Active { get { return current!=null; } }
        internal static bool Native { get; private set; }
        internal static void GameVoice(bool playing)
        {
            Native=playing;
            if (playing && Active) { Stop(); Status="Game voice has priority."; }
        }
        internal static void Stop()
        {
            CancelWorker();
            Paused=false;
            current=null; remaining.Clear(); folder=null;
        }
        internal static void Play(string root,string key,string text)
        {
            if (current!=null && !Paused && current.Key==key && current.Text==text && current.Draft==null &&
                (Status=="Speaking." || Status=="Starting local voice...")) return;
            Sequence(root,new[]{new Phrase(key,text)});
        }
        internal static void Sequence(string root,IEnumerable<Phrase> phrases)
        {
            Stop();
            if (Native) { Status="Game voice has priority."; return; }
            folder=root;
            foreach (var phrase in phrases)
            {
                if (phrase==null || String.IsNullOrWhiteSpace(phrase.Text)) continue;
                // Keep individual lines within the worker limit without cutting
                // a surrogate pair or discarding the end of a long UI row.
                for (int start=0; start<phrase.Text.Length && remaining.Count<512;)
                {
                    int length=Math.Min(3500,phrase.Text.Length-start);
                    if (start+length<phrase.Text.Length)
                    {
                        int word=phrase.Text.LastIndexOf(' ',start+length-1,length);
                        if (word>start+length/2) length=word-start+1;
                        else if (Char.IsHighSurrogate(phrase.Text[start+length-1])) --length;
                    }
                    remaining.Enqueue(start==0 && length==phrase.Text.Length ? phrase :
                        new Phrase(phrase.Key,phrase.Text.Substring(start,length),phrase.Draft));
                    start+=length;
                }
                if (remaining.Count>=512) break;
            }
            Advance();
        }
        internal static void PauseOrResume()
        {
            if (!Active) { Status="No speech to pause."; return; }
            if (Paused) { Paused=false; StartCurrent(); return; }
            CancelWorker(); Paused=true; Status="Paused. Resume repeats this line.";
        }
        internal static void Repeat(string root)
        {
            if (Active) { Paused=false; StartCurrent(); return; }
            if (String.IsNullOrEmpty(WatcherLast)) { Status="No line to repeat."; return; }
            Play(root,WatcherSpeaker,WatcherLast);
        }
        internal static void Advance()
        {
            if (remaining.Count==0) { Stop(); Status="Finished."; return; }
            current=remaining.Dequeue(); Paused=false; StartCurrent();
        }
        static void StartCurrent()
        {
            if (Native) { Stop(); Status="Game voice has priority."; return; }
            CancelWorker();
            var voice=(current.Draft ?? For(current.Key)).Copy();
            if (!Valid(voice) || voice.Volume==0) { Stop(); Status="Voice is muted or invalid."; return; }
            var last=WatcherLast;
            var who=WatcherSpeaker;
            RunVoice(folder,current.Key,current.Text,voice);
            // An explicitly auditioned text field is never the global repeat target.
            if (current!=null && current.Draft!=null) { WatcherLast=last; WatcherSpeaker=who; }
        }
        internal static void Poll()
        {
            if (!Active || Paused) return;
            var state=Status;
            if (state=="Finished.") Advance();
            else if (state!="Speaking." && state!="Starting local voice...")
            { Stop(); Status=state; }
        }
        internal static void Forget()
        {
            Stop(); WatcherLast=WatcherSpeaker=null;
        }

        internal sealed class InstalledVoice
        {
            internal string Name,Locale;
        }
        internal static volatile InstalledVoice[] Installed = new InstalledVoice[0];
        internal static volatile string VoiceNotice="";
        static volatile bool listing;
        internal static bool Listed;
        internal static void ListVoices(string root)
        {
            if (listing) return;
            Listed=true; listing=true; VoiceNotice="Checking installed voices…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    if (Path.DirectorySeparatorChar!='\\')
                    { VoiceNotice="Use the manual eSpeak voice or language field."; return; }
                    var executable=Path.Combine(Path.Combine(root,"InfinityToolkit"),"LocalVoice.exe");
                    if (!File.Exists(executable) || Hub.Digest(executable)!=Worker.Expected)
                        throw new InvalidDataException();
                    var found=new List<InstalledVoice>();
                    using (var proc=new Process())
                    {
                        proc.StartInfo=new ProcessStartInfo(executable,"--voices") {
                            UseShellExecute=false, CreateNoWindow=true, RedirectStandardOutput=true };
                        proc.OutputDataReceived += delegate(object sender,DataReceivedEventArgs e)
                        {
                            if (e.Data==null) return;
                            string[] fields=e.Data.Split('\t');
                            if (fields.Length!=2 || fields[1].Length==0 || found.Count>=128) return;
                            if (Valid(new Voice { Name=fields[1],Locale=fields[0] }))
                                found.Add(new InstalledVoice { Name=fields[1],Locale=fields[0] });
                        };
                        proc.Start(); proc.BeginOutputReadLine();
                        if (!proc.WaitForExit(10000)) { proc.Kill(); throw new TimeoutException(); }
                        proc.WaitForExit();
                        if (proc.ExitCode!=0) throw new InvalidOperationException();
                    }
                    Installed=found.ToArray();
                    VoiceNotice=found.Count==0 ? "No enabled voices found. Check Windows speech settings." :
                        "Installed voices   /   "+found.Count;
                }
                catch (Exception) { Installed=new InstalledVoice[0]; VoiceNotice="Voice list unavailable. Check LocalVoice and installed speech support."; }
                finally { listing=false; }
            });
        }
    }
}
