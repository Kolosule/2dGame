using System;
using System.Collections.Generic;

namespace Game.FogOfWar.Core
{
    /// <summary>
    /// Index layout of the fog mesh. Each ray owns three vertices: Inner (fog alpha 0), Outer (full
    /// fog) and Far (full fog, beyond the screen). Between each ray and the next (wrapping) two
    /// quads are emitted: the Inner-Outer feather band and the Outer-Far solid band. The visibility
    /// polygon is star-shaped around the viewer, so these wedges cover exactly the fogged area.
    /// </summary>
    public static class FogMeshTopology
    {
        public const int VerticesPerRay = 3;
        public const int IndicesPerRay = 12;
        public const int Inner = 0;
        public const int Outer = 1;
        public const int Far = 2;

        public static void BuildTriangles(int rayCount, List<int> indices)
        {
            if (indices == null) throw new ArgumentNullException(nameof(indices));
            indices.Clear();
            if (rayCount < 3) return;

            for (int ray = 0; ray < rayCount; ray++)
            {
                int a = ray * VerticesPerRay;
                int b = ((ray + 1) % rayCount) * VerticesPerRay;

                indices.Add(a + Inner); indices.Add(a + Outer); indices.Add(b + Outer);
                indices.Add(a + Inner); indices.Add(b + Outer); indices.Add(b + Inner);

                indices.Add(a + Outer); indices.Add(a + Far); indices.Add(b + Far);
                indices.Add(a + Outer); indices.Add(b + Far); indices.Add(b + Outer);
            }
        }
    }
}
