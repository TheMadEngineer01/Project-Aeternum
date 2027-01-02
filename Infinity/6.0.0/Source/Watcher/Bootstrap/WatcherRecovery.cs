using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NewIEMod.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace NewIEMod
{
    public sealed class LootRecoverySettings
    {
        public bool Enabled, DefeatedLoot, Stash, DirectToStash, CurrencyOnly, OrdinaryOnly, IncludeContainers;
        public int Category, Minimum, NearbyRadius, RetryInterval;
        public bool Preview = true, Confirm = true, CombatEnd = true, Cinematic = true, Departure = true;
        public bool SkipPreviouslyOwned = true, SkipPreviouslyLocked = true, SkipTrapComponents = true;
    }

    internal static class WatcherRecovery
    {
        private sealed class Claim
        {
            internal Container Pile;
            internal Inventory Bag;
            internal InventoryItem Row;
            internal Item Instance, Definition;
            internal int Quantity, Scene, Generation;
            internal Guid Session;
            internal string Save, Label;
            internal bool Encounter, Body;
        }

        private const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
        private static OwnedPatchSet hooks;
        private static bool running, settling, fault, expanded, requested;
        private static readonly List<Claim> waiting = new List<Claim>();
        private static int picked, blocked, blockedSources;
        private static long left;
        private static float next;
        private static readonly string[] classes = {"All items","Equipment","Other items"};
        private static readonly string[] thresholds = {"0","10","50","100","500"};
        private static readonly int[] price = {0,10,50,100,500};
        private static readonly string[] distances = {"Game default","1 m","2 m","3 m","5 m"};
        private static readonly int[] metres = {0,1,2,3,5};
        private static readonly string[] cleanup = {"0.5 s","1 s","2 s"};
        private static readonly float[] intervals = {.5f,1f,2f};
        private static bool ValidIndex(int x,int length) { return x>=0 && x<length; }
        private static int Index(int x,int length) { return ValidIndex(x,length)? x:0; }
        internal static bool Matches(LootRecoverySettings p,bool money,bool equipment,bool unique,float value)
        {
            if (p==null || !ValidIndex(p.Minimum,price.Length) || !ValidIndex(p.Category,classes.Length) ||
                !ValidIndex(p.NearbyRadius,metres.Length) || !ValidIndex(p.RetryInterval,intervals.Length)) return false;
            if (p.OrdinaryOnly && unique) return false;
            if (p.CurrencyOnly) return money;
            return (p.Category==0 || ((p.Category==1)==equipment)) &&
                (money || p.Minimum==0 || (value>=price[p.Minimum] && !float.IsInfinity(value)));
        }
        internal static bool CanRecover(LootRecoverySettings p, int trigger, bool fighting)
        {
            if (p==null || !p.Enabled || fighting) return false;
            switch (trigger)
            {
                case 0: return p.CombatEnd;
                case 1: return p.Cinematic;
                case 2: return p.Departure;
                default: return false;
            }
        }
        internal static bool CanTransfer(LootRecoverySettings p,bool approved)
        {
            return p!=null && p.Enabled && (approved || (!p.Preview && !p.Confirm));
        }
        private static LootRecoverySettings Policy { get { return ModMain.Preferences.Recovery; } }

        private static MethodInfo Own(string name) { return typeof(WatcherRecovery).GetMethod(name, Hidden); }
        internal static void Configure(bool enable)
        {
            if (!enable || fault)
            {
                running = false;
                GameResources.OnPreloadGame -= BeforeLoad;
                ResetFeedback();
                GameState.OnCombatEnd -= CombatEnded;
                GameState.OnCombatStart -= CombatStarted;
                waiting.Clear();
                requested = false;
                if (hooks != null && hooks.Active) hooks.Disable();
                return;
            }
            if (running) return;
            if (hooks == null) hooks = new OwnedPatchSet("NewIEMod.EncounterLoot",
                new PatchBinding(typeof(Loot).GetMethod("CopyLootObjectsToInventory", BindingFlags.Instance | BindingFlags.NonPublic),
                    postfix: Own("Dropped")),
                new PatchBinding(typeof(Cutscene).GetMethod("StartCutscene", Type.EmptyTypes), prefix: Own("Film")),
                new PatchBinding(typeof(GameState).GetMethod("ChangeLevel", new[] { typeof(MapData) }), prefix: Own("Leaving")),
                new PatchBinding(typeof(GameState).GetMethod("LoadLevel", new[] { typeof(MapData) }), prefix: Own("Leaving")));
            try
            {
                hooks.Enable();
                GameState.OnCombatStart += CombatStarted;
                GameState.OnCombatEnd += CombatEnded;
                GameResources.OnPreloadGame += BeforeLoad;
                running = true;
            }
            catch { Configure(false); throw; }
        }

        private static bool Live()
        {
            return running && !fault && ModMain.Active && Policy != null && Policy.Enabled && !GameState.IsLoading &&
                GameState.IsInGameSession && GameState.Instance && GameState.s_playerCharacter && GameState.PlayerInventory &&
                GameState.s_playerCharacter.SessionID != Guid.Empty && !GameState.Instance.TrialOfIron;
        }

        private static bool SameSession(Claim c)
        {
            return c.Scene == SceneManager.GetActiveScene().handle && c.Generation == GameState.NumSceneLoads &&
                c.Session == GameState.s_playerCharacter.SessionID && c.Save == GameState.LoadedFileName;
        }

        // A newly created body container acquires its hostile faction after the native
        // loot callback. No other owned object is eligible. Never infer death from
        // the faction flag alone, or infer permission from an absent current user.
        private static bool DeadEnemy(Container pile)
        {
            if (!pile || !Policy.DefeatedLoot || pile.StealingFactionID != FactionName.None ||
                pile.PlayerHasBeenCaughtStealingFrom || pile.AttackThief || pile.AlliesAttackThief ||
                pile.StartingState != OCL.State.Closed || pile.Key || pile.GetComponent<Trap>() ||
                pile.GetComponent<PartyMemberAI>() || !pile.GetComponent<Loot>()) return false;
            var dead = pile.GetComponent<Health>();
            var faction = pile.GetComponent<Faction>();
            return dead && dead.Dead && faction && !faction.isPartyMember &&
                faction.IsHostile(GameState.s_playerCharacter.gameObject);
        }

        private static bool Source(Container pile, bool encounter, bool body=false)
        {
            if (!pile || !pile.isActiveAndEnabled || pile.gameObject.scene != SceneManager.GetActiveScene() ||
                !pile.IsUsable || !pile.AreaLootable || (pile.IsOwned && !(encounter && body && DeadEnemy(pile))) || pile.StealingFactionID != FactionName.None ||
                pile.CurrentState != OCL.State.Closed || pile.MustHaveKey || pile.InteractionObject ||
                pile.GetComponent<ScriptEvent>() || pile.GetComponent<Detectable>() ||
                (pile.AdditionalInteractionObjects != null && pile.AdditionalInteractionObjects.Any(x => x))) return false;
            if (Policy.SkipPreviouslyOwned && (pile.AttackThief || pile.AlliesAttackThief)) return false;
            if (Policy.SkipPreviouslyLocked && (pile.StartingState != OCL.State.Closed || pile.Key)) return false;
            var trap = pile.GetComponent<Trap>();
            if (trap && (Policy.SkipTrapComponents || trap.isActiveAndEnabled)) return false;
            if (encounter) return true;
            if (!ValidIndex(Policy.NearbyRadius,metres.Length) || !DetectionFeatures.ReachableDrop(pile,metres[Policy.NearbyRadius])) return false;
            if (pile.CompareTag("DropItem") || pile.GetComponent<DeadBody>()) return true;
            // No speculative opening, populating or looting of an unseen container.
            return Policy.IncludeContainers && pile.HasInteracted && !pile.GetComponent<Health>();
        }

        private static bool SafeItem(Item item)
        {
            return item && !item.IsPrefab && item.Prefab && !item.IsQuestItem && !item.Prefab.IsQuestItem &&
                !item.GetComponent<ScriptEvent>() && !item.Prefab.GetComponent<ScriptEvent>() &&
                !(item is CampingSupplies) && !item.GetComponent<EquipmentSoulbind>() &&
                Matches(Policy,item is Currency,item is Equippable,item.Unique || item.Prefab.Unique,
                    Policy.Minimum==0 || item is Currency ? 0 : item.GetValue()) &&
                (item is Currency || !item.NeverDropAsLoot);
        }

        private static void Capture(GameObject bag, bool encounter, bool body=false)
        {
            if (!bag || !Live() || settling) return;
            var pile = bag.GetComponent<Container>();
            var inventory = bag.GetComponent<Inventory>();
            if (!pile || !inventory || inventory.ItemList == null) return;
            if (receiptSession != GameState.s_playerCharacter.SessionID)
            {
                ResetFeedback();
                receiptSession = GameState.s_playerCharacter.SessionID;
            }
            // During combat native usability may be false and ownership is still settling.
            // Track only the concrete destination. Test the full policy at execution.
            if (encounter)
            {
                if (pile.gameObject.scene != SceneManager.GetActiveScene() || pile.IsOwned ||
                    pile.StealingFactionID != FactionName.None || !pile.AreaLootable) { blocked++; blockedSources++; return; }
            }
            else if (!Source(pile, false)) return;
            foreach (var line in inventory.ItemList)
            {
                if (InventoryItem.IsNullOrEmpty(line) || waiting.Any(e => ReferenceEquals(e.Row, line))) continue;
                var item = line.BaseItem;
                if (!SafeItem(item) || line.StackSize < 1 || waiting.Count >= 512) { blocked++; continue; }
                waiting.Add(new Claim { Pile = pile, Bag = inventory, Row = line, Instance = item,
                    Definition = item.Prefab, Quantity = line.StackSize, Encounter = encounter, Body = body,
                    Label = item.Name, Generation = GameState.NumSceneLoads, Session = GameState.s_playerCharacter.SessionID,
                    Save = GameState.LoadedFileName, Scene = SceneManager.GetActiveScene().handle });
            }
        }

        // The second native object is the actual destination of the generated drops.
        // Never infer ownership from nearby objects or from item names.
        private static void Dropped(Loot __instance, GameObject __0, GameObject __1)
        {
            try
            {
                if (!Live() || !GameState.InCombat || !__instance || !__0 || !__1 || __instance.gameObject != __0 ||
                    __0.GetComponent<PartyMemberAI>()) return;
                var faction = __0.GetComponent<Faction>();
                if (!faction || faction.isPartyMember || !faction.IsHostile(GameState.s_playerCharacter.gameObject)) return;
                Capture(__1, true, __0 == __1 && DeadEnemy(__1.GetComponent<Container>()));
            }
            catch (Exception e) { Stop(e); }
        }

        private static bool Valid(Claim c)
        {
            if (!Live() || !SameSession(c) || !Source(c.Pile, c.Encounter,c.Body) || !c.Bag || c.Pile.GetComponent<Inventory>() != c.Bag ||
                !c.Instance || !c.Definition || c.Instance.Prefab != c.Definition || !SafeItem(c.Instance) ||
                c.Row.BaseItem != c.Instance || c.Row.StackSize != c.Quantity || c.Bag.ItemList == null) return false;
            var entries = c.Bag.ItemList;
            int index = entries.IndexOf(c.Row);
            return index >= 0 && ReferenceEquals(entries[index], c.Row) &&
                entries.Count(x => !InventoryItem.IsNullOrEmpty(x) && x.BaseItem == c.Instance) == 1;
        }

        private static void Stop(Exception error)
        {
            fault = true;
            waiting.Clear();
            requested = false;
            ModMain.FeatureError("loot reconciliation", error);
        }

        private static void BeforeLoad()
        {
            // Invalidate decisions before the engine swaps objects. Reloading the
            // same file can leave its old identity visible during load callbacks.
            waiting.Clear();
            requested = false;
            ResetFeedback();
        }

        private static void CombatStarted(object sender, EventArgs args)
        {
            if (settling) return;
            if (requested && waiting.Count != 0) Notify(0, 0, waiting.Sum(x => (long)x.Quantity), 0, false);
            waiting.Clear(); left = 0; picked = blocked = blockedSources = 0; requested = false;
            notedSources = notedRows = 0;
        }

        private static void CombatEnded(object sender, EventArgs args) { Signal(0); }
        private static void Film() { Signal(1); }
        private static void Leaving() { Signal(2); }

        private static void Signal(int trigger)
        {
            try
            {
                if (!Live() || settling || !CanRecover(Policy,trigger,GameState.InCombat)) return;
                if (waiting.Count == 0)
                {
                    if (blocked > notedSources + notedRows) Notify(0, 0, 0, 0, false);
                    return;
                }
                bool newlyRequested = !requested;
                requested = true;
                // Since a preview cannot be read inside a transition, keep the native
                // claim in this scene or let it expire. Never defer or cancel a game event.
                // A later event cannot approve a pending review, even after a
                // settings change. Nearby area reviews are always manual.
                if (newlyRequested && CanTransfer(Policy,false) && waiting.All(c => c.Encounter))
                    Settle(waiting.ToArray(), false);
                else if (newlyRequested) Notify(0, 0, 0, 0, true);
            }
            catch (Exception e) { Stop(e); }
        }

        private static string Settle(Claim[] batch, bool confirmed)
        {
            if (settling || !Live() || GameState.InCombat || !CanTransfer(Policy,confirmed)) return Summary();
            settling = true;
            long collected = 0, remaining = 0, changed = 0;
            try
            {
                foreach (var c in batch)
                {
                    if (!Live() || !CanTransfer(Policy,confirmed)) break;
                    // Consume each ticket once, even on partial success or failure.
                    if (!waiting.Remove(c)) continue;
                    if (!Valid(c)) { left += c.Quantity; changed += c.Quantity; continue; }
                    int moved = PartyEditor.MoveLoot(c.Bag, c.Row, c.Instance, c.Definition, c.Quantity, Policy.Stash, Policy.DirectToStash);
                    collected += moved;
                    remaining += c.Quantity - moved;
                    picked = checked(picked + moved);
                    left = checked(left + c.Quantity - moved);
                }
            }
            catch (Exception e) { Stop(e); }
            finally { settling = false; requested = waiting.Count > 0; }
            if (!fault && collected + remaining + changed > 0)
                Notify(collected, remaining, changed, 0, false);
            return Summary();
        }

        private static void ExpireClaims()
        {
            if (!running || settling || waiting.Count == 0 || Time.unscaledTime < next) return;
            next = Time.unscaledTime + intervals[Index(Policy?.RetryInterval ?? 0, intervals.Length)];
            if (!Live())
            {
                long remaining = waiting.Sum(x => (long)x.Quantity);
                if (requested && GameState.IsLoading) Notify(0, 0, remaining, 0, false);
                left += remaining; waiting.Clear(); requested = false; return;
            }
            long expired = 0;
            for (int i=waiting.Count-1; i>=0; i--)
            {
                var c=waiting[i];
                if (SameSession(c) && c.Pile && c.Bag && c.Instance) continue;
                left += c.Quantity;
                expired += c.Quantity;
                waiting.RemoveAt(i);
            }
            if (requested && expired > 0) Notify(0, 0, expired, 0, false);
            if (waiting.Count == 0) requested = false;
        }

        // Store counts only. Displaying a result must never retry a transfer, retain
        // a native item or overwrite another message already on the game's HUD.
        private sealed class Receipt
        {
            internal long Collected, Remaining, Expired, Declined;
            internal int Sources, Rows;
            internal bool Preview;
        }
        private static readonly Queue<Receipt> receipts = new Queue<Receipt>();
        private static Guid receiptSession;
        private static int notedSources, notedRows, readyFrame = -1;

        private static void ResetFeedback()
        {
            receipts.Clear();
            receiptSession = Guid.Empty;
            readyFrame = -1;
            picked = blocked = blockedSources = notedSources = notedRows = 0;
            left = 0;
        }

        private static void Notify(long collected, long remaining, long expired, long declined, bool preview)
        {
            if (!running || fault || receiptSession == Guid.Empty ||
                (GameState.s_playerCharacter && GameState.s_playerCharacter.SessionID != receiptSession)) return;
            if (receipts.Count == 0) readyFrame = -1;
            Receipt note;
            // An unresolved preview is only a reminder. A decision or expiry
            // replaces it. Never duplicate a source count across callbacks.
            if (receipts.Count > 0 && receipts.Last().Preview)
            {
                note = receipts.Last();
            }
            // If control is withheld through many encounters, combine the tail
            // instead of silently dropping any previously collected quantities.
            else if (receipts.Count >= 16) note = receipts.Last();
            else
            {
                note = new Receipt();
                receipts.Enqueue(note);
            }
            note.Preview = preview;
            note.Collected += collected; note.Remaining += remaining;
            note.Expired += expired; note.Declined += declined;
            note.Sources += blockedSources - notedSources;
            note.Rows += blocked - blockedSources - notedRows;
            notedSources = blockedSources;
            notedRows = blocked - blockedSources;
        }

        private static string Describe(Receipt note, long pending)
        {
            var parts = new List<string> { Loc.Text("Loot recovery") };
            if (note.Collected > 0) parts.Add(Loc.Text("Collected") + " " + note.Collected);
            if (note.Remaining > 0) parts.Add(Loc.Text("Left behind") + " " + note.Remaining);
            if (note.Expired > 0) parts.Add(Loc.Text("Changed or expired") + " " + note.Expired);
            if (note.Declined > 0) parts.Add(Loc.Text("Leave at source") + " " + note.Declined);
            if (pending > 0) parts.Add(Loc.Text("Pending") + " " + pending);
            if (note.Sources > 0) parts.Add(Loc.Text("Skipped sources") + " " + note.Sources);
            if (note.Rows > 0) parts.Add(Loc.Text("Skipped entries") + " " + note.Rows);
            return string.Join(" · ", parts);
        }

        private static void ShowFeedback()
        {
            if (receipts.Count == 0) return;
            if (!running || fault || !ModMain.Active || Policy == null || !Policy.Enabled)
            { ResetFeedback(); return; }
            if (GameState.IsLoading) { readyFrame = -1; return; }
            if (!Live() || receiptSession != GameState.s_playerCharacter.SessionID)
            { ResetFeedback(); return; }
            if (GameState.InCombat || GameState.Paused || GameState.Instance.CurrentMap == null ||
                Cutscene.CutsceneActive || GameState.IsCutsceneOrConversationRunning() ||
                !InGameHUD.Instance || !InGameHUD.Instance.ShowHUD || !UIWindowManager.KeyInputAvailable ||
                !FadeManager.Instance || FadeManager.Instance.IsFadeActive() || BepInExOptions.Open)
            { readyFrame = -1; return; }
            if (readyFrame < 0) { readyFrame = Time.frameCount; return; }
            if (Time.frameCount == readyFrame) return;
            var hud = UISystemMessager.Instance;
            if (!hud || !hud.isActiveAndEnabled) return;
            var label = hud.GetComponent<UILabel>();
            if (!label || !label.isActiveAndEnabled || label.alpha > 0f || !hud.GetComponent<UITweener>()) return;
            var note = receipts.Dequeue();
            readyFrame = -1;
            long pending = note.Preview && requested ? waiting.Where(Valid).Sum(c => (long)c.Quantity) : 0;
            if (note.Preview && pending == 0 && note.Sources == 0 && note.Rows == 0 &&
                note.Collected == 0 && note.Remaining == 0 && note.Expired == 0 && note.Declined == 0) return;
            hud.PostMessage(Describe(note, pending), Color.white);
        }

        internal static void Tick()
        {
            ExpireClaims();
            if (settling || receipts.Count == 0) return;
            try { ShowFeedback(); }
            catch (Exception error)
            {
                receipts.Clear();
                ModMain.FeatureError("loot notification", error);
            }
        }


        private static string Summary()
        {
            if (fault) return Loc.Text("Loot recovery stopped. Check your inventory before saving.");
            return Loc.Text("Collected") + " " + picked + " · " + Loc.Text("Left behind") + " " + left +
                " · " + Loc.Text("Skipped sources") + " " + blockedSources +
                " · " + Loc.Text("Skipped entries") + " " + (blocked - blockedSources) + " · " + Loc.Text("Pending") + " " + waiting.Sum(x=>(long)x.Quantity);
        }

        internal static void Draw()
        {
            if (OptionsGui.Button("Loot recovery")) expanded = !expanded;
            if (!expanded && !requested) return;
            if (ModMain.Preferences.Recovery == null) ModMain.Preferences.Recovery = new LootRecoverySettings();
            var p = Policy;
            if (expanded)
            {
                bool enable = OptionsGui.Toggle(p.Enabled, "Track and recover encounter drops");
                if (enable != p.Enabled) { Configure(enable); p.Enabled = enable; }
                if (!p.Enabled) return;
                p.Preview = OptionsGui.Toggle(p.Preview, "Preview items by source");
                p.Confirm = OptionsGui.Toggle(p.Confirm, "Confirm before collection");
                p.CombatEnd = OptionsGui.Toggle(p.CombatEnd, "Recover when combat ends");
                p.Cinematic = OptionsGui.Toggle(p.Cinematic, "Recover before a cutscene");
                p.Departure = OptionsGui.Toggle(p.Departure, "Recover before leaving the area");
                p.DirectToStash = OptionsGui.Toggle(p.DirectToStash, "Send eligible loot directly to stash");
                if (!p.DirectToStash) p.Stash = OptionsGui.Toggle(p.Stash, "Allow overflow into the available stash");
                else GUILayout.Label(Loc.Text("If the stash is unavailable, gear stays at the source. Money and ingredients follow game rules."));
                p.CurrencyOnly = OptionsGui.Toggle(p.CurrencyOnly, "Currency only");
                p.OrdinaryOnly = OptionsGui.Toggle(p.OrdinaryOnly, "Skip unique items");
                if (!p.CurrencyOnly)
                {
                    p.Category = OptionsGui.SelectionGrid("Item type",Index(p.Category,classes.Length),classes,3);
                    p.Minimum = OptionsGui.SelectionGrid("Minimum item value",Index(p.Minimum,price.Length),thresholds,5);
                }
                p.NearbyRadius = OptionsGui.SelectionGrid("Limit nearby search",Index(p.NearbyRadius,metres.Length),distances,3);
                p.RetryInterval = OptionsGui.SelectionGrid("Check for expired drops",Index(p.RetryInterval,intervals.Length),cleanup,3);
                p.DefeatedLoot = OptionsGui.Toggle(p.DefeatedLoot, "Include confirmed enemy corpses without theft flags");
                p.IncludeContainers = OptionsGui.Toggle(p.IncludeContainers, "Include previously opened nearby containers");
                p.SkipPreviouslyOwned = OptionsGui.Toggle(p.SkipPreviouslyOwned, "Skip containers with theft warnings");
                p.SkipPreviouslyLocked = OptionsGui.Toggle(p.SkipPreviouslyLocked, "Skip previously locked containers");
                p.SkipTrapComponents = OptionsGui.Toggle(p.SkipTrapComponents, "Skip disarmed traps too");
                GUILayout.Label(Loc.Text("Only unlocked, safe loot is eligible. Preview or confirmation requires input here before travel. Unclaimed items stay at the source."));
                if (Live() && OptionsGui.Button("Review nearby area loot"))
                {
                    foreach (var pile in UnityEngine.Object.FindObjectsOfType<Container>())
                        if (pile && !waiting.Any(c => c.Pile == pile)) Capture(pile.gameObject, false);
                    requested = waiting.Count > 0;
                }
            }
            GUILayout.Label(Summary());
            if (!requested || !Live()) return;
            var batch = waiting.Where(Valid).ToArray();
            if (p.Preview)
                foreach (var group in batch.GroupBy(c => c.Pile))
                {
                    GUILayout.Label(Loc.Text("Loot source") + " #" + group.Key.GetInstanceID());
                    foreach (var c in group) GUILayout.Label(c.Quantity + " × " + c.Label);
                }
            if (OptionsGui.Button("Leave at source"))
            {
                long declined = waiting.Sum(c => (long)c.Quantity);
                left += declined; waiting.Clear(); requested = false;
                Notify(0, 0, 0, declined, false);
                return;
            }
            if (batch.Length == 0 || !OptionsGui.Button("Collect eligible items")) return;
            bool stash = p.Stash, direct = p.DirectToStash;
            if (p.Confirm)
                Toolkit.Review("Loot recovery", Loc.Text("Loot source") + " × " + batch.Select(x => x.Pile).Distinct().Count(),
                    Summary(), Loc.Text("Collect eligible items") + " × " + batch.Sum(c => (long)c.Quantity),
                    "Items that do not fit stay where they are.",
                    () => p == Policy && p.Stash == stash && p.DirectToStash == direct && batch.All(c => waiting.Contains(c) && Valid(c)), () => Settle(batch, true));
            else Settle(batch, true);
        }
    }
}
