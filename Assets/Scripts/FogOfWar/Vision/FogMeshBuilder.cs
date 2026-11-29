using System.Collections.Generic;
using Game.FogOfWar.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.FogOfWar.Vision
{
    /// <summary>
    /// Owns the dynamic world-space fog mesh. Call Begin, AddRay once per ray in ascending angle
    /// order, then Commit. Vertex colors carry the fog alpha, so an unlit vertex-colored sprite
    /// material renders it with no texture or custom shader.
    /// </summary>
    public sealed class FogMeshBuilder
    {
        private readonly List<Vector3> vertices = new List<Vector3>(1024);
        private readonly List<Color32> colors = new List<Color32>(1024);
        private readonly List<int> indices = new List<int>(4096);

        public Mesh Mesh { get; }
        public int RayCount => vertices.Count / FogMeshTopology.VerticesPerRay;

        public FogMeshBuilder()
        {
            Mesh = new Mesh { name = "FogOfWar", hideFlags = HideFlags.DontSave };
            Mesh.MarkDynamic();
        }

        public void Begin()
        {
            vertices.Clear();
            colors.Clear();
        }

        /// <param name="inner">Distance where the fog starts (alpha 0).</param>
        /// <param name="outer">Distance where the fog reaches full strength.</param>
        /// <param name="far">Distance the solid fog extends to; must cover the camera view.</param>
        public void AddRay(Vector2 origin, Vector2 direction, float inner, float outer, float far,
                           float z, Color32 clear, Color32 fog)
        {
            vertices.Add(Point(origin, direction, inner, z));
            vertices.Add(Point(origin, direction, outer, z));
            vertices.Add(Point(origin, direction, far, z));
            colors.Add(clear);
            colors.Add(fog);
            colors.Add(fog);
        }

        public void Commit()
        {
            FogMeshTopology.BuildTriangles(RayCount, indices);
            Mesh.Clear();
            Mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            Mesh.SetVertices(vertices);
            Mesh.SetColors(colors);
            Mesh.SetTriangles(indices, 0, true);
        }

        public void Dispose()
        {
            if (Mesh == null) return;
            if (Application.isPlaying) Object.Destroy(Mesh);
            else Object.DestroyImmediate(Mesh);
        }

        private static Vector3 Point(Vector2 origin, Vector2 direction, float distance, float z)
        {
            Vector2 p = origin + direction * distance;
            return new Vector3(p.x, p.y, z);
        }
    }
}
