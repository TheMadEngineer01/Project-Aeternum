using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace InfinityToolkit
{
    // This schema carries observations and comparison proposals only. Nothing here applies a game edit.
    internal sealed class LegacyReport
    {
        internal const string Decision = "n_PX2_end_decision";
        internal readonly string Source;
        internal readonly string Build;
        internal readonly int? Value;
        internal readonly int? Journal;
        internal LegacyReport(string source, string build, int? value, int? journal)
        {
            Source = source;
            Build = build;
            Value = value;
            Journal = journal;
        }
        internal string Summary()
        {
            string route = !Value.HasValue ? "missing" : Value == 0 ? "undecided" :
                Value == 1 ? "dispersal" : Value == 2 ? "restoration" : Value == 3 ? "tempering" : "unknown";
            return Source + "   /   " + Build + "\n" + Decision + "   " + Print(Value) +
                "   (" + route + ")\nPoE journal end state   " + Print(Journal);
        }
        static string Print(int? n) { return n.HasValue ? n.Value.ToString(CultureInfo.InvariantCulture) : "unknown"; }
        static string JsonInt(int? n) { return n.HasValue ? Print(n) : "null"; }
        internal string Export()
        {
            if (Error() != null) throw new InvalidOperationException("The observed record is inconsistent.");
            return "{\"version\":1,\"source\":\"" + Source + "\",\"build\":\"" + Build +
                "\",\"n_PX2_end_decision\":" + JsonInt(Value) + ",\"journalEnd\":" + JsonInt(Journal) + "}";
        }
        internal string Error()
        {
            if (Source == "Watcher")
            {
                if (Build != "3.10.0.90434") return "Unknown Watcher build.";
            }
            else
            {
                if (Source != "Preset" && Source != "Editor" && Source != "SavePreview" &&
                    Source != "Deadfire" && Source != "NativeSelection") return "Unknown source.";
                if (Build != "5.1.0.266636" && Build != "5.1.0.266523") return "Unknown Deadfire build.";
                if (Journal.HasValue) return "A Deadfire record cannot supply a PoE journal end state.";
                if ((Source == "Preset" || Source == "Editor") && Value.HasValue && Value != 1 && Value != 2)
                    return "This editor route has no verified choice for that value.";
            }
            if (Value < 0 || Value > 3) return "Unknown Abydon value.";
            if (Journal.HasValue && (!Value.HasValue || Value < 1 || Journal != Value - 1))
                return "Quest end state and history value disagree.";
            return null;
        }

        // Strict canonical field order keeps duplicate names and unexpected fields out.
        static readonly Regex Schema = new Regex(
            @"\A\s*\{\s*""version""\s*:\s*1\s*,\s*""source""\s*:\s*""([A-Za-z]+)""\s*," +
            @"\s*""build""\s*:\s*""([.0-9]+)""\s*,\s*""n_PX2_end_decision""\s*:\s*(null|[0-3])\s*," +
            @"\s*""journalEnd""\s*:\s*(null|[0-2])\s*\}\s*\z", RegexOptions.CultureInvariant);
        static int? Number(string s) { return s == "null" ? (int?)null : s[0] - '0'; }
        internal static LegacyReport Import(string text, string build)
        {
            if (String.IsNullOrEmpty(text) || text.Length > 512) return null;
            var match = Schema.Match(text);
            if (!match.Success) return null;
            var r = new LegacyReport(match.Groups[1].Value, match.Groups[2].Value,
                Number(match.Groups[3].Value), Number(match.Groups[4].Value));
            if (r.Error() != null || (r.Build != build && !(r.Source == "Watcher" &&
                (build == "5.1.0.266636" || build == "5.1.0.266523")))) return null;
            return r;
        }
        internal string Compare(LegacyReport proposal)
        {
            if (proposal == null) return "Refused. Check the schema, build and quest dependencies.";
            if (!Value.HasValue || !proposal.Value.HasValue) return "No comparison. One or both records lack the key.";
            if (Value == proposal.Value) return "The key matches. Provenance and other character decisions can differ.";
            return Decision + "   " + Print(Value) + " → " + Print(proposal.Value) +
                ". Revisit the native history before initialization. The Exile trial, god scenes and end slides read this key.";
        }
    }
}
