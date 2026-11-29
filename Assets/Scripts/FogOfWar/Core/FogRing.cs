using System;

namespace Game.FogOfWar.Core
{
    /// <summary>
    /// Where the fog starts and reaches full strength along one vision ray. A blocked ray keeps the
    /// wall's facing surface lit (penetration) and then fades in quickly; an open ray fades in
    /// gently over the last stretch of the vision radius. Both clamp to the radius so a wall right at
    /// the edge blends into the open fade without a seam.
    /// </summary>
    public static class FogRing
    {
        public static void Resolve(bool blocked, float hitDistance, float visionRadius, float wallPenetration,
                                   float edgeFeather, float rangeFeather, out float inner, out float outer)
        {
            float radius = Math.Max(0f, visionRadius);
            float rangeStart = Math.Max(0f, radius - Math.Max(0f, rangeFeather));

            if (!blocked)
            {
                inner = rangeStart;
                outer = radius;
                return;
            }

            float reach = Math.Min(Math.Max(0f, hitDistance) + Math.Max(0f, wallPenetration), radius);
            inner = Math.Min(reach, rangeStart);
            outer = Math.Min(reach + Math.Max(0f, edgeFeather), radius);
        }
    }
}
