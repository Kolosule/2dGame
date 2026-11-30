using System;
using NUnit.Framework;
using Game.Combat.Core;

public class RangedChargeTests
{
    private static RangedCharge Ready() => new RangedCharge(true, 0, false, 0);

    [TestCase(-1, 5f)]
    [TestCase(0, 5f)]
    [TestCase(1, 5.546875f)]
    [TestCase(32, 22.5f)]
    [TestCase(63, 39.453125f)]
    [TestCase(64, 40f)]
    [TestCase(129, 40f)]
    [TestCase(640, 40f)]
    public void Speed_Reaches_Existing_Maximum_At_One_Second(int ticks, float expected)
    {
        Assert.AreEqual(expected, RangedCharge.ResolveSpeed(ticks, 1f / 64f, 5f, 40f, 1f), 0.00001f);
    }

    [TestCase(32)]
    [TestCase(64)]
    [TestCase(128)]
    public void Charge_Uses_Simulation_Time_Not_Render_Frames(int tickRate)
    {
        Assert.AreEqual(22.5f, RangedCharge.ResolveSpeed(tickRate / 2, 1f / tickRate, 5f, 40f, 1f));
        Assert.AreEqual(40f, RangedCharge.ResolveSpeed(tickRate, 1f / tickRate, 5f, 40f, 1f));
    }

    [TestCase(-1, 0f)]
    [TestCase(0, 0f)]
    [TestCase(16, 0.25f)]
    [TestCase(32, 0.5f)]
    [TestCase(64, 1f)]
    [TestCase(256, 1f)]
    public void Fraction_Matches_Projectile_Speed_And_Clamps(int ticks, float expected)
    {
        float fraction = RangedCharge.ResolveFraction(ticks, 1f / 64f, 1f);
        Assert.AreEqual(expected, fraction);
        Assert.AreEqual(5f + 35f * fraction,
            RangedCharge.ResolveSpeed(ticks, 1f / 64f, 5f, 40f, 1f));
    }

    [Test]
    public void Progress_Uses_The_Same_Elapsed_Ticks_Across_Tick_Wrap()
    {
        int elapsed = RangedCharge.ElapsedTicks(int.MinValue + 1, int.MaxValue - 1);
        Assert.AreEqual(3, elapsed);
        Assert.AreEqual(3f / 64f, RangedCharge.ResolveFraction(elapsed, 1f / 64f, 1f));
        Assert.AreEqual(0, RangedCharge.ElapsedTicks(99, 100));
    }

