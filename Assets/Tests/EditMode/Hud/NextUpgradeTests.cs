using NUnit.Framework;
using Game.Hud.Core;

public class NextUpgradeTests
{
    [Test]
    public void PicksSmallestPositiveThreshold()
    {
        Assert.AreEqual(2, NextUpgrade.IndexOfSoonest(new[] { 30, 0, 12, 20 }));
    }

    [Test]
    public void TieGoesToEarliestPathPosition()
    {
        Assert.AreEqual(1, NextUpgrade.IndexOfSoonest(new[] { 0, 12, 12 }));
    }

    [Test]
    public void NothingLeft_ReturnsMinusOne()
    {
        Assert.AreEqual(-1, NextUpgrade.IndexOfSoonest(new[] { 0, 0, -1 }));
        Assert.AreEqual(-1, NextUpgrade.IndexOfSoonest(null));
    }
}
