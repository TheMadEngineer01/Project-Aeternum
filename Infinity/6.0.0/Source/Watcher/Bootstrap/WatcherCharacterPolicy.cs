using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using NewIEMod.Core;

namespace NewIEMod
{
    internal static class WatcherCharacterPolicy
    {
        internal static string WatcherName(CharacterStatFileFormat format,string nativeName)
        {
            if (format==CharacterStatFileFormat.RewriteJson) return "Main Character";
            if (String.IsNullOrWhiteSpace(nativeName) || nativeName=="Main Character")
                throw new InvalidDataException("Load the matching campaign or enter the Watcher's exact name for original XML.");
            return nativeName;
        }
        internal static string Key(CharacterSettings s)
        {
            return String.Join("|",new object[]{s.Format,s.Scope,s.AutoApplyAfterLoad,s.ImportAtStart,
                s.ImportAtRestore,s.ImportAtJoin,s.ImportAtSummon,s.LiveSkills,s.ExactNames,
                s.Campaign??"",s.StatFilePath});
        }

        internal static CharacterStatEntry[] Snapshot(string root,CharacterSettings s,bool approve)
        {
            s.ValidateFileSelection();
            var bytes=WatcherCharacterFile.Read(root,s.StatFilePath);
            string identity=WatcherCharacterFile.Stamp(bytes,Key(s));
            if (!approve && s.ApprovedRules!=identity)
                throw new InvalidDataException("File or import settings changed. Review the rules before using them again.");
            var result=CharacterStatFile.Parse(bytes,s.Format);
            if (approve) s.ApprovedRules=identity;
            return result;
        }

        internal static bool Triggers(CharacterSettings s,string trigger)
        {
            if (!s.EnableCustomStats) return false;
            if (trigger=="load") return s.AutoApplyAfterLoad;
            return s.Format==CharacterStatFileFormat.RewriteJson &&
                (trigger=="start" && s.ImportAtStart || trigger=="restore" && s.ImportAtRestore ||
                trigger=="join" && s.ImportAtJoin || trigger=="summon" && s.ImportAtSummon);
        }
        internal static bool Automatic(CharacterSettings s)
        {
            return new[]{"load","start","restore","join","summon"}.Any(t=>Triggers(s,t));
        }
        internal static string Summary(CharacterSettings s)
        {
            var choices=new[]{"load","start","restore","join","summon"}.Where(t=>Triggers(s,t));
            return "Base imports • "+(choices.Any()?String.Join(", ",choices):"manual only")+
                "\nLive JSON bonuses • "+(s.Format==CharacterStatFileFormat.RewriteJson && s.LiveSkills?"enabled while active":"off")+
                "\nTarget matching • "+(s.ExactNames?"exact":"legacy")+
                "\nCampaign • "+(String.IsNullOrEmpty(s.Campaign)?"all compatible saves":s.Campaign);
        }
        internal static int[] Project(int[] before,CharacterStatEntry rule)
        {
            var proposed=(int[])before.Clone();
            int?[] attributes=rule.Attributes;
            for (int i=0;i<proposed.Length;i++) if (attributes[i].HasValue) proposed[i]=attributes[i].Value;
            return proposed;
        }
        internal sealed class Identity
        {
            internal bool Player, Hireling;
            internal string Override, Display, Native, Internal, Persistent;

            internal string Reason(CharacterStatEntry entry,CharacterSettings settings,bool exact)
            {
                bool original=settings.Format==CharacterStatFileFormat.OriginalXml;
                string n=entry.Name;
                if (!original && n.StartsWith(WatcherCharacterFile.IdentityPrefix,StringComparison.OrdinalIgnoreCase))
                    return String.Equals(n.Substring(WatcherCharacterFile.IdentityPrefix.Length),Persistent,
                        StringComparison.OrdinalIgnoreCase) ? "persistent actor ID" : null;
                if (Player && !original) return n=="Main Character"?"Watcher":null;
                if (n==Internal) return "internal name";
                if (n==Native) return "display name";
                if (!original && n==Display) return "localized name";
                if (!original && Hireling && n==Override) return "hireling name";
                if (exact) return null;
                if (original) return CharacterStatFile.MatchesOriginal(entry,Internal,Native)?"legacy XML substring":null;
                return !String.IsNullOrEmpty(Internal) && Internal.IndexOf(n,StringComparison.Ordinal)>=0?"Rewrite substring":null;
            }
        }
        internal sealed class Plan
        {
            internal int[] Actor;
            internal string[] Details;
            internal bool Ambiguous;
        }
        internal static Plan Resolve(CharacterSettings s,CharacterStatEntry[] rows,Identity[] actors)
        {
            var actorRows=new HashSet<int>();
            var result=new Plan { Actor=new int[rows.Length], Details=new string[rows.Length] };
            for (int i=0;i<rows.Length;i++)
            {
                var matches=new List<string>();
                int selected=-1, alternate=0;
                for (int j=0;j<actors.Length;j++)
                {
                    var actor=actors[j];
                    string reason=actor.Reason(rows[i],s,s.ExactNames);
                    if (!String.IsNullOrEmpty(actor.Reason(rows[i],s,!s.ExactNames))) alternate++;
                    if (reason==null) continue;
                    selected=j;
                    bool reused=!actorRows.Add(j);
                    result.Ambiguous|=reused;
                    matches.Add(actor.Native+" ["+actor.Persistent+"] "+reason+(reused?" (already matched)":""));
                }
                result.Ambiguous|=matches.Count>1;
                result.Actor[i]=matches.Count==1?selected:-1;
                result.Details[i]=(i+1)+" • "+rows[i].Name+" → "+
                    (matches.Count==0?"unmatched":String.Join(", ",matches))+
                    " • "+(s.ExactNames?"legacy":"exact")+" count "+alternate;
            }
            return result;
        }
        internal static string Compatibility(int[] attributes,int[] skills,string signature,
                                             int[] incoming,int[] costs,string context)
        {
            if (signature!=context) return "Different class, level, origin, unspent points, talents or abilities.";
            if (attributes.Length!=6 || incoming.Length!=6 || attributes.Concat(incoming).Any(x=>x<1 || x>30) ||
                !attributes.OrderBy(x=>x).SequenceEqual(incoming.OrderBy(x=>x)))
                return "Reassign the same six existing scores in the range 1 to 30.";
            if (skills.Length!=5 || costs.Length!=5 || skills.Concat(costs).Any(x=>x<0 || x>1000) ||
                !skills.OrderBy(x=>x).SequenceEqual(costs.OrderBy(x=>x)))
                return "Reassign only the five existing skill costs.";
            return "";
        }
        internal static string ReturnToSix(int count,bool conflict)
        {
            if (conflict) return "Gather Your Party or another party-size mod controls this roster. Check its settings first.";
            if (count>6) return "Move "+(count-6)+" member(s) to reserve in normal Party Management. No one is removed automatically.";
            return "Six or fewer active. Make and verify a separate save before restoring the six-member limit at the main menu.";
        }
    }
}
