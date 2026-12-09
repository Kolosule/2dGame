using System.Globalization;
using System.Threading;
using NUnit.Framework;
using Game.Hud.Core;

public class RespawnReadoutTests
{
    [TestCase(8.2f, 9)]
    [TestCase(8.0f, 8)]
    [TestCase(0.01f, 1)]
    [TestCase(0f, 0)]
    [TestCase(-1f, 0)]
    public void CountdownSeconds_RoundsUpAndNeverNegative(float remaining, int expected)
    {
        Assert.AreEqual(expected, RespawnReadout.CountdownSeconds(remaining));
    }

    [TestCase(12f, 3.8f, "12.0s base - 3.8s life bonus")]
    [TestCase(12f, 0f, "12.0s base")]
    [TestCase(12f, 0.04f, "12.0s base")]
    public void Breakdown_ShowsBonusOnlyWhenVisible(float baseSeconds, float bonus, string expected)
    {
        Assert.AreEqual(expected, RespawnReadout.Breakdown(baseSeconds, bonus));
    }

    [Test]
    public void Breakdown_IgnoresCommaDecimalLocale()
    {
        CultureInfo previous = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            Assert.AreEqual("12.0s base - 3.8s life bonus", RespawnReadout.Breakdown(12f, 3.8f));
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = previous;
        }
    }
}