    [TestCase(0f)]
    [TestCase(-1f)]
    [TestCase(float.NaN)]
    public void Fraction_Rejects_Invalid_Charge_Time(float chargeTime)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => RangedCharge.ResolveFraction(1, 1f / 64f, chargeTime));
    }

    [Test]
    public void Spawn_Baselines_Input_Instead_Of_Replaying_Old_Clicks()
    {
        var charge = new RangedCharge();
        Assert.IsNull(charge.Sample(100, 13, true));
        Assert.IsFalse(charge.IsCharging);
        Assert.IsNull(charge.Sample(101, 14, false));
        Assert.IsNull(charge.Sample(102, 15, true));
        Assert.IsTrue(charge.IsCharging);
    }

    [Test]
    public void Holding_Does_Not_Fire_Even_After_Full_Charge()
    {
        RangedCharge charge = Ready();
        Assert.IsNull(charge.Sample(100, 1, true));
        Assert.IsNull(charge.Sample(228, 1, true));
        Assert.IsNull(charge.Sample(740, 1, true));
        Assert.IsTrue(charge.IsCharging);
        Assert.AreEqual(100, charge.StartTick);
        Assert.AreEqual(640, charge.Sample(740, 2, false));
    }

    [Test]
    public void Release_Fires_Once_And_Clears_Charge()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 1, true);
        Assert.AreEqual(64, charge.Sample(164, 2, false));
        Assert.IsFalse(charge.IsCharging);
        Assert.AreEqual(0, charge.StartTick);
        Assert.IsNull(charge.Sample(165, 2, false));
    }

    [Test]
    public void Consecutive_Shots_Wait_For_One_Second_Of_Cooldown()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 1, true, cooldownTicks: 64);
        Assert.AreEqual(1, charge.Sample(101, 2, false, cooldownTicks: 64));
        Assert.IsNull(charge.Sample(102, 3, true, cooldownTicks: 64));
        Assert.IsFalse(charge.IsCharging);
        Assert.IsNull(charge.Sample(103, 4, false, cooldownTicks: 64));
        Assert.IsNull(charge.Sample(165, 5, true, cooldownTicks: 64));
        Assert.IsTrue(charge.IsCharging);
        Assert.AreEqual(1, charge.Sample(166, 6, false, cooldownTicks: 64));
    }

    [Test]
    public void Complete_Tap_Between_Polls_Fires_Minimum_Charge_Once()
    {
        RangedCharge charge = Ready();
        Assert.AreEqual(0, charge.Sample(100, 2, false));
        Assert.IsFalse(charge.IsCharging);
        Assert.IsNull(charge.Sample(101, 2, false));
    }

    [Test]
    public void Release_And_Repress_Fires_Old_Charge_Without_Starting_New_Charge()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 1, true, cooldownTicks: 64);
        Assert.AreEqual(32, charge.Sample(132, 3, true, cooldownTicks: 64));
        Assert.IsFalse(charge.IsCharging);
        Assert.AreEqual(0, charge.StartTick);
        Assert.IsNull(charge.Sample(196, 3, true, cooldownTicks: 64));
        Assert.IsNull(charge.Sample(197, 4, false, cooldownTicks: 64));
        Assert.IsNull(charge.Sample(198, 5, true, cooldownTicks: 64));
        Assert.AreEqual(1, charge.Sample(199, 6, false, cooldownTicks: 64));
    }

    [Test]
    public void Tap_Then_Hold_Between_Polls_Fires_Tap_And_Blocks_Hold()
    {
        RangedCharge charge = Ready();
        Assert.AreEqual(0, charge.Sample(100, 3, true, cooldownTicks: 64));
        Assert.IsFalse(charge.IsCharging);
        Assert.IsTrue(charge.IsCoolingDown);
        Assert.AreEqual(100, charge.CooldownStartTick);
        Assert.IsNull(charge.Sample(164, 4, false, cooldownTicks: 64));
    }

    [TestCase(32)]
    [TestCase(64)]
    [TestCase(128)]
    public void Cooldown_Blocks_Taps_Until_Exact_Expiration_Tick(int tickRate)
    {
        RangedCharge charge = Ready();
        Assert.AreEqual(0, charge.Sample(100, 2, false, cooldownTicks: tickRate));
        Assert.IsNull(charge.Sample(100 + tickRate - 1, 4, false, cooldownTicks: tickRate));
        Assert.IsTrue(charge.IsCoolingDown);
        Assert.AreEqual(0, charge.Sample(100 + tickRate, 6, false, cooldownTicks: tickRate));
        Assert.AreEqual(100 + tickRate, charge.CooldownStartTick);
    }

    [Test]
    public void Holding_Through_Cooldown_Requires_A_Fresh_Press_After_Expiration()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 2, false, cooldownTicks: 64);
        Assert.IsNull(charge.Sample(163, 3, true, cooldownTicks: 64));
        Assert.IsNull(charge.Sample(164, 3, true, cooldownTicks: 64));
        Assert.IsNull(charge.Sample(228, 3, true, cooldownTicks: 64));
        Assert.IsFalse(charge.IsCharging);
        Assert.IsNull(charge.Sample(229, 4, false, cooldownTicks: 64));
        Assert.IsNull(charge.Sample(230, 5, true, cooldownTicks: 64));
        Assert.AreEqual(230, charge.StartTick);
        Assert.AreEqual(64, charge.Sample(294, 6, false, cooldownTicks: 64));
    }

    [Test]
    public void Cancellation_Does_Not_Reset_Or_Extend_Cooldown()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 2, false, cooldownTicks: 64);
        charge.Cancel(2, 1);
        Assert.IsTrue(charge.IsCoolingDown);
        Assert.AreEqual(100, charge.CooldownStartTick);
        Assert.IsNull(charge.Sample(163, 4, false, 1, cooldownTicks: 64));
        Assert.AreEqual(0, charge.Sample(164, 6, false, 1, cooldownTicks: 64));
    }

    [Test]
    public void Cancellation_Without_Input_Preserves_Cooldown_And_Baselines_Returned_Input()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 2, false, cooldownTicks: 64);
        charge.Cancel(null);
        Assert.IsTrue(charge.IsCoolingDown);
        Assert.IsNull(charge.Sample(164, 4, false, cooldownTicks: 64));
        Assert.IsFalse(charge.IsCoolingDown);
        Assert.AreEqual(0, charge.Sample(165, 6, false, cooldownTicks: 64));
    }

    [Test]
    public void Cooldown_Cancellation_Sequence_Discards_Stale_Clicks()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 2, false, cooldownTicks: 64);
        Assert.IsNull(charge.Sample(163, 4, false, 1, cooldownTicks: 64));
        Assert.AreEqual(1u, charge.CancellationSequence);
        Assert.IsNull(charge.Sample(164, 4, false, 1, cooldownTicks: 64));
        Assert.AreEqual(0, charge.Sample(165, 6, false, 1, cooldownTicks: 64));
    }

    [TestCase(0)]
    [TestCase(int.MaxValue - 31)]
    public void Cooldown_Handles_Tick_Zero_And_Wrap(int shotTick)
    {
        var charge = new RangedCharge(true, uint.MaxValue - 1, false, 0);
        Assert.AreEqual(0, charge.Sample(shotTick, 0, false, cooldownTicks: 64));
        Assert.IsNull(charge.Sample(unchecked(shotTick + 63), 2, false, cooldownTicks: 64));
        Assert.AreEqual(0, charge.Sample(unchecked(shotTick + 64), 4, false, cooldownTicks: 64));
    }

    [Test]
    public void Reconstructing_Rollback_State_Preserves_Cooldown_And_Shot_Replay()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 2, false, cooldownTicks: 64);
        charge.Sample(163, 3, true, cooldownTicks: 64);
        var snapshot = new RangedCharge(
            charge.HasInput, charge.InputSequence, charge.IsCharging, charge.StartTick,
            charge.CancellationSequence, charge.IsCoolingDown, charge.CooldownStartTick);

        Assert.IsNull(charge.Sample(164, 3, true, cooldownTicks: 64));
        charge.Sample(165, 4, false, cooldownTicks: 64);
        charge.Sample(166, 5, true, cooldownTicks: 64);
        int? first = charge.Sample(230, 6, false, cooldownTicks: 64);
        Assert.AreEqual(64, first);

        charge = snapshot;
        Assert.IsNull(charge.Sample(164, 3, true, cooldownTicks: 64));
        Assert.IsFalse(charge.IsCharging);
        charge.Sample(165, 4, false, cooldownTicks: 64);
        charge.Sample(166, 5, true, cooldownTicks: 64);
        Assert.AreEqual(first, charge.Sample(230, 6, false, cooldownTicks: 64));
        Assert.AreEqual(230, charge.CooldownStartTick);
        Assert.IsNull(charge.Sample(231, 6, false, cooldownTicks: 64));
    }

    [Test]
    public void Negative_Cooldown_Is_Explicitly_Rejected()
    {
        RangedCharge charge = Ready();
        Assert.Throws<ArgumentOutOfRangeException>(() => charge.Sample(100, 2, false, cooldownTicks: -1));
    }

    [Test]
    public void Cancel_With_Input_Requires_A_New_Press()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 1, true);
        charge.Cancel(1);
        Assert.IsFalse(charge.IsCharging);
        Assert.IsNull(charge.Sample(164, 1, true));
        Assert.IsNull(charge.Sample(165, 2, false));
        charge.Sample(166, 3, true);
        Assert.AreEqual(1, charge.Sample(167, 4, false));
    }

    [Test]
    public void Cancel_Without_Input_Discards_Stale_Edges_When_Input_Returns()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 1, true);
        charge.Cancel(null);
        Assert.IsFalse(charge.HasInput);
        Assert.IsNull(charge.Sample(300, 4, false));
        charge.Sample(301, 5, true);
        Assert.AreEqual(1, charge.Sample(302, 6, false));
    }

    [Test]
    public void Releasing_And_Repressing_A_Cancelled_Hold_Does_Not_Fire_The_Old_Charge()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 1, true);
        charge.Cancel(1);
        Assert.IsNull(charge.Sample(164, 3, true));
        Assert.IsTrue(charge.IsCharging);
        Assert.AreEqual(164, charge.StartTick);
        Assert.AreEqual(1, charge.Sample(165, 4, false));
    }

    [Test]
    public void Cancellation_Is_Retained_If_Its_First_Input_Sample_Is_Missing()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 1, true);
        Assert.IsNull(charge.Sample(300, 3, false, 1));
        Assert.IsFalse(charge.IsCharging);
        Assert.AreEqual(1u, charge.CancellationSequence);
        Assert.IsNull(charge.Sample(301, 3, false, 1));
        charge.Sample(302, 4, true, 1);
        Assert.AreEqual(1, charge.Sample(303, 5, false, 1));
    }

    [Test]
    public void Neutral_Button_State_Without_A_Release_Does_Not_Fire()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 1, true);
        Assert.IsNull(charge.Sample(110, 1, false));
        Assert.AreEqual(64, charge.Sample(164, 2, false));
    }

    [Test]
    public void Counter_Wrap_Preserves_Press_And_Release()
    {
        var charge = new RangedCharge(true, uint.MaxValue, false, 0);
        Assert.IsNull(charge.Sample(100, 0, true));
        Assert.AreEqual(64, charge.Sample(164, 1, false));
    }

    [Test]
    public void Tick_Zero_And_Tick_Wrap_Are_Valid_Charge_Starts()
    {
        RangedCharge charge = Ready();
        charge.Sample(0, 1, true);
        Assert.AreEqual(1, charge.Sample(1, 2, false));
        charge.Sample(int.MaxValue - 1, 3, true);
        Assert.AreEqual(3, charge.Sample(int.MinValue + 1, 4, false));
    }

    [Test]
    public void Rewinding_State_Reproduces_The_Same_Released_Speed()
    {
        RangedCharge charge = Ready();
        charge.Sample(100, 1, true);
        RangedCharge snapshot = charge;
        int? first = charge.Sample(164, 2, false);
        charge = snapshot;
        Assert.AreEqual(first, charge.Sample(164, 2, false));
        Assert.IsNull(charge.Sample(165, 2, false));
    }

    [TestCase(-1f, 40f, 2f)]
    [TestCase(41f, 40f, 2f)]
    [TestCase(0f, 0f, 2f)]
    [TestCase(5f, 40f, 0f)]
    [TestCase(5f, 40f, -1f)]
    [TestCase(float.NaN, 40f, 2f)]
    [TestCase(5f, float.PositiveInfinity, 2f)]
    [TestCase(5f, 40f, float.NaN)]
    public void Invalid_Tuning_Is_Explicitly_Rejected(float minimum, float maximum, float duration)
    {
        Assert.IsFalse(RangedCharge.IsConfigurationValid(minimum, maximum, duration));
        Assert.Throws<ArgumentException>(() => RangedCharge.ResolveSpeed(64, 1f / 64f, minimum, maximum, duration));
    }

    [TestCase(0f)]
    [TestCase(-1f)]
    [TestCase(float.NaN)]
    public void Invalid_Tick_Duration_Is_Explicitly_Rejected(float duration)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RangedCharge.ResolveSpeed(64, duration, 5f, 40f, 2f));
    }
}
