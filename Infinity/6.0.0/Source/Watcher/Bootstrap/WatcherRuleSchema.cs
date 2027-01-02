using System;
using System.IO;
using System.Globalization;

namespace NewIEMod
{
    // Reject incomplete and duplicate fields before Unity can silently default or overwrite them.
    internal sealed class WatcherRuleSchema
    {
        readonly string text;
        int at;
        static readonly string[][] fields={
            new[]{"Version","Game","Rules"},
            new[]{"Map","ContainerId","ObjectName","ListName","Replace","Suspended","Drops"},
            new[]{"Id","Category","Title","Description","Quantity","Unique"}
        };
        WatcherRuleSchema(string value) { text=value; }
        internal static bool Valid(string value)
        {
            if (String.IsNullOrEmpty(value) || value.Length>262144) return false;
            var reader=new WatcherRuleSchema(value);
            try { reader.Record(0); reader.Space(); return reader.at==value.Length; }
            catch(InvalidDataException) { return false; }
        }
        void Space() { while(at<text.Length && " \t\n\r".IndexOf(text[at])>=0) ++at; }
        bool Eat(char c)
        {
            Space();
            if (at>=text.Length || text[at]!=c) return false;
            ++at; return true;
        }
        void Need(char c) { if (!Eat(c)) throw new InvalidDataException(); }
        void Word(string word)
        {
            Space();
            if (text.Length-at<word.Length || String.CompareOrdinal(text,at,word,0,word.Length)!=0) throw new InvalidDataException();
            at+=word.Length;
        }
        string Quoted(bool key)
        {
            Need('"'); int start=at;
            while(at<text.Length)
            {
                char c=text[at++];
                if (c=='"') return text.Substring(start,at-start-1);
                if (c<32 || at-start>1024) break;
                if (c!='\\') continue;
                if (key || at==text.Length) break;
                c=text[at++];
                if ("\"\\/bfnrt".IndexOf(c)>=0) continue;
                if (c!='u') break;
                for(int i=0;i<4;i++)
                    if (at>=text.Length || !Uri.IsHexDigit(text[at++])) throw new InvalidDataException();
            }
            throw new InvalidDataException();
        }
        void Number()
        {
            Space();
            int first=at;
            if (at<text.Length && text[at]=='-') ++at;
            int digits=at;
            while(at<text.Length && text[at]>='0' && text[at]<='9') ++at;
            int value;
            if (at==digits || at-digits>1 && text[digits]=='0' ||
                !Int32.TryParse(text.Substring(first,at-first),NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out value))
                throw new InvalidDataException();
        }
        void Record(int level)
        {
            Need('{');
            int seen=0;
            do
            {
                string key=Quoted(true);
                int bit=Array.IndexOf(fields[level],key);
                if (bit<0 || (seen&(1<<bit))!=0) throw new InvalidDataException();
                seen|=1<<bit; Need(':'); Space();
                switch (key)
                {
                    case "Rules": case "Drops":
                        Need('['); int count=0;
                        do
                        {
                            if (++count>(level==0 ? WatcherLootPolicy.MaximumRules : WatcherLootPolicy.MaximumDrops))
                                throw new InvalidDataException();
                            Record(level+1);
                        } while(Eat(','));
                        Need(']'); break;
                    case "Replace": case "Suspended": case "Unique":
                        Word(at<text.Length && text[at]=='t'?"true":"false"); break;
                    case "Quantity": case "Title": case "Description": Number(); break;
                    case "Version": Word("1"); break;
                    case "Game": Word("\"Aeternum\""); break;
                    default: Quoted(false); break;
                }
            } while(Eat(','));
            Need('}');
            if (seen!=(1<<fields[level].Length)-1) throw new InvalidDataException();
        }
    }
}
