using NUnit.Framework;
using Game.Hud.Core;

public class AuraIntensityTests
{
    [TestCase(-1, 0f)]
    [TestCase(0, 0f)]
    [TestCase(1, 0.0102f)]
    [TestCase(10, 0.12f)]
    [TestCase(25, 0.375f)]
    [TestCase(40, 0.72f)]
    [TestCase(50, 1f)]
    [TestCase(100, 1f)]
    [TestCase(int.MaxValue, 1f)]
    public void ValueUsesBlendedGrowthAndSaturatesAtFifty(int value, float expected)
    {
        Assert.AreEqual(expected, AuraIntensity.Resolve(value, 50), 0.00001f);
    }

    [Test]
    public void EveryValueIncreasesSmoothlyIncludingFormerTierBoundaries()
    {
        for (int value = 1; value <= 50; value++)
        {
            float previous = AuraIntensity.Resolve(value - 1, 50);
            float current = AuraIntensity.Resolve(value, 50);
            Assert.Greater(current, previous, "Value " + value);
            Assert.Less(current - previous, 0.03f, "Value " + value);
        }
    }

    [TestCase(0)]
    [TestCase(-1)]
    public void InvalidCapIsRejected(int cap)
    {
        Assert.Throws<System.ArgumentOutOfRangeException>(() => AuraIntensity.Resolve(10, cap));
    }
}
