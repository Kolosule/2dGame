using System.Collections.Generic;
using Game.FogOfWar.Core;
using Game.FogOfWar.Vision;
using NUnit.Framework;
using UnityEngine;

public class LineOfSightCasterTests
{
    private readonly List<GameObject> created = new List<GameObject>();
    private LineOfSightCaster caster;
    private int ground;

    [SetUp]
    public void SetUp()
    {
        ground = LayerMask.NameToLayer("Ground");
        Assert.GreaterOrEqual(ground, 0, "Gameplay occluders use the Ground layer.");
        caster = new LineOfSightCaster(1 << ground);
        // A wall 1 wide and 4 tall, centered at (5, 0): spans x 4.5..5.5, y -2..2.
        Box("Wall", new Vector2(5f, 0f), new Vector2(1f, 4f), ground);
    }

    [TearDown]
    public void TearDown()
    {
        foreach (GameObject go in created) Object.DestroyImmediate(go);
        created.Clear();
        Physics2D.SyncTransforms();
    }

    [Test]
    public void RayStopsAtTheFirstWallSurface()
    {
        Assert.IsTrue(caster.CastRay(Vector2.zero, Vector2.right, 20f, out float distance));
        Assert.AreEqual(4.5f, distance, 0.01f);
    }

    [Test]
    public void OpenRayReachesTheVisionRadius()
    {
        Assert.IsFalse(caster.CastRay(Vector2.zero, Vector2.up, 20f, out float distance));
        Assert.AreEqual(20f, distance);
    }

    [Test]
    public void OnlyOccluderLayersBlockSight()
    {
        Box("Default-layer crate", new Vector2(0f, 3f), new Vector2(2f, 1f), 0);
        GameObject trigger = Box("Ground trigger", new Vector2(-3f, 0f), new Vector2(1f, 4f), ground);
        trigger.GetComponent<BoxCollider2D>().isTrigger = true;
        Physics2D.SyncTransforms();

        Assert.IsFalse(caster.CastRay(Vector2.zero, Vector2.up, 20f, out _));
        Assert.IsFalse(caster.CastRay(Vector2.zero, Vector2.left, 20f, out _));
    }

    [Test]
    public void ViewerInsideAnOccluderStillSeesOutOfIt()
    {
        Box("Far wall", new Vector2(12f, 0f), new Vector2(1f, 4f), ground);
        Physics2D.SyncTransforms();

        Assert.IsTrue(caster.CastRay(new Vector2(5f, 0f), Vector2.right, 20f, out float distance));
        Assert.AreEqual(6.5f, distance, 0.01f, "The wall the viewer is inside is ignored; the next one blocks.");
        Assert.IsTrue(caster.HasLineOfSight(new Vector2(5f, 0f), new Vector2(8f, 0f)));
    }

    [Test]
    public void LineOfSightIsBlockedOnlyThroughWalls()
    {
        Assert.IsFalse(caster.HasLineOfSight(Vector2.zero, new Vector2(10f, 0f)));
        Assert.IsTrue(caster.HasLineOfSight(Vector2.zero, new Vector2(10f, 5f)));
        Assert.IsTrue(caster.HasLineOfSight(Vector2.zero, new Vector2(-10f, 0f)));
    }

    [Test]
    public void TargetBehindTheWallIsHiddenAndInTheOpenIsVisible()
    {
        Assert.IsFalse(caster.CanSee(Vector2.zero, 20f, new Vector2(10f, 0f), 0.5f));
        Assert.IsTrue(caster.CanSee(Vector2.zero, 20f, new Vector2(-10f, 0f), 0.5f));
    }

    [Test]
    public void TargetBeyondTheVisionRadiusIsHidden()
    {
        Assert.IsFalse(caster.CanSee(Vector2.zero, 20f, new Vector2(-25f, 0f), 0.5f));
        Assert.IsTrue(caster.CanSee(Vector2.zero, 20f, new Vector2(-19.5f, 0f), 0.5f));
    }

    [Test]
    public void TallTargetPeekingOverTheWallIsVisible()
    {
        // Center is blocked, but the top sample (center + 0.8 * halfHeight) clears the wall's top.
        Assert.IsFalse(caster.CanSee(Vector2.zero, 20f, new Vector2(10f, 3.5f), 0f));
        Assert.IsTrue(caster.CanSee(Vector2.zero, 20f, new Vector2(10f, 3.5f), 2.5f));
    }

    [Test]
    public void CornerAnglesPointAtEveryWallCornerInRange()
    {
        Box("Out of range", new Vector2(60f, 0f), new Vector2(1f, 1f), ground);
        Physics2D.SyncTransforms();
        var angles = new List<float>();
        caster.GatherCornerAngles(Vector2.zero, 20f, angles);

        Assert.AreEqual(4, angles.Count);
        foreach (Vector2 corner in new[] { new Vector2(4.5f, -2f), new Vector2(5.5f, -2f), new Vector2(5.5f, 2f), new Vector2(4.5f, 2f) })
            Assert.That(angles, Has.Some.EqualTo(Mathf.Atan2(corner.y, corner.x)).Within(1e-4f));
    }

    [Test]
    public void FogMeshPlacesEachRaysInnerOuterAndFarVertices()
    {
        var builder = new FogMeshBuilder();
        try
        {
            var clear = new Color32(0, 0, 0, 0);
            var fog = new Color32(5, 6, 7, 200);
            Vector2 origin = new Vector2(1f, 2f);
            Vector2[] directions = { Vector2.right, Vector2.up, Vector2.left, Vector2.down };
            builder.Begin(new Vector2(3f, 0f), 4f);
            foreach (Vector2 direction in directions)
                builder.AddRay(origin, direction, 3f, 4f, 30f, 0f, clear, fog);
            builder.Commit();

            Mesh mesh = builder.Mesh;
            Assert.AreEqual(4 * FogMeshTopology.VerticesPerRay, mesh.vertexCount);
            Assert.AreEqual(4 * FogMeshTopology.IndicesPerRay, mesh.triangles.Length);
            Assert.AreEqual(new Vector3(4f, 2f, 0f), mesh.vertices[0]);
            Assert.AreEqual(new Vector3(5f, 2f, 0f), mesh.vertices[1]);
            Assert.AreEqual(new Vector3(31f, 2f, 0f), mesh.vertices[2]);
            Assert.AreEqual(0, mesh.colors32[0].a);
            Assert.AreEqual(200, mesh.colors32[1].a);
            Assert.AreEqual(200, mesh.colors32[2].a);
            // World-anchored mist UVs: (position + offset) / tile size.
            Assert.AreEqual(new Vector2(7f / 4f, 0.5f), mesh.uv[0]);
            Assert.AreEqual(new Vector2(34f / 4f, 0.5f), mesh.uv[2]);
        }
        finally
        {
            builder.Dispose();
        }
    }

    [Test]
    public void MistTextureRepeatsSoTheWorldMappedPatternTiles()
    {
        Texture2D texture = FogNoiseTexture.Create(16, 2, 2, 7, 0.5f);
        try
        {
            Assert.AreEqual(TextureWrapMode.Repeat, texture.wrapModeU);
            Assert.AreEqual(TextureWrapMode.Repeat, texture.wrapModeV);
        }
        finally
        {
            Object.DestroyImmediate(texture);
        }
    }

    private GameObject Box(string name, Vector2 center, Vector2 size, int layer)
    {
        var go = new GameObject(name) { layer = layer };
        go.transform.position = center;
        go.AddComponent<BoxCollider2D>().size = size;
        created.Add(go);
        Physics2D.SyncTransforms();
        return go;
    }
}
