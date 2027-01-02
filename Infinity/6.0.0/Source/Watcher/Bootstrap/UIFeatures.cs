using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NewIEMod.Core;
using UnityEngine;

namespace NewIEMod
{
    public static partial class UIFeatures
    {
        public const string TooltipOwner = "NewIEMod.UI.Tooltips";
        public const string LayoutOwner = "NewIEMod.UI.Layout";
        private static OwnedPatchSet tooltipPatches, layoutPatches;
        private static UISettings current = new UISettings();
        private static bool enabled;
        private static string modPath;
        private static readonly UIOwnership layoutValues = new UIOwnership();
        private static readonly UIOwnership actionTipValues = new UIOwnership();
        private static UIActionBarTooltip actionTooltip;
        private static UIWidget actionSource;
        private static readonly Dictionary<Transform, Vector3> positions = new Dictionary<Transform, Vector3>();
        private static readonly Dictionary<UIMapTooltip, UIOwnership> tipValues = new Dictionary<UIMapTooltip, UIOwnership>();
        private static readonly HashSet<Transform> portraitTransforms = new HashSet<Transform>();
        private static readonly Dictionary<Transform, Vector3> portraitWritten = new Dictionary<Transform, Vector3>();
        private static readonly Dictionary<Transform, Vector3> portraitNativeWritten = new Dictionary<Transform, Vector3>();
        private static HudAssets hudAssets = new HudAssets();
        private static readonly List<UnityEngine.Object> clones = new List<UnityEngine.Object>();
        private static Transform uiRoot;
        private static readonly string[] paths = { "HUD/Bottom/ActionBarWindow/ActionBar/FormationButtonSet", "HUD/Bottom/PartyBarWindow/PartyBar/PartyPortraitBar", "HUD/Bottom/PartyBarWindow/SolidHud", "HUD/Bottom/ActionBarWindow/ActionBar/trimB", "HUD/Bottom/PartyBarWindow/AbilitiesBar", "HUD/Bottom/ActionBarWindow/ActionBar/ButtonsLeft", "HUD/Bottom/ActionBarWindow/ActionBar/ButtonsRight", "HUD/Bottom/ActionBarWindow/ActionBar/TimeWidget", "HUD/Bottom/ConsoleWindow" };
        private static readonly string[] names = { "Formation", "Party portraits", "Party background", "HUD background", "Abilities", "Left HUD buttons", "Right HUD buttons", "Clock", "Combat / dialogue log", "Customize button" };
        private static bool editorOpen;
        private static string editorError;
        private static int selectedLayoutElement;
        private static Vector2 dragStart, offsetStart;
        private static bool dragging;
        private static Rect editorRect = new Rect(30f, 90f, 420f, 430f);
        private static UISettings editorOriginal;
        private static UITexture frame;
        private static GameObject frameObject;
        private static int frameLeft, frameBottom, frameRight;
        private static string status = "Load a game to customize its HUD.";
        private static Action<UISettings> persistLayout;
        private static GameObject host;
        private static bool restoringTips;
        private static bool restoringLayout;
        private static int viewportWidth, viewportHeight;
        private static readonly Dictionary<string, string> pendingPaths = new Dictionary<string, string>();
        private static readonly Dictionary<string, string> committedPaths = new Dictionary<string, string>();

        private sealed class HudAssets
        {
            internal string ButtonPath, FramePath;
            internal Texture2D Button, Frame;
            internal PngDimensions FrameSize;
            internal HudFrameBorders Borders;

