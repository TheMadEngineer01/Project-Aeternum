using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace InfinityToolkit
{
    public static partial class Hub
    {
        static partial void ResetRewardDetails() { PillarsReward.Reset(); }
        static partial void RewardDetails(string auditId) { PillarsReward.Draw(auditId); }
    }

    // The caller supplies only an audit ID. Neither UI text nor a user-supplied path is a lookup key.
    internal static partial class PillarsReward
    {
        internal sealed class Spec
        {
            internal readonly string Audit, Key, Type, Path;
            internal readonly Guid Id;
            internal readonly int Title;
            internal Spec(string audit,string key,string id,string type,int title,string path)
            {
                Audit=audit; Key=key; Id=id.Length==0 ? Guid.Empty : new Guid(id);
                Type=type; Title=title; Path=path;
            }
            internal bool Matches(string key, Guid id)
            {
                return Id!=Guid.Empty && Id==id && String.Equals(Key,key,StringComparison.OrdinalIgnoreCase);
            }
        }
        internal static Spec Lookup(string audit)
        {
            foreach (var spec in Records) if (spec.Audit==audit) return spec;
            return null;
        }
        internal static bool IsLimited(string id)
        {
            switch (id)
            {
                case "AET-005":case "AET-006":case "AET-007":case "AET-008":
                case "MER-001":case "MER-002":case "MER-003":case "MER-004":case "MER-005":
                case "MER-006":case "MER-007":case "MER-008":case "MER-009":case "MER-014":
                case "MER-020":case "MER-021":case "MER-022":case "MER-169":return true;
                default:return false;
            }
        }
        internal static bool Reviewable(string audit, bool marker, bool processed, bool complete,
            int count, bool undo, bool hasReceipt)
        {
            if (!marker || !processed || !complete || count!=(undo?1:0) || hasReceipt!=undo) return false;
            // No pets, ship equipment, event-only, backer or unverified grant templates.
            return audit=="AET-007" || audit=="MER-002" || audit=="MER-003" || audit=="MER-008";
        }
        static RewardStatus PortraitFiles(Spec spec,string current)
        {
            int present=0;
            string pattern=spec.Path;
            string variants=pattern.Substring(pattern.IndexOf('{')+1,pattern.IndexOf('}')-pattern.IndexOf('{')-1);
            string[] suffixes=variants.Split(',');
            foreach (string suffix in suffixes)
            {
                string file=System.IO.Path.Combine(Application.dataPath,pattern.Replace("{"+variants+"}",suffix));
                if (!File.Exists(file)) continue;
                using (var stream=File.OpenRead(file))
                {
                    if (stream.Length<33) continue;
                    bool ok=true;
                    foreach (int b in new int[] {137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82})
                        if (stream.ReadByte()!=b) { ok=false; break; }
                    if (ok) ++present;
                }
            }
            return new RewardStatus {
                Definition=present+" of "+suffixes.Length+" expected PNG headers found. "+spec.Key,
                Inventory=String.IsNullOrEmpty(current) ? "Current player portrait unavailable." :
                    String.Equals(Path.GetFileNameWithoutExtension(current),spec.Key+"_sm",StringComparison.OrdinalIgnoreCase)
                    ? "The current player portrait uses this small-image name." : "The current portrait has a different file name.",
                History="Portrait files carry no item receipt.",
                Note="A matching file name cannot establish the origin of custom art or a backer tier."
            };
        }
        // Only one uncommitted operation can exist. Confirm re-reads the world and the native proof.
        internal sealed class Plan
        {
            internal readonly string Audit, Description;
            internal readonly Func<bool> Current;
            internal readonly Action<Action<string>> Commit;
            internal readonly float Started=Time.realtimeSinceStartup;
            internal Plan(string id,string description,Func<bool> current,Action<Action<string>> commit)
            { Audit=id; Description=description; Current=current; Commit=commit; }
        }
        static Plan pending;
        static bool acknowledged,working;
        static string message,subject;
        internal static void Reset()
        {
            pending=null; acknowledged=false; subject=message=null;
        }
        internal static RewardStatus Inspect(string audit)
        {
            var spec=Lookup(audit);
            try
            {
                var state=Snapshot(audit,spec);
                if (state!=null && (working || pending!=null)) state.Action=null;
                return state;
            }
            catch (Exception) { return new RewardStatus { Definition="The game could not resolve this record.",
                Inventory="Unavailable", History="Unknown", Note="Wait for area loading to finish, then inspect again." }; }
        }
        internal static void Review(string audit)
        {
            if (working || pending!=null || !IsLimited(audit)) return;
            subject=audit; acknowledged=false;
            try { pending=Prepare(Lookup(audit)); }
            catch (Exception) { pending=null; }
            message=pending==null ? "The current session cannot verify this change. Inspect again after checking the inventory." : "";
        }
        internal static void Draw(string audit)
        {
            if (working) { GUILayout.Label("A checkpoint or inventory check is in progress."); return; }
            if (audit!=subject) { Reset(); return; }
            if (!String.IsNullOrEmpty(message)) GUILayout.Label(message);
            var next=pending;
            if (next==null || next.Audit!=audit) return;
            if (Time.realtimeSinceStartup-next.Started>60f) { Reset(); GUILayout.Label("Review expired. Inspect again."); return; }
            GUILayout.Label(next.Description);
            GUILayout.Label("This changes one inventory copy. Platform access and native grant history stay unchanged. " +
                "Undo requires the same untouched, unequipped copy. Keep a separate save in case the game interrupts the change.");
            acknowledged=GUILayout.Toggle(acknowledged,"I made a separate manual save for this test.");
            if (GUILayout.Button("Cancel review")) { Reset(); return; }
            if (!acknowledged || !GUILayout.Button("Confirm this one change")) return;
            Reset(); subject=audit;
            try
            {
                if (!next.Current()) { message="The preview is stale. Inspect again."; return; }
                working=true;
                next.Commit(result => { working=false; subject=audit; message=result; });
            }
            catch (Exception) { working=false; message="Operation interrupted. Check the inventory and restore the earlier save before retrying."; }
        }
    }
}
