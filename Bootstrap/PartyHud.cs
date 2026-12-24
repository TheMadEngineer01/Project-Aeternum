using System;
using UnityEngine;

namespace NewIEMod
{
    // Do not reparent NGUI controls or change native slot order, anchors, tween targets or input handlers.
    internal sealed class PartyHud
    {
        private sealed class Placement
        {
            internal readonly Transform Node;
            private Vector3 original, size, written, scaled;
            internal Placement(Transform node)
            {
                Node = node;
                if (!node) return;
                written = original = node.localPosition;
                scaled = size = node.localScale;
            }

            // A native anchor can change either axis independently after a resize or minimize.
            internal Vector3 BaseWorld()
            {
                var pos = Node.localPosition;
                if (!Mathf.Approximately(pos.x, written.x)) original.x = pos.x;
                if (!Mathf.Approximately(pos.y, written.y)) original.y = pos.y;
                original.z = pos.z;
                if (Node.localScale != scaled) size = Node.localScale;
                return Node.parent.TransformPoint(original);
            }

            internal void Move(Camera camera, Transform pivot, float x, float y, float factor)
            {
                if (!Node || !pivot) return;
                BaseWorld();
                scaled = new Vector3(size.x * factor, size.y * factor, size.z);
                if (Node.localScale != scaled) Node.localScale = scaled;
                Vector3 at = camera.WorldToScreenPoint(pivot.position);
                var delta = Node.parent.InverseTransformVector(camera.ScreenToWorldPoint(
                    new Vector3(camera.pixelRect.xMin + x, camera.pixelRect.yMin + y, at.z)) - pivot.position);
                written = Node.localPosition + new Vector3(delta.x, delta.y, 0f);
                if (Node.localPosition != written) Node.localPosition = written;
            }

            internal void Reset()
            {
                if (!Node || !Node.parent) return;
                BaseWorld();
                Node.localPosition = written = original;
                Node.localScale = scaled = size;
            }
        }

        // B06 let the parent chase the screen-centred child and left the log
        // constrained by a marker which now sits to the right of the portraits.
        // Keep native tweens and clipping, but hold their expanded anchors in
        // the action panel's local space for the lifetime of this arrangement.
        private readonly UIOwnership docking = new UIOwnership();
        private UIConsole boundLog;

        private void Hold(Transform node)
        {
            if (!node) return;
            foreach (var anchor in node.GetComponents<UIAnchor>())
            {
                docking.Set(anchor, "x", () => anchor.DisableX, value => anchor.DisableX = value, true);
                docking.Set(anchor, "y", () => anchor.DisableY, value => anchor.DisableY = value, true);
                docking.Set(anchor, "round", () => anchor.RoundToWhole, value => anchor.RoundToWhole = value, false);
            }
        }

        private void Dock()
        {
            Hold(buttons.Node);
            Hold(console.Node);
            Hold(buttonHandle.Node);
            Hold(logHandle.Node);
            foreach (var name in new[] { "ActionBarExpandedAnchor", "ActionBarExpandedAnchor_TBM" })
            {
                var dest = buttons.Node.Find(name);
                if (!dest) continue;
                Hold(dest);
                // Both templates and the extra TB toggle fit to the right of the local clip origin.
                docking.Set(dest, "expanded", () => dest.localPosition, value => dest.localPosition = value,
                    new Vector3(260f, 52f, dest.localPosition.z));
            }
            if (!minimizeAction || !minimizeAction.MinimizedState)
                docking.Set(action, "open", () => action.localPosition, value => action.localPosition = value,
                    new Vector3(260f, 52f, action.localPosition.z));
        }

        private void BindLog()
        {
            var ui = UIConsole.Instance;
            if (!ui || ui == boundLog || !ui.Background || !ui.Background.transform.IsChildOf(console.Node)) return;
            var left = bottom.Find("PartyBarWindow");
            if (!left || !ui.ScreenBR || ui.ScreenBR.transform.parent != bottom) return;
            // The log now occupies a different row. Its horizontal budget is the
            // viewport width, independent of the rightmost button or portrait.
            docking.Set(ui, "left", () => ui.LeftMarker, value => ui.LeftMarker = value, left.gameObject);
            docking.Set(ui, "last", () => ui.LastPartyPortraitMarker, value => ui.LastPartyPortraitMarker = value, left.gameObject);
            boundLog = ui;
            var size = ui.Background.transform.localScale;
            if (size.x < ui.MinSize.x) ui.SetSize(new Vector2(ui.MinSize.x, size.y));
        }

