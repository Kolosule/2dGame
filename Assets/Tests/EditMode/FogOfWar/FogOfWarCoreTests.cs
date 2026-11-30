using System.Collections.Generic;
using Game.FogOfWar.Core;
using NUnit.Framework;

public class FogOfWarCoreTests
{
    private const float Turn = VisionAngles.FullTurn;

    [Test]
    public void UniformRingIsEvenAndSorted()
    {
        var angles = new List<float>();
        VisionAngles.Build(angles, 8, null, 0.001f, 1e-5f);

        Assert.AreEqual(8, angles.Count);
        for (int i = 0; i < angles.Count; i++)
            Assert.AreEqual(Turn * i / 8f, angles[i], 1e-5f);
    }

    [Test]
    public void EachCornerAddsRaysJustBeforeAtAndJustAfterIt()
    {
        var angles = new List<float>();
        VisionAngles.Build(angles, 4, new[] { 0.3f, -0.1f }, 0.001f, 1e-5f);

        foreach (float expected in new[] { 0.299f, 0.3f, 0.301f, Turn - 0.101f, Turn - 0.1f, Turn - 0.099f })
            Assert.That(angles, Has.Some.EqualTo(expected).Within(1e-5f));
        Assert.AreEqual(4 + 6, angles.Count);
        AssertAscendingInRange(angles);
    }

    [Test]
    public void NearDuplicatesMergeIncludingAcrossTheSeam()
    {
        var angles = new List<float>();
        // The corner at 0 coincides with the first uniform ray; its "before" ray lands at Turn - offset,
        // which is within minSeparation of 0 across the seam and must be merged.
        VisionAngles.Build(angles, 4, new[] { 0f }, 0.00001f, 0.0001f);

        Assert.AreEqual(4, angles.Count);
        Assert.AreEqual(0f, angles[0], 1e-6f);
        AssertAscendingInRange(angles);
    }

    [TestCase(-0.5f)]
    [TestCase(7f)]
    [TestCase(-13f)]
    public void NormalizeWrapsIntoOneTurn(float angle)
    {
        float wrapped = VisionAngles.Normalize(angle);
        Assert.That(wrapped, Is.GreaterThanOrEqualTo(0f).And.LessThan(Turn));
        Assert.AreEqual(0f, System.Math.IEEERemainder(wrapped - angle, Turn), 1e-4f);
    }

    [Test]
    public void OpenRayFadesOverTheEndOfTheVisionRadius()
    {
        FogRing.Resolve(false, 0f, 20f, 0.35f, 0.6f, 3f, out float inner, out float outer);
        Assert.AreEqual(17f, inner, 1e-5f);
        Assert.AreEqual(20f, outer, 1e-5f);
    }

    [Test]
    public void BlockedRayKeepsTheWallFaceLitThenFadesQuickly()
    {
        FogRing.Resolve(true, 4f, 20f, 0.35f, 0.6f, 3f, out float inner, out float outer);
        Assert.AreEqual(4.35f, inner, 1e-5f);
        Assert.AreEqual(4.95f, outer, 1e-5f);
    }

    [Test]
    public void WallAtTheVisionEdgeMatchesAnOpenRay()
    {
        FogRing.Resolve(true, 19.9f, 20f, 0.35f, 0.6f, 3f, out float inner, out float outer);
        FogRing.Resolve(false, 0f, 20f, 0.35f, 0.6f, 3f, out float openInner, out float openOuter);
        Assert.AreEqual(openInner, inner, 1e-5f);
        Assert.AreEqual(openOuter, outer, 1e-5f);
    }

    [Test]
    public void FogNeverStartsAfterItIsFull()
    {
        for (float hit = 0f; hit <= 25f; hit += 0.25f)
        {
            FogRing.Resolve(true, hit, 20f, 0.35f, 0.6f, 3f, out float inner, out float outer);
            Assert.That(inner, Is.LessThanOrEqualTo(outer), "hit " + hit);
            Assert.That(outer, Is.LessThanOrEqualTo(20f), "hit " + hit);
        }
    }