            internal void ReleaseExcept(HudAssets retained)
            {
                if (Button && Button != retained.Button) UnityEngine.Object.Destroy(Button);
                if (Frame && Frame != retained.Frame) UnityEngine.Object.Destroy(Frame);
            }
        }
        public static string DescribeNativeButtonAtlas()
        {
            var manager = UIOptionsManager.Instance;
            var root = manager ? manager.transform.parent : null;
            var left = root ? root.Find("HUD/Bottom/ActionBarWindow/ActionBar/ButtonsLeft") : null;
            if (!left) return "Native ActionBar hierarchy is unavailable.";
            var sprites = left.GetComponentsInChildren<UISprite>(true);
            return string.Join("\n", sprites.Select(value => value.transform.parent.name + "/" + value.name + "; sprite=" + value.spriteName + "; atlas=" + (value.atlas ? value.atlas.name : "none")).ToArray())
                + "\n" + string.Join("\n", sprites.Select(value => value.atlas).Where(value => value && value.texture).Distinct().Select(atlas =>
                    "Native HUD atlas=" + atlas.name + "; texture=" + atlas.texture.name + "; dimensions=" + atlas.texture.width + "x" + atlas.texture.height
                    + "; coordinates=" + atlas.coordinates + "; pixelSize=" + atlas.pixelSize.ToString(CultureInfo.InvariantCulture) + "; sprites=" + atlas.spriteList.Count + "\n"
                    + string.Join("\n", atlas.spriteList.Select(value => value.name + "; outer=" + value.outer + "; inner=" + value.inner + "; rotated=" + value.rotated + "; padding=" + value.paddingLeft + "," + value.paddingRight + "," + value.paddingTop + "," + value.paddingBottom).ToArray())).ToArray());
        }
        private static readonly PropertyInfo targetIsParty = typeof(UIMapTooltip).GetProperty("TargetIsParty", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        private static MethodInfo nativeTipPosition;
        private static readonly FieldInfo gridStarted = typeof(UIGrid).GetField("mStarted", BindingFlags.Instance | BindingFlags.NonPublic);
        public static bool TooltipActive { get { return tooltipPatches != null && tooltipPatches.Active; } }
        public static bool LayoutActive { get { return layoutPatches != null && layoutPatches.Active; } }
        private static bool LayoutReady
        {
            get
            {
                var manager = UIOptionsManager.Instance;
                var bar = UIPartyPortraitBar.Instance;
                return uiRoot && manager && uiRoot == manager.transform.parent && bar && bar.transform.IsChildOf(uiRoot);
            }
        }
        public static bool VerticalActive { get { return !restoringLayout && enabled && current.EnableCustomUI && current.VerticalPartyBar && LayoutReady; } }
        public static int OwnedValueCount { get { return layoutValues.Count + actionTipValues.Count + tipValues.Values.Sum(value => value.Count); } }
        public static string Status { get { return status; } }
        public static Camera HudCamera
        {
            get
            {
                // The native global cache can retain the startup camera from a separate UI root.
                var manager = UIOptionsManager.Instance;
                var root = manager ? manager.transform.parent : null;
                var hud = root ? root.Find("HUD") : null;
                var camera = root ? root.GetComponent<Camera>() : null;
                return camera && camera.orthographic && root.GetComponent<UICamera>() && hud
                    && hud.GetComponent<InGameUILayout>() == InGameUILayout.Instance ? camera : null;
            }
        }

        public static void Initialize(string folder)
        {
            if (host || tooltipPatches != null || layoutPatches != null) throw new InvalidOperationException("The UI module is already initialized.");
            modPath = Path.GetFullPath(folder);
            if (gridStarted == null || !Compatibility.IsSupportedModule(gridStarted.Module)
                || gridStarted.MetadataToken != Compatibility.RuntimeToken(gridStarted.Module, 67120307) || gridStarted.FieldType != typeof(bool))
                throw new InvalidOperationException("The native HUD grid startup contract differs.");
            nativeTipPosition = Target(typeof(UIMapTooltip), "UpdatePosition", 100668186, typeof(void));
            tooltipPatches = new OwnedPatchSet(TooltipOwner,
                new PatchBinding(Target(typeof(UIMapTooltipManager), "Show", 100668208, typeof(UIMapTooltip), typeof(GameObject), typeof(bool), typeof(bool)), prefix: Patch("ShowTipPrefix")),
                new PatchBinding(Target(typeof(UIMapTooltip), "Set", 100668187, typeof(void), typeof(GameObject)), prefix: Patch("TipSetPrefix"), postfix: Patch("TipSetPostfix")),
                new PatchBinding(nativeTipPosition, postfix: Patch("TipPositionPostfix")),
                new PatchBinding(Target(typeof(UICamera), "Update", 100680243, typeof(void)), transpiler: Patch("InstantTooltipTranspiler")),
                new PatchBinding(Target(typeof(UIActionBarTooltip), "GlobalShow", 100667217, typeof(void), typeof(UIWidget), typeof(string)), prefix: Patch("ActionTipPrefix"), postfix: Patch("ActionTipPostfix")),
                new PatchBinding(Target(typeof(UIActionBarTooltip), "GlobalShow", 100667218, typeof(void), typeof(UIWidget), typeof(string), typeof(UIAnchor.Side)), prefix: Patch("ActionTipPrefix"), postfix: Patch("ActionTipPostfix")),
                new PatchBinding(Target(typeof(UIActionBarTooltip), "GlobalHide", 100667219, typeof(void)), prefix: Patch("ActionTipPrefix")));
            layoutPatches = new OwnedPatchSet(LayoutOwner,
                new PatchBinding(Target(typeof(UIPartyPortraitBar), "RepositionPortraits", 100668548, typeof(void)), transpiler: Patch("PortraitCoordinates"), postfix: Patch("PortraitBarPostfix")),
                new PatchBinding(Target(typeof(UIPartyPortraitBar), "Update", 100668544, typeof(void)), postfix: Patch("PortraitBarPostfix")),
                new PatchBinding(Target(typeof(UIPartyPortrait), "Update", 100668519, typeof(void)), transpiler: Patch("PortraitCoordinates")),
                new PatchBinding(Target(typeof(UIPartyPortrait), "Displace", 100668523, typeof(void)), transpiler: Patch("PortraitCoordinates")),
                new PatchBinding(Target(typeof(UIPartyPortrait), "Undisplace", 100668524, typeof(void)), transpiler: Patch("PortraitCoordinates")),
                new PatchBinding(Target(typeof(UIPartyPortrait), "LetGo", 100668521, typeof(void)), transpiler: Patch("PortraitCoordinates")),
                new PatchBinding(Target(typeof(UIPortraitOnClick), "OnDrag", 100668600, typeof(void), typeof(Vector2)), prefix: Patch("PortraitDragPrefix")),
                new PatchBinding(Target(typeof(UIPortraitOnClick), "OnPress", 100668602, typeof(void), typeof(bool)), postfix: Patch("PortraitPressPostfix")));
            PresentationFeatures.Initialize(modPath);
            host = new GameObject("NewIEMod.UI.Host");
            UnityEngine.Object.DontDestroyOnLoad(host);
            host.hideFlags = HideFlags.HideAndDontSave;
            host.AddComponent<NewIEModUIHost>();
        }
        // Keep the game's target visibility, formatting, redirection and immunity rules.
        // Only replace lookup calls made by the two UI readers. Combat, hit chances and
        // the bestiary continue to use the game's own knowledge and calculations.
        private static OwnedPatchSet defensePatches;
        private static void SetEnemyDefenses(bool active)
        {
            if (defensePatches == null)
            {
                if (!active) return;
                var draw = Target(typeof(UIPartyMemberStatGetter), "UpdateText", 100668499, typeof(void));
                var rows = Target(typeof(UIPartyMemberDTGetter), "ReloadCharacter", 100668480, typeof(void), typeof(CharacterStats));
                var replace = Patch(nameof(DefenseDisplayCalls));
                defensePatches = new OwnedPatchSet("NewIEMod.UI.EnemyDefenses",
                    new PatchBinding(draw, transpiler: replace), new PatchBinding(rows, transpiler: replace));
            }

            bool changed = defensePatches.Active != active ||
                defenseTier != current.Inspection.Level(current.AlwaysRevealEnemyDefenses);
            defenseTier=current.Inspection.Level(current.AlwaysRevealEnemyDefenses);
            Set(defensePatches, active);
            if (!changed || !GameState.IsInGameSession || GameState.IsLoading) return;

            // Values refresh every frame. The list of type-specific reductions normally
            // refreshes on selection only, so refresh an already visible tooltip once.
            var reload = Target(typeof(UIPartyMemberDTGetter), "MarkReload", 100668479, typeof(void), typeof(CharacterStats));
            foreach (var rows in UnityEngine.Object.FindObjectsOfType<UIPartyMemberDTGetter>())
            {
                if (!rows || !rows.isActiveAndEnabled) continue;
                var owner = UIWindowManager.FindParentISelectACharacter(rows.transform) as UIMapTooltip;
                if (owner && owner.SelectedCharacter) reload.Invoke(rows, new object[] { owner.SelectedCharacter });
            }
        }

        private static IEnumerable<CodeInstruction> DefenseDisplayCalls(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var certainty = typeof(BestiaryCertainty).MakeByRefType();
            var defense = Target(typeof(CharacterStats), "GetPerceivedDefense", 100664568, typeof(int),
                typeof(CharacterStats.DefenseType), certainty);
            var reduction = Target(typeof(CharacterStats), "GetPerceivedDamThresh", 100664569, typeof(float),
                typeof(DamagePacket.DamageType), typeof(bool), certainty);
            var code = new List<CodeInstruction>(instructions);
            bool label = original.DeclaringType == typeof(UIPartyMemberStatGetter);
            if (code.Count(x => x.Calls(defense)) != (label ? 1 : 0) ||
                code.Count(x => x.Calls(reduction)) != (label ? 1 : 2))
                throw new InvalidOperationException("Unexpected enemy defense display calls.");
            foreach (var line in code)
            {
                bool stat = line.Calls(defense);
                if (!stat && !line.Calls(reduction)) continue;
                line.opcode = OpCodes.Call;
                line.operand = Patch(stat ? nameof(DisplayedDefense) : nameof(DisplayedReduction));
            }
            return code;
        }

        private static bool RevealDefensesFor(CharacterStats target)
        {
            if (!enabled || !current.AlwaysRevealEnemyDefenses || !target || !GameState.s_playerCharacter ||
                target.IsPartyMember || !target.gameObject.activeInHierarchy) return false;
            var faction = target.GetComponent<Faction>();
            return faction && !faction.isPartyMember && !faction.IsInPlayerFaction &&
                faction.IsHostile(GameState.s_playerCharacter.gameObject);
        }

        private static int DisplayedDefense(CharacterStats target, CharacterStats.DefenseType type, out BestiaryCertainty known)
        {
            if ((uint)type >= (uint)CharacterStats.DefenseType.Count || !RevealDefensesFor(target))
                return target.GetPerceivedDefense(type, out known);
            known = BestiaryCertainty.Exact;
            return target.CalculateDefense(type, null, null, false, false);
        }

        private static float DisplayedReduction(CharacterStats target, DamagePacket.DamageType type, bool veilPiercing, out BestiaryCertainty known)
        {
            if (((uint)type >= (uint)DamagePacket.DamageType.Count && type != DamagePacket.DamageType.All) || current.Inspection.Level(current.AlwaysRevealEnemyDefenses)<3 || !RevealDefensesFor(target))
                return target.GetPerceivedDamThresh(type, veilPiercing, out known);
            known = BestiaryCertainty.Exact;
            return target.CalcDT(type, veilPiercing);
        }

        public static void Shutdown()
        {
            ClearInspection();
            enabled = false; editorOpen = false; dragging = false;
            var errors = new List<Exception>();
            foreach (var action in new Action[] { RestoreTips, RestoreLayout, PresentationFeatures.Shutdown,
                () => SetEnemyDefenses(false),
                () => { if (tooltipPatches != null) tooltipPatches.Disable(); }, () => { if (layoutPatches != null) layoutPatches.Disable(); } })
                try { action(); } catch (Exception error) { errors.Add(error); }
            if (host) UnityEngine.Object.Destroy(host);
            host = null;
            var emptyAssets = new HudAssets();
            hudAssets.ReleaseExcept(emptyAssets); hudAssets = emptyAssets;
            ReleasePreview(); pendingPaths.Clear(); committedPaths.Clear(); persistLayout = null; editorOriginal = null;
            defensePatches = null; tooltipPatches = null; layoutPatches = null; current = new UISettings();
            if (errors.Count != 0) throw new AggregateException("UI shutdown failed.", errors);
        }
        public static void SetLayoutSaveHandler(Action<UISettings> handler) { persistLayout = handler; }
        public static UISettings Current { get { return current.Clone(); } }

        public static void Apply(UISettings options, bool active)
        {
            if (options == null) options = new UISettings();
            options.Validate();
            var previous = current.Clone();
            var previousEnabled = enabled;
            var previousAssets = hudAssets;
            var proposedAssets = PrepareAssets(options, active, previousAssets);
            try { ApplyCore(options, active, proposedAssets); }
            catch (Exception transition)
            {
                try { ApplyCore(previous, previousEnabled, previousAssets); }
                catch (Exception rollback) { throw new AggregateException("UI transition and rollback failed.", transition, rollback); }
                finally
                {
                    proposedAssets.ReleaseExcept(hudAssets);
                    previousAssets.ReleaseExcept(hudAssets);
                }
                throw;
            }
            previousAssets.ReleaseExcept(hudAssets);
        }
        private static void ApplyCore(UISettings options, bool active, HudAssets assets)
        {
            RestoreLayout();
            RestoreTips();
            ClearInspection();
            enabled = active;
            current = options.Clone();
            hudAssets = assets;
            if (!active || !options.EnableCustomUI) { editorOpen = false; dragging = false; }
            var tooltips = active && (options.OneTooltip || options.InstantHighlightTooltips || options.WorldPartyTooltips || options.EnableCustomUI ||
                options.Inspection.Card || options.Inspection.Context || options.Inspection.Information>0);
            SetEnemyDefenses(active && options.AlwaysRevealEnemyDefenses);
            Set(tooltipPatches, tooltips);
            Set(layoutPatches, active && options.EnableCustomUI);
            PresentationFeatures.Apply(options, active);
            uiRoot = null;
            Tick();
        }
        public static void Tick()
        {
            PresentationFeatures.Tick();
            RefreshFrameVisibility();
            layoutValues.Prune();
            foreach (var dead in tipValues.Keys.Where(tip => !tip).ToArray()) tipValues.Remove(dead);
            if (!enabled) return;
            UpdateInspection();
            UpdateDetails();
            if (!current.EnableCustomUI) { if (current.ArtworkOnly) RefreshAppearance(); return; }
            var manager = UIOptionsManager.Instance;
            var root = manager ? manager.transform.parent : null;
            if (!root || !UIPartyPortraitBar.Instance || !GameState.IsInGameSession || GameState.IsLoading) return;
            if (uiRoot != root || viewportWidth != Screen.width || viewportHeight != Screen.height)
            {
                // Reposition before native Start only schedules a later, unowned coordinate writer.
                var hudGrids = new[] { root.Find(paths[5]), root.Find(paths[6]) };
                if (hudGrids.Any(target => target && target.GetComponent<UIGrid>() && !(bool)gridStarted.GetValue(target.GetComponent<UIGrid>()))) return;
                RestoreLayout();
                uiRoot = root;
                ApplyLayout();
            }
            CachePortraits();
        }
        internal static void RefreshFrameVisibility()
        {
            if (frame) frame.enabled = enabled && current.EnableCustomUI && GameState.IsInGameSession && !GameState.IsLoading && InGameHUD.Instance && InGameHUD.Instance.ShowHUD;
        }
        private static void ApplyLayout()
        {
            for (var i = 0; i < paths.Length; i++)
            {
                var target = Find(paths[i]);
                if (!target) continue;
                positions[target] = target.localPosition;
                if (i != 4 && i != 5 && i != 6 && current.PositionOffsets[i] != Vector2.zero)
                {
                    DisableMovingAnchors(target);
                    var desired = positions[target] + new Vector3(current.PositionOffsets[i].x, current.PositionOffsets[i].y, 0f);
                    layoutValues.Set(target, "position", () => target.localPosition, value => target.localPosition = value, desired);
                }
            }
            // Native parent anchors couple the action HUD and log to portraits. Preserve them, disable them only while customizing.
            foreach (var path in new[] { "HUD/Bottom/ActionBarWindow", "HUD/Bottom/ConsoleWindow" })
            {
                var parent = Find(path);
                if (parent) DisableMovingAnchors(parent);
            }
            var actionWindow = Find("HUD/Bottom/ActionBarWindow");
            if (actionWindow)
                foreach (var panel in actionWindow.GetComponents<UIPanel>())
                    layoutValues.Set(panel, "clipping", () => panel.clipping, value => panel.clipping = value, UIDrawCall.Clipping.None);
            var left = Find(paths[5]);
            var right = Find(paths[6]);
            var leftArrangement = current.HorizontalHud ? UIGrid.Arrangement.Horizontal : UIGrid.Arrangement.Vertical;
            var rightArrangement = current.HorizontalHud ? UIGrid.Arrangement.Vertical : UIGrid.Arrangement.Horizontal;
            var leftApplied = SetGrid(left, leftArrangement);
            var rightApplied = SetGrid(right, rightArrangement);
            var trim = Find(paths[3]);
            if (trim && current.HideHudTexture) ConcealArtwork(trim.gameObject);
            foreach (var buttons in new[] { left, right })
                if (buttons)
                    for (var i = 0; i < buttons.childCount; i++)
                    {
                        var background = buttons.GetChild(i).Find("Background");
                        if (background && current.HideButtonBackgrounds) ConcealArtwork(background.gameObject);
                    }
            var radio = Find("HUD/Bottom/ConsoleWindow/Console/RadioGroup");
            if (radio && current.LogButtonsLeft)
            {
                var anchor = radio.GetComponent<UIAnchor>();
                if (anchor) layoutValues.Set(anchor, "side", () => anchor.side, value => anchor.side = value, UIAnchor.Side.TopLeft);
                SetPosition(radio.Find("TabCombat"), new Vector3(144f, 0f, 0f));
                SetPosition(radio.Find("TabDialog"), new Vector3(200f, 0f, 0f));
            }
            var big = Find("Overlay/MapTooltips/BigTooltip");
            if (big && current.TooltipOffset)
            {
                var anchor = big.GetComponent<UIAnchor>();
                if (anchor) layoutValues.Set(anchor, "pixelOffset", () => anchor.pixelOffset, value => anchor.pixelOffset = value, new Vector2(150f, -25f));
            }
            CachePortraits();
            if (current.VerticalPartyBar)
            {
                foreach (var target in portraitTransforms)
                {
                    portraitNativeWritten[target] = target.localPosition;
                    target.localPosition = ToVertical(target.localPosition);
                    portraitWritten[target] = target.localPosition;
                }
                // Default offset would put the downward stack below the display. Move it above its native bottom row.
                var bar = UIPartyPortraitBar.Instance.transform;
                if (current.PositionOffsets[1] == Vector2.zero)
                {
                    DisableMovingAnchors(bar);
                    var height = (UIPartyPortraitBar.Instance.PortraitWidth + 20f) * 5f;
                    SetPosition(bar, bar.localPosition + new Vector3(0f, height, 0f));
                }
            }
            UIPartyPortraitBar.Instance.RepositionPortraits();
            ApplyPortraitOptions();
            ApplyButtonTexture(left);
            // Alternate orientation changes the row count. Fit its zero-offset baseline before applying an exact editor delta.
            ApplyButtonGroupBaseline(left, current.HorizontalHud && leftApplied, leftArrangement);
            ApplyButtonGroupBaseline(right, current.HorizontalHud && rightApplied, rightArrangement);
            var abilities = Find(paths[4]);
            if (current.HorizontalHud && leftApplied && rightApplied) ApplyAbilitiesClearance(abilities, left, right);
            ApplySavedOffset(abilities, 4);
            ApplySavedOffset(left, 5);
            ApplySavedOffset(right, 6);
            ApplyFrame();
            viewportWidth = Screen.width; viewportHeight = Screen.height;
            status = "Layout is active. Save settings to retain it for the next session.";
        }
        private static void CachePortraits()
        {
            var bar = UIPartyPortraitBar.Instance;
            if (!bar) return;
            foreach (var portrait in bar.GetComponentsInChildren<UIPartyPortrait>(true)) portraitTransforms.Add(portrait.transform);
            portraitTransforms.RemoveWhere(target => !target);
        }
        private static void PortraitBarPostfix(UIPartyPortraitBar __instance)
        {
            if (restoringLayout || !enabled || !current.EnableCustomUI || !__instance || !LayoutReady || !__instance.transform.IsChildOf(uiRoot)) return;
            try { CachePortraits(); ApplyPortraitOptions(); } catch (Exception error) { ModMain.FeatureError("party portrait layout", error); }
        }
        private static void ApplyPortraitOptions()
        {
            foreach (var target in portraitTransforms)
            {
                if (!target) continue;
                var highlight = target.Find("StupidPanelBack");
                if (highlight && current.DisablePortraitHighlights) ConcealArtwork(highlight.gameObject);
                var statusEffects = target.Find("StatusEffects");
                if (statusEffects && current.BuffsSideLeft)
                {
                    var anchor = statusEffects.GetComponent<UIAnchor>();
                    if (anchor)
                    {
                        layoutValues.Set(anchor, "side", () => anchor.side, value => anchor.side = value, UIAnchor.Side.TopLeft);
                        layoutValues.Set(anchor, "pixelOffset", () => anchor.pixelOffset, value => anchor.pixelOffset = value, new Vector2(-27f, 0f));
                    }
                }
            }
            if (VerticalActive && UIPartyPortraitBar.Instance)
            {
                var bar = UIPartyPortraitBar.Instance;
                // Its horizontal trim cannot describe the vertical stack; restore it when the option is disabled.
                if (bar.RightEdge) SetActive(bar.RightEdge.gameObject, false);
                if (bar.SolidBackground) SetActive(bar.SolidBackground.gameObject, false);
            }
        }
        private static void DisableMovingAnchors(Transform target)
        {
            foreach (var anchor in target.GetComponents<UIAnchor>()) layoutValues.Set(anchor, "enabled", () => anchor.enabled, value => anchor.enabled = value, false);
        }
        private static bool SetGrid(Transform target, UIGrid.Arrangement arrangement)
        {
            if (!target) return false;
            var grid = target.GetComponent<UIGrid>();
            if (!grid) return false;
            if (grid.arrangement == arrangement) return true;
            layoutValues.Set(grid, "arrangement", () => grid.arrangement, value => grid.arrangement = value, arrangement);
            if (grid.arrangement != arrangement) return false;
            var before = new Dictionary<Transform, Vector3>();
            for (var i = 0; i < target.childCount; i++) before[target.GetChild(i)] = target.GetChild(i).localPosition;
            layoutValues.Set(grid, "repositionNow", () => grid.repositionNow, value => grid.repositionNow = value, false);
            try { grid.Reposition(); }
            finally
            {
                foreach (var pair in before)
                {
                    var child = pair.Key;
                    if (!child) continue;
                    var desired = child.localPosition;
                    if (desired == pair.Value) continue;
                    // Register the actual prior coordinates. Restoration never calls a grid writer over newer child positions.
                    child.localPosition = pair.Value;
                    SetPosition(child, desired);
                }
            }
            return grid.arrangement == arrangement;
        }
        private static void ApplyButtonGroupBaseline(Transform target, bool fit, UIGrid.Arrangement arrangement)
        {
            if (!target) return;
            var baseline = target.localPosition;
            var grid = target.GetComponent<UIGrid>();
            if (fit && grid && grid.arrangement == arrangement) baseline += ButtonGroupFitDelta(target);
            if (baseline == target.localPosition) return;
            DisableMovingAnchors(target);
            SetPosition(target, baseline);
        }
        private static void ApplySavedOffset(Transform target, int index)
        {
            if (!target || current.PositionOffsets[index] == Vector2.zero) return;
            DisableMovingAnchors(target);
            var offset = current.PositionOffsets[index];
            SetPosition(target, target.localPosition + new Vector3(offset.x, offset.y, 0f));
        }
        private static void ApplyAbilitiesClearance(Transform abilities, Transform left, Transform right)
        {
            if (!abilities || !abilities.gameObject.activeInHierarchy) return;
            var camera = HudCamera;
            var strip = VisibleHudBounds(abilities);
            if (strip.width <= 0f || strip.height <= 0f) return;
            const float gap = 2f;
            var lift = 0f;
            foreach (var group in new[] { left, right })
            {
                if (!group) continue;
                var bounds = VisibleHudBounds(group);
                if (bounds.width <= 0f || bounds.height <= 0f) continue;
                if (strip.xMin < bounds.xMax + gap && strip.xMax > bounds.xMin - gap
                    && strip.yMin < bounds.yMax + gap && strip.yMax > bounds.yMin - gap)
                    lift = Math.Max(lift, bounds.yMax + gap - strip.yMin);
            }
            if (lift <= 0f) return;
            if (!camera || strip.yMax + lift > camera.pixelRect.yMax - gap)
                throw new InvalidOperationException("The alternate HUD ability strip cannot clear the button groups inside the actual camera viewport.");
            var origin = camera.WorldToScreenPoint(abilities.position);
            var delta = abilities.parent.InverseTransformVector(camera.ScreenToWorldPoint(origin + new Vector3(0f, lift, 0f)) - camera.ScreenToWorldPoint(origin));
            DisableMovingAnchors(abilities);
            SetPosition(abilities, abilities.localPosition + new Vector3(delta.x, delta.y, 0f));
        }
        private static Vector3 ButtonGroupFitDelta(Transform target)
        {
            var camera = HudCamera;
            if (!camera || !target.parent) throw new InvalidOperationException("The actual native HUD camera is unavailable for button fitting.");
            var viewport = camera.pixelRect;
            const float margin = 2f;
            var bounds = VisibleHudBounds(target);
            if (bounds.width <= 0f || bounds.height <= 0f) throw new InvalidOperationException("The native HUD button group has no visible widget bounds.");
            if (bounds.width > viewport.width - margin * 2f || bounds.height > viewport.height - margin * 2f)
                throw new InvalidOperationException("The alternate HUD button group cannot fit the actual camera viewport at its native scale.");
            var dx = Mathf.Clamp(0f, viewport.xMin + margin - bounds.xMin, viewport.xMax - margin - bounds.xMax);
            var dy = Mathf.Clamp(0f, viewport.yMin + margin - bounds.yMin, viewport.yMax - margin - bounds.yMax);
            var origin = camera.WorldToScreenPoint(target.position);
            var delta = target.parent.InverseTransformVector(camera.ScreenToWorldPoint(origin + new Vector3(dx, dy, 0f)) - camera.ScreenToWorldPoint(origin));
            return new Vector3(delta.x, delta.y, 0f);
        }
        internal static Rect VisibleHudBounds(Transform target)
        {
            var camera = HudCamera;
            if (!camera) throw new InvalidOperationException("The actual native HUD camera is unavailable for control bounds.");
            var points = new List<Vector3>();
            foreach (var widget in target.GetComponentsInChildren<UIWidget>())
            {
                // Native rendering multiplies widget alpha by its panel alpha. Cached panel culling can lag our synchronous movement.
                if (!widget.enabled || !widget.gameObject.activeInHierarchy || widget.finalAlpha <= .001f) continue;
                var size = widget.relativeSize;
                var pivot = widget.pivotOffset;
                // These are the pinned NGUIMath widget corners, including native pivot padding and transform scale.
                var x = pivot.x * size.x;
                var y = (pivot.y - 1f) * size.y;
                points.Add(widget.transform.TransformPoint(new Vector3(x, y, 0f)));
                points.Add(widget.transform.TransformPoint(new Vector3(x, y + size.y, 0f)));
                points.Add(widget.transform.TransformPoint(new Vector3(x + size.x, y, 0f)));
                points.Add(widget.transform.TransformPoint(new Vector3(x + size.x, y + size.y, 0f)));
            }
            if (points.Count == 0) return Rect.zero;
            foreach (var collider in target.GetComponentsInChildren<Collider>())
            {
                if (!collider.enabled || !collider.gameObject.activeInHierarchy) continue;
                var box = collider as BoxCollider;
                // Box local geometry is current immediately after grid movement; physics bounds can lag until the next update.
                var center = box ? box.center : collider.bounds.center;
                var half = box ? box.size * .5f : collider.bounds.extents;
                for (var bits = 0; bits < 8; bits++)
                {
                    var corner = center + new Vector3((bits & 1) == 0 ? -half.x : half.x, (bits & 2) == 0 ? -half.y : half.y, (bits & 4) == 0 ? -half.z : half.z);
                    points.Add(box ? box.transform.TransformPoint(corner) : corner);
                }
            }
            var min = new Vector2(float.MaxValue, float.MaxValue);
            var max = new Vector2(float.MinValue, float.MinValue);
            var near = camera.nearClipPlane;
            var far = camera.farClipPlane;
            if (float.IsNaN(near) || float.IsInfinity(near) || float.IsNaN(far) || float.IsInfinity(far) || near >= far)
                throw new InvalidOperationException("The native HUD camera clip range is invalid.");
            foreach (var world in points)
            {
                var point = camera.WorldToScreenPoint(world);
                // The orthographic HUD camera can render controls on both sides of z=0.
                if (float.IsNaN(point.x) || float.IsInfinity(point.x) || float.IsNaN(point.y) || float.IsInfinity(point.y)
                    || float.IsNaN(point.z) || float.IsInfinity(point.z) || point.z < near || point.z > far)
                    throw new InvalidOperationException("The native HUD button projection is invalid.");
                min = Vector2.Min(min, point); max = Vector2.Max(max, point);
            }
            return Rect.MinMaxRect(min.x, min.y, max.x, max.y);
        }
        private static void SetPosition(Transform target, Vector3 desired)
        {
            if (target) layoutValues.Set(target, "position", () => target.localPosition, value => target.localPosition = value, desired);
        }
        private static void SetActive(GameObject target, bool active) { layoutValues.Set(target, "active", () => target.activeSelf, value => target.SetActive(value), active); }
        private static Transform Find(string path) { return uiRoot ? uiRoot.Find(path) : null; }
        private static float Pitch { get { var bar = UIPartyPortraitBar.Instance; return bar ? Math.Max(1f, bar.PortraitWidth + bar.Spacing) : 1f; } }
        private static float VerticalPitch { get { var bar = UIPartyPortraitBar.Instance; return bar ? Math.Max(1f, bar.PortraitWidth + 20f) : 1f; } }
        public static Vector3 ToVertical(Vector3 value) { return new Vector3(-value.y, -value.x * VerticalPitch / Pitch, value.z); }
        public static Vector3 ToHorizontal(Vector3 value) { return new Vector3(-value.y * Pitch / VerticalPitch, -value.x, value.z); }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static Vector3 ReadPortraitPosition(Transform target) { return VerticalActive && portraitTransforms.Contains(target) ? ToHorizontal(target.localPosition) : target.localPosition; }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void WritePortraitPosition(Transform target, Vector3 value)
        {
            if (VerticalActive && portraitTransforms.Contains(target)) { portraitNativeWritten[target] = value; target.localPosition = ToVertical(value); portraitWritten[target] = target.localPosition; }
            else target.localPosition = value;
        }
        private static IEnumerable<CodeInstruction> PortraitCoordinates(IEnumerable<CodeInstruction> instructions, MethodBase __originalMethod)
        {
            var getter = typeof(Transform).GetProperty("localPosition").GetGetMethod();
            var setter = typeof(Transform).GetProperty("localPosition").GetSetMethod();
            var code = instructions.ToList();
            var changes = 0;
            foreach (var instruction in code)
            {
                if (instruction.Calls(getter)) { instruction.opcode = OpCodes.Call; instruction.operand = Patch("ReadPortraitPosition"); changes++; }
                else if (instruction.Calls(setter)) { instruction.opcode = OpCodes.Call; instruction.operand = Patch("WritePortraitPosition"); changes++; }
            }
            var token = Compatibility.BaselineToken(__originalMethod.Module, __originalMethod.MetadataToken);
            var expected = token == 100668519 ? 12 : token == 100668548 ? 3 : token == 100668521 ? 1 : 2;
            if (changes != expected) throw new InvalidOperationException("The exact native portrait coordinate site count differs in " + __originalMethod.Name);
            return code;
        }
        private static void PortraitDragPrefix(ref Vector2 delta) { if (VerticalActive) delta = new Vector2(-delta.y * Pitch / VerticalPitch, delta.x); }
        private static void PortraitPressPostfix(bool __0, ref float ___m_DraggedX) { if (VerticalActive && __0) ___m_DraggedX = 0f; }

        private static bool ShowTipPrefix(GameObject __0, ref UIMapTooltip __result)
        {
            if (!enabled || !current.OneTooltip || GameInput.UsingGamepad || !__0 || GameCursor.ObjectUnderCursor == __0) return true;
            __result = null;
            return false;
        }
        private static void TipSetPrefix(UIMapTooltip __instance)
        {
            if (restoringTips) return;
            UIOwnership owner;
            if (tipValues.TryGetValue(__instance, out owner)) { owner.Restore(); tipValues.Remove(__instance); }
        }
        private static void TipSetPostfix(UIMapTooltip __instance, GameObject target, UIAnchorToWorld ___WorldAnchor)
        {
            if (restoringTips || !enabled || !target || !__instance) return;
            try
            {
                var owner = new UIOwnership();
                tipValues[__instance] = owner;
                var anchor = __instance.PortraitAnchor;
                if (current.WorldPartyTooltips && IsParty(__instance) && GameCursor.OverrideCharacterUnderCursor != target)
                {
                    if (anchor) owner.Set(anchor, "enabled", () => anchor.enabled, value => anchor.enabled = value, false);
                    if (___WorldAnchor) { owner.Set(___WorldAnchor, "enabled", () => ___WorldAnchor.enabled, value => ___WorldAnchor.enabled = value, true); ___WorldAnchor.SetAnchor(target); }
                }
                if (current.EnableCustomUI && IsParty(__instance) && anchor && anchor.enabled) SetPortraitTipOrientation(__instance, owner);
            }
            catch (Exception error) { ModMain.FeatureError("map tooltip presentation", error); }
        }
        private static void SetPortraitTipOrientation(UIMapTooltip tip, UIOwnership owner)
        {
            var anchor = tip.PortraitAnchor;
            var camera = HudCamera;
            if (!camera || !anchor.widgetContainer) return;
            var point = camera.WorldToScreenPoint(anchor.widgetContainer.transform.position);
            UIAnchor.Side side;
            Vector2 relative;
            if (VerticalActive) { side = point.x < Screen.width * .5f ? UIAnchor.Side.Right : UIAnchor.Side.Left; relative = Vector2.zero; }
            else { side = point.y > Screen.height * .5f ? UIAnchor.Side.Bottom : UIAnchor.Side.Top; relative = Vector2.zero; }
            owner.Set(anchor, "side", () => anchor.side, value => anchor.side = value, side);
            owner.Set(anchor, "relative", () => anchor.relativeOffset, value => anchor.relativeOffset = value, relative);
            if (tip.PointerAnchor)
            {
                var pointer = tip.PointerAnchor;
                owner.Set(pointer, "enabled", () => pointer.enabled, value => pointer.enabled = value, false);
                SetTipPosition(tip);
            }
        }
        private static void TipPositionPostfix(UIMapTooltip __instance)
        {
            if (!restoringTips && enabled && current.EnableCustomUI && __instance && IsParty(__instance) && __instance.PortraitAnchor && __instance.PortraitAnchor.enabled)
                try { SetTipPosition(__instance); } catch (Exception error) { ModMain.FeatureError("portrait tooltip position", error); }
        }
        private static void SetTipPosition(UIMapTooltip tip)
        {
            var anchor = tip.PortraitAnchor;
            if (!tip.Background || !anchor.widgetContainer) return;
            var portraitSize = anchor.widgetContainer.transform.localScale;
            var tipSize = tip.Background.transform.localScale;
            var offset = VerticalActive
                ? new Vector2((anchor.side == UIAnchor.Side.Right ? 1f : -1f) * (Math.Abs(portraitSize.x) + Math.Abs(tipSize.x)) * .5f, 0f)
                : new Vector2(0f, (anchor.side == UIAnchor.Side.Top ? 1f : -1f) * (Math.Abs(portraitSize.y) + Math.Abs(tipSize.y)) * .5f);
            UIOwnership owner;
            if (!tipValues.TryGetValue(tip, out owner)) return;
            owner.Set(anchor, "pixelOffset.x", () => anchor.pixelOffset.x, value => anchor.pixelOffset = new Vector2(value, anchor.pixelOffset.y), offset.x);
            // Native UpdatePosition writes only y. Keep x separately owned so another writer is not overwritten.
            owner.Set(anchor, "pixelOffset.y", () => anchor.pixelOffset.y, value => anchor.pixelOffset = new Vector2(anchor.pixelOffset.x, value), offset.y, true);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        private static bool HighlightInstant(KeyCode nativeKey)
        {
            return Input.GetKey(nativeKey) || (enabled && current.InstantHighlightTooltips && !GameInput.UsingGamepad
                && !UIOnScreenKeyboardWindow.IsOpenThisFrame && GameState.ApplicationIsFocused && !UICamera.inputHasFocus
                && InGameHUD.Instance && InGameHUD.Instance.HighlightActive);
        }
        private static IEnumerable<CodeInstruction> InstantTooltipTranspiler(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            var getKey = typeof(Input).GetMethod("GetKey", new[] { typeof(KeyCode) });
            var matches = 0;
            for (var i = 1; i < code.Count; i++)
                if (code[i].Calls(getKey) && code[i - 1].opcode == OpCodes.Ldc_I4 && code[i - 1].operand is int && (int)code[i - 1].operand == (int)KeyCode.RightShift)
                { code[i].opcode = OpCodes.Call; code[i].operand = Patch("HighlightInstant"); matches++; }
            if (matches != 1) throw new InvalidOperationException("Native final tooltip delay bypass must occur exactly once.");
            return code;
        }
        private static void ActionTipPrefix() { RestoreActionTip(); }
        private static void ActionTipPostfix(UIWidget __0)
        {
            if (!enabled || !current.EnableCustomUI || !uiRoot || !__0) return;
            try
            {
                var target = Find("HUD/ActionBarTooltip");
                actionTooltip = target ? target.GetComponent<UIActionBarTooltip>() : null;
                actionSource = __0;
                var anchor = target ? target.GetComponent<UIAnchor>() : null;
                if (!actionTooltip || !anchor || !HudCamera) { actionTooltip = null; actionSource = null; return; }
                actionTipValues.Set(anchor, "enabled", () => anchor.enabled, value => anchor.enabled = value, false);
                RefreshActionTip();
            }
            catch (Exception error)
            {
                RestoreActionTip();
                ModMain.FeatureError("Action tooltip placement", error);
            }
        }
        internal static void RefreshActionTip()
        {
            if (!enabled || !current.EnableCustomUI || !actionTooltip || !actionSource) return;
            var target = actionTooltip.transform;
            var camera = HudCamera;
            if (!camera) return;
            var bounds = NGUIMath.CalculateRelativeWidgetBounds(target);
            var origin = camera.WorldToScreenPoint(target.position);
            var low = camera.WorldToScreenPoint(target.TransformPoint(bounds.min)) - origin;
            var high = camera.WorldToScreenPoint(target.TransformPoint(bounds.max)) - origin;
            var sourceBounds = NGUIMath.CalculateRelativeWidgetBounds(actionSource.transform);
            var sourceLow = camera.WorldToScreenPoint(actionSource.transform.TransformPoint(sourceBounds.min));
            var sourceHigh = camera.WorldToScreenPoint(actionSource.transform.TransformPoint(sourceBounds.max));
            var point = camera.WorldToScreenPoint(actionSource.transform.position);
            var x = point.x > Screen.width * .5f ? sourceHigh.x - high.x : sourceLow.x - low.x;
            var y = point.y > Screen.height * .5f ? sourceLow.y - 8f - high.y : sourceHigh.y + 8f - low.y;
            x = Mathf.Clamp(x, 2f - low.x, Math.Max(2f - low.x, Screen.width - 2f - high.x));
            y = Mathf.Clamp(y, 2f - low.y, Math.Max(2f - low.y, Screen.height - 2f - high.y));
            var desired = target.parent.InverseTransformPoint(camera.ScreenToWorldPoint(new Vector3(x, y, origin.z)));
            // The native tooltip owns its depth, including depth changes during the same display.
            actionTipValues.Set(target, "position.xy", () => (Vector2)target.localPosition,
                value => target.localPosition = new Vector3(value.x, value.y, target.localPosition.z),
                (Vector2)desired);
        }
        private static void RestoreActionTip()
        {
            actionTipValues.Restore(); actionTooltip = null; actionSource = null;
        }
        private static void RestoreTips()
        {
            var values = tipValues.ToArray();
            tipValues.Clear();
            restoringTips = true;
            try
            {
                RestoreActionTip();
                foreach (var pair in values)
                {
                    pair.Value.Restore();
                    // Recompute the current native height baseline without resetting foreign anchor fields.
                    if (pair.Key && pair.Key.Target) nativeTipPosition.Invoke(pair.Key, null);
                }
            }
            finally { restoringTips = false; }
        }
        private static bool IsParty(UIMapTooltip tip) { return tip && targetIsParty != null && (bool)targetIsParty.GetValue(tip, null); }
        private static void RestoreLayout()
        {
#if BEPINEX
            PartyHud.Restore();
#endif
            restoringLayout = true;
            try
            {
            RestoreActionTip();
            foreach (var pair in portraitWritten)
                if (pair.Key && pair.Key.localPosition == pair.Value && portraitNativeWritten.ContainsKey(pair.Key)) pair.Key.localPosition = portraitNativeWritten[pair.Key];
            portraitWritten.Clear();
            portraitNativeWritten.Clear();
            portraitTransforms.Clear();
            ReleaseDetails(); artworkOwners.Restore(); layoutValues.Restore();
            positions.Clear();
            if (frameObject) UnityEngine.Object.Destroy(frameObject);
            frameObject = null; frame = null;
            foreach (var clone in clones) if (clone) UnityEngine.Object.Destroy(clone);
            clones.Clear();
            uiRoot = null;
            }
            finally { restoringLayout = false; }
        }

        private static Texture2D DecodeTexture(string name, byte[] bytes, PngDimensions size, bool readable)
        {
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!ImageConversion.LoadImage(texture, bytes, !readable)) throw new InvalidDataException("Custom PNG could not be decoded.");
                if (texture.width != size.Width || texture.height != size.Height)
                    throw new InvalidDataException("Decoded custom PNG dimensions differ from its validated header.");
                texture.name = "NewIEMod.Custom." + Path.GetFileName(name);
                return texture;
            }
            catch { UnityEngine.Object.Destroy(texture); throw; }
        }

