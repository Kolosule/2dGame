using NUnit.Framework;
using Game.Hud.Core;

public class FlagStatusTextTests
{
    [TestCase(FlagStatus.AtBase, "SAFE", HudTone.Normal)]
    [TestCase(FlagStatus.Carried, "STOLEN!", HudTone.Danger)]
    [TestCase(FlagStatus.Dropped, "DROPPED - TOUCH TO RETURN", HudTone.Warning)]
    public void OwnFlag_WordingAndTone(FlagStatus status, string text, HudTone tone)
    {
        Assert.AreEqual(text, FlagStatusText.OwnFlag(status));
        Assert.AreEqual(tone, FlagStatusText.OwnFlagTone(status));
    }

    [TestCase(FlagStatus.AtBase, false, "AT ENEMY BASE")]
    [TestCase(FlagStatus.Carried, true, "YOU HAVE IT!")]
    [TestCase(FlagStatus.Carried, false, "TEAMMATE HAS IT")]
    [TestCase(FlagStatus.Dropped, false, "DROPPED - GRAB IT")]
    public void EnemyFlag_DistinguishesLocalCarrier(FlagStatus status, bool local, string text)
    {
        Assert.AreEqual(text, FlagStatusText.EnemyFlag(status, local));
    }

    [Test]
    public void CarrierObjective_EmptyUnlessCarrying()
    {
        Assert.AreEqual("", FlagStatusText.CarrierObjective(false, FlagStatus.Carried));
    }

    [Test]
    public void CarrierObjective_WarnsWhenOwnFlagIsNotHome()
    {
        Assert.AreEqual("TAKE THE FLAG TO YOUR BASE TO WIN",
            FlagStatusText.CarrierObjective(true, FlagStatus.AtBase));
        Assert.AreEqual("YOUR FLAG MUST BE HOME BEFORE YOU CAN CAPTURE",
            FlagStatusText.CarrierObjective(true, FlagStatus.Dropped));
    }
}
