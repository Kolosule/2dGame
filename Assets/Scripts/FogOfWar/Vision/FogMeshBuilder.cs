using System.Collections.Generic;
using Game.FogOfWar.Core;
using UnityEngine;
using UnityEngine.Rendering;

namespace Game.FogOfWar.Vision
{
    /// <summary>
    /// Owns the dynamic world-space fog mesh. Call Begin, AddRay once per ray in ascending angle
    /// order, then Commit. Vertex colors carry the fog color and its soft edges; world-anchored UVs
    /// let the material's repeating mist texture modulate the density.
    /// </summary>
    public sealed class FogMeshBuilder
    {
        private readonly List<Vector3> vertices = new List<Vector3>(1024);
        private readonly List<Color32> colors = new List<Color32>(1024);
        private readonly List<Vector2> uvs = new List<Vector2>(1024);
        private readonly List<int> indices = new List<int>(4096);
        private Vector2 uvOffset;
        private float uvScale = 1f;

        public Mesh Mesh { get; }
        public int RayCount => vertices.Count / FogMeshTopology.VerticesPerRay;

        public FogMeshBuilder()
        {
            Mesh = new Mesh { name = "FogOfWar", hideFlags = HideFlags.DontSave };
            Mesh.MarkDynamic();
        }

        /// <summary>
        /// Starts a frame. UVs are world-anchored: uv = (worldPosition + uvOffset) / tileSize, so a
        /// repeating mist texture stays fixed to the map and drifts when uvOffset changes.
        /// </summary>
        public void Begin(Vector2 uvOffset = default, float tileSize = 1f)
        {
            vertices.Clear();
            colors.Clear();
            uvs.Clear();
            this.uvOffset = uvOffset;
            uvScale = 1f / Mathf.Max(0.0001f, tileSize);
        }

        /// <param name="inner">Distance where the fog starts (alpha 0).</param>
        /// <param name="outer">Distance where the fog reaches full strength.</param>
        /// <param name="far">Distance the solid fog extends to; must cover the camera view.</param>
        public void AddRay(Vector2 origin, Vector2 direction, float inner, float outer, float far,
                           float z, Color32 clear, Color32 fog)
        {
            AddVertex(origin + direction * inner, z, clear);
            AddVertex(origin + direction * outer, z, fog);
            AddVertex(origin + direction * far, z, fog);
        }

        public void Commit()
        {
            FogMeshTopology.BuildTriangles(RayCount, indices);
            Mesh.Clear();
            Mesh.indexFormat = vertices.Count > 65000 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            Mesh.SetVertices(vertices);
            Mesh.SetColors(colors);
            Mesh.SetUVs(0, uvs);
            Mesh.SetTriangles(indices, 0, true);
        }

        public void Dispose()
        {
            if (Mesh == null) return;
            if (Application.isPlaying) Object.Destroy(Mesh);
            else Object.DestroyImmediate(Mesh);
        }

        private void AddVertex(Vector2 point, float z, Color32 color)
        {
            vertices.Add(new Vector3(point.x, point.y, z));
            colors.Add(color);
            uvs.Add((point + uvOffset) * uvScale);
        }
    }
}
