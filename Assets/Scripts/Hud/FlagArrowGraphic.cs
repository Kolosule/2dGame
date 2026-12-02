using UnityEngine;
using UnityEngine.UI;

/// <summary>A right-facing, sprite-independent arrow whose fill is the owning flag's color.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class FlagArrowGraphic : MaskableGraphic
{
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        AddArrow(mesh, 1f, HudStyle.FlagArrowOutline);
        AddArrow(mesh, 0.72f, color);
    }

    private void AddArrow(VertexHelper mesh, float scale, Color tint)
    {
        Rect rect = GetPixelAdjustedRect();
        Vector2 size = rect.size * scale;
        Vector2 center = rect.center;
        int start = mesh.currentVertCount;
        AddVertex(mesh, center, size, -0.5f, -0.2f, tint);
        AddVertex(mesh, center, size, 0f, -0.2f, tint);
        AddVertex(mesh, center, size, 0f, -0.5f, tint);
        AddVertex(mesh, center, size, 0.5f, 0f, tint);
        AddVertex(mesh, center, size, 0f, 0.5f, tint);
        AddVertex(mesh, center, size, 0f, 0.2f, tint);
        AddVertex(mesh, center, size, -0.5f, 0.2f, tint);
        mesh.AddTriangle(start, start + 5, start + 1);
        mesh.AddTriangle(start, start + 6, start + 5);
        mesh.AddTriangle(start + 2, start + 4, start + 3);
    }

    private static void AddVertex(VertexHelper mesh, Vector2 center, Vector2 size,
        float x, float y, Color tint)
    {
        mesh.AddVert(center + Vector2.Scale(size, new Vector2(x, y)), tint, Vector2.zero);
    }
}
