using Game.Audio.Core;
using NUnit.Framework;

public class WindSpeedTests
{
    [TestCase(0f, 0f)]
    [TestCase(15f, 0f)]
    [TestCase(16f, 0f)]
    [TestCase(18f, 2f / 24f)]
    [TestCase(28f, 0.5f)]
    [TestCase(40f, 1f)]
    [TestCase(80f, 1f)]
    public void IntensityTracksSpeedAndClamps(float speed, float expected)
    {
        Assert.That(WindSpeed.Intensity(speed, 16f, 40f), Is.EqualTo(expected).Within(0.0001f));
    }

    [Test]
    public void InvalidSpeedAndCollapsedThresholdsAreSafe()
    {
        Assert.AreEqual(0f, WindSpeed.Intensity(float.NaN, 16f, 40f));
        Assert.AreEqual(0f, WindSpeed.Intensity(float.PositiveInfinity, 16f, 40f));
        Assert.AreEqual(0f, WindSpeed.Intensity(16f, 16f, 16f));
        Assert.AreEqual(1f, WindSpeed.Intensity(17f, 16f, 16f));
    }

    [Test]
    public void SmoothFadesInAndOutWithoutOvershooting()
    {
        Assert.That(WindSpeed.Smooth(0f, 1f, 0.06f, 0.12f), Is.EqualTo(0.5f).Within(0.0001f));
        Assert.That(WindSpeed.Smooth(1f, 0f, 0.125f, 0.25f), Is.EqualTo(0.5f).Within(0.0001f));
        Assert.AreEqual(0f, WindSpeed.Smooth(0.1f, 0f, 1f, 0.25f));
        Assert.AreEqual(1f, WindSpeed.Smooth(0f, 1f, 0f, 0f));
    }
}