        private static PartyHud active;
        private readonly Camera camera;
        private readonly Transform bottom, action, log, trim;
        private readonly Placement portraits, buttons, console, buttonHandle, logHandle, backing, abilities;
        private readonly UIHUDMinimizeButton minimizeAction, minimizeLog;
        private readonly Transform[] controls;
        private Rect buttonsRect;
        private int nextMeasure;
        private float priorUnit;
        private int priorCount;
        private bool priorToggle, priorGamepad;

        private PartyHud(Camera view, Transform root, Transform bar)
        {
            camera = view;
            bottom = root;
            portraits = new Placement(bar);
            abilities = new Placement(root.Find("PartyBarWindow/AbilitiesBar"));
            backing = new Placement(root.Find("PartyBarWindow/SolidHud"));
            buttons = new Placement(root.Find("ActionBarWindow"));
            console = new Placement(root.Find("ConsoleWindow"));
            action = root.Find("ActionBarWindow/ActionBar");
            log = root.Find("ConsoleWindow/Console");
            trim = log ? log.Find("trimB/Trim") : null;
            buttonHandle = new Placement(root.Find("ActionBarMinimize"));
            logHandle = new Placement(root.Find("ConsoleMinimize"));
            if (buttonHandle.Node) minimizeAction = buttonHandle.Node.GetComponent<UIHUDMinimizeButton>();
            if (logHandle.Node) minimizeLog = logHandle.Node.GetComponent<UIHUDMinimizeButton>();
            if (action) controls = new[] { action.Find("ButtonsLeft"), action.Find("ButtonsRight"),
                action.Find("Keyboard Controls"), action.Find("trimB"), action.Find("BUT_TBM_Toggle") };
        }

        internal static void Restore()
        {
            var old = active;
            active = null;
            if (old == null) return;
            old.portraits.Reset();
            old.backing.Reset();
            old.abilities.Reset();
            old.buttons.Reset();
            old.console.Reset();
            old.buttonHandle.Reset();
            old.logHandle.Reset();
            old.docking.Restore();
        }

        internal static void Update()
        {
            bool nativeDock = WatcherViewport.DockNative;
            if ((!PartyFeatures.Expanded && !nativeDock) || !GameState.IsInGameSession || GameState.IsLoading || UIFeatures.LayoutEditorOpen)
            { Restore(); return; }
            var bar = UIPartyPortraitBar.Instance;
            if (!bar || !bar.isActiveAndEnabled || bar.ActivePortraitCount < 1 ||
                !(bar.ActivePortraitCount <= PartyRosterHooks.NativeSlots ? nativeDock : PartyFeatures.Expanded))
            { Restore(); return; }
            if (active == null || !active.camera || !active.bottom || active.portraits.Node != bar.transform ||
                !active.action || !active.log || !active.bottom.IsChildOf(active.camera.transform))
            {
                Restore();
                var view = UIFeatures.HudCamera;
                var root = view ? view.transform.Find("HUD/Bottom") : null;
                if (!root || !bar.transform.IsChildOf(root)) return;
                var hud = new PartyHud(view, root, bar.transform);
                if (!hud.action || !hud.log) return;
                active = hud;
                hud.Dock();
            }
            active.BindLog();
            active.Arrange(bar);
        }

        private float Unit(Transform node)
        {
            return Mathf.Abs(camera.WorldToScreenPoint(node.TransformPoint(Vector3.right)).x -
                             camera.WorldToScreenPoint(node.position).x);
        }

        private void MeasureButtons()
        {
            // Include native colliders and the turn-based toggle. Exclude expandable formation popovers.
            var origin = camera.WorldToScreenPoint(action.position);
            float pixel = Unit(action);
            if (pixel <= 0f) return;
            // A window fade can temporarily make all widgets report zero size.
            // Reserve the complete 3.10 control footprint, including the clock
            // surround and right-hand trim, even on the first frame after rejoin.
            float left = -228f, right = 228f, low = -73f, high = 73f;
            foreach (var group in controls)
            {
                if (!group || !group.gameObject.activeInHierarchy) continue;
                var bounds = UIFeatures.VisibleHudBounds(group);
                if (bounds.width <= 0f || bounds.height <= 0f) continue;
                left = Mathf.Min(left, (bounds.xMin - origin.x) / pixel);
                right = Mathf.Max(right, (bounds.xMax - origin.x) / pixel);
                low = Mathf.Min(low, (bounds.yMin - origin.y) / pixel);
                high = Mathf.Max(high, (bounds.yMax - origin.y) / pixel);
            }
            buttonsRect = Rect.MinMaxRect(left, low, right, high);
        }

