using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NewIEMod
{
    internal static partial class PartyEditor
    {
        private sealed class OrderDraft
        {
            internal OrderKind Kind;
            internal Guid Recipient;
            internal string Quantity = "1";
            internal bool Unique, Overflow;
            internal string Tier = "";
        }

        private static bool editOrders;
        private static OrderMode targetMode;
        private static int orderPage;
        private static InventoryOrder previewOrder;
        private static readonly OrderDraft[] Drafts = new OrderDraft[OrderModes.Length];

        private static void ResetOrders()
        {
            previewOrder = null;
            editOrders = false;
            orderPage = 0;
            targetMode = OrderMode.Single;
            Array.Clear(Drafts, 0, Drafts.Length);
        }

        private static bool DrawInventoryOrders()
        {
            editOrders = OptionsGui.Toggle(editOrders, "Choose inventory destinations or prepare a batch");
            if (!editOrders)
            {
                previewOrder = null;
                return false;
            }
            try
            {
                if (!scan.Complete || !scan.Rows.IsEmpty)
                    GUILayout.Label(string.Format(Loc.Text("Reading installed item IDs · {0} / {1}"), scan.Done, scan.Total));
                else if (!ModMain.Active || GameState.Instance.TrialOfIron)
                    GUILayout.Label(Loc.Text("Enable the mod and load a non-Trial of Iron save to edit inventories."));
                else if (previewOrder != null)
                    DrawOrderPreview(previewOrder);
                else
                    DrawNewOrder();
            }
            catch (Exception error) when (!(error is ExitGUIException))
            {
                previewOrder = null;
                editOrders = false;
                ModMain.FeatureError("inventory preview", error);
                Toolkit.Status(Loc.Text("Inventory preview stopped. Check the party and inventories before trying again."));
            }
            return true;
        }

        private static void DrawNewOrder()
        {
            var context = OrderContext.Capture();
            if (context == null)
            {
                GUILayout.Label(Loc.Text("Party identity or inventory unavailable. Finish party management first."));
                return;
            }
            targetMode = (OrderMode)OptionsGui.SelectionGrid("inventory.mode", (int)targetMode, OrderModes, 2);
            int mode = (int)targetMode;
            var draft = Drafts[mode] ?? (Drafts[mode] = new OrderDraft());
            foreach (var person in context.Active)
            {
                string role = person.Bag == GameState.PlayerInventory ? Loc.Text("Watcher") :
                    person.Actor.GetComponent<PartyMemberAI>().IsAdventurer ? Loc.Text("Adventurer") : Loc.Text("Companion");
                string label = role + " · " + person.Label;
                if (!person.Valid)
                    GUILayout.Label(label + " · " + Loc.Text("Unavailable"));
                else if (targetMode == OrderMode.Single)
                {
                    if (OptionsGui.ChoiceButton((draft.Recipient == person.Id ? "✓ " : "") + label,
                        "inventory.recipient." + person.Id.ToString("N"))) draft.Recipient = person.Id;
                }
                else if (targetMode != OrderMode.Stash)
                    GUILayout.Label(label);
            }
            if (context.Reserves.Count != 0)
            {
                GUILayout.Label(Loc.Text("Reserves are excluded. Recall a reserve through Party Management to edit that inventory."));
                foreach (var stored in context.Reserves)
                {
                    string label = (stored.IsAdventurer ? Loc.Text("Adventurer") : Loc.Text("Companion")) + " · " +
                        stored.DisplayName + " [" + stored.GUID.ToString("N").Substring(0, 8) + "]";
                    if (targetMode != OrderMode.Single) GUILayout.Label(label);
                    else if (OptionsGui.ChoiceButton((draft.Recipient == stored.GUID ? "✓ " : "") + label + " · " +
                        Loc.Text("Select for native recall"), "inventory.reserve." + stored.GUID.ToString("N")))
                        draft.Recipient = stored.GUID;
                }
            }
            if (targetMode == OrderMode.Each)
                GUILayout.Label(Loc.Text("Each eligible active member receives a separate set. Quantities multiply by the number of recipients."));
            else if (targetMode == OrderMode.Shared)
                GUILayout.Label(Loc.Text("One set is shared in party order. Removals cover every eligible active member."));
            if (!context.CanStash)
            {
                draft.Overflow = false;
                GUILayout.Label(Loc.Text("Stash access is restricted. Extra items will be refused."));
                if (targetMode == OrderMode.Stash) return;
            }
            else if (targetMode != OrderMode.Stash)
                draft.Overflow = OptionsGui.Toggle(draft.Overflow, "Send only excess additions to the stash");

            draft.Kind = (OrderKind)OptionsGui.SelectionGrid("inventory.group", (int)draft.Kind, OrderLabels, 2);
            bool exact = draft.Kind == OrderKind.Exact;
            bool gear = !exact && draft.Kind <= OrderKind.Capes;
            if (exact)
            {
                if (!selectedPrefab || selected == null)
                {
                    GUILayout.Label(Loc.Text("Return to search to select an item, or choose a category here."));
                    return;
                }
                GUILayout.Label(selected.Id + " · " + selected.Category);
                if (DeveloperDefinition(selected.Id) || DeveloperDefinition(selectedPrefab.name))
                {
                    GUILayout.Label(Loc.Text("Preview only. This item is marked for debugging or excluded from use."));
                    return;
                }
                if (UnsafeInitialTraits(selectedPrefab))
                {
                    GUILayout.Label(Loc.Text("Preview only. The game does not preserve this item's original properties."));
                    return;
                }
            }
            draft.Unique = gear && targetMode != OrderMode.Each &&
                OptionsGui.Toggle(draft.Unique, "Unique equipment only");
            if (draft.Unique)
                GUILayout.Label(Loc.Text("Only native unique equipment listed by a merchant in this area is considered. Existing copies elsewhere cannot be ruled out. This may duplicate unique items."));
            draft.Tier = gear && !draft.Unique ? ChooseTier(draft.Kind, draft.Tier) : "";
            int amount = 1;
            if (!gear)
            {
                GUILayout.Label(Loc.Text("Quantity per definition"));
                draft.Quantity = LimitedField("inventory.amount", draft.Quantity, 8);
                if (!Positive(draft.Quantity, QuantityLimit, out amount))
                {
                    GUILayout.Label(Loc.Text("Enter a whole number from 1 to 99."));
                    return;
                }
            }
            else GUILayout.Label(Loc.Text("One copy per eligible definition. Existing equipment is never upgraded."));
            if (targetMode == OrderMode.Single && !context.Active.Any(x => x.Id == draft.Recipient && x.Valid))
            {
                GUILayout.Label(Loc.Text("Select an available recipient."));
                return;
            }
            GUILayout.Label(Loc.Text("Back up your save first. Protected, scripted, ambiguous and unsupported items are excluded."));
            bool add = OptionsGui.Button("Preview additions");
            bool remove = !draft.Unique && targetMode != OrderMode.Each &&
                (!exact || targetMode != OrderMode.Shared) &&
                OptionsGui.Button(exact ? "Preview selected removal" : "Preview removing all eligible items in this category");
            if (add || remove)
            {
                orderPage = 0;
                previewOrder = PrepareOrder(context, draft, targetMode, amount, remove, selected);
                if (previewOrder == null) Toolkit.Status(Loc.Text("No eligible inventory destination."));
            }
        }

        private static string ChooseTier(OrderKind kind, string current)
        {
            var tiers = new List<string> { "" };
            var names = new List<string> { "Native defaults / all tiers" };
            foreach (string suffix in new[] { "_Fine", "_Exceptional", "_Superb", "_Legendary" })
            {
                if (!Catalog.Any(x => Classify(x) == kind && x.Id.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))) continue;
                tiers.Add(suffix);
                names.Add(suffix.Substring(1));
            }
            if (tiers.Count < 2) return "";
            GUILayout.Label(Loc.Text("Installed quality variants"));
            return tiers[OptionsGui.SelectionGrid("inventory.tier", Math.Max(0, tiers.IndexOf(current)), names.ToArray(), 2)];
        }

        private static InventoryOrder PrepareOrder(OrderContext context, OrderDraft draft, OrderMode mode,
            int amount, bool remove, CatalogEntry chosen)
        {
            bool exact = draft.Kind == OrderKind.Exact;
            bool equipment = !exact && draft.Kind <= OrderKind.Capes;
            if (amount < 1 || amount > QuantityLimit || (equipment && amount != 1) ||
                (draft.Unique && (!equipment || remove || mode == OrderMode.Each)) ||
                (draft.Tier != "" && (!equipment || draft.Unique)) ||
                (exact && (chosen == null || (remove && mode == OrderMode.Shared))) ||
                (remove && mode == OrderMode.Each) || context == null || !context.Current() || Toolkit.Reviewing)
                return null;
            var recipients = new List<Recipient>();
            if (mode == OrderMode.Stash)
            {
                if (!context.CanStash) return null;
                recipients.Add(context.Stash);
            }
            else recipients.AddRange(context.Active.Where(x => x.Valid && (mode != OrderMode.Single || x.Id == draft.Recipient)));
            if (recipients.Count == 0) return null;
            int primary = recipients.Count;
            bool spill = !remove && draft.Overflow && mode != OrderMode.Stash && context.CanStash;
            if (spill) recipients.Add(context.Stash);
            var bags = recipients.Select(x => new BagView(x)).ToArray();
            var candidates = exact ? new[] { chosen } : Catalog.Where(row =>
                Classify(row) == draft.Kind && row.Id.EndsWith(draft.Tier, StringComparison.OrdinalIgnoreCase) &&
                (!remove || bags.Any(bag => bag.Count(row.Id) > 0))).OrderBy(row => row.Id, StringComparer.OrdinalIgnoreCase).ToArray();
            return new InventoryOrder
            {
                Context = context, Kind = draft.Kind, Remove = remove, PerMember = mode == OrderMode.Each,
                Quality = draft.Tier, Amount = amount, Unique = draft.Unique, Spill = spill,
                RecipientCount = primary, Bags = bags, Totals = new int[bags.Length],
                Candidates = candidates, Sources = draft.Unique ? UnityEngine.Object.FindObjectsOfType<Store>() : null
            };
        }

        private static void DrawOrderPreview(InventoryOrder order)
        {
            if (OptionsGui.Button("Discard preview"))
            {
                previewOrder = null;
                return;
            }
            if (Event.current.type == EventType.Layout && order.LastFrame != Time.frameCount)
            {
                order.LastFrame = Time.frameCount;
                if (!order.Context.Current())
                {
                    previewOrder = null;
                    Toolkit.Status(Loc.Text("The party or save changed. Prepare a new preview."));
                    return;
                }
                // Unity asset access is main-thread-only. The preview never mutates
                // the inventory, and cancellation discards its virtual reservations.
                if (order.Index < order.Candidates.Length)
                {
                    order.Visit(order.Candidates[order.Index]);
                    ++order.Index;
                }
            }
            GUILayout.Label((order.Remove ? Loc.Text("Review removal") : Loc.Text("Review addition")) + " · " +
                Loc.Text(OrderLabels[(int)order.Kind]) + " · " + Loc.Text(OrderModes[(int)targetMode]) + " " + order.Quality);
            if (order.Index < order.Candidates.Length)
            {
                GUILayout.Label(string.Format(Loc.Text("Checking definitions · {0} / {1}"), order.Index, order.Candidates.Length));
                return;
            }
            GUILayout.Label(order.Summary());
            for (int i = 0; i < order.Bags.Length; ++i)
            {
                var bag=order.Bags[i];
                GUILayout.Label(bag.Owner.Label+"   •   Change "+order.Totals[i]+"   •   Occupied stacks "+bag.Contents.Count+
                    (bag.Infinite?"   •   Unlimited":" / "+bag.Limit));
            }
            GUILayout.Label(order.Spill?"Overflow may use the stash.":"No overflow to the stash.");
            var settings=ModMain.Preferences.SaveManagement;
            if (settings!=null) settings.BeforeChanges=OptionsGui.Toggle(settings.BeforeChanges,"Require a verified checkpoint before reviewed edits");
            foreach (var member in order.Context.Active.Where(x => !x.Valid))
                GUILayout.Label(member.Label + " · " + Loc.Text("Unavailable"));
            if (order.Context.Reserves.Count > 0)
                GUILayout.Label(string.Format(Loc.Text("Reserves excluded · {0}"), order.Context.Reserves.Count));
            if (order.Lines.Count == 0)
            {
                GUILayout.Label(Loc.Text("No eligible changes. Check protection, quantity, access and available space."));
                return;
            }
            orderPage = Page(order.Lines.Count, orderPage);
            foreach (var row in order.Lines.Skip(orderPage * PageSize).Take(PageSize))
                GUILayout.Label(row.Entry.Display+"   •   "+order.Detail(row)+"   •   Stack size "+(row.Definition ? row.Definition.MaxStackSize.ToString() : "unknown"));
            if (order.Unique)
                GUILayout.Label(Loc.Text("A unique copy may already exist elsewhere. This can create duplicates."));
            if (OptionsGui.Button("Continue to confirmation"))
            {
                previewOrder = null;
                if (order.Matching()) order.Review();
                else Toolkit.Status(Loc.Text("Inventory changed. Prepare a new preview."));
            }
        }
    }
}
