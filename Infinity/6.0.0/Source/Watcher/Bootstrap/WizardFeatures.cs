using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.ExceptionServices;
using System.Security.Cryptography;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static partial class WizardFeatures
    {
        public const string Owner = "NewIEMod.Wizard.Preparation";
        private static OwnedPatchSet patches;
        private static WizardSettings current = new WizardSettings();
        private static FieldInfo rowSpells, rowLevel;
        private static MethodInfo childClick, childRightClick;
        private static MethodInfo nativeLevelFull;
        private static FieldInfo gridStarted, gridChildCount;
        private static bool initialized;
        private static readonly Dictionary<UIGrimoireInSpellRow, RowState> rows = new Dictionary<UIGrimoireInSpellRow, RowState>();
        public static bool Active { get { return patches != null && patches.Active; } }
        public static WizardSettings Current { get { return current.Clone(); } }
        public static int OwnedTileCount { get { return rows.Values.Sum(value => value.Added.Count(tile => tile)); } }

        private sealed class RowState
        {
            internal UIGrimoireInSpellRow Row;
            internal List<UIGrimoireSpell> List;
            internal UIGrimoireSpell[] Original;
            internal int OriginalMaxPerLine;
            internal int AppliedMaxPerLine;
            internal UIGrid OriginalGrid;
            internal int OriginalChildCount, AppliedChildCount;
            internal bool OwnsChildCount, OriginalRepositionNow, AppliedRepositionNow, OwnsRepositionNow;
            internal readonly List<UIGrimoireSpell> Added = new List<UIGrimoireSpell>();
            internal readonly Dictionary<Transform, PositionLease> Positions = new Dictionary<Transform, PositionLease>();
        }
        private sealed class PositionLease
        {
            internal Transform Parent;
            internal Vector3 Original, Applied;
            internal bool Owns, Released;
        }
        private sealed class LayoutSnapshot
        {
            internal RowState Row;
            internal Dictionary<Transform, Vector3> Before;
            internal int ChildCount;
            internal bool RepositionNow, Started;
        }
        private sealed class BookSnapshot
        {
            internal Grimoire Book;
            internal Grimoire.SpellChapter[] Chapters;
            internal Grimoire.SpellChapter[] ChapterValues;
            internal GenericSpell[][] Slots;
            internal BookSnapshot(Grimoire book)
            {
                Book = book; Chapters = book.Spells;
                ChapterValues = Chapters == null ? null : Chapters.ToArray();
                Slots = Chapters == null ? null : Chapters.Select(value => value == null ? null : value.SpellData).ToArray();
            }
            internal void Restore()
            {
                if (!Book) return;
                Book.Spells = Chapters;
                if (Chapters != null)
                {
                    Array.Copy(ChapterValues, Chapters, Chapters.Length);
                    for (int index = 0; index < Chapters.Length; index++)
                        if (Chapters[index] != null) Chapters[index].SpellData = Slots[index];
                }
            }
        }

        public static void Initialize(string modPath)
        {
            if (Active || rows.Count != 0) throw new InvalidOperationException("Wizard ownership must be removed before initialization.");
            rowSpells = typeof(UIGrimoireInSpellRow).GetField("m_Spells", BindingFlags.NonPublic | BindingFlags.Instance);
            rowLevel = typeof(UIGrimoireInSpellRow).GetField("m_SpellLevel", BindingFlags.NonPublic | BindingFlags.Instance);
            childClick = typeof(UIGrimoireInSpellRow).GetMethod("OnChildClick", BindingFlags.NonPublic | BindingFlags.Instance);
            childRightClick = typeof(UIGrimoireInSpellRow).GetMethod("OnChildRightClick", BindingFlags.NonPublic | BindingFlags.Instance);
            gridStarted = typeof(UIGrid).GetField("mStarted", BindingFlags.NonPublic | BindingFlags.Instance);
            gridChildCount = typeof(UIGrid).GetField("childCount", BindingFlags.NonPublic | BindingFlags.Instance);
            var chapterConstructor = typeof(Grimoire.SpellChapter).GetConstructor(Type.EmptyTypes);
            if (rowSpells == null || rowSpells.FieldType != typeof(List<UIGrimoireSpell>) || rowLevel == null || rowLevel.FieldType != typeof(int)
                || childClick == null || childRightClick == null
                || gridStarted == null || gridStarted.FieldType != typeof(bool) || gridChildCount == null || gridChildCount.FieldType != typeof(int)
                || childClick.MetadataToken != Compatibility.RuntimeToken(childClick.Module, 100669869)
                || childRightClick.MetadataToken != Compatibility.RuntimeToken(childRightClick.Module, 100669868)
                || chapterConstructor == null || chapterConstructor.MetadataToken != Compatibility.RuntimeToken(chapterConstructor.Module, 100685647))
                throw new InvalidOperationException("Unsupported native grimoire row/chapter contract.");
            nativeLevelFull = Method(100672541);
            patches = new OwnedPatchSet(Owner,
                new PatchBinding(Method(100672540), prefix: Patch("StartBook")),
                new PatchBinding(Method(100672539), postfix: Patch("RestoreBook")),
                new PatchBinding(Method(100672537), prefix: Patch("RestoreSpellNames")),
                new PatchBinding(Method(100672543), prefix: Patch("HasPreparedSpell")),
                new PatchBinding(Method(100672544), prefix: Patch("FindUnlearnedSpells")),
                new PatchBinding(Method(100685650), postfix: Patch("ChapterFull")),
                new PatchBinding(nativeLevelFull, prefix: Patch("LevelFull")),
                new PatchBinding(Method(100669866), postfix: Patch("InitRow")),
                new PatchBinding(Method(100669873), prefix: Patch("ReloadRow"), transpiler: Patch("SelectExtraTiles")),
                new PatchBinding(Method(100669931), prefix: Patch("LoadBook")),
                new PatchBinding(Method(100669888), transpiler: Patch("ReplaceFullConsumer")),
                new PatchBinding(Method(100679729), prefix: Patch("BeforeLayout"), postfix: Patch("AfterLayout")));
            current = new WizardSettings(); initialized = true;
        }

        public static void Apply(WizardSettings value, bool active)
        {
            if (!initialized) throw new InvalidOperationException("Wizard preparation is not initialized.");
            if (value == null) throw new ArgumentNullException("value"); value.Validate();
            var previous = current;
            var snapshots = LiveBooks().Select(book => new BookSnapshot(book)).ToArray();
            current = active ? value.Clone() : new WizardSettings();
            try { Install(); }
            catch (Exception transition)
            {
                current = previous;
                var errors = new List<Exception> { transition };
                foreach (var snapshot in snapshots) Attempt(snapshot.Restore, errors);
                Attempt(Install, errors);
                if (errors.Count > 1) throw new AggregateException("Wizard preparation transition and recovery failed.", errors);
                throw;
            }
        }
        public static void Disable() { if (initialized) Apply(new WizardSettings(), false); }
        private static void Install()
        {
            if (current.BonusPreparationSlots == 0)
            {
                var errors = new List<Exception>();
                foreach (var state in rows.Values.ToArray()) Attempt(() => RestoreRow(state), errors);
                Attempt(patches.Disable, errors);
                if (errors.Count != 0) throw new AggregateException("Wizard preparation ownership recovery failed.", errors);
                return;
            }
            patches.Enable();
            foreach (var book in LiveBooks()) NormalizeBook(book);
            foreach (var row in Resources.FindObjectsOfTypeAll<UIGrimoireInSpellRow>())
                if (Live(row) && rowSpells.GetValue(row) != null) EnsureRow(row, DisplaySlots(row));
            var manager = UIGrimoireManager.Instance;
            if (Live(manager) && manager.SelectedCharacter && manager.LoadedGrimoire) manager.Reload();
        }
        private static void Attempt(Action action, List<Exception> errors)
        { try { action(); } catch (Exception error) { errors.Add(error); } }
        private static bool Live(Component value) { return value && value.gameObject.scene.IsValid(); }
        private static IEnumerable<Grimoire> LiveBooks()
        { return Resources.FindObjectsOfTypeAll<Grimoire>().Where(Live); }

        private static void NormalizeBook(Grimoire book)
        {
            if (!Live(book)) return;
            if (book.Spells == null || book.Spells.Length < Grimoire.MaxSpellLevel)
            {
                var enlarged = new Grimoire.SpellChapter[Grimoire.MaxSpellLevel];
                if (book.Spells != null) Array.Copy(book.Spells, enlarged, book.Spells.Length);
                book.Spells = enlarged;
            }
            // Never delete another feature's chapters or a player's occupied excess preparations.
            for (int level = 0; level < Grimoire.MaxSpellLevel; level++)
            {
                if (book.Spells[level] == null) book.Spells[level] = CreateChapter();
                else book.Spells[level].SpellData = WizardPreparationPolicy.ResizePreserving(book.Spells[level].SpellData,
                    current.BonusPreparationSlots, spell => spell);
            }
        }
        private static bool StartBook(Grimoire __instance)
        { if (!Live(__instance)) return true; NormalizeBook(__instance); return false; }
        private static void RestoreBook(Grimoire __instance) { if (Live(__instance)) NormalizeBook(__instance); }
        private static void LoadBook(Grimoire __0) { if (Live(__0)) NormalizeBook(__0); }
        [MethodImpl(MethodImplOptions.NoInlining)] private static Grimoire.SpellChapter CreateChapter()
        { return new Grimoire.SpellChapter { SpellData = new GenericSpell[Slots()] }; }
        [MethodImpl(MethodImplOptions.NoInlining)] private static int Slots()
        { return WizardPreparationPolicy.Capacity(current.BonusPreparationSlots); }

        private static bool RestoreSpellNames(Grimoire __instance, List<string> __0)
        {
            if (!Live(__instance)) return true;
            if (__0 == null) throw new ArgumentNullException("value");
            var prepared = new List<GenericSpell>[Grimoire.MaxSpellLevel];
            for (int level = 0; level < prepared.Length; level++) prepared[level] = new List<GenericSpell>();
            foreach (string name in __0)
            {
                if (String.IsNullOrEmpty(name)) continue;
                var spell = GameResources.LoadPrefab<GenericSpell>(name, false);
                if (!spell) continue; // Native restoration skips unavailable spell prefabs.
                if (spell.SpellLevel < 1 || spell.SpellLevel > Grimoire.MaxSpellLevel)
                    throw new InvalidOperationException("Saved grimoire spell has an unsupported level: " + name);
                prepared[spell.SpellLevel - 1].Add(spell);
            }
            var chapters = new Grimoire.SpellChapter[Grimoire.MaxSpellLevel];
            for (int level = 0; level < chapters.Length; level++)
            {
                chapters[level] = new Grimoire.SpellChapter { SpellData = new GenericSpell[Math.Max(Slots(), prepared[level].Count)] };
                prepared[level].CopyTo(chapters[level].SpellData);
            }
            // Commit only after all native prefab loads and validation succeed. Larger saved preparations survive a lower enabled limit.
            __instance.Spells = chapters;
            return false;
        }
        private static bool HasPreparedSpell(Grimoire __instance, GenericSpell spell, ref bool __result)
        {
            __result = false;
            if (!spell || spell.SpellLevel < 1 || spell.SpellLevel > Grimoire.MaxSpellLevel || __instance.Spells == null
                || spell.SpellLevel > __instance.Spells.Length) return false;
            var chapter = __instance.Spells[spell.SpellLevel - 1];
            __result = chapter != null && chapter.SpellData != null && chapter.SpellData.Any(value => value
                && value.DisplayName.StringID == spell.DisplayName.StringID);
            return false;
        }
        private static bool FindUnlearnedSpells(Grimoire __instance, List<GenericSpell> newSpells, CharacterStats casterStats, int maxSpellLevel)
        {
            if (!Live(__instance)) return true;
            if (!casterStats) return false;
            if (newSpells == null) throw new ArgumentNullException("newSpells");
            NormalizeBook(__instance);
            for (int level = 0; level < Math.Min(maxSpellLevel, Grimoire.MaxSpellLevel); level++)
                foreach (var spell in __instance.Spells[level].SpellData)
                    if (spell && !newSpells.Any(existing => GenericAbility.NameComparer.Instance.Equals(existing, spell))
                        && !casterStats.ActiveAbilities.Any(ability => ability is GenericSpell && ability.DisplayName.StringID == spell.DisplayName.StringID))
                        newSpells.Add(spell);
            return false;
        }
        private static void ChapterFull(Grimoire.SpellChapter __instance, ref bool __result)
        { __result = WizardPreparationPolicy.IsFull(__instance.SpellData == null ? 0 : __instance.SpellData.Count(spell => spell), current.BonusPreparationSlots); }
        private static bool LevelFull(Grimoire __instance, int level, ref bool __result)
        {
            if (!Live(__instance)) return true;
            __result = true;
            if (level < 1 || level > Grimoire.MaxSpellLevel) return false;
            NormalizeBook(__instance);
            __result = WizardPreparationPolicy.IsFull(__instance.Spells[level - 1].SpellData.Count(spell => spell), current.BonusPreparationSlots);
            return false;
        }
        [MethodImpl(MethodImplOptions.NoInlining)] private static bool ReadLevelFull(Grimoire book, int level)
        {
            // Recompile the real native editor caller so a previously warmed Mono caller cannot retain an inlined four-slot helper.
            // Reflection dispatch reaches the owned/native helper and preserves other owners' postfixes.
            if (ReferenceEquals(book, null)) throw new NullReferenceException();
            try { return (bool)nativeLevelFull.Invoke(book, new object[] { level }); }
            catch (TargetInvocationException error)
            { if (error.InnerException != null) ExceptionDispatchInfo.Capture(error.InnerException).Throw(); throw; }
        }
        private static IEnumerable<CodeInstruction> ReplaceFullConsumer(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList(); int count = 0;
            foreach (var instruction in code)
                if ((instruction.opcode == OpCodes.Call || instruction.opcode == OpCodes.Callvirt) && Equals(instruction.operand, nativeLevelFull))
                { instruction.opcode = OpCodes.Call; instruction.operand = Patch("ReadLevelFull"); count++; }
            if (count != 1) throw new InvalidOperationException("The native known-spell editing capacity consumer differs.");
            return code;
        }

        private static void InitRow(UIGrimoireInSpellRow __instance)
        { if (Live(__instance)) EnsureRow(__instance, DisplaySlots(__instance)); }
        private static void ReloadRow(UIGrimoireInSpellRow __instance, int spellLevel)
        { if (Live(__instance)) EnsureRow(__instance, DisplaySlots(__instance, spellLevel)); }
        private static int DisplaySlots(UIGrimoireInSpellRow row, int spellLevel = 0)
        {
            if (spellLevel == 0) spellLevel = (int)rowLevel.GetValue(row);
            int result = Slots(); var manager = UIGrimoireManager.Instance;
            if (manager && manager.LoadedGrimoire && spellLevel >= 1 && spellLevel <= Grimoire.MaxSpellLevel
                && manager.LoadedGrimoire.Spells != null && spellLevel <= manager.LoadedGrimoire.Spells.Length)
            {
                var chapter = manager.LoadedGrimoire.Spells[spellLevel - 1];
                if (chapter != null && chapter.SpellData != null) result = Math.Max(result, chapter.SpellData.Count(spell => spell));
            }
            return result;
        }
        private static void EnsureRow(UIGrimoireInSpellRow row, int count)
        {
            var list = rowSpells.GetValue(row) as List<UIGrimoireSpell>;
            if (list == null) return; // Native Init owns the base row and its one level-change subscription.
            RowState state;
            if (!rows.TryGetValue(row, out state))
            {
                if (list.Count != 4 || list.Any(tile => !tile) || list[0] != row.RootSpell || !row.Grid || !row.RootSpell.Icon)
                    throw new InvalidOperationException("The native four-tile grimoire row is owned or altered by another feature.");
                state = new RowState { Row = row, List = list, Original = list.ToArray(), OriginalGrid = row.Grid,
                    OriginalMaxPerLine = row.Grid.maxPerLine, AppliedMaxPerLine = row.Grid.maxPerLine,
                    OriginalChildCount = (int)gridChildCount.GetValue(row.Grid), AppliedChildCount = (int)gridChildCount.GetValue(row.Grid),
                    OriginalRepositionNow = row.Grid.repositionNow, AppliedRepositionNow = row.Grid.repositionNow };
                foreach (var child in GridChildren(row.Grid)) ObserveNewPosition(state, child);
                rows.Add(row, state);
            }
            AssertRow(state);
            bool relayout = state.List.Count != count || state.AppliedMaxPerLine != count;
            // A repeated configuration does not acquire or overwrite a newer position. A capacity change must own the entire native layout first.
            if (relayout && !OwnsLayout(state))
                throw new InvalidOperationException("Grimoire grid layout changed while wizard preparation was active.");
            while (state.List.Count > count && state.Added.Count != 0) RetireLastTile(state);
            while (state.List.Count < count)
            {
                var clone = NGUITools.AddChild(row.RootSpell.transform.parent.gameObject, row.RootSpell.gameObject);
                var tile = clone.GetComponent<UIGrimoireSpell>();
                if (!tile || !tile.Icon) { UnityEngine.Object.Destroy(clone); throw new InvalidOperationException("Native grimoire tile cloning failed."); }
                state.Added.Add(tile); state.List.Add(tile);
                ObserveNewPosition(state, tile.transform);
                var listener = UIEventListener.Get(tile.Icon.gameObject);
                var click = (UIEventListener.VoidDelegate)Delegate.CreateDelegate(typeof(UIEventListener.VoidDelegate), row, childClick);
                var right = (UIEventListener.VoidDelegate)Delegate.CreateDelegate(typeof(UIEventListener.VoidDelegate), row, childRightClick);
                // Remove copied occurrences of these exact callbacks on our own clone before attaching once.
                listener.onClick = Once(listener.onClick, click); listener.onRightClick = Once(listener.onRightClick, right);
                tile.SetVisibility(false);
            }
            if (relayout)
            {
                row.Grid.maxPerLine = count; state.AppliedMaxPerLine = count;
                row.Grid.Reposition();
            }
        }
        private static Transform[] GridChildren(UIGrid grid)
        { return Enumerable.Range(0, grid.transform.childCount).Select(index => grid.transform.GetChild(index)).ToArray(); }
        private static void ObserveNewPosition(RowState state, Transform child)
        {
            state.Positions.Add(child, new PositionLease { Parent = child.parent, Original = child.localPosition, Applied = child.localPosition });
        }
        private static bool OwnsLayout(RowState state)
        {
            if (!state.Row || state.Row.Grid != state.OriginalGrid || !state.OriginalGrid
                || state.OriginalGrid.maxPerLine != state.AppliedMaxPerLine) return false;
            bool owned = true;
            foreach (var pair in state.Positions)
            {
                if (!pair.Key) continue;
                var lease = pair.Value;
                var spring = pair.Key.GetComponent<SpringPosition>();
                if (spring && spring.enabled) owned = false; // An independently animated position is not a synchronous layout lease.
                if (pair.Key.parent != lease.Parent || !pair.Key.localPosition.Equals(lease.Applied))
                { lease.Released = true; lease.Owns = false; }
                if (lease.Released) owned = false;
            }
            // New children have no layout lease. Native Reposition must never move them on our behalf.
            return owned && GridChildren(state.OriginalGrid).All(child => state.Positions.ContainsKey(child));
        }
        private static bool BeforeLayout(UIGrid __instance, ref LayoutSnapshot __state)
        {
            var state = rows.Values.FirstOrDefault(value => value.OriginalGrid == __instance);
            if (state == null) return true;
            if (!OwnsLayout(state)) return false;
            bool started = (bool)gridStarted.GetValue(__instance);
            __state = new LayoutSnapshot { Row = state, Started = started,
                Before = started ? GridChildren(__instance).ToDictionary(child => child, child => child.localPosition) : null,
                ChildCount = (int)gridChildCount.GetValue(__instance), RepositionNow = __instance.repositionNow };
            return true;
        }
        private static void AfterLayout(UIGrid __instance, LayoutSnapshot __state)
        {
            if (__state == null) return;
            var state = __state.Row;
            // The current game updates childCount even when reposition is deferred until Start.
            int actual = (int)gridChildCount.GetValue(__instance);
            if (actual != __state.ChildCount)
            { state.AppliedChildCount = actual; state.OwnsChildCount = actual != state.OriginalChildCount; }
            if (!__state.Started)
            {
                // The later native call passes through this guard and owns only positions it then changes.
                if (__instance.repositionNow != __state.RepositionNow)
                { state.AppliedRepositionNow = __instance.repositionNow; state.OwnsRepositionNow = true; }
                return;
            }
            foreach (var pair in __state.Before)
            {
                if (!pair.Key) continue;
                var lease = state.Positions[pair.Key];
                if (!pair.Key.localPosition.Equals(pair.Value))
                { lease.Applied = pair.Key.localPosition; lease.Owns = !lease.Applied.Equals(lease.Original); }
            }
        }
        private static UIEventListener.VoidDelegate Once(UIEventListener.VoidDelegate value, UIEventListener.VoidDelegate callback)
        {
            if (value != null) foreach (var item in value.GetInvocationList()) if (item.Equals(callback)) value -= callback;
            return value + callback;
        }
        private static void AssertRow(RowState state)
        {
            if (!state.Row) return;
            if (!ReferenceEquals(rowSpells.GetValue(state.Row), state.List) || state.List.Count != state.Original.Length + state.Added.Count
                || !state.List.Take(state.Original.Length).SequenceEqual(state.Original)
                || !state.List.Skip(state.Original.Length).SequenceEqual(state.Added))
                throw new InvalidOperationException("Grimoire tile ownership changed while wizard preparation was active.");
        }
        private static void RetireLastTile(RowState state)
        {
            var tile = state.Added[state.Added.Count - 1]; state.Added.RemoveAt(state.Added.Count - 1); state.List.Remove(tile);
            if (tile) { state.Positions.Remove(tile.transform); tile.gameObject.SetActive(false); tile.transform.SetParent(null, false); UnityEngine.Object.Destroy(tile.gameObject); }
        }
        private static void RestoreRow(RowState state)
        {
            if (!state.Row) { rows.Remove(state.Row); return; }
            // Cleanup can proceed even if a foreign feature changed the list after our installation.
            // Remove only our exact clone references from both the original and replacement lists.
            var currentList = rowSpells.GetValue(state.Row) as List<UIGrimoireSpell>;
            var errors = new List<Exception>();
            foreach (var tile in state.Added.ToArray())
            {
                state.List.Remove(tile);
                if (currentList != null && !ReferenceEquals(currentList, state.List)) currentList.Remove(tile);
                if (tile) Attempt(() => { state.Positions.Remove(tile.transform); tile.gameObject.SetActive(false); tile.transform.SetParent(null, false); UnityEngine.Object.Destroy(tile.gameObject); }, errors);
            }
            state.Added.Clear();
            foreach (var pair in state.Positions)
                if (pair.Key && pair.Value.Owns && !pair.Value.Released && pair.Key.parent == pair.Value.Parent
                    && pair.Key.localPosition.Equals(pair.Value.Applied))
                    Attempt(() => pair.Key.localPosition = pair.Value.Original, errors);
            if (state.Row.Grid == state.OriginalGrid && state.Row.Grid && state.Row.Grid.maxPerLine == state.AppliedMaxPerLine)
                Attempt(() => state.Row.Grid.maxPerLine = state.OriginalMaxPerLine, errors);
            if (state.OriginalGrid)
            {
                if (state.OwnsChildCount && (int)gridChildCount.GetValue(state.OriginalGrid) == state.AppliedChildCount)
                    Attempt(() => gridChildCount.SetValue(state.OriginalGrid, state.OriginalChildCount), errors);
                if (state.OwnsRepositionNow && state.OriginalGrid.repositionNow == state.AppliedRepositionNow)
                    Attempt(() => state.OriginalGrid.repositionNow = state.OriginalRepositionNow, errors);
            }
            rows.Remove(state.Row);
            if (errors.Count != 0) throw new AggregateException("Owned grimoire tile retirement failed.", errors);
        }
        private static IEnumerable<CodeInstruction> SelectExtraTiles(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList(); int replaced = 0;
            for (int index = 0; index < code.Count - 1; index++)
                if (code[index].opcode == OpCodes.Ldc_I4_4 && code[index + 1].opcode == OpCodes.Bge_S)
                { code[index].opcode = OpCodes.Ldc_I4; code[index].operand = Int32.MaxValue; replaced++; }
            if (replaced != 1) throw new InvalidOperationException("Native selected grimoire tile bound differs.");
            return code;
        }

        public static void DrawUI(Action<WizardSettings> configure)
        {
            var draft = ModMain.Preferences.Wizard.Clone();
            ModMain.DrawChoice("Wizard preparations per spell level", draft.BonusPreparationSlots,
                new[] { "Game default (4)", "One extra (5)", "Two extra (6)", "Three extra (7)" },
                index => {
                    if (index < ModMain.Preferences.Wizard.BonusPreparationSlots)
                    { BeginBookReview(WizardPreparationPolicy.Capacity(index),false); return; }
                    CancelReview();
                    draft.BonusPreparationSlots = index; configure(draft);
                }, 2201);
            DrawBookReview();
            GUILayout.Label(Loc.Get("ui.original-blues-and-rewrite-support-zero-through-three-extr"));
            GUILayout.Label(Loc.Get("ui.lowering-an-enabled-limit-keeps-already-prepared-spells-an"));
            GUILayout.Label(Loc.Get("ui.game-default-or-master-disable-immediately-returns-the-edi"));
            GUILayout.Label(Loc.Get("ui.prepared-spells-are-saved-game-data-keep-this-option-enabl"));
        }

        private sealed class Contract
        {
            internal readonly string Type, Name, Hash;
            internal Contract(string type, string name, string hash) { Type = type; Name = name; Hash = hash; }
        }
        private static readonly Dictionary<int, Contract> contracts = new Dictionary<int, Contract> {
            {100672540,new Contract("Grimoire","Start","F689E644D5D714D4430D146E10437044082B8B2CD68F217EA314CC67B30F93E6")},
            {100672539,new Contract("Grimoire","Restored","18E8945997BF0C96CF1284FD32A12AF6493C0C2D701BEC19B5679D5FD63E2C96")},
            {100672537,new Contract("Grimoire","set_SerializedSpellNames","CD4B557F425DCB5F6E254996766D30C82E543E36C89489ACE03E6874B90DED99")},
            {100672543,new Contract("Grimoire","HasSpell","9DE3F082A0DF3A28CBE85ECF54D12A4D9B51DCF7FA5D35211ACA980DC1D26740")},
            {100672544,new Contract("Grimoire","FindNewSpells","5144F4B13F66DD35870F19FDF3A068DD8E4FC9CA3EEAC5BB47D85ECEA23B2549")},
            {100685650,new Contract("Grimoire+SpellChapter","IsFull","B8F35E294316D0C407027672B0652B9E658B68733A40E360BDC6234E620BECA5")},
            {100672541,new Contract("Grimoire","IsLevelFull","1C312F0BBA66B68AD58FC7AC406D3CEE3C78D956E07F668C2698685F15409FBE")},
            {100669866,new Contract("UIGrimoireInSpellRow","Init","FEAE78E2EAA58427A06D0A598C6B274CA81B5EA1718CEF6BAD0DB5CC5A8B5EFB")},
            {100669873,new Contract("UIGrimoireInSpellRow","Reload","EC7D692D48F9E3D5A10CAFDDE40A7DC6C3857EC0B4B70B290D7F747F5C68A99A")},
            {100669931,new Contract("UIGrimoireManager","LoadGrimoire","22347056498965F2149DEC1499A630C6D79F8A81AB7E848985DDAF1CE7769B21")},
            {100669888,new Contract("UIGrimoireKnownSpells","Reload","BB0CBD7FED3635C8FE5579E982DDDAEAE315CF70BDB1D9991FABCB2243C0F857")},
            {100679729,new Contract("UIGrid","Reposition","0D8189C81E0F5F4D713808407716E219C2106C49ABA43FC30BCF85EEFB253BFE")}
        };
        private static MethodInfo Patch(string name) { return typeof(WizardFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        private static MethodInfo Method(int token)
        {
            var expected = contracts[token];
            var module = typeof(GameState).Module;
            var method = module.ResolveMethod(Compatibility.RuntimeToken(module, token)) as MethodInfo;
            if (!Compatibility.IsSupportedModule(module) || method == null
                || method.DeclaringType.FullName != expected.Type || method.Name != expected.Name || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported wizard preparation target: " + expected.Type + "." + expected.Name);
            using (var sha = SHA256.Create())
                if (BitConverter.ToString(sha.ComputeHash(method.GetMethodBody().GetILAsByteArray())).Replace("-", "") != Compatibility.RuntimeHash(method, expected.Hash))
                    throw new InvalidOperationException("Unsupported wizard preparation method body: " + expected.Type + "." + expected.Name);
            return method;
        }
    }
}
