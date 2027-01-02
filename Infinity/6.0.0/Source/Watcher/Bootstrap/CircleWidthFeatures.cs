using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NewIEMod.Core;

namespace NewIEMod
{
    public static class CircleWidthFeatures
    {
        public const string Owner = "NewIEMod.Appearance.CircleWidth";
        private sealed class WidthLease
        {
            public float OriginalSelection, OriginalEngagement, Written, WrittenEngagement;
            public WidthLease Clone() { return (WidthLease)MemberwiseClone(); }
        }
        private static readonly Dictionary<InGameHUD, WidthLease> leases = new Dictionary<InGameHUD, WidthLease>();
        private static OwnedPatchSet patches;
        private static float width = 0.03f;
        public static bool Active { get { return patches != null && patches.Active; } }
        public static float Width { get { return width; } }
        public static int OwnedHUDCount { get { return leases.Count; } }

        public static bool IsValidWidth(float value)
        { return !Single.IsNaN(value) && !Single.IsInfinity(value) && value > 0f && value <= 20f; }

        public static void Initialize()
        {
            if (Active || leases.Count != 0) throw new InvalidOperationException("Circle width must be restored before initialization.");
            var target = typeof(InGameHUD).GetMethod("Awake", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly,
                null, Type.EmptyTypes, null);
            if (!Compatibility.IsSupportedModule(typeof(InGameHUD).Module)
                || target == null || target.MetadataToken != Compatibility.RuntimeToken(target.Module, 100666350) || target.ReturnType != typeof(void) || target.GetMethodBody() == null)
                throw new InvalidOperationException("Unsupported native HUD creation target for circle width.");
            patches = new OwnedPatchSet(Owner, new PatchBinding(target,
                postfix: typeof(CircleWidthFeatures).GetMethod("ObserveAwake", BindingFlags.Static | BindingFlags.NonPublic)));
            width = 0.03f;
        }

        public static void Apply(LegacyUtilitySettings options, bool enabled)
        {
            if (options == null) throw new ArgumentNullException("options");
            options.Validate();
            if (patches == null) throw new InvalidOperationException("Circle width has not been initialized.");
            bool requested = enabled && options.CustomCircleWidth;
            bool wasActive = Active;
            float previous = width;
            var priorLeases = leases.ToDictionary(pair => pair.Key, pair => pair.Value.Clone());
            var priorValues = leases.Keys.Where(hud => hud).ToDictionary(hud => hud, hud => new[] { hud.SelectionCircleWidth, hud.EngagedCircleWidth });
            try
            {
                width = options.CircleWidth;
                if (!requested) { patches.Disable(); RestoreAll(); return; }
                patches.Enable();
                if (wasActive && previous != width)
                    foreach (var hud in leases.Keys.ToArray()) if (hud) Write(hud, true);
                Tick();
            }
            catch (Exception transition)
            {
                try
                {
                    width = previous;
                    foreach (var added in leases.Keys.Where(hud => !priorLeases.ContainsKey(hud)).ToArray())
                    {
                        var lease = leases[added];
                        if (added) { if (added.SelectionCircleWidth == lease.Written) added.SelectionCircleWidth = lease.OriginalSelection; if (added.EngagedCircleWidth == lease.WrittenEngagement) added.EngagedCircleWidth = lease.OriginalEngagement; }
                    }
                    leases.Clear();
                    foreach (var pair in priorLeases) if (pair.Key) leases.Add(pair.Key, pair.Value);
                    foreach (var pair in priorValues) if (pair.Key) { pair.Key.SelectionCircleWidth = pair.Value[0]; pair.Key.EngagedCircleWidth = pair.Value[1]; }
                    if (wasActive) patches.Enable(); else patches.Disable();
                }
                catch (Exception rollback) { throw new AggregateException("Circle width transition and restoration failed.", transition, rollback); }
                throw;
            }
        }

        private static void ObserveAwake(InGameHUD __instance)
        {
            try { if (Active && __instance) Write(__instance, false); }
            catch (Exception error) { ModMain.FeatureError("new HUD circle width", error); }
        }

        internal static void RefreshWidths()
        {
            if (Active) foreach (var hud in leases.Keys.ToArray()) if (hud) Write(hud,true);
        }
        public static void Tick()
        {
            foreach (var dead in leases.Keys.Where(hud => !hud).ToArray()) leases.Remove(dead);
            if (Active && InGameHUD.Instance && !leases.ContainsKey(InGameHUD.Instance)) Write(InGameHUD.Instance, false);
        }
        public static void RefreshLoadedWorld() { Tick(); }

        private static void Write(InGameHUD hud, bool update)
        {
            WidthLease lease;
            if (!leases.TryGetValue(hud, out lease))
            {
                lease = new WidthLease { OriginalSelection = hud.SelectionCircleWidth, OriginalEngagement = hud.EngagedCircleWidth };
                leases.Add(hud, lease);
            }
            else if (update)
            {
                // An explicit new selection may supersede a foreign value. Restore that value,
                // rather than an older baseline, if this mod still owns the later write.
                if (hud.SelectionCircleWidth != lease.Written) lease.OriginalSelection = hud.SelectionCircleWidth;
                if (hud.EngagedCircleWidth != lease.WrittenEngagement) lease.OriginalEngagement = hud.EngagedCircleWidth;
            }
            hud.SelectionCircleWidth = width;
            hud.EngagedCircleWidth = lease.WrittenEngagement = WatcherWorldControls.Engagement(width);
            lease.Written = width;
        }

        private static void RestoreAll()
        {
            foreach (var pair in leases)
            {
                if (!pair.Key) continue;
                if (pair.Key.SelectionCircleWidth == pair.Value.Written) pair.Key.SelectionCircleWidth = pair.Value.OriginalSelection;
                if (pair.Key.EngagedCircleWidth == pair.Value.WrittenEngagement) pair.Key.EngagedCircleWidth = pair.Value.OriginalEngagement;
            }
            leases.Clear();
        }
        public static void Shutdown()
        { if (patches != null) patches.Disable(); RestoreAll(); }
    }
}
