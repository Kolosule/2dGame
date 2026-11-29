using System.Collections.Generic;
using UnityEngine;

namespace Game.FogOfWar.Vision
{
    /// <summary>
    /// Allocation-free Physics2D queries for line of sight against occluder colliders (the Ground
    /// layer in Gameplay). A query that starts inside an occluder ignores that collider, so a viewer
    /// clipped into a wall (or a respawn camera gliding through one) still sees out of it.
    /// </summary>
    public sealed class LineOfSightCaster
    {
        private const float StartInsideDistance = 1e-4f;

        private readonly RaycastHit2D[] hits = new RaycastHit2D[16];
        private readonly List<Collider2D> occluders = new List<Collider2D>(64);
        private readonly List<Vector2> pathPoints = new List<Vector2>(64);
        private ContactFilter2D filter;

        public LineOfSightCaster(LayerMask occluderMask)
        {
            filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(occluderMask);
        }

        /// <summary>
        /// Casts toward <paramref name="direction"/> (normalized). Returns true and the distance to
        /// the first occluder surface when blocked; otherwise false and <paramref name="maxDistance"/>.
        /// </summary>
        public bool CastRay(Vector2 origin, Vector2 direction, float maxDistance, out float distance)
        {
            int count = Physics2D.Raycast(origin, direction, filter, hits, maxDistance);
            return NearestBlockingHit(count, maxDistance, out distance);
        }

        public bool HasLineOfSight(Vector2 from, Vector2 to)
        {
            int count = Physics2D.Linecast(from, to, filter, hits);
            return !NearestBlockingHit(count, float.MaxValue, out _);
        }

        /// <summary>
        /// True when any of the target's center, upper or lower sample points is within
        /// <paramref name="radius"/> of the viewer and not occluded.
        /// </summary>
        public bool CanSee(Vector2 origin, float radius, Vector2 targetCenter, float targetHalfHeight)
        {
            float radiusSqr = radius * radius;
            Vector2 up = new Vector2(0f, Mathf.Max(0f, targetHalfHeight) * 0.8f);
            return CanSeePoint(origin, radiusSqr, targetCenter)
                || CanSeePoint(origin, radiusSqr, targetCenter + up)
                || CanSeePoint(origin, radiusSqr, targetCenter - up);
        }

        /// <summary>Angles (radians) from the origin to every occluder corner within the radius.</summary>
        public void GatherCornerAngles(Vector2 origin, float radius, List<float> angles)
        {
            angles.Clear();
            int count = Physics2D.OverlapCircle(origin, radius, filter, occluders);
            float limitSqr = (radius + 1f) * (radius + 1f);

            for (int i = 0; i < count; i++)
            {
                Collider2D occluder = occluders[i];
                if (occluder == null) continue;
                CollectCorners(occluder, pathPoints);

                for (int p = 0; p < pathPoints.Count; p++)
                {
                    Vector2 delta = pathPoints[p] - origin;
                    if (delta.sqrMagnitude > limitSqr || delta.sqrMagnitude < 1e-8f) continue;
                    angles.Add(Mathf.Atan2(delta.y, delta.x));
                }
            }
        }

        private bool CanSeePoint(Vector2 origin, float radiusSqr, Vector2 point)
        {
            return (point - origin).sqrMagnitude <= radiusSqr && HasLineOfSight(origin, point);
        }

        private bool NearestBlockingHit(int count, float maxDistance, out float distance)
        {
            bool blocked = false;
            distance = maxDistance;
            for (int i = 0; i < count; i++)
            {
                float d = hits[i].distance;
                if (d <= StartInsideDistance || d >= distance) continue;
                distance = d;
                blocked = true;
            }
            return blocked;
        }

        /// <summary>World-space corners of an occluder's outline.</summary>
        private void CollectCorners(Collider2D occluder, List<Vector2> points)
        {
            points.Clear();
            Transform t = occluder.transform;

            switch (occluder)
            {
                case BoxCollider2D box:
                {
                    Vector2 half = box.size * 0.5f;
                    Vector2 center = box.offset;
                    points.Add(t.TransformPoint(center + new Vector2(-half.x, -half.y)));
                    points.Add(t.TransformPoint(center + new Vector2(half.x, -half.y)));
                    points.Add(t.TransformPoint(center + new Vector2(half.x, half.y)));
                    points.Add(t.TransformPoint(center + new Vector2(-half.x, half.y)));
                    return;
                }
                case PolygonCollider2D polygon:
                    for (int path = 0; path < polygon.pathCount; path++)
                    {
                        polygon.GetPath(path, localPath);
                        AppendLocal(localPath, polygon.offset, t, points);
                    }
                    return;
                case CompositeCollider2D composite:
                    for (int path = 0; path < composite.pathCount; path++)
                    {
                        composite.GetPath(path, localPath);
                        AppendLocal(localPath, Vector2.zero, t, points);
                    }
                    return;
                case EdgeCollider2D edge:
                    edge.GetPoints(localPath);
                    AppendLocal(localPath, edge.offset, t, points);
                    return;
                default:
                {
                    Bounds b = occluder.bounds;
                    points.Add(new Vector2(b.min.x, b.min.y));
                    points.Add(new Vector2(b.max.x, b.min.y));
                    points.Add(new Vector2(b.max.x, b.max.y));
                    points.Add(new Vector2(b.min.x, b.max.y));
                    return;
                }
            }
        }

        private readonly List<Vector2> localPath = new List<Vector2>(64);

        private static void AppendLocal(List<Vector2> local, Vector2 offset, Transform t, List<Vector2> points)
        {
            for (int i = 0; i < local.Count; i++)
                points.Add(t.TransformPoint(local[i] + offset));
        }
    }
}
