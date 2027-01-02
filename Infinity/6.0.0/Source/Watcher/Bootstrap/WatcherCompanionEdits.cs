#if BEPINEX
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;
using Score = CharacterStats.AttributeScoreType;

namespace NewIEMod
{
    // Only the explicit party-editor confirmation creates intent. Never learn values from a save.
    internal static class WatcherCompanionEdits
    {
        private static readonly Score[] Fields = { Score.Might, Score.Constitution, Score.Dexterity,
            Score.Perception, Score.Intellect, Score.Resolve };
        private static string root;
        private static OwnedPatchSet patches;
        private static Dictionary<Guid, int[]> edits = new Dictionary<Guid, int[]>();
        private static Guid session;
        private static LoadTicket incoming;
        private static bool refresh;
        private static readonly HashSet<Guid> joined = new HashSet<Guid>();
        private static int joinFrame;

        private sealed class LoadTicket { public string Leaf, Key; }
        private sealed class SaveTicket
        {
            public Guid Session;
            public string Leaf, Map;
            public TacticalMode Mode;
            public SaveGameInfo[] Before;
            public Dictionary<Guid, int[]> Values;
        }

        private static MethodInfo Patch(string name)
        {
            return typeof(WatcherCompanionEdits).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        internal static void Enable(string path)
        {
            if (patches == null)
            {
                root = Path.GetFullPath(path);
                patches = new OwnedPatchSet("NewIEMod.Party.ConfirmedAttributes",
                    PaidStoryRetraining.Binding(),
                    new PatchBinding(AutosaveFeatures.SaveTarget, prefix: Patch(nameof(BeforeSave)), postfix: Patch(nameof(AfterSave))),
                    new PatchBinding(HostSafetyLoad.LoadTarget, prefix: Patch(nameof(BeforeLoad)), postfix: Patch(nameof(AfterLoad))),
                    new PatchBinding(CharacterFeatures.JoinedTarget, postfix: Patch(nameof(Joined))));
            }
            patches.Enable();
        }

        private static void Clear()
        {
            edits.Clear();
            joined.Clear();
            session = Guid.Empty;
            incoming = null;
            refresh = false;
        }

        internal static void Disable()
        {
            Clear();
            if (patches != null && patches.Active) patches.Disable();
            patches = null;
            root = null;
        }

        private static bool Enabled
        {
            get { return patches != null && patches.Active && ModMain.Active; }
        }

        private static Guid Id(CharacterStats target)
        {
            if (!target || !GameState.s_playerCharacter || target.gameObject == GameState.s_playerCharacter.gameObject)
                return Guid.Empty;
            var companion = target.GetComponent<CompanionInstanceID>();
            if (!companion) return Guid.Empty;
            var slot = companion.Companion;
            // 3.10 has eleven persistent companions. Prologue guests and the talking item are temporary.
            if ((slot < CompanionNames.Companions.Eder || slot > CompanionNames.Companions.Hiravias) &&
                slot != CompanionNames.Companions.Monk && slot != CompanionNames.Companions.Maneha) return Guid.Empty;
            // InstanceID.Guid allocates a new identity if it is absent. A review must never do that.
            Guid id = PartyEditor.PersistentId(companion);
            return id != Guid.Empty && id == companion.GetCompanionGuid() ? id : Guid.Empty;
        }

        internal static Guid ReviewId(CharacterStats target)
        {
            return Enabled && GameState.Instance && !GameState.Instance.TrialOfIron && GameState.s_playerCharacter &&
                GameState.s_playerCharacter.SessionID != Guid.Empty && incoming == null ? Id(target) : Guid.Empty;
        }

        internal static void Imported(CharacterStats target, CharacterStatEntry row)
        {
            if (edits.Count==0 || !target) return;
            try
            {
                int[] values;
                Guid id=Id(target);
                if (!edits.TryGetValue(id,out values)) return;
                var attributes=row.Attributes;
                for (int i=0;i<6;i++)
                    if (attributes[i].HasValue && values[i]!=0 && values[i]!=attributes[i].Value)
                        values[i]=values[i+6]=0;
                if (!values.Any(x=>x!=0)) edits.Remove(id);
            }
            catch (Exception error) { Failure("companion comparison",error); }
        }

        internal static void Superseded(CharacterStats target)
        {
            if (edits.Count == 0) return;
            try { Prune(target); }
            catch (Exception error) { Clear(); Failure("companion comparison", error); }
        }

        private static void Failure(string context, Exception error)
        {
            ModMain.FeatureError(context, error);
            Toolkit.Status(Loc.Get("tools.the-action-could-not-be-verified-check-the-current-s-f2fbc39c"));
        }

        private static void Prune(CharacterStats target)
        {
            int[] entry;
            Guid id = Id(target);
            if (!edits.TryGetValue(id, out entry)) return;
            for (int i = 0; i < Fields.Length; i++)
                if (entry[i] != 0 && target.GetBaseAttribute(Fields[i]) != entry[i])
                    entry[i] = entry[i + 6] = 0;
            if (!entry.Any(x => x != 0)) edits.Remove(id);
        }

        internal static void Remember(CharacterStats target, int index, int before, int value)
        {
            if (ReviewId(target) == Guid.Empty || index < 0 || index >= Fields.Length || before < 1 || before > 1000 ||
                value < 1 || value > 1000 || before == value || target.GetBaseAttribute(Fields[index]) != value) return;
            Guid id = Id(target);
            var current = GameState.s_playerCharacter.SessionID;
            if (session != current) { Clear(); session = current; }
            int[] entry;
            if (!edits.TryGetValue(id, out entry)) edits.Add(id, entry = new int[12]);
            if (entry[index] != before) entry[index + 6] = before;
            entry[index] = value;
            if (entry[index + 6] == value) entry[index] = entry[index + 6] = 0;
            if (!entry.Any(x => x != 0)) edits.Remove(id);
        }

        private static string Leaf(string name)
        {
            return name.EndsWith(".savegame", StringComparison.Ordinal) ? name : name + ".savegame";
        }

        private static void BeforeSave(string __0, out SaveTicket __state)
        {
            __state = null;
            try
            {
                if (edits.Count == 0 || !Enabled || incoming != null || !GameState.Instance ||
                    GameState.Instance.TrialOfIron || !GameState.s_playerCharacter ||
                    session != GameState.s_playerCharacter.SessionID) return;
                if (refresh || joined.Count != 0 || GameState.IsLoading) return;
                foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
                {
                    if (!member || !member.IsActiveInParty) continue;
                    Superseded(member.GetComponent<CharacterStats>());
                }
                if (edits.Count == 0) return;
                var copy = edits.ToDictionary(x => x.Key, x => (int[])x.Value.Clone());
                SaveGameInfo.WaitUntilSafeToSaveLoad();
                __state = new SaveTicket { Leaf = Leaf(__0), Session = session, Map = GameState.ApplicationLoadedLevelName,
                    Mode = GameState.Instance.TacticalMode, Before = SaveGameInfo.CachedSaveGameInfo.ToArray(), Values = copy };
            }
            catch (Exception error) { Failure("companion record preparation", error); }
        }

        private static void AfterSave(bool __result, SaveTicket __state)
        {
            if (!__result || __state == null) return;
            try
            {
                // A true return means the ZIP worker started. A fresh completed file is still required.
                SaveGameInfo.WaitUntilSafeToSaveLoad();
                var saved = __state;
                if (!Enabled || session != saved.Session || !GameState.s_playerCharacter ||
                    session != GameState.s_playerCharacter.SessionID ||
                    SaveGameInfo.CachedSaveGameInfo.Count(info => info != null && !info.TrialOfIron &&
                        info.SessionID == saved.Session && info.MapName == saved.Map && info.TacticalMode == saved.Mode &&
                        info.FileName == saved.Leaf && !saved.Before.Any(old => ReferenceEquals(old,info))) != 1)
                    throw new InvalidDataException("Companion record could not confirm the completed save.");
                string key = WatcherCompanionRecord.Key(GameResources.SaveGamePath, saved.Leaf);
                WatcherCompanionRecord.Write(root, key, saved.Session, saved.Values);
            }
            catch (Exception error) { Failure("companion record write", error); }
        }

        private static void BeforeLoad(string __0, out LoadTicket __state)
        {
            __state = null;
            try
            {
                if (!Enabled || !Directory.Exists(Path.Combine(root, "CompanionEdits"))) return;
                SaveGameInfo.WaitUntilSafeToSaveLoad();
                // LoadGame opens the supplied leaf verbatim. Only the save writer appends the extension.
                __state = new LoadTicket { Leaf = __0, Key = WatcherCompanionRecord.Key(GameResources.SaveGamePath, __0) };
            }
            catch (Exception error) { Failure("companion record identity", error); }
        }

        private static void AfterLoad(bool __result, LoadTicket __state)
        {
            if (!__result) return;
            Clear();
            incoming = __state;
        }

        internal static void LevelReady()
        {
            refresh = incoming != null || edits.Count != 0;
        }

        private static void Joined(PartyMemberAI __result)
        {
            try
            {
                if (!__result || edits.Count == 0 || !Enabled) return;
                var id = Id(__result.GetComponent<CharacterStats>());
                if (!edits.ContainsKey(id)) return;
                joined.Add(id);
                joinFrame = Time.frameCount;
            }
            catch (Exception error) { ModMain.FeatureError("companion rejoin", error); }
        }

        internal static void Tick()
        {
            if (!refresh && joined.Count == 0 && edits.Count == 0 && incoming == null) return;
            try
            {
                if (!Enabled) { Clear(); return; }
                if (!GameState.Instance || GameState.IsLoading) return;
                if (!GameState.s_playerCharacter || !GameState.IsInGameSession)
                {
                    if (incoming == null) Clear();
                    return;
                }
                if (GameState.Instance.TrialOfIron) { Clear(); return; }
                var current = GameState.s_playerCharacter.SessionID;
                if (session != Guid.Empty && current != session) { Clear(); return; }
                if (incoming != null && !refresh) return;
                if (!refresh && (joined.Count == 0 || Time.frameCount == joinFrame)) return;
                if (GameState.InCombat || GameState.IsCutsceneOrConversationRunning()) return;
                if (incoming != null)
                {
                    var loaded = incoming;
                    incoming = null;
                    if (current == Guid.Empty || loaded.Leaf != GameState.LoadedFileName ||
                        WatcherCompanionRecord.Key(GameResources.SaveGamePath,loaded.Leaf) != loaded.Key)
                        throw new InvalidDataException("Save identity changed during load.");
                    session = current;
                    edits = WatcherCompanionRecord.Read(root, loaded.Key, session);
                }
                if (edits.Count != 0) Restore();
                refresh = false;
                joined.Clear();
            }
            catch (Exception error) { Clear(); Failure("companion record restore", error); }
        }

        private static void Restore()
        {
            var actors = new Dictionary<Guid, CharacterStats>();
            foreach (var member in PartyMemberAI.OnlyPrimaryPartyMembers)
            {
                if (!member || !member.IsActiveInParty) continue;
                var actor = member.GetComponent<CharacterStats>();
                var id = Id(actor);
                if (id == Guid.Empty || (!refresh && !joined.Contains(id)) || !edits.ContainsKey(id)) continue;
                actors.Add(id,actor); // Reject ambiguous identity before writing anything.
            }
            var undo = new Stack<Action>();
            try
            {
                foreach (var pair in actors)
                {
                    var actor = pair.Value;
                    var entry = edits[pair.Key];
                    for (int i = 0; i < Fields.Length; i++)
                    {
                        var field = Fields[i];
                        int initial = actor.GetBaseAttribute(field);
                        if (entry[i] == 0 || initial == entry[i]) continue;
                        // A novel base is evidence of another change. Do not undo it or add a modifier.
                        if (initial != entry[i+6]) { entry[i] = entry[i+6] = 0; continue; }
                        undo.Push(() => PartyEditor.WriteBase(actor, field, initial));
                        PartyEditor.WriteBase(actor,field,entry[i]);
                        if (actor.GetBaseAttribute(field) != entry[i])
                            throw new InvalidOperationException("Companion record readback failed.");
                    }
                    if (!entry.Any(x => x != 0)) edits.Remove(pair.Key);
                }
            }
            catch
            {
                while (undo.Count != 0) undo.Pop()();
                throw;
            }
        }
    }
}
#endif