        private static HudAssets PrepareAssets(UISettings options, bool active, HudAssets previous)
        {
            var proposed = new HudAssets();
            if (!active || !options.EnableCustomUI) return proposed;
            var root = Path.Combine(modPath, "Custom");
            try
            {
                if (options.UseCustomButtonTexture) PrepareButtons(root, options, previous, proposed);
                if (!string.IsNullOrEmpty(options.FramePath)) PrepareFrame(root, options.FramePath, previous, proposed);
                return proposed;
            }
            catch { proposed.ReleaseExcept(previous); throw; }
        }

        private static void PrepareButtons(string root, UISettings options, HudAssets previous, HudAssets proposed)
        {
            var relative = options.ButtonTexturePath;
            proposed.ButtonPath = ConfinedFile.ResolvePath(root, relative);
            var legacy = options.CustomButtonLayout != ButtonTextureLayout.Native;
            int requiredHeight = legacy ? 256 : 512;
            string sizeError = legacy ? "A legacy button PNG must be 512x256 pixels." : "A native-layout button PNG must be 512x512 pixels.";
            if (previous.Button && string.Equals(proposed.ButtonPath, previous.ButtonPath, StringComparison.OrdinalIgnoreCase))
            {
                if (previous.Button.width != 512 || previous.Button.height != requiredHeight) throw new InvalidDataException(sizeError);
                proposed.Button = previous.Button;
                return;
            }
            byte[] bytes;
            PngDimensions size;
            using (var stream = ConfinedFile.OpenRead(root, relative))
                bytes = PresentationAssetFile.ReadPng(stream, out size, Math.Min(512, SystemInfo.maxTextureSize));
            if (size.Width != 512 || size.Height != requiredHeight) throw new InvalidDataException(sizeError);
            proposed.Button = DecodeTexture(proposed.ButtonPath, bytes, size, legacy);
        }

