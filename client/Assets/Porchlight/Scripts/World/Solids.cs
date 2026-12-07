using System.Collections.Generic;
using Porchlight.Protocol;
using UnityEngine;

namespace Porchlight.Client.World
{
    /// <summary>
    /// Keeps a character out of the solid things on the ground (houses,
    /// mailboxes, lamps, shops), which the server lists in Welcome. Walking
    /// into one slides along it. The server does the same with every move
    /// (server/internal/sim/collision.go); keep the two in step, or the
    /// server will refuse moves and snap the player back.
    /// </summary>
    public static class Solids
    {
        /// <summary>Moves a character at <paramref name="p"/> to the nearest point clear of every obstacle.</summary>
        public static Vector3 Resolve(IReadOnlyList<Obstacle> obstacles, float radius, Vector3 p)
        {
            if (obstacles == null || obstacles.Count == 0) return p;
            var at = new Vector2(p.x, p.z);
            // A few passes settle a point wedged between two obstacles.
            for (var pass = 0; pass < 4; pass++)
            {
                var moved = false;
                foreach (var o in obstacles)
                {
                    if (Push(o, at, radius, out var to) > 1e-6f)
                    {
                        at = to;
                        moved = true;
                    }
                }
                if (!moved) break;
            }
            return new Vector3(at.x, p.y, at.y);
        }

        /// <summary>
        /// How far a character of <paramref name="radius"/> at <paramref name="p"/>
        /// overlaps <paramref name="o"/> (zero or less when clear), and the
        /// nearest point where it doesn't.
        /// </summary>
        static float Push(Obstacle o, Vector2 p, float radius, out Vector2 to)
        {
            var c = new Vector2(o.X, o.Z);
            var d = p - c;
            to = p;
            if (o.Radius > 0f)
            {
                var need = o.Radius + radius;
                var dist = d.magnitude;
                if (dist >= need) return need - dist;
                var dir = dist < 1e-6f ? Vector2.right : d / dist;
                to = c + dir * need;
                return need - dist;
            }

            // In the box's own axes: across it, and along its heading.
            var h = o.Heading * Mathf.Deg2Rad;
            var fwd = new Vector2(Mathf.Sin(h), Mathf.Cos(h));
            var right = new Vector2(fwd.y, -fwd.x);
            var local = new Vector2(Vector2.Dot(d, right), Vector2.Dot(d, fwd));
            var q = new Vector2(Mathf.Clamp(local.x, -o.HalfWidth, o.HalfWidth), Mathf.Clamp(local.y, -o.HalfDepth, o.HalfDepth));
            var e = local - q;
            var edge = e.magnitude;
            Vector2 moved;
            float depth;
            if (edge > 0f)
            {
                if (edge >= radius) return radius - edge;
                moved = q + e / edge * radius;
                depth = radius - edge;
            }
            else
            {
                // Inside: out through the nearest side.
                var px = o.HalfWidth - Mathf.Abs(local.x);
                var pz = o.HalfDepth - Mathf.Abs(local.y);
                if (px < pz)
                {
                    moved = new Vector2(Sign(local.x) * (o.HalfWidth + radius), local.y);
                    depth = px + radius;
                }
                else
                {
                    moved = new Vector2(local.x, Sign(local.y) * (o.HalfDepth + radius));
                    depth = pz + radius;
                }
            }
            to = c + right * moved.x + fwd * moved.y;
            return depth;
        }

        static float Sign(float v) => v < 0f ? -1f : 1f;
    }
}
