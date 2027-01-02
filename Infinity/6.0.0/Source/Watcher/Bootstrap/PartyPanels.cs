#if BEPINEX
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace NewIEMod
{
    // These postfixes run on the roster owner's existing, build-checked Init
    // targets. The game still constructs and binds every icon and inventory row.
    internal static class PartyPanels
    {
        private const int Native = PartyRosterHooks.NativeSlots;
        private const int Expanded = PartyRosterHooks.PrimarySlots;
        private static readonly UIOwnership changes = new UIOwnership();
        private static readonly List<Component> added = new List<Component>();

        internal static MethodInfo Postfix(int token)
        {
            string name;
            switch (token)
            {
                case 100670858: name = nameof(Management); break;
                case 100670654: name = nameof(Selector); break;
                case 100670920: name = nameof(Camping); break;
                case 100670313: name = nameof(Inventory); break;
                default: return null;
            }
            return typeof(PartyPanels).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
        }

        private static int ActiveCount()
        {
            var members = PartyMemberAI.PartyMembers;
            int count = 0;
            for (int i = 0; members != null && i < Expanded && i < members.Length; i++)
                if (members[i]) count++;
            return count;
        }

        private static T Attach<T>(GameObject owner) where T : Component
        {
            added.RemoveAll(previous => !previous);
            var component = owner.AddComponent<T>();
            added.Add(component);
            return component;
        }

        private static void Position(Transform target, float x)
        {
            var position = target.localPosition;
            position.x = x;
            changes.Set(target, "x", () => target.localPosition, value => target.localPosition = value, position);
        }

        private static void Scale(Transform target, float x, float y)
        {
            changes.Set(target, "scale", () => target.localScale, value => target.localScale = value,
                new Vector3(x, y, target.localScale.z));
        }

        private static void Widen(Transform target, float extra)
        {
            Scale(target, target.localScale.x + extra, target.localScale.y);
        }

        private static void Columns(UIGrid grid, int count)
        {
            changes.Set(grid, "columns", () => grid.maxPerLine, value => grid.maxPerLine = value, count);
        }

        private static void Management(UIPartyManagementParty __instance)
        {
            var grid = __instance.GetComponent<UIGrid>();
            if (!grid || grid.maxPerLine != Native / 2) return; // Init also runs on each Reload.
            changes.Prune();
            var content = grid.transform.parent;
            var window = content.parent;
            var frame = window.Find("trimA_lt/Background");
            var panel = window.Find("CurrentParty/Background");
            var header = window.Find("CurrentPartyTitle/Background");
            var details = window.Find("trimB/Background");
            var info = content.Find("MemberInfo");
            var right = new[] { window.Find("Roster"), window.Find("RosterTitle"),
                content.Find("RosterContent"), content.Find("Scrollbar"), content.Find("CloseButton"),
                content.Find("AcceptButton"), content.Find("CancelButton") };
            int columns = Expanded / 2;
            if (frame && panel && header && details && info && Array.TrueForAll(right, target => target))
            {
                // 3.10's active panel is 265 wide with three 85-unit columns.
                // Grow around its center. Move the complete reserve group,
                // including its independent clip, scroll controls and header.
                float extra = (columns - grid.maxPerLine) * grid.cellWidth;
                Widen(frame, extra);
                Widen(panel, extra);
                Widen(header, extra);
                Widen(details, extra);
                Position(info, info.localPosition.x - extra / 2f);
                Position(grid.transform, grid.transform.localPosition.x - extra / 2f);
                foreach (var target in right) Position(target, target.localPosition.x + extra / 2f);

                var anchor = __instance.PartyCount ? __instance.PartyCount.GetComponent<UIAnchor>() : null;
                if (anchor)
                    changes.Set(anchor, "offset", () => anchor.pixelOffset, value => anchor.pixelOffset = value,
                        new Vector2(180f, anchor.pixelOffset.y));

                // The centered management window normally has no scaler. Allow
                // the game's own resolution listener to shrink it on narrow views.
                if (!window.GetComponent<UIResolutionScaler>() && window.localScale == Vector3.one)
                {
                    var scaler = Attach<UIResolutionScaler>(window.gameObject);
                    scaler.DesignedWidth = scaler.MaxUpscaleX = 1200;
                    scaler.DesignedHeight = scaler.MaxUpscaleY = 560;
                    scaler.MaintainAspect = true;
                    scaler.Apply();
                }
            }
            else
            {
                // An altered frame must not let active icons overlap the bench.
                float factor = (float)grid.maxPerLine / columns;
                Scale(grid.transform, factor, factor);
                changes.Set(grid, "height", () => grid.cellHeight, value => grid.cellHeight = value,
                    grid.cellHeight / factor);
            }
            Columns(grid, columns);
            grid.Reposition();
        }

        private static void Selector(UILootPartySelector __instance)
        {
            // Loot, character sheet, inventory and grimoire each have their
            // own pitch and origin. Leave the stash and input-mode anchors alone.
            var grid = __instance.PartyGrid;
            if (!grid) return;
            changes.Prune();
            float scale = (float)Native / Math.Max(Native, ActiveCount());
            var root = grid.transform;
            Position(root, root.localPosition.x + (scale - root.localScale.x) * grid.cellWidth / 2f);
            Scale(root, scale, scale);
            // Native LoadParty hides empty members and repositions the grid next.
        }

        private static void Camping(UIRestConfirmBox __instance)
        {
            var grid = __instance.PartyMemberGrid;
            if (!grid) return;
            changes.Prune();
            // Fit 3 x 4 bonus dropdowns into the existing 2 x 3 parchment.
            // SetData subsequently populates them and builds its input context.
            bool expand = ActiveCount() > Native;
            Columns(grid, expand ? 3 : 2);
            float scale = expand ? 2f / 3f : 1f;
            Scale(grid.transform, scale, scale);
        }

        private static void Inventory(UIInventoryRowPanel __instance)
        {
            var rows = __instance;
            // Store already has a native scrolling parent. Only the fixed party
            // pane in Inventory has an unclipped panel and a separate RowGrid.
            if (rows.DragPanel || !rows.RowGrid || rows.RowGrid.transform.parent != rows.transform ||
                rows.Rows == null || rows.Rows.Length != Expanded) return;
            var panel = rows.GetComponent<UIPanel>();
            if (!panel || panel.clipping != UIDrawCall.Clipping.None || rows.GetComponent<UIDraggablePanel>()) return;
            changes.Prune();
            // Match PartyBox's 460 x 635 interior. Preserve full item hit areas.
            changes.Set(panel, "clip", () => panel.clipping, value => panel.clipping = value,
                UIDrawCall.Clipping.HardClip);
            changes.Set(panel, "range", () => panel.clipRange, value => panel.clipRange = value,
                new Vector4(230f, -317.5f, 460f, 635f));
            var scroll = Attach<UIDraggablePanel>(rows.gameObject);
            scroll.scale = Vector3.up;
            scroll.disableDragIfFits = true;
            scroll.dragEffect = UIDraggablePanel.DragEffect.None;
            scroll.scrollWheelFactor = 0f;
            scroll.onScrolled += ScrollRow;
            changes.Set(rows, "scroll", () => rows.DragPanel, value => rows.DragPanel = value, scroll);
            foreach (var receiver in rows.GetComponentsInChildren<UIDragPanelContents>(true))
                if (!receiver.draggablePanel)
                    changes.Set(receiver, "scroll", () => receiver.draggablePanel,
                        value => receiver.draggablePanel = value, scroll);
            foreach (var row in rows.Rows)
            {
                if (!row || !row.Portrait || row.Portrait.GetComponent<UIDragPanelContents>()) continue;
                var wheel = Attach<UIDragPanelContents>(row.Portrait.gameObject);
                wheel.draggablePanel = scroll;
                wheel.DragEnabled = false;
            }
            scroll.ResetPosition();
        }

        private static void ScrollRow(GameObject owner, float delta)
        {
            if (!owner || delta == 0f) return;
            var rows = owner.GetComponent<UIInventoryRowPanel>();
            if (!rows || !rows.DragPanel || !rows.RowGrid) return;
            float pitch = rows.RowGrid.cellHeight;
            float extent = pitch * Math.Max(0, ActiveCount() - Native);
            float next = rows.DragPanel.GetScroll() + (delta > 0f ? pitch : -pitch);
            rows.DragPanel.SetScroll(Mathf.Clamp(next, -extent, 0f));
        }

        // Only reached after the roster has safely returned to the empty title
        // screen. A closed gameplay scene normally has no surviving controls.
        internal static void Restore()
        {
            foreach (var component in added)
            {
                if (!component) continue;
                var scroll = component as UIDraggablePanel;
                if (scroll)
                {
                    scroll.onScrolled -= ScrollRow;
                    // Inactive windows may be torn down before their first Awake.
                    if (scroll.panel && scroll.GetScroll() != 0f) scroll.SetScroll(0f);
                }
                var scaler = component as UIResolutionScaler;
                if (scaler)
                {
                    var scale = scaler.transform.localScale;
                    if (scale.x == scaler.GetScaleX() && scale.y == scaler.GetScaleY())
                        scaler.transform.localScale = Vector3.one;
                }
            }
            try { changes.Restore(); }
            finally
            {
                foreach (var component in added)
                    if (component) UnityEngine.Object.Destroy(component);
                added.Clear();
            }
        }
    }
}
#endif