        private static void PrepareFrame(string root, string relative, HudAssets previous, HudAssets proposed)
        {
            proposed.FramePath = ConfinedFile.ResolvePath(root, relative);
            byte[] bytes = null;
            if (previous.Frame && string.Equals(proposed.FramePath, previous.FramePath, StringComparison.OrdinalIgnoreCase))
            {
                proposed.FrameSize = previous.FrameSize;
                proposed.Frame = previous.Frame;
            }
            else
            {
                using (var stream = ConfinedFile.OpenRead(root, relative))
                    bytes = PresentationAssetFile.ReadPng(stream, out proposed.FrameSize, SystemInfo.maxTextureSize);
            }
            using (var stream = ConfinedFile.OpenRead(root, Path.ChangeExtension(relative, ".txt")))
                proposed.Borders = PresentationAssetFile.ReadFrameBorders(stream, proposed.FrameSize);
            if (bytes != null) proposed.Frame = DecodeTexture(proposed.FramePath, bytes, proposed.FrameSize, false);
        }

        private static void ApplyButtonTexture(Transform left)
        {
            var texture = hudAssets.Button;
            if (!texture) return;
            var source = left ? left.Find("01.Attack/Background") : null;
            var sourceSprite = source ? source.GetComponent<UISprite>() : null;
            var nativeAtlas = sourceSprite ? sourceSprite.atlas : null;
            var legacy = current.CustomButtonLayout != ButtonTextureLayout.Native;
            var mapping = legacy ? LegacyButtonRects(current.CustomButtonLayout == ButtonTextureLayout.LegacyRepacked) : null;
            if (!nativeAtlas || !nativeAtlas.texture) throw new InvalidOperationException("The native ActionBar atlas is unavailable.");
            if (legacy)
            {
                var attack = nativeAtlas.GetSprite("ICO_attack");
                if (texture.width != 512 || texture.height != 256 || nativeAtlas.texture.width != 512 || nativeAtlas.texture.height != 512
                    || nativeAtlas.coordinates != UIAtlas.Coordinates.Pixels || nativeAtlas.spriteList.Count != 57 || attack == null || attack.outer != new Rect(365f, 366f, 42f, 42f))
                    throw new InvalidOperationException("Legacy button sheets require the verified 512x256 source and pinned 512x512 native ActionBar layout.");
            }
            else if (nativeAtlas.texture.width != texture.width || nativeAtlas.texture.height != texture.height)
                throw new InvalidOperationException("A native-layout custom PNG must match the ActionBar atlas dimensions. Select an explicit legacy layout for a 512x256 sheet.");
            var copies = new Dictionary<UIAtlas, UIAtlas>();
            foreach (var group in new[] { Find("HUD") })
                if (group)
                    foreach (var sprite in group.GetComponentsInChildren<UISprite>(true))
                    {
                        var original = sprite.atlas;
                        if (original != nativeAtlas || (mapping != null && !mapping.ContainsKey(sprite.spriteName))) continue;
                        UIAtlas clone;
                        if (!copies.TryGetValue(original, out clone))
                        {
                            var atlasObject = new GameObject("NewIEMod.Custom.ButtonAtlas");
                            atlasObject.hideFlags = HideFlags.HideAndDontSave;
                            atlasObject.transform.SetParent(host.transform, false);
                            clones.Add(atlasObject);
                            clone = atlasObject.AddComponent<UIAtlas>();
                            clone.coordinates = original.coordinates;
                            var records = original.spriteList.Select(CopySprite).ToList();
                            if (mapping != null)
                                foreach (var record in records)
                                {
                                    Rect mapped;
                                    if (!mapping.TryGetValue(record.name, out mapped)) continue;
                                    var old = record.outer;
                                    record.inner = new Rect(mapped.x + 512f + record.inner.x - old.x, mapped.y + record.inner.y - old.y, record.inner.width, record.inner.height);
                                    record.outer = new Rect(mapped.x + 512f, mapped.y, mapped.width, mapped.height);
                                    record.rotated = false;
                                }
                            clone.spriteList = records;
                            clone.pixelSize = original.pixelSize;
                            clone.spriteMaterial = new Material(original.spriteMaterial);
                            clones.Add(clone.spriteMaterial);
                            clone.spriteMaterial.mainTexture = legacy ? LegacyComposite(original.texture, texture) : texture;
                            copies.Add(original, clone);
                        }
                        layoutValues.Set(sprite, "atlas", () => sprite.atlas, value => sprite.atlas = value, clone);
                    }
            if (copies.Count == 0) throw new InvalidOperationException("No HUD atlas matches the custom button texture's dimensions.");
        }
        private static UIAtlas.Sprite CopySprite(UIAtlas.Sprite source)
        {
            return new UIAtlas.Sprite { name = source.name, outer = source.outer, inner = source.inner, rotated = source.rotated,
                paddingLeft = source.paddingLeft, paddingRight = source.paddingRight, paddingTop = source.paddingTop, paddingBottom = source.paddingBottom };
        }
        private static Dictionary<string, Rect> LegacyButtonRects(bool repacked)
        {
            var result = new Dictionary<string, Rect>(StringComparer.Ordinal);
            AddLegacyRect(result, repacked, "ICO_attack", 207, 193, 281, 171);
            AddLegacyRect(result, repacked, "ICO_cancel", 257, 143, 367, 214);
            AddLegacyRect(result, repacked, "ICO_inventory", 300, 173, 324, 128);
            AddLegacyRect(result, repacked, "ICO_charSheet", 340, 87, 410, 171);
            AddLegacyRect(result, repacked, "ICO_journal", 343, 130, 281, 128);
            AddLegacyRect(result, repacked, "ICO_map", 426, 86, 339, 85);
            AddLegacyRect(result, repacked, "ICO_strongHold", 429, 172, 395, 42);
            AddLegacyRect(result, repacked, "ICO_rest_stronghold", 469, 86, 352, 42);
            AddLegacyRect(result, repacked, "ICO_options", 343, 173, 367, 128);
            AddLegacyRect(result, repacked, "ICO_selectAll", 386, 172, 324, 171);
            AddLegacyRect(result, repacked, "ICO_stealth", 429, 129, 410, 214);
            AddLegacyRect(result, repacked, "ICO_rest", 386, 129, 367, 171);
            AddLegacyRect(result, repacked, "ICO_defend", 429, 0, 382, 85);
            AddLegacyRect(result, repacked, "ICO_formationA", 300, 130, 296, 85);
            AddLegacyRect(result, repacked, "ICO_formationB", 257, 186, 309, 9);
            AddLegacyRect(result, repacked, "ICO_formationC", 383, 49, 266, 9);
            AddLegacyRect(result, repacked, "ICO_formationCustom", 429, 43, 281, 214);
            AddLegacyRect(result, repacked, "portSelected", 125, 0, 0, 19, 105, 118);
            AddLegacyRect(result, repacked, "portSelectedNot", 0, 61, 0, 138, 105, 118);
            AddLegacyRect(result, repacked, "HUD_logFrame", 231, 0, 106, 18, 75, 76);
            AddLegacyRect(result, repacked, "ICO_frame42px", 207, 143, 231, 120, 49, 49);
            return result;
        }
        private static void AddLegacyRect(Dictionary<string, Rect> result, bool repacked, string name, int originalX, int originalY, int repackedX, int repackedY, int width = 42, int height = 42)
        { result.Add(name, new Rect(repacked ? repackedX : originalX, repacked ? repackedY : originalY, width, height)); }
        private static Texture2D LegacyComposite(Texture native, Texture2D legacy)
        {
            var before = RenderTexture.active;
            var temporary = RenderTexture.GetTemporary(native.width, native.height, 0);
            var readable = new Texture2D(native.width, native.height, TextureFormat.RGBA32, false);
            Texture2D composite = null;
            try
            {
                Graphics.Blit(native, temporary); RenderTexture.active = temporary;
                readable.ReadPixels(new Rect(0f, 0f, native.width, native.height), 0, 0); readable.Apply(false, false);
                var nativePixels = readable.GetPixels32(); var legacyPixels = legacy.GetPixels32();
                var pixels = new Color32[1024 * 512];
                for (var y = 0; y < 512; y++) Array.Copy(nativePixels, y * 512, pixels, y * 1024, 512);
                // Source PNG coordinates are top-left; Unity pixel arrays are bottom-left.
                for (var y = 0; y < 256; y++) Array.Copy(legacyPixels, y * 512, pixels, (y + 256) * 1024 + 512, 512);
                composite = new Texture2D(1024, 512, TextureFormat.RGBA32, false);
                composite.name = "NewIEMod.Custom.ButtonComposite";
                composite.filterMode = native.filterMode; composite.wrapMode = TextureWrapMode.Clamp;
                composite.SetPixels32(pixels); composite.Apply(false, false);
                clones.Add(composite);
                return composite;
            }
            catch { if (composite) UnityEngine.Object.Destroy(composite); throw; }
            finally { RenderTexture.active = before; RenderTexture.ReleaseTemporary(temporary); UnityEngine.Object.Destroy(readable); }
        }
        private static void ApplyFrame()
        {
            var texture = hudAssets.Frame;
            if (!texture) return;
            frameLeft = hudAssets.Borders.Left;
            frameBottom = hudAssets.Borders.Bottom;
            frameRight = hudAssets.Borders.Right;
            var hud = Find("HUD");
            if (!hud) return;
            var nativeTrim = Find("HUD/Trim");
            var camera = HudCamera;
            if (!camera || !nativeTrim || hud.parent != camera.transform || nativeTrim.parent != hud)
                throw new InvalidOperationException("Native HUD camera and background plane are unavailable.");
            // Match the native background plane. Near-clip placement would cover controls in other UIPanels.
            var hudToCamera = Matrix4x4.TRS(hud.localPosition, hud.localRotation, hud.localScale);
            var trimInCamera = hudToCamera.MultiplyPoint3x4(nativeTrim.localPosition);
            var center = hudToCamera.inverse.MultiplyPoint3x4(new Vector3(0f, 0f, trimInCamera.z));
            var horizontal = hud.InverseTransformVector(camera.transform.right * (camera.orthographicSize * camera.aspect * 2f));
            var vertical = hud.InverseTransformVector(camera.transform.up * (camera.orthographicSize * 2f));
            frame = NGUITools.AddWidget<UITexture>(hud.gameObject);
            frameObject = frame.gameObject;
            frameObject.name = "NewIEMod.Custom.Frame";
            frame.mainTexture = texture;
            frame.color = Color.white;
            frame.pivot = UIWidget.Pivot.Center;
            frame.depth = -20;
            // Relative transforms and vectors avoid translating through the distant startup UI world.
            frame.transform.localPosition = center;
            frame.transform.localScale = new Vector3(Math.Abs(horizontal.x), Math.Abs(vertical.y), 1f);
            SetActive(nativeTrim.gameObject, false);
        }