        private void Arrange(UIPartyPortraitBar bar)
        {
            var rect = camera.pixelRect;
            float unit = Unit(bottom);
            if (unit <= 0f || rect.width < 320f * unit || rect.height < 240f * unit || bar.PortraitWidth <= 0f)
            { Restore(); return; }
            bool toggle = controls[4] && controls[4].gameObject.activeInHierarchy;
            int count = bar.ActivePortraitCount;
            if (priorCount != count || toggle != priorToggle || priorGamepad != GameInput.UsingGamepad ||
                Time.frameCount >= nextMeasure ||
                !Mathf.Approximately(unit, priorUnit))
            {
                MeasureButtons();
                priorCount = count;
                priorToggle = toggle;
                priorGamepad = GameInput.UsingGamepad;
                priorUnit = unit;
                nextMeasure = Time.frameCount + 120;
            }
            if (buttonsRect.width <= 0f) { Restore(); return; }
            bool vertical = UIFeatures.VerticalActive;
            // 3.10 prefab border, minion and status indicators extend beyond the portrait collider.
            float halfWidth = Mathf.Max(60f, bar.PortraitWidth * .5f) * unit;
            float halfHeight = 59f * unit;
            float rowWidth = 2f * halfWidth + (vertical ? 0f : (count - 1) * (bar.PortraitWidth + bar.Spacing) * unit);
            float rowHeight = 2f * halfHeight + (vertical ? (count - 1) * (bar.PortraitWidth + 20f) * unit : 0f);
            float logWidth = (trim ? Mathf.Max(1f, trim.localScale.x) : 620f) * unit;
            float logHeight = ((trim ? Mathf.Max(1f, trim.localScale.y) : 106f) + 42f) * unit;
            var origin = camera.WorldToScreenPoint(portraits.BaseWorld());
            var plan = PartyHudGeometry.Fit(rect.width, rect.height, unit, rowWidth, rowHeight,
                halfWidth, halfHeight, origin.x - rect.xMin, origin.y - rect.yMin, vertical,
                buttonsRect.width * unit, buttonsRect.height * unit, logWidth, logHeight);
            if (!(plan.PortraitScale > 0f && plan.ControlsScale > 0f && plan.LogScale > 0f))
            { Restore(); return; }
            portraits.Move(camera, portraits.Node, plan.PortraitX, plan.PortraitY, plan.PortraitScale);
            if (backing.Node && !vertical && (!bar.SolidBackground || !bar.SolidBackground.transform.IsChildOf(portraits.Node)))
                backing.Move(camera, backing.Node, plan.PortraitX - halfWidth * plan.PortraitScale,
                    plan.PortraitY - halfHeight * plan.PortraitScale, plan.PortraitScale);
            else backing.Reset();

            // The optional vertical rail passes through the native ability strip's left origin.
            if (vertical && abilities.Node && plan.PortraitX < rect.width * .25f)
            {
                var at = camera.WorldToScreenPoint(abilities.BaseWorld());
                float safe = plan.PortraitX + halfWidth * plan.PortraitScale + plan.Gap;
                abilities.Move(camera, abilities.Node, Mathf.Max(at.x - rect.xMin, safe), at.y - rect.yMin, 1f);
            }
            else abilities.Reset();

            float u = plan.ControlsScale * unit;
            if (minimizeAction && minimizeAction.MinimizedState) buttons.Reset();
            else buttons.Move(camera, action, plan.ControlsRight - buttonsRect.xMax * u,
                plan.ControlsBottom - buttonsRect.yMin * u, plan.ControlsScale);
            buttonHandle.Move(camera, buttonHandle.Node, plan.ControlsRight + plan.Handle * .5f,
                plan.ControlsBottom + buttonsRect.height * u * .5f, 1f);

            bool hidden = minimizeLog && minimizeLog.MinimizedState;
            if (hidden) console.Reset();
            else console.Move(camera, log, plan.LogRight, plan.LogBottom, plan.LogScale);
            logHandle.Move(camera, logHandle.Node, plan.LogRight - plan.Handle * .5f - (hidden ? 0f : logWidth * plan.LogScale),
                plan.LogBottom + (logHeight - 42f * unit) * .5f * plan.LogScale, 1f);
        }
    }
}