    [TestCase(FogTargetKind.Player, 1, 1, false, false, true, TestName = "Teammate player")]
    [TestCase(FogTargetKind.Player, 1, 2, false, false, false, TestName = "Enemy player")]
    [TestCase(FogTargetKind.Player, 1, 2, false, true, true, TestName = "Enemy flag carrier")]
    [TestCase(FogTargetKind.Player, 0, 0, false, false, false, TestName = "Viewer team not replicated")]
    [TestCase(FogTargetKind.Player, 1, 1, true, false, true, TestName = "Viewer's own player")]
    [TestCase(FogTargetKind.AiEnemy, 1, 3, false, false, false, TestName = "Hostile AI")]
    [TestCase(FogTargetKind.AiEnemy, 1, 1, false, false, true, TestName = "Allied AI")]
    [TestCase(FogTargetKind.Projectile, 2, 2, false, false, true, TestName = "Teammate projectile")]
    [TestCase(FogTargetKind.Projectile, 2, 1, false, false, false, TestName = "Enemy projectile")]
    [TestCase(FogTargetKind.Projectile, 2, 2, true, false, true, TestName = "Own projectile")]
    [TestCase(FogTargetKind.Coin, 1, 0, false, false, false, TestName = "Coin")]
    [TestCase(FogTargetKind.Coin, 1, 0, false, true, false, TestName = "Coin ignores carrier flag")]
    public void AlwaysVisibleRules(FogTargetKind kind, int viewerTeam, int targetTeam, bool owned,
                                   bool carrying, bool expected)
    {
        Assert.AreEqual(expected, FogTargetRules.AlwaysVisible(kind, viewerTeam, targetTeam, owned, carrying));
        Assert.IsTrue(FogTargetRules.IsVisible(kind, viewerTeam, targetTeam, owned, carrying, true));
        Assert.AreEqual(expected, FogTargetRules.IsVisible(kind, viewerTeam, targetTeam, owned, carrying, false));
    }

    [Test]
    public void NeverSeenTargetStartsHidden()
    {
        var latch = new RevealLatch();
        Assert.IsFalse(latch.Evaluate(false, 0f, 0.15f));
        Assert.IsFalse(latch.Evaluate(false, 5f, 0.15f));
    }

    [Test]
    public void SeenTargetLingersThenHides()
    {
        var latch = new RevealLatch();
        Assert.IsTrue(latch.Evaluate(true, 1f, 0.15f));
        Assert.IsTrue(latch.Evaluate(false, 1.1f, 0.15f));
        Assert.IsFalse(latch.Evaluate(false, 1.2f, 0.15f));
        Assert.IsTrue(latch.Evaluate(true, 2f, 0.15f));

        latch.Reset();
        Assert.IsFalse(latch.Evaluate(false, 2.01f, 0.15f));
    }

    [Test]
    public void MeshTopologyCoversEveryWedgeAndWrapsToTheFirstRay()
    {
        var indices = new List<int>();
        FogMeshTopology.BuildTriangles(5, indices);

        Assert.AreEqual(5 * FogMeshTopology.IndicesPerRay, indices.Count);
        Assert.That(indices, Is.All.InRange(0, 5 * FogMeshTopology.VerticesPerRay - 1));

        // Last wedge (ray 4 -> ray 0) starts with ray 4's inner/outer and ends on ray 0's.
        int last = 4 * FogMeshTopology.IndicesPerRay;
        CollectionAssert.AreEqual(new[] { 12, 13, 1, 12, 1, 0, 13, 14, 2, 13, 2, 1 },
                                  indices.GetRange(last, FogMeshTopology.IndicesPerRay));
    }

    [Test]
    public void TooFewRaysProduceNoTriangles()
    {
        var indices = new List<int> { 1, 2, 3 };
        FogMeshTopology.BuildTriangles(2, indices);
        Assert.IsEmpty(indices);
    }

    [Test]
    public void MistNoiseTilesSeamlesslyAndStaysInRange()
    {
        float min = 1f, max = 0f;
        for (int i = 0; i < 32; i++)
        {
            float u = i / 32f, v = (i * 7 % 32) / 32f;
            float n = FogNoise.Sample(u, v, 4, 4, 1337);
            min = System.Math.Min(min, n);
            max = System.Math.Max(max, n);
            Assert.That(n, Is.InRange(0f, 1f));
            Assert.AreEqual(n, FogNoise.Sample(u + 1f, v, 4, 4, 1337), 1e-4f, "u wraps");
            Assert.AreEqual(n, FogNoise.Sample(u, v - 1f, 4, 4, 1337), 1e-4f, "v wraps");
            Assert.AreEqual(n, FogNoise.Sample(u, v, 4, 4, 1337), "deterministic");
        }
        Assert.Greater(max - min, 0.2f, "The mist must not be flat.");
    }

    [TestCase(0f)]
    [TestCase(0.55f)]
    [TestCase(1f)]
    public void MistDensityStaysBetweenThinAndFull(float strength)
    {
        float previous = -1f;
        for (float noise = 0f; noise <= 1f; noise += 0.05f)
        {
            float density = FogNoise.Density(noise, strength);
            Assert.That(density, Is.InRange(1f - strength - 1e-5f, 1f + 1e-5f));
            Assert.That(density, Is.GreaterThanOrEqualTo(previous), "Thicker noise never thins the mist.");
            previous = density;
        }
        Assert.AreEqual(1f, FogNoise.Density(0.5f, 0f), 1e-5f);
    }

    private static void AssertAscendingInRange(List<float> angles)
    {
        for (int i = 0; i < angles.Count; i++)
        {
            Assert.That(angles[i], Is.GreaterThanOrEqualTo(0f).And.LessThan(Turn));
            if (i > 0) Assert.Greater(angles[i], angles[i - 1]);
        }
    }
}