        public static bool DrawSettings(UISettings settings)
        {
            var changedBefore = GUI.changed;
            GUI.changed = false;
            DrawPresentation(settings);
            if (WatcherSections.Begin("HUD positioning"))
            {
                settings.EnableCustomUI = OptionsGui.Toggle(settings.EnableCustomUI, "Enable HUD customization");
                GUILayout.Label("Positioning can activate stored offsets and artwork. Game and dialogue sizing pause while positioning is enabled.");
                settings.VerticalPartyBar = OptionsGui.Toggle(settings.VerticalPartyBar, "Vertical party portraits");
                settings.HorizontalHud = OptionsGui.Toggle(settings.HorizontalHud, "Alternate HUD button orientation");
                settings.BuffsSideLeft = OptionsGui.Toggle(settings.BuffsSideLeft, "Buff icons to the left of portraits");
                settings.LogButtonsLeft = OptionsGui.Toggle(settings.LogButtonsLeft, "Combat / dialogue log tabs on the left");
                settings.TooltipOffset = OptionsGui.Toggle(settings.TooltipOffset, "Offset the large enemy tooltip for a custom frame");
                DrawPositionTools(settings);
            }
            if (WatcherSections.Begin("Custom artwork"))
            {
                GUILayout.Label(Loc.Get("ui.button-png-path-within-custom"));
                settings.ButtonTexturePath = DrawBufferedPath("buttons", settings.ButtonTexturePath, "Apply button path");
                if (string.IsNullOrEmpty(settings.ButtonTexturePath))
                    settings.UseCustomButtonTexture = false;
                else
                {
                    GUILayout.Label(Loc.Get("ui.custom-sheet-packing-d00f34116b51"));
                    settings.CustomButtonLayout = (ButtonTextureLayout)OptionsGui.SelectionGrid("Custom sheet packing", (int)settings.CustomButtonLayout,
                        new[] { "Current native", "Original legacy", "Repacked legacy" }, 3);
                    settings.UseCustomButtonTexture = OptionsGui.Toggle(settings.UseCustomButtonTexture, "Use custom button texture");
                }
                GUILayout.Label(Loc.Get("ui.frame-png-path-within-custom-blank-uses-the-game-s-frame-i"));
                settings.FramePath = DrawBufferedPath("frame", settings.FramePath, "Apply frame path");
                DrawArtworkPreview(settings);
            }
            if (WatcherSections.Begin("Backers and memorials"))
            {
            GUILayout.Label(Loc.Get("ui.backer-npc-names-b610bb8fb4fc"));
            settings.BackerNames = (BackerNamePolicy)OptionsGui.SelectionGrid("Backer NPC names", (int)settings.BackerNames,
                new[] { "Original", "Fantasy names", "Race only" }, 3);
            settings.DisableBackerDialogs = OptionsGui.Toggle(settings.DisableBackerDialogs, "Disable backer NPC dialogues");
            settings.MinimizeTombstones = OptionsGui.Toggle(settings.MinimizeTombstones, "Minimize tombstone interaction and highlighting");
            GUILayout.Label(Loc.Get("ui.custom-memorial-xml-path-within-custom-blank-uses-game-ent"));
            settings.MemorialEntriesPath = DrawBufferedPath("memorial", settings.MemorialEntriesPath, "Apply memorial path");
            DrawMemorialBrowser(settings);
            PresentationFeatures.DrawBackerBrowser(settings);
            }
            if (WatcherSections.Begin("World presentation"))
            {
            settings.ChangeFogOpacity = OptionsGui.Toggle(settings.ChangeFogOpacity, "Adjust visual fog opacity without changing discovery or line of sight");
            bool fogEnabled=GUI.enabled;
            try
            {
                GUI.enabled=fogEnabled && settings.ChangeFogOpacity;
                GUILayout.Label(Loc.Format("ui.fog-opacity-0", (object)(settings.FogOpacity.ToString("0.00", CultureInfo.InvariantCulture))));
                settings.FogOpacity = OptionsGui.HorizontalSlider("Visual fog opacity", settings.FogOpacity, 0f, 1f);
            }
            finally { GUI.enabled=fogEnabled; }
            settings.HideWeaponEffects = OptionsGui.Toggle(settings.HideWeaponEffects, "Hide special weapon equip glows and effects");
            DrawFogNumber(settings);
            }
            var changed = GUI.changed;
            GUI.changed |= changedBefore;
            return changed;
        }
        private static string DrawBufferedPath(string key, string currentPath, string buttonLabel)
        {
            string committed;
            if (!committedPaths.TryGetValue(key, out committed) || committed != currentPath)
            { committedPaths[key] = currentPath; pendingPaths[key] = currentPath; }
            var changedBefore = GUI.changed;
            pendingPaths[key] = OptionsGui.PathField("Custom UI path: " + key, pendingPaths[key] ?? "");
            GUI.changed = changedBefore;
            if (OptionsGui.Button(buttonLabel)) { GUI.changed = true; return pendingPaths[key].Trim(); }
            return currentPath;
        }
        public static bool LayoutEditorOpen { get { return editorOpen; } }
        public static bool OpenLayoutEditor()
        {
            if (!enabled || !GameState.IsInGameSession || GameState.IsLoading || !InGameHUD.Instance
                || ModMain.Preferences == null || ModMain.Preferences.UI == null)
                return false;
            if (editorOpen) return true;
            var original = ModMain.Preferences.UI.Clone();
            var draft = original.Clone(); draft.EnableCustomUI = true;
            if (!ModMain.ConfigureUI(draft)) return false;
            try
            {
                Tick();
                if (!uiRoot) { if (!ModMain.ConfigureUI(original)) throw new InvalidOperationException("Layout editor cannot restore its opening snapshot."); return false; }
                BeginEditorSession(); editorError = null; editorOriginal = original; editorOpen = true; dragging = false;
                return true;
            }
            catch (Exception opening)
            {
                if (!ModMain.ConfigureUI(original)) throw new AggregateException("Layout editor opening and restoration failed.", opening, new InvalidOperationException("Opening snapshot was refused."));
                throw;
            }
        }
        public static bool CloseLayoutEditor(bool save)
        {
            if (!editorOpen) return false;
            if (save) { if (persistLayout == null) return false; persistLayout(current.Clone()); }
            else if (editorOriginal != null && !ModMain.ConfigureUI(editorOriginal)) return false;
            EndEditorSession(save); editorOpen = false; dragging = false; editorOriginal = null;
            return true;
        }
        public static bool ResetLayoutEditorToDefault()
        {
            if (!editorOpen) return false;
            return ResetEditorLayout();
        }

