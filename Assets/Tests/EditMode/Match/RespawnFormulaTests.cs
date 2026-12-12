using NUnit.Framework;
using Game.Match.Core;

public class RespawnFormulaTests
{
    private static readonly RespawnTuning Tuning = new RespawnTuning
    {
        StartSeconds = 3f, EndSeconds = 12f, FloorSeconds = 2f, PointsFalloff = 30f,
        SecondsPerDeath = 1f, MaxBaseSeconds = 20f
    };

    // Agreed design examples at Sudden Death: 2 + 10 * e^(-pts/30).
    [TestCase(0f, 12.00f, 0.00f)]
    [TestCase(10f, 9.17f, 2.83f)]
    [TestCase(20f, 7.13f, 4.87f)]
    [TestCase(30f, 5.68f, 6.32f)]
    public void SuddenDeath_LifePointsDiscountTimeAboveFloor(float points, float total, float bonus)
    {
        float progress = RespawnFormula.Progress(MatchPhase.SuddenDeath, 0f, 0f);
        RespawnDelay d = RespawnFormula.Compute(progress, 0, points, Tuning);

        Assert.AreEqual(12f, d.BaseSeconds, 1e-4f);
        Assert.AreEqual(total, d.TotalSeconds, 0.01f);
        Assert.AreEqual(bonus, d.BonusSeconds, 0.01f);
    }

    [TestCase(0f, 3f)]
    [TestCase(0.5f, 7.5f)]
    [TestCase(1f, 12f)]
    public void Base_RampsLinearlyWithProgress(float progress, float expectedBase)
    {
        Assert.AreEqual(expectedBase, RespawnFormula.Compute(progress, 0, 0f, Tuning).TotalSeconds, 1e-4f);
    }

    [Test]
    public void HugeLifePoints_ApproachButNeverUndercutFloor()
    {
        Assert.AreEqual(2f, RespawnFormula.Compute(1f, 0, 1e6f, Tuning).TotalSeconds, 1e-4f);
        Assert.Greater(RespawnFormula.Compute(1f, 0, 90f, Tuning).TotalSeconds, 2f);
    }

    [Test]
    public void NegativeOrNaNLifePoints_GiveNoBonus()
    {
        Assert.AreEqual(0f, RespawnFormula.Compute(1f, 0, -50f, Tuning).BonusSeconds, 1e-6f);
        Assert.AreEqual(0f, RespawnFormula.Compute(1f, 0, float.NaN, Tuning).BonusSeconds, 1e-6f);
    }

    [Test]
    public void BaseBelowFloor_IsRaisedToFloor()
    {
        var t = Tuning;
        t.StartSeconds = 1f;
        Assert.AreEqual(2f, RespawnFormula.Compute(0f, 0, 0f, t).TotalSeconds, 1e-4f);
    }

    // Sudden Death (time base 12s) with earlier deaths: base = 12 + 1s each, capped at 20s.
    [TestCase(3, 0f, 3f, 15.00f)]
    [TestCase(3, 30f, 3f, 6.78f)]   // 2 + 13 * e^-1: the life bonus also shrinks the death time
    [TestCase(8, 0f, 8f, 20.00f)]
    [TestCase(20, 0f, 8f, 20.00f)]  // cap
    [TestCase(-1, 0f, 0f, 12.00f)]  // defensive: never a negative death count
    public void PriorDeaths_AddSecondsUpToCap(int priorDeaths, float points, float deathSeconds, float total)
    {
        RespawnDelay d = RespawnFormula.Compute(1f, priorDeaths, points, Tuning);

        Assert.AreEqual(12f, d.TimeSeconds, 1e-4f);
        Assert.AreEqual(deathSeconds, d.DeathSeconds, 1e-4f);
        Assert.AreEqual(total, d.TotalSeconds, 0.01f);
    }

    [Test]
    public void ZeroMaxBase_MeansNoCap()
    {
        var t = Tuning;
        t.MaxBaseSeconds = 0f;
        Assert.AreEqual(32f, RespawnFormula.Compute(1f, 20, 0f, t).TotalSeconds, 1e-4f);
    }

    [Test]
    public void CapBelowTimeBase_ClampsTimeAndAddsNoDeathSeconds()
    {
        var t = Tuning;
        t.MaxBaseSeconds = 10f;
        RespawnDelay d = RespawnFormula.Compute(1f, 5, 0f, t);

        Assert.AreEqual(10f, d.TimeSeconds, 1e-4f);
        Assert.AreEqual(0f, d.DeathSeconds, 1e-4f);
    }

    [TestCase(MatchPhase.Live, 300f, 600f, 0.5f)]
    [TestCase(MatchPhase.Live, 900f, 600f, 1f)]   // Live can't exceed the end delay
    [TestCase(MatchPhase.Live, 300f, 0f, 0f)]     // non-positive duration -> start delay
    [TestCase(MatchPhase.SuddenDeath, 0f, 600f, 1f)]
    [TestCase(MatchPhase.Warmup, 300f, 600f, 0f)]
    [TestCase(MatchPhase.Countdown, 300f, 600f, 0f)]
    public void Progress_ByPhase(MatchPhase phase, float elapsed, float duration, float expected)
    {
        Assert.AreEqual(expected, RespawnFormula.Progress(phase, elapsed, duration), 1e-6f);
    }
}
