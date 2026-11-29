using System;
using System.Collections.Generic;

namespace Game.FogOfWar.Core
{
    /// <summary>
    /// Builds the sorted ray-angle set for one visibility polygon: an even ring (bounds the gap
    /// between rays, so the fog arc and range edge stay round) plus a ray just before, at and just
    /// after every occluder corner (so shadow edges are exact instead of jagged).
    /// </summary>
    public static class VisionAngles
    {
        public const float FullTurn = (float)(2.0 * Math.PI);

        /// <summary>Wraps any angle in radians into [0, FullTurn).</summary>
        public static float Normalize(float radians)
        {
            float wrapped = radians % FullTurn;
            if (wrapped < 0f) wrapped += FullTurn;
            return wrapped >= FullTurn ? 0f : wrapped;
        }

        /// <summary>
        /// Fills <paramref name="result"/> with ascending angles in [0, FullTurn), merging any two
        /// closer than <paramref name="minSeparation"/> (including across the 0/FullTurn seam).
        /// </summary>
        public static void Build(List<float> result, int uniformCount, IReadOnlyList<float> cornerAngles,
                                 float cornerOffset, float minSeparation)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            if (uniformCount < 3) throw new ArgumentOutOfRangeException(nameof(uniformCount));

            result.Clear();
            for (int i = 0; i < uniformCount; i++)
                result.Add(FullTurn * i / uniformCount);

            if (cornerAngles != null)
            {
                for (int i = 0; i < cornerAngles.Count; i++)
                {
                    float corner = cornerAngles[i];
                    result.Add(Normalize(corner - cornerOffset));
                    result.Add(Normalize(corner));
                    result.Add(Normalize(corner + cornerOffset));
                }
            }

            result.Sort();

            int kept = 0;
            for (int read = 0; read < result.Count; read++)
            {
                if (kept > 0 && result[read] - result[kept - 1] < minSeparation) continue;
                result[kept++] = result[read];
            }
            while (kept > 1 && result[0] + FullTurn - result[kept - 1] < minSeparation) kept--;
            result.RemoveRange(kept, result.Count - kept);
        }
    }
}