        internal static void DrawOverlay()
        {
            DrawInspectionCard();
            if (!enabled || !current.EnableCustomUI || !uiRoot || !InGameHUD.Instance || !InGameHUD.Instance.ShowHUD) return;
            if (frame && InGameHUD.Instance)
            {
                var left = frameLeft * (float)Screen.width / frame.mainTexture.width;
                var right = frameRight * (float)Screen.width / frame.mainTexture.width;
                var bottom = frameBottom * (float)Screen.height / frame.mainTexture.height;
                if (left > 0) InGameHUD.BlockClicksInRect(new Rect(0f, 0f, left, Screen.height));
                if (right > 0) InGameHUD.BlockClicksInRect(new Rect(Screen.width - right, 0f, right, Screen.height));
                if (bottom > 0) InGameHUD.BlockClicksInRect(new Rect(0f, Screen.height - bottom, Screen.width, bottom));
            }
            var editOffset = current.PositionOffsets[9];
            var button = new Rect(Mathf.Clamp(30f + editOffset.x, 0f, Math.Max(0f, Screen.width - 130f)), Mathf.Clamp(30f - editOffset.y, 0f, Math.Max(0f, Screen.height - 32f)), 130f, 30f);
            if (InGameHUD.Instance) InGameHUD.BlockClicksInRect(button);
            if (GUI.Button(button, Loc.Get("ui.customize-hud")))
            { if (editorOpen) CloseLayoutEditor(false); else OpenLayoutEditor(); }
            if (!editorOpen) return;
            editorRect.x = Mathf.Clamp(editorRect.x, 0f, Math.Max(0f, Screen.width - editorRect.width));
            editorRect.y = Mathf.Clamp(editorRect.y, 0f, Math.Max(0f, Screen.height - editorRect.height));
            InGameHUD.BlockClicksInRect(editorRect);
            editorRect = GUI.Window(19374021, editorRect, DrawEditorWindow, Loc.Get("ui.new-ie-mod-hud-layout"));
            if (editorOpen && guides) DrawGuides();
            if (selectedLayoutElement < paths.Length)
            {
                var target = Find(paths[selectedLayoutElement]);
                var camera = HudCamera;
                if (target && camera)
                {
                    var point = camera.WorldToScreenPoint(target.position);
                    var handle = new Rect(Mathf.Clamp(point.x - 45f, 0f, Math.Max(0f, Screen.width - 90f)), Mathf.Clamp(Screen.height - point.y - 15f, 0f, Math.Max(0f, Screen.height - 30f)), 90f, 30f);
                    InGameHUD.BlockClicksInRect(handle);
                    GUI.Box(handle, Loc.Format("ui.drag-0", (object)(names[selectedLayoutElement])));
                    var e = Event.current;
                    if (e.type == EventType.MouseDown && e.button == 0 && handle.Contains(e.mousePosition)) { dragging = true; dragStart = e.mousePosition; offsetStart = current.PositionOffsets[selectedLayoutElement]; e.Use(); }
                    if (dragging && e.type == EventType.MouseDrag)
                    {
                        var start = camera.ScreenToWorldPoint(new Vector3(dragStart.x, Screen.height - dragStart.y, point.z));
                        var end = camera.ScreenToWorldPoint(new Vector3(e.mousePosition.x, Screen.height - e.mousePosition.y, point.z));
                        var delta = target.parent.InverseTransformVector(end - start);
                        var next = current.Clone(); if (!DragEditor(next,selectedLayoutElement,offsetStart.x+delta.x,offsetStart.y+delta.y)) { e.Use(); return; }
                        Apply(next, true); e.Use();
                    }
                    if (dragging && e.type == EventType.MouseUp) { dragging = false; e.Use(); }
                }
            }
            else
            {
                var handle = new Rect(button.x, Mathf.Clamp(button.y + 34f, 0f, Math.Max(0f, Screen.height - 30f)), 130f, 30f);
                InGameHUD.BlockClicksInRect(handle);
                GUI.Box(handle, Loc.Get("ui.drag-customize-button"));
                var e = Event.current;
                if (e.type == EventType.MouseDown && e.button == 0 && handle.Contains(e.mousePosition)) { dragging = true; dragStart = e.mousePosition; offsetStart = current.PositionOffsets[9]; e.Use(); }
                if (dragging && e.type == EventType.MouseDrag)
                {
                    var delta = e.mousePosition - dragStart;
                    var next = current.Clone(); if (!DragEditor(next,9,offsetStart.x+delta.x,offsetStart.y+-delta.y)) { e.Use(); return; }
                    Apply(next, true); e.Use();
                }
                if (dragging && e.type == EventType.MouseUp) { dragging = false; e.Use(); }
            }
        }
        private static void NudgeSelected(int x, int y)
        {
            MoveEditor(x,y,positionStep);
        }
        private static void DrawEditorWindow(int id)
        {
            selectedLayoutElement = GUILayout.SelectionGrid(selectedLayoutElement, names, 2);
            EditorTools();
            var offset = current.PositionOffsets[selectedLayoutElement];
            GUILayout.Label("Offset   X " + offset.x.ToString("0.#") + "   Y " + offset.y.ToString("0.#"));
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Left")) NudgeSelected(-1, 0);
            if (GUILayout.Button("Right")) NudgeSelected(1, 0);
            if (GUILayout.Button("Up")) NudgeSelected(0, 1);
            if (GUILayout.Button("Down")) NudgeSelected(0, -1);
            GUILayout.EndHorizontal();
            GUILayout.Label("Save layout keeps HUD settings only. Cancel restores this session.");
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(Loc.Get("ui.save-layout")))
            {
                try { if (!CloseLayoutEditor(true)) editorError = "Could not save. Retry or cancel."; }
                catch (Exception error)
                {
                    editorError = "Could not save. Check Settings.xml, retry or cancel.";
                    ModMain.FeatureError("HUD preferences", error);
                }
            }
            if (GUILayout.Button(Loc.Get("ui.cancel"))) CloseLayoutEditor(false);
            if (GUILayout.Button(Loc.Get("ui.reset-ui-to-defaults"))) ResetLayoutEditorToDefault();
            GUILayout.EndHorizontal();
            if (editorError != null) GUILayout.Label(editorError);
            GUI.DragWindow(new Rect(0f, 0f, editorRect.width, 22f));
        }
        private static void Set(OwnedPatchSet set, bool active) { if (active) set.Enable(); else set.Disable(); }
        private static MethodInfo Patch(string name) { return typeof(UIFeatures).GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic); }
        private static MethodInfo Target(Type type, string name, int token, Type result, params Type[] args)
        {
            var method = type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly, null, args, null);
            if (method == null || !Compatibility.IsSupportedModule(method.Module)
                || method.MetadataToken != Compatibility.RuntimeToken(method.Module, token)
                || method.ReturnType != result || method.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported UI target: " + type.Name + "." + name);
            return method;
        }
    }
    internal sealed class NewIEModUIHost : MonoBehaviour
    {
        private void OnGUI() { try { Loc.Draw(UIFeatures.DrawOverlay); } catch (Exception error) { ModMain.FeatureError("HUD layout editor", error); } }
        private void LateUpdate()
        {
#if BEPINEX
            try { PartyHud.Update(); }
            catch (Exception error) { PartyHud.Restore(); ModMain.FeatureError("expanded party HUD", error); }
#endif
            try { UIFeatures.RefreshFrameVisibility(); UIFeatures.RefreshActionTip(); }
            catch (Exception error) { ModMain.FeatureError("HUD frame and tooltip placement", error); }
        }
    }
}
