#if BEPINEX
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace NewIEMod
{
    internal static partial class WatcherGameplay
    {
        // A conservative XZ envelope around each known trap polygon. A near
        // miss may also be refused. Unknown traps are never queried for shape.
        internal struct TrapBox
        {
            internal float Left, Right, Bottom, Top;

            private static bool Finite(float value)
            {
                return !Single.IsNaN(value) && !Single.IsInfinity(value);
            }

            private static bool Inside(float a, float b, double min, double max, ref double near, ref double far)
            {
                double delta = (double)b - a;
                if (delta == 0) return a >= min && a <= max;
                double start = (min - a) / delta, end = (max - a) / delta;
                near = Math.Max(near, Math.Min(start, end));
                far = Math.Min(far, Math.Max(start, end));
                return near <= far;
            }

            internal bool Allows(Vector3 start, Vector3 end, float radius)
            {
                if (!Finite(start.x) || !Finite(start.z) || !Finite(end.x) || !Finite(end.z) ||
                    !Finite(radius) || radius < 0 || !Finite(Left) || !Finite(Right) ||
                    !Finite(Bottom) || !Finite(Top) || Right <= Left || Top <= Bottom) return false;
                double near = 0, far = 1;
                return !Inside(start.x, end.x, (double)Left - radius, (double)Right + radius, ref near, ref far) ||
                    !Inside(start.z, end.z, (double)Bottom - radius, (double)Top + radius, ref near, ref far);
            }

            internal static bool FromVertices(List<Vector3> vertices, Vector3 offset, out TrapBox box)
            {
                box = new TrapBox { Left = Single.PositiveInfinity, Bottom = Single.PositiveInfinity,
                    Right = Single.NegativeInfinity, Top = Single.NegativeInfinity };
                if (vertices == null || vertices.Count < 3 || vertices.Count > 4096) return false;
                foreach (var vertex in vertices)
                {
                    float x = offset.x + vertex.x, z = offset.z + vertex.z;
                    if (!Finite(x) || !Finite(z)) return false;
                    box.Left = Math.Min(box.Left, x);
                    box.Right = Math.Max(box.Right, x);
                    box.Bottom = Math.Min(box.Bottom, z);
                    box.Top = Math.Max(box.Top, z);
                }
                return box.Right > box.Left && box.Top > box.Bottom;
            }
        }

        internal static bool CheckWalk(out List<TrapBox> known)
        {
            known = null;
            if (!rules.Cautious) return true;
            if (!InRun() || GameState.InCombat) return false;
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (!scene.IsValid() || !scene.isLoaded) return false;
            var active = PE_Collider2D.activeCollider2Ds;
            if (active == null || active.Count > 16384) return false;
            var traps = new List<Trap>();
            foreach (var collider in active)
            {
                if (!collider || !collider.isActiveAndEnabled || collider.gameObject.scene != scene) continue;
                traps.Clear();
                collider.GetComponents(traps);
                foreach (var trap in traps)
                {
                    if (!trap || !trap.isActiveAndEnabled || !trap.Visible || trap.Disarmed) continue;
                    TrapBox box;
                    if (!TrapBox.FromVertices(collider.VertList, collider.transform.position, out box)) return false;
                    if (known == null) known = new List<TrapBox>();
                    if (known.Count >= 256) return false;
                    known.Add(box);
                    break;
                }
            }
            return true;
        }

        internal static bool PathClear(List<TrapBox> known, NavMeshPath route, Vector3 start, Vector3 end, float radius)
        {
            if (known == null) return true;
            var corners = route == null ? null : route.corners;
            if (corners == null || corners.Length == 0 || corners.Length > 512) return false;
            foreach (var trap in known)
            {
                var previous = start;
                foreach (var corner in corners)
                {
                    if (!trap.Allows(previous, corner, radius)) return false;
                    previous = corner;
                }
                if (!trap.Allows(previous, end, radius)) return false;
            }
            return true;
        }
    }
}
#endif
